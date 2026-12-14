using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    // The provider owns submersion. Edge events trigger the entry splash,
    // while current state drives loops even after a pause or audio restart.
    [DisallowMultipleComponent]
    public sealed class BlockiverseSwimFeedback : MonoBehaviour
    {
        // A stroke roughly every second and a half of continuous swimming. Slower than a real
        // swimmer's cadence on purpose: the player is gliding, not racing, and anything quicker
        // turns into the machine-gunning that footsteps were rate-capped to avoid.
        public const float StrokeIntervalSeconds = 1.5f;

        // Horizontal speed only, and deliberately not 0.35: that is exactly
        // BlockiverseSwimMotion.PassiveSinkSpeedMetersPerSecond, so a total-speed test at that
        // threshold strokes forever for a player sinking with no input at all.
        public const float StrokeMinimumSpeed = 0.30f;

        // A splash cannot repeat inside this window. ExitSwimming forces the state to Dry whenever
        // locomotion is suppressed or creative flight takes over — opening a menu while afloat does
        // it — so without this, closing the menu re-enters and splashes again without the player
        // ever having left the water.
        public const float ResplashLockoutSeconds = 1.5f;

        // Allow a short release when crossing the surface. An explicit stop,
        // scene change, or switch to molten fluid ends the water mix immediately.
        public const float SubmergedReleaseSeconds = 0.35f;

        // Anything faster than this in one frame is a teleport or a respawn, not motion: it would
        // otherwise register as a maximum-volume entry splash and a stroke on the same frame.
        public const float TeleportSpeedThreshold = 25.0f;

        [SerializeField] BlockiverseSwimProvider swimProvider;
        [SerializeField] BlockiverseAudioCuePlayer audioCuePlayer;

        Vector3 lastPosition;
        float lastDescentSpeed;
        float nextStrokeTime;
        float nextSplashAllowedTime;
        float submergedReleaseAt;
        bool subscribed;
        bool suspended;
        bool touchingEmberflow;
        BlockiverseWaterView waterView;
        VoxelWorld observedWorld;

        public BlockiverseSwimProvider SwimProvider => swimProvider;
        public BlockiverseAudioCuePlayer AudioCuePlayer => audioCuePlayer;

        public void Configure(BlockiverseSwimProvider provider, BlockiverseAudioCuePlayer cuePlayer)
        {
            Unsubscribe();
            StopFeedback();
            swimProvider = provider;
            audioCuePlayer = cuePlayer;
            if (isActiveAndEnabled)
                Subscribe();
        }

        void OnEnable()
        {
            ResolveReferences();
            waterView = GetComponentInParent<BlockiverseWaterView>();
            lastPosition = transform.position;
            suspended = false;
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
            StopFeedback();
        }

        void ResolveReferences()
        {
            if (swimProvider == null)
                swimProvider = GetComponent<BlockiverseSwimProvider>() ?? GetComponentInParent<BlockiverseSwimProvider>();

            if (audioCuePlayer == null)
                audioCuePlayer = GetComponent<BlockiverseAudioCuePlayer>() ?? FindAnyObjectByType<BlockiverseAudioCuePlayer>();
        }

        void Subscribe()
        {
            if (subscribed || swimProvider == null)
                return;

            swimProvider.StateChanged += OnSwimStateChanged;
            subscribed = true;
        }

        void Unsubscribe()
        {
            // Cleared even when the provider is already gone (a destroyed component reads null), or
            // a later Configure would see subscribed still true and never resubscribe.
            if (!subscribed)
                return;

            subscribed = false;

            if (swimProvider != null)
                swimProvider.StateChanged -= OnSwimStateChanged;
        }

        static bool InputActive => BlockiverseRuntimeState.AllowWorldInput && !BlockiverseRuntimeState.IsGamePaused;

        void OnSwimStateChanged(SwimState previous, SwimState next, FluidFamily family)
        {
            if (!InputActive || suspended || swimProvider == null || !swimProvider.isActiveAndEnabled)
                return;
            if (!ShouldSplash(previous, next, family) || Time.time < nextSplashAllowedTime)
                return;
            nextSplashAllowedTime = Time.time + ResplashLockoutSeconds;
            nextStrokeTime = Time.time + StrokeIntervalSeconds;
            if (waterView != null)
                waterView.EmitEntrySplash();
            if (audioCuePlayer != null && audioCuePlayer.isActiveAndEnabled)
                audioCuePlayer.PlayCue(BlockiverseAudioCue.WaterSplash, EntrySplashScale(lastDescentSpeed));
        }

        void LateUpdate()
        {
            Vector3 position = transform.position;
            Vector3 delta = position - lastPosition;
            lastPosition = position;
            var world = swimProvider != null ? swimProvider.World : null;
            if (observedWorld != null && world != observedWorld)
                StopFeedback();
            observedWorld = world;
            if (!InputActive || swimProvider == null || !swimProvider.isActiveAndEnabled || world == null)
            {
                if (!suspended)
                    StopFeedback();
                suspended = true;
                return;
            }

            if (suspended)
            {
                // Suppression resets the provider to dry. Regaining control
                // underwater is not a second physical entry.
                nextSplashAllowedTime = Time.time + ResplashLockoutSeconds;
                nextStrokeTime = Time.time + StrokeIntervalSeconds;
                suspended = false;
            }
            float dt = Time.deltaTime;
            bool teleported = dt <= 0f || delta.sqrMagnitude > TeleportSpeedThreshold * TeleportSpeedThreshold * dt * dt;
            lastDescentSpeed = teleported ? 0f : Mathf.Max(0f, -delta.y / dt);

            bool emberflow = swimProvider.Family == FluidFamily.Emberflow && swimProvider.State != SwimState.Dry;
            bool audioEnabled = audioCuePlayer != null && audioCuePlayer.isActiveAndEnabled;
            if (audioEnabled)
                ReconcileLoops(emberflow);
            if (emberflow || teleported || !swimProvider.IsSwimming || Time.time < nextStrokeTime)
                return;

            // The passive sink and treading at rest are not strokes.
            float threshold = StrokeMinimumSpeed * dt;
            if (delta.x * delta.x + delta.z * delta.z < threshold * threshold)
                return;
            nextStrokeTime = Time.time + StrokeIntervalSeconds;
            if (audioEnabled)
                audioCuePlayer.PlaySwimStroke(swimProvider.Submersion.HeadSubmerged);
            if (waterView != null && waterView.isActiveAndEnabled)
                waterView.EmitStroke();
        }

        void ReconcileLoops(bool emberflow)
        {
            if (touchingEmberflow != emberflow)
            {
                audioCuePlayer.StopWaterMotion();
                touchingEmberflow = emberflow;
            }
            bool underwater = ShouldLoopSubmerged(swimProvider.State, swimProvider.Family,
                swimProvider.Submersion.HeadSubmerged);
            if (underwater)
                submergedReleaseAt = Time.time + SubmergedReleaseSeconds;
            bool linger = !emberflow && Time.time < submergedReleaseAt &&
                audioCuePlayer.IsLoopActive(BlockiverseAudioCue.SubmergedLoop);
            SetLoop(BlockiverseAudioCue.SubmergedLoop, underwater || linger);
            if (emberflow)
                audioCuePlayer.StopLoop(BlockiverseAudioCue.MoltenShore);
            SetLoop(BlockiverseAudioCue.EmberflowLoop, emberflow);
        }

        void SetLoop(BlockiverseAudioCue cue, bool wanted)
        {
            if (audioCuePlayer.IsLoopActive(cue) == wanted)
                return;
            if (wanted)
                audioCuePlayer.StartLoop(cue);
            else
                audioCuePlayer.StopLoop(cue);
        }

        void StopFeedback()
        {
            observedWorld = null;
            lastDescentSpeed = 0f;
            touchingEmberflow = false;
            submergedReleaseAt = nextStrokeTime = nextSplashAllowedTime = 0f;
            if (audioCuePlayer == null)
                return;
            audioCuePlayer.StopLoop(BlockiverseAudioCue.SubmergedLoop);
            audioCuePlayer.StopLoop(BlockiverseAudioCue.EmberflowLoop);
            audioCuePlayer.StopWaterMotion();
        }

        /// <summary>
        /// True when this transition is the player actually entering the water.
        /// Wading is walking, not entry: footsteps already cover shallow water through the Water
        /// surface bank, so splashing there would double up on every step.
        /// </summary>
        public static bool ShouldSplash(SwimState previous, SwimState next, FluidFamily family)
        {
            if (family == FluidFamily.Emberflow)
                return false;

            bool wasOut = previous == SwimState.Dry || previous == SwimState.Wading;
            bool isIn = next == SwimState.Swimming || next == SwimState.Surfaced;
            return wasOut && isIn;
        }

        /// <summary>
        /// True while the head is under. This is the same line the underwater view switches on,
        /// so the sound changes at the moment the view does rather than a beat away from it.
        /// </summary>
        public static bool ShouldLoopSubmerged(SwimState state, FluidFamily family, bool headSubmerged = false) =>
            family != FluidFamily.Emberflow &&
            (state == SwimState.Swimming || (state == SwimState.Wading && headSubmerged));

        // A step off a bank barely registers; a fall from height lands full. Floored so a
        // gentle entry is still audible rather than silently swallowed.
        public static float EntrySplashScale(float descentSpeedMetersPerSecond)
        {
            const float quietEntry = 1.0f;
            const float loudEntry = 6.0f;
            float t = Mathf.InverseLerp(quietEntry, loudEntry, descentSpeedMetersPerSecond);
            return Mathf.Lerp(0.45f, 1.0f, t);
        }
    }
}
