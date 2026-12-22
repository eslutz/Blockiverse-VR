using UnityEngine;

namespace Blockiverse.Gameplay
{
    public enum BlockiverseAudioCategory
    {
        Effects,
        Ui,
        Weather,
        Music,
        Ambience,
        Creatures,
        NpcDialogue
    }

    [DisallowMultipleComponent]
    public sealed class BlockiverseFeedbackSettings : MonoBehaviour
    {
        // The world fader preserves the authored relative mix. Voices and music
        // are independently adjustable and the master controls every category.
        public const float DefaultAmbienceVolume = .30f;
        public const float DefaultMusicVolume = .20f;
        [SerializeField, Range(0f, 1f)] float masterVolume = 1f;
        [SerializeField, Range(0f, 1f)] float worldVolume = 1f;
        [SerializeField, Range(0f, 1f)] float musicVolume = DefaultMusicVolume;
        [SerializeField, Range(0f, 1f)] float npcDialogueVolume = 1f;
        [SerializeField, Range(0f, 1f)] float hapticIntensity = 1f;
        [SerializeField] bool reduceEffects;
        [SerializeField] int captionPercent = 100;

        static float Safe(float value, float fallback = 1f) =>
            float.IsFinite(value) ? Mathf.Clamp01(value) : fallback;

        public float MasterVolume { get => masterVolume; set => masterVolume = Safe(value); }
        public float WorldVolume { get => worldVolume; set => worldVolume = Safe(value); }
        public float MusicVolume { get => musicVolume; set => musicVolume = Safe(value, DefaultMusicVolume); }
        public float NpcDialogueVolume { get => npcDialogueVolume; set => npcDialogueVolume = Safe(value); }
        public float HapticIntensity { get => hapticIntensity; set => hapticIntensity = Safe(value); }
        public bool ReduceEffects { get => reduceEffects; set => reduceEffects = value; }

        public int CaptionPercent
        {
            get => captionPercent;
            set => captionPercent = value is 0 or 50 or 75 or 100 or 150 or 200 ? value : 100;
        }

        // A live visit temporarily makes room for the microphone. The fade follows
        // the unscaled clock, even if the player leaves before it has finished.
        bool liveDialogue;
        float fadeFrom;
        double fadeStarted;

        float DialogueBlend(double now)
        {
            if (!liveDialogue && fadeFrom == 0f) return 0f;
            float progress = Mathf.Clamp01((float)(now - fadeStarted) / (liveDialogue ? .12f : .65f));
            return Mathf.SmoothStep(fadeFrom, liveDialogue ? 1f : 0f, progress);
        }

        public void SetLiveDialogue(bool active)
        {
            if (active == liveDialogue) return;
            double now = Time.unscaledTimeAsDouble;
            fadeFrom = DialogueBlend(now);
            fadeStarted = now;
            liveDialogue = active;
        }

        // These background loops share the Weather and Effects sliders with
        // gameplay cues. Apply their fade at the loop source, never to the bus.
        internal float BackgroundLoopScale =>
            Mathf.Lerp(1f, .12f, DialogueBlend(Time.unscaledTimeAsDouble));

        public float ResolveVolume(BlockiverseAudioCategory category)
        {
            float categoryVolume = category switch
            {
                BlockiverseAudioCategory.Music => musicVolume,
                BlockiverseAudioCategory.Ambience => worldVolume * DefaultAmbienceVolume,
                BlockiverseAudioCategory.Creatures => worldVolume * .8f,
                BlockiverseAudioCategory.NpcDialogue => npcDialogueVolume,
                _ => worldVolume
            };

            if (category is BlockiverseAudioCategory.Music or BlockiverseAudioCategory.Ambience)
            {
                // At most one fifth of the default bed. Never raise a quiet or muted slider.
                float normal = category == BlockiverseAudioCategory.Music ? DefaultMusicVolume : DefaultAmbienceVolume;
                categoryVolume = Mathf.Lerp(categoryVolume, .2f * Mathf.Min(categoryVolume, normal),
                    DialogueBlend(Time.unscaledTimeAsDouble));
            }
            return Mathf.Clamp01(masterVolume * categoryVolume);
        }

        public float ResolveHapticIntensity() => hapticIntensity;

        void OnValidate()
        {
            MasterVolume = masterVolume;
            WorldVolume = worldVolume;
            MusicVolume = musicVolume;
            NpcDialogueVolume = npcDialogueVolume;
            HapticIntensity = hapticIntensity;
            CaptionPercent = captionPercent;
        }
    }
}
