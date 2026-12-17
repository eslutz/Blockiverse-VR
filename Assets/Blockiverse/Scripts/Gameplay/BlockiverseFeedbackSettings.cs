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
        [SerializeField, Range(0f, 1f)] float masterVolume = 1.0f;
        [SerializeField, Range(0f, 1f)] float effectsVolume = 1.0f;
        [SerializeField, Range(0f, 1f)] float uiVolume = 1.0f;
        [SerializeField, Range(0f, 1f)] float weatherVolume = 1.0f;
        public const float DefaultAmbienceVolume = 0.6f;
        [SerializeField, Range(0f, 1f)] float creatureVolume = .8f;
        // Default mix for wildlife, cave air and wind (audio rules, section 4).
        [SerializeField, Range(0f, 1f)] float ambienceVolume = DefaultAmbienceVolume;
        // Music defaults to a bed level under the world audio (§4 bus table: Music 50%).
        [SerializeField, Range(0f, 1f)] float musicVolume = 0.5f;
        [SerializeField] bool muteAll;
        [SerializeField, Range(0f, 1f)] float npcDialogueVolume = 1f;
        [SerializeField] bool npcCaptionBubbles = true;
        [SerializeField] bool hapticsEnabled = true;
        [SerializeField, Range(0f, 1f)] float hapticIntensity = 1.0f;
        [SerializeField] bool reducedFlash;
        [SerializeField] bool reducedParticles;
        // Easter egg: swaps block break/place back to the original synthesized
        // cues the game shipped with before the production audio pass.
        [SerializeField] bool classicBlockSounds;

        public float MasterVolume
        {
            get => masterVolume;
            set => masterVolume = Mathf.Clamp01(value);
        }

        public float EffectsVolume
        {
            get => effectsVolume;
            set => effectsVolume = Mathf.Clamp01(value);
        }

        public float UiVolume
        {
            get => uiVolume;
            set => uiVolume = Mathf.Clamp01(value);
        }

        public float WeatherVolume
        {
            get => weatherVolume;
            set => weatherVolume = Mathf.Clamp01(value);
        }

        public float AmbienceVolume
        {
            get => ambienceVolume;
            set => ambienceVolume = Mathf.Clamp01(value);
        }

        public float NpcDialogueVolume
        {
            get => npcDialogueVolume;
            set => npcDialogueVolume = float.IsFinite(value) ? Mathf.Clamp01(value) : 1f;
        }

        public bool NpcCaptionBubbles
        {
            get => npcCaptionBubbles;
            set => npcCaptionBubbles = value;
        }

        public float CreatureVolume
        {
            get => creatureVolume;
            set => creatureVolume = Mathf.Clamp01(value);
        }

        public float MusicVolume
        {
            get => musicVolume;
            set => musicVolume = Mathf.Clamp01(value);
        }

        public bool MuteAll
        {
            get => muteAll;
            set => muteAll = value;
        }

        public bool HapticsEnabled
        {
            get => hapticsEnabled;
            set => hapticsEnabled = value;
        }

        public float HapticIntensity
        {
            get => hapticIntensity;
            set => hapticIntensity = Mathf.Clamp01(value);
        }

        public bool ReducedFlash
        {
            get => reducedFlash;
            set => reducedFlash = value;
        }

        public bool ReducedParticles
        {
            get => reducedParticles;
            set => reducedParticles = value;
        }

        public bool ClassicBlockSoundsEnabled
        {
            get => classicBlockSounds;
            set => classicBlockSounds = value;
        }

        public float ResolveVolume(BlockiverseAudioCategory category)
        {
            if (muteAll)
                return 0f;

            float categoryVolume = category switch
            {
                BlockiverseAudioCategory.Ui => uiVolume,
                BlockiverseAudioCategory.Weather => weatherVolume,
                BlockiverseAudioCategory.Music => musicVolume,
                BlockiverseAudioCategory.Ambience => ambienceVolume,
                BlockiverseAudioCategory.Creatures => creatureVolume,
                BlockiverseAudioCategory.NpcDialogue => npcDialogueVolume,
                _ => effectsVolume
            };

            return Mathf.Clamp01(masterVolume * categoryVolume);
        }

        public float ResolveHapticIntensity()
        {
            return hapticsEnabled
                ? hapticIntensity
                : 0f;
        }

        void OnValidate()
        {
            MasterVolume = masterVolume;
            EffectsVolume = effectsVolume;
            UiVolume = uiVolume;
            WeatherVolume = weatherVolume;
            MusicVolume = musicVolume;
            AmbienceVolume = ambienceVolume;
            CreatureVolume = creatureVolume;
            NpcDialogueVolume = npcDialogueVolume;
            HapticIntensity = hapticIntensity;
        }
    }
}
