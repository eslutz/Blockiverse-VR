using Blockiverse.Core;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Baked mono one-shots. Reserve two of six emitters for warnings. The
    // remaining four cover wildlife, tools and short nonverbal reactions.
    [DisallowMultipleComponent]
    public sealed partial class NpcSoundscape : MonoBehaviour
    {
        enum Cue : byte { None, Ambient, Warning, Recoil, Work, Startle }
        struct Emitter
        {
            public AudioSource source;
            public NpcAsset<AudioClip> asset;
            public int actor;
            public bool warning, incidental;
            public NpcCall call;
            public AmbientGesture gesture;
            public NpcKind kind;
            public int take;
            public BlockiverseAudioCategory category;
            public float gain;
            public bool Busy => asset != null || source != null && source.isPlaying;
        }

        // Presentation radii in metres, shared with NpcWorldPresenter. A cue's
        // emitter fades out at the same distance the presenter stops
        // triggering it, so the two must not drift apart.
        public const float WorkRange = 12, CallRange = 17, WarningRange = 22, FootfallRange = 10;

        public static float ReactionRange(NpcKind kind, NpcAction action) =>
            kind.Named() || kind.Worker() ? WorkRange : kind.Hostile() || action == NpcAction.Warn ? WarningRange : CallRange;

        public const int WorkTakes = 3;
        readonly System.Random workRandom = new();
        readonly int[] lastWork = new int[NpcCatalog.SpeciesCount];

        int NextWorkTake(int kind)
        {
            // Store one-based indices so zero marks the first visit.
            int previous = lastWork[kind];
            int take = previous == 0 ? workRandom.Next(WorkTakes) :
                (previous + workRandom.Next(WorkTakes - 1)) % WorkTakes;
            lastWork[kind] = take + 1;
            return take;
        }

        readonly Emitter[] voices = new Emitter[6];
        readonly float[] nextCall = new float[NpcCatalog.SpeciesCount];
        float nextWork, nextAmbient, nextStartle, nextStep;
        SceneBinding<BlockiverseAudioCuePlayer> surfaceBinding;
        BlockiverseAudioCuePlayer surfaces;
        SceneBinding<BlockiverseFeedbackSettings> binding;
        BlockiverseFeedbackSettings settings;

        static Cue Select(NpcKind kind, NpcAction action)
        {
            if (kind.Worker()) return action switch
            {
                NpcAction.Work => Cue.Work,
                NpcAction.Warn => Cue.Startle,
                _ => Cue.None
            };
            if (kind.Hostile()) return action switch
            {
                NpcAction.Telegraph or NpcAction.Warn => Cue.Warning,
                NpcAction.Recoil => Cue.Recoil,
                _ => Cue.None
            };
            if (!kind.Animal()) return Cue.None;
            if (kind == NpcKind.Chimehorn && action == NpcAction.Warn) return Cue.Warning;
            if (action is NpcAction.Graze or NpcAction.Dig or NpcAction.Guide) return Cue.Ambient;
            if (kind == NpcKind.GloamSnail && action == NpcAction.Cower) return Cue.Ambient;
            return NpcCatalog.Get(kind).Family is NpcFamily.Air or NpcFamily.Water &&
                action is NpcAction.Walk or NpcAction.Retreat ? Cue.Ambient : Cue.None;
        }

        public static string Recording(NpcKind kind, NpcAction action, int appearance = 0)
        {
            const string prefix = "FieldSounds/";
            var cue = Select(kind, action);
            if (cue == Cue.None) return null;
            if (cue == Cue.Startle) return prefix + "startle_" + (appearance % kind.AppearanceCount());
            if (cue == Cue.Work && appearance > 0 && appearance < WorkTakes)
                return prefix + NpcCatalog.Get(kind).Id + "_" + appearance;
            string suffix = cue == Cue.Recoil ? "_recoil" :
                kind == NpcKind.Chimehorn && cue == Cue.Warning ? "_warn" : "";
            return prefix + NpcCatalog.Get(kind).Id + suffix;
        }

        public void React(NpcView view, Vector3 position, bool changed = true)
        {
            var cue = Select(view.Kind, view.Action);
            if (changed) Silence(view.Id);
            if (cue == Cue.None || BlockiverseRuntimeState.IsGamePaused) return;
            float now = Time.time;
            int kind = (int)view.Kind;
            if (cue == Cue.Ambient)
            {
                // Action entry and idle calls use the same mastered takes, pose
                // envelopes and cooldowns. Movement belongs to the rig's stroke.
                if (!changed || now < nextCall[kind] || now < nextAmbient ||
                    NpcAmbientCalls.AnimalGesture(view.Kind) != AmbientGesture.Call ||
                    !TryAmbient(view, position, AmbientGesture.Call)) return;
                nextCall[kind] = now + 9 + (view.Id * 3 + (int)now) % 7;
                nextAmbient = now + 1.9f;
                return;
            }
            // Commit a telegraph only once, including when observers receive
            // multiple snapshots of the same windup. A school shares its call.
            if (cue is Cue.Warning or Cue.Recoil)
            {
                if (!changed || cue == Cue.Warning && view.Kind.Hostile() && view.Light > NpcCatalog.Dark) return;
            }
            else if (cue == Cue.Startle)
            {
                if (!changed || now < nextStartle) return;
                nextStartle = now + 2;
            }
            else
            {
                if (now < nextCall[kind] || now < nextWork) return;
                nextCall[kind] = now + 5 + (view.Id * 3 + (int)now) % 7;
                nextWork = now + 1.4f;
            }

            var category = cue switch
            {
                Cue.Startle => BlockiverseAudioCategory.NpcDialogue,
                Cue.Work => BlockiverseAudioCategory.Effects,
                _ => BlockiverseAudioCategory.Creatures
            };
            binding.Resolve(this, ref settings);
            float volume = Gain(category);
            if (volume <= 0) return;
            bool urgent = cue == Cue.Warning;
            if (urgent) InterruptAmbient();
            int slot = urgent ? 0 : 2;
            while (slot < voices.Length && voices[slot].Busy) slot++;
            if (slot == voices.Length)
            {
                if (!urgent) return;
                // Unity protects higher-priority voices under global pressure.
                // Apply the same ordering inside this local six-source pool.
                int weakest = -1;
                for (int i = 0; i < voices.Length; i++)
                {
                    if (voices[i].warning || voices[i].source.priority <= weakest) continue;
                    weakest = voices[i].source.priority;
                    slot = i;
                }
                if (slot == voices.Length) return;
            }

            int look = cue == Cue.Work ? NextWorkTake(kind) :
                cue == Cue.Startle ? view.Variant % view.Kind.AppearanceCount() : 0;
            ref Emitter emitter = ref Voice(slot);
            Release(ref emitter);
            emitter.asset = new NpcAsset<AudioClip>(Recording(view.Kind, view.Action, look));
            emitter.actor = view.Id;
            emitter.warning = urgent;
            emitter.incidental = false;
            emitter.category = category;
            emitter.gain = cue switch
            {
                Cue.Warning => .95f,
                Cue.Recoil => .47f,
                Cue.Work => .32f,
                Cue.Startle => .35f,
                _ => .38f
            };
            AudioSource voice = emitter.source;
            voice.transform.position = position;
            BlockiverseAudioCuePlayer.ConfigureSpatial(voice, ReactionRange(view.Kind, view.Action), 1.5f,
                urgent ? 16 : 155);
            SpatialSoundObstruction.ResetChannel(voice);
            SpatialSoundObstruction.SetGain(voice, volume * emitter.gain);
            voice.pitch = (view.Young ? 1.19f : 1f) + ((view.Id + (int)now) % 9 - 4) * .014f;
            BeginCue(ref emitter);
        }

        void BeginCue(ref Emitter emitter)
        {
            if (!emitter.asset.Ready || BlockiverseRuntimeState.IsGamePaused) return;
            if (emitter.asset.Value == null)
            {
                Release(ref emitter);
                return;
            }
            emitter.source.clip = emitter.asset.Value;
            emitter.source.Play();
            if (emitter.gesture == AmbientGesture.Greet)
            {
                captionUntil = Time.time + 1.45f;
                greeter = emitter.kind;
                caption = emitter.take switch { 0 => "Hi!", 1 => "Hey!", _ => "Hello!" };
            }
        }

        static void Release(ref Emitter emitter)
        {
            if (emitter.source != null)
            {
                emitter.source.Stop();
                emitter.source.clip = null;
            }
            emitter.asset?.Dispose();
            emitter.asset = null;
            emitter.actor = 0;
            emitter.warning = emitter.incidental = false;
            emitter.call = null;
            emitter.gesture = AmbientGesture.None;
        }

        ref Emitter Voice(int slot)
        {
            ref Emitter emitter = ref voices[slot];
            if (emitter.source == null)
            {
                var node = new GameObject("Field sound");
                node.transform.SetParent(transform, false);
                var source = emitter.source = node.AddComponent<AudioSource>();
                source.playOnAwake = false;
            }
            return ref emitter;
        }

        // Reuse the rotating terrain banks, but keep footfalls under the
        // creature slider and out of the two reserved warning channels.
        public void Footfall(NpcView view, Vector3 foot, Voxel.VoxelWorld world)
        {
            if (BlockiverseRuntimeState.IsGamePaused || Time.time < nextStep || !view.Kind.Animal()) return;
            int slot = voices.Length - 1;
            while (slot >= 4 && voices[slot].Busy) slot--;
            if (slot < 4) return;
            var probe = new Bounds(foot + Vector3.up * .25f, new Vector3(.35f, .5f, .35f));
            if (!BlockiverseLocomotionFeedback.TryResolveSurface(world, probe, out var surface)) return;
            binding.Resolve(this, ref settings);
            float volume = Gain(BlockiverseAudioCategory.Creatures);
            if (volume <= 0) return;
            surfaceBinding.Resolve(this, ref surfaces);
            if (surfaces == null || !surfaces.isActiveAndEnabled) return;
            var clip = surfaces.ResolveSurfaceFootstepClip(surface);
            if (clip == null) return;

            nextStep = Time.time + .074f;
            ref var emitter = ref Voice(slot);
            emitter.actor = view.Id;
            emitter.category = BlockiverseAudioCategory.Creatures;
            float size = Mathf.Clamp01(NpcCatalog.Get(view.Kind).Height * (view.Young ? .46f : .78f));
            emitter.gain = Mathf.Lerp(.18f, .46f, size);
            var voice = emitter.source;
            voice.transform.position = foot;
            BlockiverseAudioCuePlayer.ConfigureSpatial(voice, FootfallRange, 1.5f, 185);
            SpatialSoundObstruction.ResetChannel(voice);
            SpatialSoundObstruction.SetGain(voice, volume * emitter.gain);
            voice.pitch = Mathf.Lerp(1.61f, 1.03f, size) + ((int)(Time.time * 23) % 5 - 2) * .033f;
            voice.clip = clip;
            voice.Play();
        }

        float Gain(BlockiverseAudioCategory category) =>
            settings != null ? settings.ResolveVolume(category) : .8f;

        public void Silence(int actorId)
        {
            for (int i = 0; i < voices.Length; i++)
            {
                ref var v = ref voices[i];
                if (v.actor == actorId) Release(ref v);
            }
        }

        void Update()
        {
            if (Suppressed) InterruptAmbient();
            bool warning = false;
            for (int i = 0; i < voices.Length; i++)
            {
                ref var v = ref voices[i];
                if (v.source == null || v.actor == 0) continue;
                SpatialSoundObstruction.SetGain(v.source, Gain(v.category) * v.gain);
                if (v.asset != null && v.source.clip == null)
                {
                    // A pending stroke must recheck the current pose before it can start.
                    if (!NpcAmbientCalls.FollowsMotion(v.gesture)) BeginCue(ref v);
                }
                else if (!v.source.isPlaying && !AudioListener.pause) Release(ref v);
                warning |= v.warning && v.source.clip != null && v.source.volume > 0f;
            }
            if (settings != null) settings.SetCreatureWarning(warning);
        }

        void OnDisable()
        {
            for (int i = 0; i < voices.Length; i++) Release(ref voices[i]);
            captionUntil = 0;
            if (settings != null) settings.SetCreatureWarning(false);
        }

        void OnDestroy()
        {
            // These clips are shared Resources assets. Only destroy emitters.
            foreach (var voice in voices) if (voice.source != null) Destroy(voice.source.gameObject);
        }
    }
}
