using Blockiverse.Core;
using Blockiverse.MetaPlatform;
using UnityEngine;

namespace Blockiverse.VR
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseDominantHandResolver : MonoBehaviour
    {
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        bool resolved;

        public void Configure(BlockiverseComfortSettings settings) => comfortSettings = settings;

        // Run before settings persistence loads in Start. A manual choice or
        // legacy profile must never be overwritten by a later XR restart.
        void Awake() => ApplySystemDominantHandIfUnset(MetaControllerHandPreference.Instance);

        public bool ApplySystemDominantHandIfUnset(IControllerHandPreference preference)
        {
            if (resolved) return false;
            if (comfortSettings == null) comfortSettings = GetComponent<BlockiverseComfortSettings>();
            if (comfortSettings == null) return false;
            resolved = true;
            if (BlockiversePlayerStorage.HasKey(BlockiverseSettingsPersistence.DominantHandPrefsKey) ||
                BlockiversePlayerStorage.HasKey(BlockiverseSettingsPersistence.SwapSticksPrefsKey))
                return false;

            if (preference.Read() is not { } hand)
            {
                BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap,
                    "System hand preference unavailable. Keeping the configured stick layout.", this);
                return false;
            }

            comfortSettings.SwapSticks = hand == BlockiverseControllerRole.Left;
            return true;
        }
    }
}
