using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

namespace Blockiverse.VR
{
    // The stick stays head-relative. Vertical movement uses the same collision
    // path as swimming, through XRI's constrained body manipulator.
    [DisallowMultipleComponent]
    public sealed class BlockiverseCreativeFlightController : LocomotionProvider, IGravityController
    {
        public const float AirborneDelay = .15f;
        // Matches the swim provider's ramp so rising and descending feel the same in both.
        const float VerticalAccelerationMetersPerSecondSquared = 6.0f;

        [SerializeField] BlockiverseInputRig inputRig;
        [SerializeField] CreativeWorldManager worldManager;
        SceneBinding<CreativeWorldManager> worldBinding;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        BlockiverseGaitCycle gaitCycle;
        [SerializeField] bool flightEnabledDefault;

        bool hasExplicitFlightState;
        bool requestedFlightActive;
        bool providerStateInitialized;
        bool lastProviderActive;
        double? airborneSince;
        bool gravityLockHeld;
        bool registeredAsGravityController;
        float verticalVelocity;

        public XROriginMovement transformation { get; set; } = new XROriginMovement();

        // Exposed for the same reason the swim provider exposes it: a lock taken and never released
        // strands the player hanging in mid-air with no way to fall.
        public bool GravityLockHeld => gravityLockHeld;

        public float VerticalVelocity => verticalVelocity;

        public BlockiverseInputRig InputRig => inputRig;
        public bool IsFlightActive { get; private set; }
        public bool FlightEnabledDefault
        {
            get => flightEnabledDefault;
            set => flightEnabledDefault = value;
        }

        public bool CanStartFlight => IsCreativePlayer() && inputRig != null && !InWater;
        bool InWater => inputRig.SwimProvider != null && inputRig.SwimProvider.State != SwimState.Dry;

        public void Configure(
            BlockiverseInputRig rig,
            CreativeWorldManager manager = null,
            MultiplayerSurvivalSync sync = null)
        {
            if (inputRig != rig)
            {
                // The cached gait belongs to the old rig; leaving it would keep suppressing the old
                // rig's cycle while the new rig's cycle never learns about flight.
                if (gaitCycle != null)
                    gaitCycle.ExternallySuppressed = false;

                gaitCycle = null;
                inputRig = rig;
            }

            if (manager != null)
                worldBinding.Assign(ref worldManager, manager);
            if (sync != null)
                syncBinding.Assign(ref survivalSync, sync);
            if (Application.isPlaying)
                ApplyFlightState();
        }

        protected override void Awake()
        {
            base.Awake();

            // Applied after gravity and jump, which both sit at 0, so flight's vertical motion
            // wins on the entry frame before the gravity lock has taken effect.
            transformationPriority = 1;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            DiscoverDependencies();
            RegisterAsGravityController();
            ApplyFlightState();
        }

        protected override void OnDisable()
        {
            // Releasing here is what stops a disabled provider leaving gravity off forever, which
            // would hang the player motionless in mid-air with nothing to explain why.
            ReleaseGravityLock();
            verticalVelocity = 0.0f;
            ApplyProviderState(active: false);
            IsFlightActive = false;
            base.OnDisable();
        }

        void Update()
        {
            UpdateFlightToggleInput();
            ApplyFlightState();
            TickFlightMotion(Time.deltaTime);
        }

        // World transitions restore a mode, never velocity or half a double tap.
        public void ResetForWorld(bool flying)
        {
            ReleaseGravityLock();
            if (locomotionState == LocomotionState.Moving)
                TryEndLocomotion();
            verticalVelocity = 0f;
            airborneSince = null;
            SetFlightActive(flying);
        }

        public void SetFlightActive(bool active)
        {
            hasExplicitFlightState = true;
            requestedFlightActive = active;
            ApplyFlightState();
        }

        public void ApplyFlightState()
        {
            DiscoverDependencies();

            bool creative = IsCreativePlayer();
            if (!creative)
            {
                hasExplicitFlightState = false;
                requestedFlightActive = false;
            }

            bool active = creative && IsFlightRequestedActive();
            ApplyProviderState(active);
            IsFlightActive = active;
        }

        public static bool FlightRequested(bool flying, bool grounded, bool inWater,
            double airborneSeconds, bool upPressed, bool downHeld) =>
            flying ? !(grounded && downHeld)
                : !inWater && !grounded && upPressed && airborneSeconds >= AirborneDelay;

        void DiscoverDependencies()
        {
            if (inputRig == null)
            {
                BlockiverseInputRig discoveredRig = GetComponent<BlockiverseInputRig>() ?? GetComponentInParent<BlockiverseInputRig>();
                if (discoveredRig != null)
                    inputRig = discoveredRig;
            }

            if (!Application.isPlaying)
                return;

            worldBinding.Resolve(this, ref worldManager, FindObjectsInactive.Include);

            syncBinding.Resolve(this, ref survivalSync, FindObjectsInactive.Include);
        }

        bool IsCreativePlayer()
        {
            if ((worldBinding.HasBound && worldManager == null) || (syncBinding.HasBound && survivalSync == null))
                return false;
            if (survivalSync != null)
                return survivalSync.CurrentMode == PlayerModeState.Creative;

            return worldManager != null && worldManager.GameMode == WorldGameMode.Creative;
        }

        bool IsFlightRequestedActive()
        {
            return hasExplicitFlightState ? requestedFlightActive : flightEnabledDefault;
        }

        void UpdateFlightToggleInput()
        {
            if (inputRig == null || !IsCreativePlayer() || inputRig.LocomotionSuppressed ||
                !BlockiverseRuntimeState.AllowWorldInput)
            {
                airborneSince = null;
                return;
            }
            double now = Time.unscaledTimeAsDouble;
            bool grounded = inputRig.IsGrounded;
            if (grounded || InWater) airborneSince = null;
            else airborneSince ??= now;
            bool active = FlightRequested(IsFlightActive, grounded, InWater,
                now - (airborneSince ?? now), inputRig.UpPressed, inputRig.CrouchHeldRaw);
            if (active == IsFlightActive) return;
            if (!active) inputRig.WaitForDownRelease();
            SetFlightActive(active);
        }

        void TickFlightMotion(float deltaSeconds)
        {
            bool suppressed = inputRig != null && inputRig.LocomotionSuppressed;

            if (!Application.isPlaying || !IsFlightActive || suppressed)
            {
                ReleaseGravityLock();
                verticalVelocity = 0.0f;

                if (locomotionState == LocomotionState.Moving)
                    TryEndLocomotion();

                return;
            }

            float walkSpeed = inputRig != null && inputRig.ComfortSettings != null
                ? inputRig.ComfortSettings.ContinuousMoveSpeed : 1.8f;
            float target = ResolveVerticalTarget(inputRig != null && inputRig.UpHeld,
                inputRig != null && inputRig.CrouchHeldRaw, inputRig != null && inputRig.SprintActive, walkSpeed);
            verticalVelocity = Mathf.MoveTowards(
                verticalVelocity, target, VerticalAccelerationMetersPerSecondSquared * deltaSeconds);

            // Hovering is genuinely not moving. Ending locomotion here keeps "Moving" meaning what
            // it says, exactly as the swim provider does at neutral buoyancy.
            if (Mathf.Approximately(verticalVelocity, 0.0f))
            {
                if (locomotionState == LocomotionState.Moving)
                    TryEndLocomotion();

                return;
            }

            // Re-requested every frame and deliberately NOT gated on the return value: the mediator
            // answers false once this provider is already Moving, so treating that as failure
            // queues motion on the entry frame and never again.
            TryStartLocomotionImmediately();

            if (locomotionState != LocomotionState.Moving)
                return;

            transformation.motion = new Vector3(0.0f, verticalVelocity * deltaSeconds, 0.0f);
            TryQueueTransformation(transformation);
        }

        public static float ResolveVerticalTarget(bool riseHeld, bool sinkHeld, bool sprintActive,
            float walkSpeed = 1.8f)
        {
            if (riseHeld == sinkHeld) return 0f;
            float speed = BlockiverseInputRig.ResolveHorizontalMoveSpeed(walkSpeed, sprintActive, true);
            return riseHeld ? speed : -speed;
        }

        void AcquireGravityLock()
        {
            if (gravityLockHeld || inputRig == null || inputRig.GravityProvider == null)
                return;

            gravityLockHeld = TryLockGravity(GravityOverride.ForcedOff);
        }

        void ReleaseGravityLock()
        {
            if (!gravityLockHeld)
                return;

            RemoveGravityLock();
            gravityLockHeld = false;
        }

        // GravityProvider auto-populates its controller list exactly once, from components already
        // present, so a provider added to a runtime-built rig is never consulted without this --
        // the failure documented for swimming in quest-runtime-engineering-standards.md
        // ("XRI Locomotion And Gravity"), and it would bite identically here.
        void RegisterAsGravityController()
        {
            if (registeredAsGravityController || inputRig == null || inputRig.GravityProvider == null)
                return;

            if (!inputRig.GravityProvider.gravityControllers.Contains(this))
                inputRig.GravityProvider.gravityControllers.Add(this);

            registeredAsGravityController = true;
        }

        public bool canProcess => isActiveAndEnabled;

        public bool gravityPaused => IsFlightActive;

        public bool TryLockGravity(GravityOverride gravityOverride) =>
            inputRig != null && inputRig.GravityProvider != null &&
            inputRig.GravityProvider.TryLockGravity(this, gravityOverride);

        public void RemoveGravityLock()
        {
            if (inputRig != null && inputRig.GravityProvider != null)
                inputRig.GravityProvider.UnlockGravity(this);
        }

        public void OnGravityLockChanged(GravityOverride gravityOverride)
        {
        }

        public void OnGroundedChanged(bool isGrounded)
        {
        }

        void ApplyProviderState(bool active)
        {
            if (inputRig == null)
                return;

            bool providerStateChanged = !providerStateInitialized || lastProviderActive != active;
            providerStateInitialized = true;
            lastProviderActive = active;

            // Flight keeps the ordinary turn split: the dominant hand turns, the off hand only
            // translates. Do not wire the off hand's Turn action in for flight ("both sticks can
            // turn"): each hand's Move and Turn actions are bound to that SAME physical thumbstick
            // (BlockiverseInputActions.inputactions, XRI LeftHand/RightHand — both actions read
            // <XRController>{hand}/thumbstick), so the off hand's stick would feed BOTH the move
            // provider and a turn provider from the same physical input — pushing it forward moved
            // you AND turned you at once (Eric's report, 2026-08-24).
            inputRig.CreativeFlightLocomotionActive = active;

            // Flight moves the rig without walking, and its ground-skimming still reads as
            // grounded to the gravity provider's sphere cast. Suppressing the gait cycle keeps
            // footstep cues and the walk bob out of flight entirely.
            if (gaitCycle == null)
                gaitCycle = inputRig.GetComponent<BlockiverseGaitCycle>();

            if (gaitCycle != null)
                gaitCycle.ExternallySuppressed = active;

            if (inputRig.LocomotionSuppressed)
            {
                var suppressedMove = inputRig.ContinuousMoveProvider;
                if (suppressedMove != null)
                {
                    suppressedMove.enableFly = false;
                    suppressedMove.enabled = false;
                }

                var suppressedGravity = inputRig.GravityProvider;
                if (suppressedGravity != null)
                {
                    suppressedGravity.enabled = true;
                    suppressedGravity.useGravity = false;
                }

                var suppressedJump = inputRig.JumpProvider;
                if (suppressedJump != null)
                    suppressedJump.enabled = false;

                return;
            }

            // Enabled while FLYING, and otherwise left alone. Horizontal flight is the ordinary
            // move provider, so a flying player keeps every comfort setting they already have --
            // speed, vignette, deadzone -- instead of a second bespoke path that has none of them.
            //
            // But this method runs every frame, so forcing `enabled = true` unconditionally makes
            // it fight every other owner of that provider: the teleport/glide mode machinery, and
            // the locomotion-suppression handoff during world loads. When flight is off, whoever
            // owns locomotion owns it -- RefreshLocomotionProviderState below is the restore path.
            var move = inputRig.ContinuousMoveProvider;
            if (move != null)
            {
                move.enableFly = false;

                if (active)
                    move.enabled = true;
            }

            var gravity = inputRig.GravityProvider;
            if (gravity != null)
            {
                gravity.enabled = true;

                // Still written explicitly, even though the lock below is the robust mechanism.
                // The suppression branch above sets useGravity = false and returns early, so this
                // is the ONLY thing that turns gravity back on when suppression lifts -- and world
                // loads suppress locomotion. Dropping it left gravity off for good afterwards.
                gravity.useGravity = !active;
            }

            RegisterAsGravityController();

            // The lock is what survives a comfort re-push, which re-asserts useGravity behind us.
            // Taken here rather than on the next Update, so there is no frame in which flight is
            // active and gravity is still pulling.
            if (active)
                AcquireGravityLock();
            else
                ReleaseGravityLock();

            // A real jump while flying is meaningless -- jump/A is the ascend verb here.
            var jump = inputRig.JumpProvider;
            if (jump != null)
                jump.enabled = !active && !inputRig.SwimLocomotionActive;

            if (!active && providerStateChanged)
                inputRig.RefreshLocomotionProviderState();
        }
    }
}
