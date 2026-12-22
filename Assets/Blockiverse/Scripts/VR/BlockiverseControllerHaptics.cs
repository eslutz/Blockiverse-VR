using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using Blockiverse.Core;
using Blockiverse.Gameplay;

namespace Blockiverse.VR
{
    public readonly struct BlockiverseHapticPattern
    {
        public BlockiverseHapticPattern(float amplitude, float durationSeconds)
        {
            Amplitude = float.IsFinite(amplitude) ? Mathf.Clamp01(amplitude) : 0f;
            DurationSeconds = float.IsFinite(durationSeconds) ? Mathf.Max(0f, durationSeconds) : 0f;
        }

        public float Amplitude { get; }
        public float DurationSeconds { get; }

        public static BlockiverseHapticPattern BlockBreak => new(0.6f, 0.05f);
        public static BlockiverseHapticPattern BlockPlace => new(0.4f, 0.04f);
        public static BlockiverseHapticPattern UiTick => new(0.25f, 0.02f);
        public static BlockiverseHapticPattern UiClick => new(0.34f, 0.035f);
        public static BlockiverseHapticPattern Pickup => new(.43f, .055f);
        public static BlockiverseHapticPattern Strike => new(.58f, .065f);
        public static BlockiverseHapticPattern StrikeRefused => new(.17f, .065f);
        public static BlockiverseHapticPattern CraftSuccess => new(0.28f, 0.04f);
        public static BlockiverseHapticPattern CraftFail => new(0.18f, 0.06f);
        public static BlockiverseHapticPattern PlayerDamage => new(0.35f, 0.08f);
        public static BlockiverseHapticPattern LowHealth => new(0.22f, 0.12f);
        public static BlockiverseHapticPattern PlayerDeath => new(0.5f, 0.12f);
        public static BlockiverseHapticPattern TeleportRefused => new(.17f, .075f);
        public static BlockiverseHapticPattern TeleportLand => new(0.22f, 0.04f);
        public static BlockiverseHapticPattern SnapTurn => new(0.16f, 0.025f);

        public BlockiverseHapticPattern Scale(float intensity)
        {
            return new BlockiverseHapticPattern(Amplitude * Mathf.Clamp01(intensity), DurationSeconds);
        }
    }

    public sealed class BlockiverseControllerHaptics : MonoBehaviour, IXRHapticImpulseChannel
    {
        [SerializeField] BlockiverseControllerRole role;

        static readonly System.Collections.Generic.List<InputDevice> DeviceScratch = new();
        InputDevice cachedDevice;
        BlockiverseInputRig rig;
        BlockiverseFeedbackSettings settings;
        double impulseEndsAt;

        // A requested impulse has passed the local accessibility and focus gates.
        // The XR runtime may still have no controller with haptic support.
        public event System.Action<BlockiverseHapticPattern> ImpulseRequested;

        void OnEnable() => ResolveOwner();
        void OnDisable() => StopActiveImpulse();

        void OnTransformParentChanged()
        {
            StopActiveImpulse();
            ResolveOwner();
        }

        void ResolveOwner()
        {
            rig = GetComponentInParent<BlockiverseInputRig>();
            settings = GetComponentInParent<BlockiverseFeedbackSettings>();
        }

        internal void StopActiveImpulse()
        {
            if (cachedDevice.isValid && Time.realtimeSinceStartupAsDouble < impulseEndsAt)
                cachedDevice.StopHaptics();
            impulseEndsAt = 0;
        }

        public BlockiverseControllerRole Role => role;

        public void Configure(BlockiverseControllerRole controllerRole)
        {
            StopActiveImpulse();
            role = controllerRole;
            cachedDevice = default;
        }

        public bool SendPattern(BlockiverseHapticPattern pattern, BlockiverseFeedbackSettings source = null)
        {
            if (!isActiveAndEnabled || (rig != null && (rig.InputSuspended || !rig.isActiveAndEnabled)))
                return false;

            // Interaction, teleport and snap turn all pass through here. Scale once.
            if (source == null)
                source = settings;
            if (source != null)
                pattern = pattern.Scale(source.ResolveHapticIntensity());
            if (pattern.Amplitude <= 0f || pattern.DurationSeconds <= 0f)
                return false;

            ImpulseRequested?.Invoke(pattern);
            if (!TryGetCachedImpulseDevice(out InputDevice device) ||
                !device.SendHapticImpulse(0u, pattern.Amplitude, pattern.DurationSeconds))
                return false;

            impulseEndsAt = Time.realtimeSinceStartupAsDouble + pattern.DurationSeconds;
            return true;
        }

        // XRI channel semantics allow devices to ignore frequency. Use the XR
        // device for both delivery and explicit cancellation on tracking loss.
        bool IXRHapticImpulseChannel.SendHapticImpulse(float amplitude, float duration, float frequency) =>
            SendImpulse(amplitude, duration);

        public bool SendImpulse(float amplitude, float durationSeconds) =>
            SendPattern(new BlockiverseHapticPattern(amplitude, durationSeconds));

        bool TryGetCachedImpulseDevice(out InputDevice device)
        {
            if (SupportsImpulse(cachedDevice))
            {
                device = cachedDevice;
                return true;
            }

            InputDeviceCharacteristics hand = role == BlockiverseControllerRole.Left
                ? InputDeviceCharacteristics.Left
                : InputDeviceCharacteristics.Right;

            InputDeviceCharacteristics characteristics =
                InputDeviceCharacteristics.Controller | hand;

            DeviceScratch.Clear();
            InputDevices.GetDevicesWithCharacteristics(characteristics, DeviceScratch);

            foreach (InputDevice candidate in DeviceScratch)
            {
                if (SupportsImpulse(candidate))
                {
                    cachedDevice = candidate;
                    device = candidate;
                    return true;
                }
            }

            device = default;
            return false;
        }

        static bool SupportsImpulse(InputDevice device) =>
            device.isValid &&
            device.TryGetHapticCapabilities(out HapticCapabilities capabilities) &&
            capabilities.supportsImpulse;
    }
}
