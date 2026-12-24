using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Blockiverse.Gameplay
{
    public sealed partial class BlockiverseAudioCuePlayer
    {
        // One reusable voice per loop. A reversing weather front can bring back the
        // fading voice without reloading a streaming clip or doubling the source.
        const float LoopFadeSeconds = 0.42f;
        const float OpenCutoffHz = 22000f;

        sealed class LoopVoice
        {
            public AudioSource Source;
            public AudioLowPassFilter Filter;
            public float Level;
            public float Target;
            public float FadePerSecond;
            public float Cutoff;
            public float CurrentCutoff = OpenCutoffHz;
            public bool Active => Source != null && Source.clip != null;

            public void Stop()
            {
                if (Source == null)
                    return;
                SpatialSoundObstruction.ResetChannel(Source);
                Source.Stop();
                Source.clip = null;
                if (Filter != null)
                    Filter.enabled = false;
            }
        }

        readonly Dictionary<BlockiverseAudioCue, LoopVoice> loops = new();
        Transform worldAudioRoot;
        // Let the rumble of the previous strike decay under the next one.
        // Allocate at most two sources, recycling the oldest during a burst.
        struct ThunderVoice
        {
            public AudioSource Source;
            public float Scale;
        }

        ThunderVoice currentThunder, previousThunder;
        AudioSource quench;
        AudioSource waterMotion;
        AudioLowPassFilter strokeFilter;
        float waterMotionScale;

        // The XR origin moves and rotates. Contact sounds and fire must stay
        // where the event occurred, including during a snap turn or a teleport.
        Transform WorldAudioRoot
        {
            get
            {
                if (!Application.isPlaying)
                    return transform;
                if (worldAudioRoot != null)
                    return worldAudioRoot;
                var root = new GameObject("Blockiverse Spatial Audio");
                if (gameObject.scene.IsValid() && gameObject.scene.isLoaded && root.scene != gameObject.scene)
                    SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                worldAudioRoot = root.transform;
                return worldAudioRoot;
            }
        }

        void OnDestroy()
        {
            if (worldAudioRoot == null)
                return;
            if (Application.isPlaying)
                Destroy(worldAudioRoot.gameObject);
            else
                DestroyImmediate(worldAudioRoot.gameObject);
        }

        static AudioSource CreateSource(string name, Transform parent)
        {
            var host = new GameObject(name);
            host.transform.SetParent(parent, worldPositionStays: false);
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            return source;
        }

        public bool StartLoop(BlockiverseAudioCue cue) => StartLoopInternal(cue, null, 1f, OpenCutoffHz, false);

        public bool StartLoopAt(BlockiverseAudioCue cue, Vector3 worldPosition) =>
            StartLoopInternal(cue, worldPosition, 1f, OpenCutoffHz, false);

        /// <summary>Set desired level relative to the player's mix. Zero fades a loop to a full stop.</summary>
        public void BlendLoop(BlockiverseAudioCue cue, float level, float cutoffHz = OpenCutoffHz,
            Vector3? worldPosition = null, float fadeInSeconds = LoopFadeSeconds)
        {
            if (!(level > 0f))
            {
                if (loops.TryGetValue(cue, out var voice) && voice.Active)
                {
                    voice.Target = 0f;
                    voice.FadePerSecond = 1f / LoopFadeSeconds;
                    if (!Application.isPlaying || !(ResolveVolume(cue) > 0f))
                        voice.Stop();
                }
                return;
            }

            StartLoopInternal(cue, worldPosition, Mathf.Clamp01(level), Mathf.Clamp(cutoffHz, 100f, OpenCutoffHz), true, fadeInSeconds);
        }

        bool StartLoopInternal(BlockiverseAudioCue cue, Vector3? position, float level, float cutoff, bool fade,
            float fadeInSeconds = LoopFadeSeconds)
        {
            if (!isActiveAndEnabled || !IsLoopCue(cue))
                return false;
            EnsureReferences();
            AudioClip clip = ResolveClip(cue);
            loops.TryGetValue(cue, out LoopVoice voice);
            // A muted loop still follows the listener under cover. Never start
            // a new voice while muted or restore the last outdoor mix indoors.
            if (clip == null || (!(ResolveVolume(cue) > 0f) &&
                (voice == null || !voice.Active || voice.Source.clip != clip)))
                return false;

            Transform parent = position.HasValue ? WorldAudioRoot : transform;
            if (voice == null || voice.Source == null)
            {
                voice = new LoopVoice { Source = CreateSource($"{cue} Loop Audio Source", parent) };
                loops[cue] = voice;
            }

            bool start = !voice.Active || voice.Source.clip != clip;
            AudioSource source = voice.Source;
            if (source.transform.parent != parent)
                source.transform.SetParent(parent, false);
            if (position.HasValue)
            {
                source.transform.position = position.Value;
                ConfigureSpatial(source, MaxDistanceFor(cue));
            }
            else
            {
                source.transform.localPosition = Vector3.zero;
                SpatialSoundObstruction.ResetChannel(source);
                source.spatialBlend = 0f;
            }

            if (start)
                voice.FadePerSecond = level / Mathf.Max(.01f, fadeInSeconds);
            else if (!Mathf.Approximately(level, voice.Target))
                voice.FadePerSecond = 1f / LoopFadeSeconds;
            voice.Target = level;
            voice.Cutoff = cutoff;
            if (start || !fade)
                voice.Level = fade && Application.isPlaying ? 0f : level;
            if (cutoff < OpenCutoffHz && voice.Filter == null)
                voice.Filter = source.TryGetComponent(out AudioLowPassFilter existing)
                    ? existing : source.gameObject.AddComponent<AudioLowPassFilter>();
            if (start)
                voice.CurrentCutoff = cutoff;

            ApplyLoopVolume(voice, cue, 0f);
            if (!start)
                return false;
            source.clip = clip;
            source.loop = true;
            source.Play();
            CuePlayed?.Invoke(cue, clip);
            return true;
        }

        public bool IsLoopActive(BlockiverseAudioCue cue) =>
            loops.TryGetValue(cue, out var voice) && voice.Active;

        public bool StopLoop(BlockiverseAudioCue cue)
        {
            if (!loops.TryGetValue(cue, out var voice) || !voice.Active)
                return false;
            voice.Stop();
            return true;
        }

        public void StopAllLoops()
        {
            foreach (var voice in loops.Values)
                voice.Stop();
        }

        int CountActiveLoopSources()
        {
            int active = 0;
            foreach (var voice in loops.Values)
                if (voice.Active)
                    active++;
            return active;
        }

        void RefreshLoopVolumes(float elapsed = 0f)
        {
            foreach (var pair in loops)
                if (pair.Value.Active)
                    ApplyLoopVolume(pair.Value, pair.Key, elapsed);
        }

        void ApplyLoopVolume(LoopVoice voice, BlockiverseAudioCue cue, float elapsed)
        {
            voice.Level = Mathf.MoveTowards(voice.Level, voice.Target, elapsed * voice.FadePerSecond);
            if (voice.Level <= 0f && voice.Target <= 0f)
            {
                voice.Stop();
                return;
            }

            if (voice.Filter != null)
            {
                // Keep the ramp independent of the last value retained by a
                // disabled Unity filter. A repeat poll with zero elapsed time
                // must not turn the filter back on after reaching open sky.
                voice.CurrentCutoff = Mathf.MoveTowards(voice.CurrentCutoff, voice.Cutoff,
                    elapsed * OpenCutoffHz / LoopFadeSeconds);
                SpatialSoundObstruction.SetCutoff(voice.Source, voice.Filter, voice.CurrentCutoff);
            }

            float level = ResolveVolume(cue, voice.Level);
            // Persistent sound leaking from the speakers can mask the pause
            // between turns. Ambience already fades in ResolveVolume. Keep
            // submersion, lava, thunder and other warnings at normal gain.
            if (feedbackSettings != null && cue is
                (BlockiverseAudioCue.RainLightLoop or BlockiverseAudioCue.RainHeavyLoop or
                 BlockiverseAudioCue.SnowWindLoop or BlockiverseAudioCue.WaterfallLoop or
                 BlockiverseAudioCue.TorchLoop or BlockiverseAudioCue.CampfireLoop))
                level *= feedbackSettings.BackgroundLoopScale;
            SetLevel(voice.Source, level);
        }

        static void SetLevel(AudioSource source, float level)
        {
            bool silent = !(level > 0f);
            if (source.mute != silent)
                source.mute = silent;
            SpatialSoundObstruction.SetGain(source, silent ? 0f : level);
        }

        // Thunder and swimming must be cancellable without cutting off the
        // menu click that paused the game.
        bool TryPlayEnvironmentalShot(BlockiverseAudioCue cue, AudioClip clip, float scale, float level, bool headSubmerged)
        {
            AudioSource source;
            if (cue is BlockiverseAudioCue.ThunderNear or BlockiverseAudioCue.ThunderFar)
            {
                if (currentThunder.Source != null && currentThunder.Source.isPlaying)
                    (previousThunder, currentThunder) = (currentThunder, previousThunder);
                if (currentThunder.Source == null)
                    currentThunder.Source = CreateSource("Thunder", transform);
                currentThunder.Scale = scale;
                source = currentThunder.Source;
            }
            else if (cue is BlockiverseAudioCue.WaterSplash or BlockiverseAudioCue.SwimStroke)
            {
                if (waterMotion == null)
                    waterMotion = CreateSource("Water Motion", transform);
                // Use the swimmer's head sample even if the weather bus is muted
                // or the submerged loop is still fading out at the surface.
                if (headSubmerged && strokeFilter == null)
                {
                    strokeFilter = waterMotion.gameObject.AddComponent<AudioLowPassFilter>();
                    strokeFilter.cutoffFrequency = 1250f;
                }
                if (strokeFilter != null)
                    strokeFilter.enabled = headSubmerged;
                waterMotionScale = scale;
                source = waterMotion;
            }
            else
                return false;

            source.clip = clip;
            SetLevel(source, level);
            source.Play();
            return true;
        }

        AudioSource emberPop;
        float emberPopScale;

        // A pop ends before the next burst. Its dedicated voice can be stopped
        // on immersion/pause without interrupting mining or UI feedback.
        void PlayEmberPop(Vector3 position, AudioClip clip, float scale, float level)
        {
            if (emberPop == null)
            {
                emberPop = CreateSource("Emberflow pop", WorldAudioRoot);
                ConfigureSpatial(emberPop, MaxDistanceFor(BlockiverseAudioCue.EmberPop));
            }
            SpatialSoundObstruction.ResetChannel(emberPop);
            emberPopScale = scale;
            emberPop.transform.position = position;
            emberPop.clip = clip;
            SetLevel(emberPop, level);
            emberPop.Play();
        }

        public void StopEmberPop() => StopShot(emberPop);

        void PlayQuench(Vector3 position, AudioClip clip, float level)
        {
            if (quench == null)
            {
                quench = CreateSource("Emberflow quench", WorldAudioRoot);
                ConfigureSpatial(quench, MaxDistanceFor(BlockiverseAudioCue.Quench));
            }
            SpatialSoundObstruction.ResetChannel(quench);
            quench.transform.position = position;
            quench.clip = clip;
            SetLevel(quench, level * .62f);
            quench.Play();
        }

        public void StopQuench() => StopShot(quench);

        void RefreshEnvironmentalShots()
        {
            if (emberPop != null && emberPop.isPlaying)
                SetLevel(emberPop, ResolveVolume(BlockiverseAudioCue.EmberPop, emberPopScale));
            if (quench != null && quench.isPlaying)
                SetLevel(quench, ResolveVolume(BlockiverseAudioCue.Quench, .62f));
            RefreshThunder(currentThunder);
            RefreshThunder(previousThunder);
            if (waterMotion != null && waterMotion.isPlaying)
                SetLevel(waterMotion, ResolveVolume(BlockiverseAudioCue.WaterSplash, waterMotionScale));
        }

        void RefreshThunder(ThunderVoice voice)
        {
            if (voice.Source != null && voice.Source.isPlaying)
                SetLevel(voice.Source, ResolveVolume(BlockiverseAudioCue.ThunderNear, voice.Scale));
        }

        public void StopThunder()
        {
            StopShot(currentThunder.Source);
            StopShot(previousThunder.Source);
        }

        public void StopWaterMotion() => StopShot(waterMotion);

        static void StopShot(AudioSource voice)
        {
            if (voice == null)
                return;
            voice.Stop();
            voice.clip = null;
        }
    }
}
