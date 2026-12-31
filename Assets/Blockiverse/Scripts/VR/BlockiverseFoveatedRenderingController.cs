using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Blockiverse.VR
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseFoveatedRenderingController : MonoBehaviour
    {
        // Prefer the provider's low fixed tier. Foveation bands cannot
        // be blended by the scene shader. Keep dynamic resolution independent.
        public const float DefaultFoveatedRenderingLevel = 0.33f;
        const float RetryIntervalSeconds = 0.5f;

        [SerializeField, Range(0.0f, 1.0f)] float foveatedRenderingLevel = DefaultFoveatedRenderingLevel;
        [SerializeField] bool allowGazeTrackedFoveation;

        readonly List<XRDisplaySubsystem> displaySubsystems = new();
        float nextApplyTime;
        bool appliedToRunningDisplay;
        XRDisplaySubsystem appliedDisplay;
        float reportedLevel;

        public float FoveatedRenderingLevel => foveatedRenderingLevel;
        public bool AllowGazeTrackedFoveation => allowGazeTrackedFoveation;
        public bool AppliedToRunningDisplay => appliedToRunningDisplay && appliedDisplay != null && appliedDisplay.running;
        public float ReportedLevel => AppliedToRunningDisplay ? reportedLevel : 0f;

        public void Configure(float level, bool allowGazeTracking = false)
        {
            foveatedRenderingLevel = Mathf.Clamp01(level);
            allowGazeTrackedFoveation = allowGazeTracking;
            appliedToRunningDisplay = false;
            TryApply();
        }

        void OnEnable()
        {
            TryApply();
        }

        void OnDisable() => InvalidateDisplay();

        void OnApplicationPause(bool paused) => InvalidateDisplay();

        void InvalidateDisplay()
        {
            appliedDisplay = null;
            appliedToRunningDisplay = false;
            nextApplyTime = 0f;
        }

        void Update()
        {
            if (Time.unscaledTime < nextApplyTime)
                return;

            // A session can be restarted on the same subsystem. Check readback even
            // after a successful apply, without writing settings every frame.
            if (AppliedToRunningDisplay && appliedDisplay.foveatedRenderingLevel == reportedLevel &&
                appliedDisplay.foveatedRenderingFlags == RequestedFlags)
            {
                nextApplyTime = Time.unscaledTime + RetryIntervalSeconds;
                return;
            }

            TryApply();
        }

        XRDisplaySubsystem.FoveatedRenderingFlags RequestedFlags => allowGazeTrackedFoveation
            ? XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed : 0;

        public bool TryApply()
        {
            InvalidateDisplay();
            nextApplyTime = Time.unscaledTime + RetryIntervalSeconds;
            displaySubsystems.Clear();
            SubsystemManager.GetSubsystems(displaySubsystems);

            foreach (XRDisplaySubsystem displaySubsystem in displaySubsystems)
            {
                if (displaySubsystem == null || !displaySubsystem.running)
                    continue;

                displaySubsystem.foveatedRenderingFlags = RequestedFlags;
                displaySubsystem.foveatedRenderingLevel = foveatedRenderingLevel;
                // Providers can quantize the level to a discrete hardware setting.
                float level = displaySubsystem.foveatedRenderingLevel;
                if (displaySubsystem.foveatedRenderingFlags != RequestedFlags ||
                    !(foveatedRenderingLevel > 0f ? level > 0f : level == 0f))
                    continue;

                reportedLevel = level;
                appliedDisplay = displaySubsystem;
                appliedToRunningDisplay = true;
                break;
            }

            return appliedToRunningDisplay;
        }
    }
}
