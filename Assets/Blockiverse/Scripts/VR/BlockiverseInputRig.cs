using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using Unity.XR.CoreUtils;

namespace Blockiverse.VR
{
    [DefaultExecutionOrder(XRInteractionUpdateOrder.k_LocomotionProviders - 1)]
    public sealed partial class BlockiverseInputRig : MonoBehaviour, IBlockiverseInputRig
    {
        const float DefaultContinuousMoveSpeed = 1.8f;


        const float CrouchCameraDropMetersPerSecond = 3.0f;
        const float DefaultSnapTurnDegrees = 45.0f;
        const float DefaultContinuousTurnSpeed = 60.0f;
        const float DefaultJumpHeightMeters = 1.3f;
        const string HeadPositionPath = "<XRHMD>/centerEyePosition";
        const string HeadRotationPath = "<XRHMD>/centerEyeRotation";
        const string HeadTrackingStatePath = "<XRHMD>/trackingState";
        const string LeftControllerPositionPath = "<XRController>{LeftHand}/devicePosition";
        const string LeftControllerRotationPath = "<XRController>{LeftHand}/deviceRotation";
        const string LeftControllerTrackingStatePath = "<XRController>{LeftHand}/trackingState";
        const string RightControllerPositionPath = "<XRController>{RightHand}/devicePosition";
        const string RightControllerRotationPath = "<XRController>{RightHand}/deviceRotation";
        const string RightControllerTrackingStatePath = "<XRController>{RightHand}/trackingState";
        const string LeftAimPoseName = "Left Aim Pose";
        const string RightAimPoseName = "Right Aim Pose";
        const string LeftRayOriginName = "Left Ray Origin";
        const string RightRayOriginName = "Right Ray Origin";
        const string ControllerRayOriginName = "Ray Origin";

        [SerializeField] InputActionAsset inputActions;
        [SerializeField] TrackedPoseDriver headPoseDriver;
        [SerializeField] XRBodyTransformer bodyTransformer;
        [SerializeField] LocomotionMediator locomotionMediator;
        [SerializeField] ContinuousMoveProvider continuousMoveProvider;
        [SerializeField] TeleportationProvider teleportationProvider;
        [SerializeField] SnapTurnProvider snapTurnProvider;
        [SerializeField] ContinuousTurnProvider continuousTurnProvider;
        [SerializeField] GravityProvider gravityProvider;
        [SerializeField] JumpProvider jumpProvider;
        [SerializeField] BlockiverseSwimProvider swimProvider;
        [SerializeField] CharacterController characterController;
        BlockiverseGaitCycle wiredGaitCycle;
        BlockiversePlayerBodyManipulator playerBodyManipulator;
        float appliedCrouchCameraDrop;
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        [SerializeField] BlockiverseHeightReset heightReset;
        [SerializeField] BlockiverseAudioCuePlayer audioCuePlayer;
        [SerializeField] BlockiverseControllerHaptics leftControllerHaptics;
        [SerializeField] BlockiverseControllerHaptics rightControllerHaptics;
        [SerializeField] BlockiverseFoveatedRenderingController foveatedRenderingController;
        [SerializeField] UnityEvent menuPressed = new();
        [SerializeField] UnityEvent hotbarNextPressed = new();
        [SerializeField] UnityEvent hotbarPreviousPressed = new();

        Action<LocomotionProvider> teleportEndedHandler;
        Action<LocomotionProvider> snapTurnEndedHandler;

        // Cached gameplay/hand actions — resolved once per InputActionAsset so the hot Update
        // poll avoids five string-keyed FindActionMap/FindAction lookups every frame.
        InputActionAsset cachedActionAsset;
        InputAction cachedMenuAction;
        InputAction cachedHotbarNextAction;
        InputAction cachedHotbarPreviousAction;
        InputAction cachedSprintAction;
        InputAction cachedCrouchAction;
        BlockiverseControllerRole cachedTurnHand;

        // Last comfort values applied to the XRI providers.
        bool comfortApplied;
        bool panelOwnsInput;
        public bool PanelOwnsInput
        {
            get => panelOwnsInput;
            set
            {
                if (panelOwnsInput == value) return;
                panelOwnsInput = value;
                if (value) wristLeft = wristRight = false;
                ApplyRayMasks();
            }
        }

        BlockiverseLocomotionMode lastLocomotionMode;
        bool lastSmoothTurn;
        float lastMoveSpeed;
        float lastContinuousTurnSpeed;
        float lastSnapTurnDegrees;
        BlockiverseControllerRole lastTurnHand;
        bool lastSprintActive;
        bool lastSwimming;
        // Flight now changes the resolved move speed (cruise = land sprint), so it has to take
        // part in the change detection below. Without it the guard would skip the re-push and the
        // new speed would never reach the provider — the change would fail by being ignored.
        bool lastFlying;
        float lastSwimSpeedFactor = 1.0f;
        bool locomotionSuppressed;
        bool creativeFlightLocomotionActive;
        bool sprintActive;
        bool crouchToggled;
        bool crouchHeld;
        XRRayInteractor leftInteractionRay;
        XRRayInteractor rightInteractionRay;

        static LayerMask? cachedTerrainLayerMask;
        static LayerMask? cachedTargetingLayerMask;

        public InputActionAsset InputActions => inputActions;
        public UnityEvent MenuPressed => menuPressed;
        public UnityEvent HotbarNextPressed => hotbarNextPressed;
        public UnityEvent HotbarPreviousPressed => hotbarPreviousPressed;
        public bool SprintActive => sprintActive;
        internal bool Sitting { get; set; }
        public bool CrouchActive => Sitting || crouchToggled;
        // Swimming and flight read Down as a hold, independent of the ground toggle.
        public bool CrouchHeldRaw => crouchHeld;

        public TrackedPoseDriver HeadPoseDriver => headPoseDriver;
        public XRBodyTransformer BodyTransformer => bodyTransformer;
        public LocomotionMediator LocomotionMediator => locomotionMediator;
        public ContinuousMoveProvider ContinuousMoveProvider => continuousMoveProvider;
        public TeleportationProvider TeleportationProvider => teleportationProvider;

        internal bool CanBeginTeleport(BlockiverseComfortSettings settings) =>
            isActiveAndEnabled && !LocomotionSuppressed && !creativeFlightLocomotionActive &&
            (BlockiverseRuntimeState.AllowWorldInput || BlockiverseRuntimeState.InTitleWorld || BeltAvailable) &&
            settings != null && settings.LocomotionMode == BlockiverseLocomotionMode.Teleport;

        void CancelPendingTeleport()
        {
            if (teleportationProvider is BlockiverseTeleportationProvider provider)
                provider.CancelPendingTeleport();
        }

        public SnapTurnProvider SnapTurnProvider => snapTurnProvider;
        public ContinuousTurnProvider ContinuousTurnProvider => continuousTurnProvider;
        public GravityProvider GravityProvider => gravityProvider;
        public JumpProvider JumpProvider => jumpProvider;
        public CharacterController CharacterController => characterController;
        public BlockiverseComfortSettings ComfortSettings => comfortSettings;
        public BlockiverseSwimProvider SwimProvider => swimProvider;

        // True while the swim provider owns vertical motion. Crouch and jump both change meaning
        // here, so this is read by the rig itself rather than only by the provider.
        public bool SwimLocomotionActive => swimProvider != null && swimProvider.IsSwimming;
        public BlockiverseAudioCuePlayer AudioCuePlayer => audioCuePlayer;
        public BlockiverseControllerHaptics LeftControllerHaptics => leftControllerHaptics;
        public BlockiverseControllerHaptics RightControllerHaptics => rightControllerHaptics;
        public BlockiverseFoveatedRenderingController FoveatedRenderingController => foveatedRenderingController;
        public XRRayInteractor LeftInteractionRay => leftInteractionRay;
        public XRRayInteractor RightInteractionRay => rightInteractionRay;
        public BlockiverseControllerRole ActiveMoveHand => GetMoveHand();
        public BlockiverseControllerRole ActiveTurnHand => GetTurnHand();
        public float MoveInputMagnitude => MoveInput.magnitude;

        // The raw stick vector, not just its length. The shore-climb assist needs a heading to
        // know which column to look at, and it only ever fires while the player is actively
        // pushing toward the bank.
        public Vector2 MoveInput
        {
            get
            {
                if (!CanUseHand(GetMoveHand()))
                    return Vector2.zero;
                if (SingleControllerEnabled)
                    return singleMove.manualValue;

                string mapName = GetControllerMapName(GetMoveHand());
                return TryFindAction(mapName, BlockiverseInputActionNames.Move, out InputAction moveAction)
                    ? moveAction.ReadValue<Vector2>()
                    : Vector2.zero;
            }
        }
        public bool LocomotionSuppressed
        {
            get => locomotionSuppressed || InputSuspended;
            set
            {
                if (locomotionSuppressed == value)
                    return;

                locomotionSuppressed = value;
                if (value)
                    CancelPendingTeleport();
                comfortApplied = false;
                ApplyComfortSettingsToProviders();
                UpdateTurnProviderEnabledState();
            }
        }
        public bool CreativeFlightLocomotionActive
        {
            get => creativeFlightLocomotionActive;
            set
            {
                if (creativeFlightLocomotionActive == value)
                    return;

                creativeFlightLocomotionActive = value;
                comfortApplied = false;
                ApplyComfortSettingsToProviders();
                UpdateTurnProviderEnabledState();
            }
        }

        public bool TryGetInteractionRayPose(
            BlockiverseControllerRole hand,
            out Vector3 origin,
            out Vector3 direction)
        {
            origin = default;
            direction = default;

            XRRayInteractor interactionRay = hand == BlockiverseControllerRole.Left
                ? leftInteractionRay
                : rightInteractionRay;
            Transform rayOrigin = interactionRay != null && interactionRay.rayOriginTransform != null
                ? interactionRay.rayOriginTransform
                : interactionRay != null
                    ? interactionRay.transform
                    : null;
            if (rayOrigin == null)
                return false;

            origin = rayOrigin.position;
            direction = rayOrigin.forward;
            return direction.sqrMagnitude > Mathf.Epsilon;
        }

        public void RefreshLocomotionProviderState()
        {
            comfortApplied = false;
            ApplyComfortSettingsToProviders();
            UpdateTurnProviderEnabledState();
        }

        public void Configure(InputActionAsset actions)
        {
            inputActions = actions;
            ConfigureXriProviderInputs();

            if (isActiveAndEnabled)
                inputActions?.Enable();
        }

        public void ConfigureLocomotion(
            TeleportationProvider teleport,
            SnapTurnProvider snapTurn,
            BlockiverseHeightReset reset,
            ContinuousMoveProvider continuousMove = null,
            LocomotionMediator mediator = null,
            XRBodyTransformer transformer = null,
            BlockiverseComfortSettings settings = null,
            ContinuousTurnProvider continuousTurn = null,
            GravityProvider gravity = null,
            JumpProvider jump = null,
            CharacterController controller = null)
        {
            teleportationProvider = teleport;
            snapTurnProvider = snapTurn;
            heightReset = reset;
            continuousMoveProvider = continuousMove != null ? continuousMove : continuousMoveProvider;
            locomotionMediator = mediator != null ? mediator : locomotionMediator;
            bodyTransformer = transformer != null ? transformer : bodyTransformer;
            comfortSettings = settings != null ? settings : comfortSettings;
            continuousTurnProvider = continuousTurn != null ? continuousTurn : continuousTurnProvider;
            gravityProvider = gravity != null ? gravity : gravityProvider;
            jumpProvider = jump != null ? jump : jumpProvider;
            characterController = controller != null ? controller : characterController;
            ConfigureXriLocomotionProviders();
        }

        public void ConfigureTeleportFeedback(BlockiverseAudioCuePlayer cuePlayer)
        {
            audioCuePlayer = cuePlayer;
            SubscribeLocomotionFeedback();
        }

        public void ConfigureHeadPoseDriver(TrackedPoseDriver driver)
        {
            headPoseDriver = driver;
            ConfigureHeadPoseDriverActions(headPoseDriver);
            EnableHeadPoseDriver();
        }

        public void RepairRuntimeTracking()
        {
            EnsureHeadPoseDriver();
            EnsureControllerPoseDrivers();
            RemoveStaleControllerRayOrigins();
            EnsureXriLocomotionProviders();
            EnsureRayInteractorInputs();
            EnsureFoveatedRenderingController();
            BlockiverseXrUiInputConfigurator.ConfigureForRig(this);
        }

        public InputAction FindAction(string mapName, string actionName)
        {
            if (inputActions == null)
                throw new InvalidOperationException("Blockiverse input actions are not assigned.");

            InputActionMap map = inputActions.FindActionMap(mapName, throwIfNotFound: true);
            return map.FindAction(actionName, throwIfNotFound: true);
        }

        public InputAction ResolveJumpActionForCurrentControls()
        {
            if (!FaceAvailable || waitForUpRelease || Sitting)
                return null;
            return TryFindAction(GetControllerMapName(GetTurnHand()), BlockiverseInputActionNames.PrimaryButton,
                out var up) ? up : null;
        }

        public static void ConfigureHeadPoseDriverActions(TrackedPoseDriver driver)
        {
            ConfigurePoseDriverActions(driver, HeadPositionPath, HeadRotationPath, HeadTrackingStatePath);
        }

        public static void ConfigureControllerPoseDriverActions(TrackedPoseDriver driver, BlockiverseControllerRole role)
        {
            if (role == BlockiverseControllerRole.Left)
            {
                ConfigurePoseDriverActions(
                    driver,
                    LeftControllerPositionPath,
                    LeftControllerRotationPath,
                    LeftControllerTrackingStatePath);
            }
            else
            {
                ConfigurePoseDriverActions(
                    driver,
                    RightControllerPositionPath,
                    RightControllerRotationPath,
                    RightControllerTrackingStatePath);
            }
        }

        public static void ConfigurePoseDriverActionReferences(
            TrackedPoseDriver driver,
            InputActionReference positionReference,
            InputActionReference rotationReference,
            InputActionReference trackingStateReference)
        {
            if (driver == null)
                return;

            if (positionReference != null && driver.positionInput.reference != positionReference)
                driver.positionInput = new InputActionProperty(positionReference);

            if (rotationReference != null && driver.rotationInput.reference != rotationReference)
                driver.rotationInput = new InputActionProperty(rotationReference);

            if (trackingStateReference != null && driver.trackingStateInput.reference != trackingStateReference)
                driver.trackingStateInput = new InputActionProperty(trackingStateReference);

            driver.ignoreTrackingState = false;
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            BlockiverseTrackedPoseDriverLifecycle.Ensure(driver);
        }

        public static float ResolveSprintMoveSpeed(float baseMoveSpeed, bool sprintActive) =>
            sprintActive ? BlockiverseComfortSettings.RunSpeed(baseMoveSpeed) : baseMoveSpeed;

        public static float ResolveHorizontalMoveSpeed(float baseMoveSpeed, bool sprintActive, bool flightActive)
        {
            float normal = ResolveSprintMoveSpeed(baseMoveSpeed, sprintActive || flightActive);
            return sprintActive && flightActive ? normal * 2 : normal;
        }

        static void ConfigurePoseDriverActions(
            TrackedPoseDriver driver,
            string positionPath,
            string rotationPath,
            string trackingStatePath)
        {
            if (driver == null)
                return;

            if (!HasBinding(driver.positionInput, positionPath))
            {
                driver.positionInput = new InputActionProperty(
                    new InputAction("Position", binding: positionPath, expectedControlType: "Vector3"));
            }

            if (!HasBinding(driver.rotationInput, rotationPath))
            {
                driver.rotationInput = new InputActionProperty(
                    new InputAction("Rotation", binding: rotationPath, expectedControlType: "Quaternion"));
            }

            if (!HasBinding(driver.trackingStateInput, trackingStatePath))
            {
                driver.trackingStateInput = new InputActionProperty(
                    new InputAction("Tracking State", binding: trackingStatePath, expectedControlType: "Integer"));
            }

            driver.ignoreTrackingState = false;
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
            driver.updateType = TrackedPoseDriver.UpdateType.UpdateAndBeforeRender;
            BlockiverseTrackedPoseDriverLifecycle.Ensure(driver);
        }

        void Awake()
        {
            RepairRuntimeTracking();
        }

        void Start()
        {
            // LocomotionMediator initializes its transformer during Awake; repair once more after
            // all Awake calls so GravityProvider and JumpProvider see a complete mediator.
            RepairRuntimeTracking();
            if (!TryGetComponent<BlockiverseEquippedToolPresenter>(out _))
                gameObject.AddComponent<BlockiverseEquippedToolPresenter>();
        }

        void OnEnable()
        {
            RepairRuntimeTracking();
            inputActions?.Enable();
            SubscribeLocomotionFeedback();
        }

        void OnDisable()
        {
            CancelPendingTeleport();
            ResetControllerState();
            UnsubscribeLocomotionFeedback();
            inputActions?.Disable();
            DisableTrackedPoseDrivers();
        }

        void OnDestroy()
        {
            ResetControllerState();
            UnsubscribeLocomotionFeedback();
            inputActions?.Disable();
            DisableTrackedPoseDrivers();
            ReleaseActionReferences();
        }

        void Update()
        {
            RefreshCachedActions();
            if (WaitingForInput())
                return;
            UpdateStickInput();
            WireGaitMoveIntent();
            UpdateSprintInput();
            UpdateVerticalInput();
            ApplyCrouchState();
            ApplyComfortSettingsToProviders();
            UpdateTurnProviderEnabledState();
            ReadPress(BlockiverseControllerRole.Right, in rightButtons, rightInteractionRay, ref rightPress);
            ReadPress(BlockiverseControllerRole.Left, in leftButtons, leftInteractionRay, ref leftPress);
            UpdateMenu();
            UpdateWristShortcut();
            UpdateHotbar();
        }

        // The gait cycle advances on rig travel, but turns rotate the origin around the camera and
        // translate the rig without the player walking. Handing it the move-stick magnitude lets it
        // demand real locomotion intent. Lazy because the gait may be added at runtime by the
        // feedback components' fallbacks.
        void WireGaitMoveIntent()
        {
            if (wiredGaitCycle != null)
                return;

            wiredGaitCycle = GetComponent<BlockiverseGaitCycle>();

            if (wiredGaitCycle != null)
                wiredGaitCycle.MoveIntentOverride = () => MoveInputMagnitude;
        }

        void RefreshCachedActions()
        {
            BlockiverseControllerRole turnHand = GetTurnHand();

            if (cachedActionAsset == inputActions &&
                cachedTurnHand == turnHand &&
                cachedSingleController == SingleControllerEnabled)
            {
                return;
            }

            ResetControllerState();
            cachedSingleController = SingleControllerEnabled;
            cachedActionAsset = inputActions;
            cachedTurnHand = turnHand;

            string turnMap = GetControllerMapName(turnHand);
            string moveMap = GetControllerMapName(GetMoveHand());

            TryFindAction(BlockiverseInputActionNames.GameplayMap, BlockiverseInputActionNames.Menu, out cachedMenuAction);
            leftButtons.Bind(this, BlockiverseControllerRole.Left);
            rightButtons.Bind(this, BlockiverseControllerRole.Right);
            TryFindAction(moveMap, BlockiverseInputActionNames.SecondaryButton, out cachedHotbarNextAction);
            TryFindAction(moveMap, BlockiverseInputActionNames.PrimaryButton, out cachedHotbarPreviousAction);
            TryFindAction(turnMap, BlockiverseInputActionNames.Crouch, out cachedCrouchAction);
            TryFindAction(moveMap, BlockiverseInputActionNames.Sprint, out cachedSprintAction);
            TryFindAction(turnMap, BlockiverseInputActionNames.PrimaryButton, out cachedPrimaryAction);
            TryFindAction(turnMap, BlockiverseInputActionNames.Move, out cachedStickAction);
        }

        // Crouch has to be physically real: shrink the collision capsule so the player fits a
        // one-block opening, and lower the view by the same amount so it reads as crouching.
        // Without this the crouch toggle changed only block-placement rules and looked broken.
        void ApplyCrouchState()
        {
            // While swimming OR flying, crouch is the descend input and nothing else: shrinking the
            // capsule and dropping the camera would move the VIEW for an input that is supposed to
            // move the BODY.
            //
            // Flight was missing from this guard, and Eric found it on device — descending in
            // creative flight also crouched him, so releasing the button stood him back up and
            // shifted his view every time he stopped descending. The ruleset carve-out
            // (voxel_survival_ruleset.md §5.6) names only swimming, but it states its reason:
            // crouch's height change is suppressed "because its only meaning there is 'go down'".
            // Airborne, that reason holds exactly as well, so this follows the rule's principle
            // rather than contradicting its letter.
            //
            // Known trade, made deliberately: IsFlightActive is a persistent mode, not a descent,
            // so this also removes crouch while merely hovering — you cannot shrink the capsule to
            // fit a gap mid-flight. That costs a rare manoeuvre; leaving it in costs a view shift
            // on every descent.
            bool crouching = CrouchActive && !SwimLocomotionActive && !CreativeFlightLocomotionActive;
            bool realHeight = comfortSettings != null && comfortSettings.RealPlayerHeightEnabled;

            if (playerBodyManipulator != null)
            {
                playerBodyManipulator.Crouching = crouching;
                // Picked up live so the settings toggle applies without a restart.
                playerBodyManipulator.UseRealPlayerHeight = realHeight;
            }

            XROrigin origin = GetComponent<XROrigin>();
            Transform cameraOffset = origin != null && origin.CameraFloorOffsetObject != null
                ? origin.CameraFloorOffsetObject.transform
                : null;
            if (cameraOffset == null)
                return;

            float standingHeight = playerBodyManipulator != null
                ? playerBodyManipulator.StandingCapsuleHeightMeters
                : BlockiversePlayerBodyManipulator.DefaultStandingCapsuleHeight;
            float crouchHeight = playerBodyManipulator != null
                ? playerBodyManipulator.CrouchCapsuleHeightMeters
                : BlockiversePlayerBodyManipulator.DefaultCrouchCapsuleHeight;
            float targetDrop = crouching ? Mathf.Max(0.0f, standingHeight - crouchHeight) : 0.0f;
            if (Sitting && origin.Camera != null)
                targetDrop = Mathf.Clamp(origin.CameraInOriginSpaceHeight + appliedCrouchCameraDrop - .82f, 0, 1.4f);

            if (Mathf.Approximately(targetDrop, appliedCrouchCameraDrop))
                return;

            // Ease the view change; an instant vertical jump is uncomfortable in VR.
            float smoothed = Mathf.MoveTowards(
                appliedCrouchCameraDrop,
                targetDrop,
                Mathf.Max(0.01f, Time.deltaTime) * CrouchCameraDropMetersPerSecond);

            Vector3 localPosition = cameraOffset.localPosition;
            localPosition.y += appliedCrouchCameraDrop - smoothed;
            cameraOffset.localPosition = localPosition;
            appliedCrouchCameraDrop = smoothed;
        }

        void UpdateMenu()
        {
            if ((SingleControllerEnabled && UiHand != BlockiverseControllerRole.Left) ||
                !IsTrackedOrUnconfigured(BlockiverseControllerRole.Left))
                return;
            if (cachedMenuAction != null && cachedMenuAction.WasPressedThisFrame())
                menuPressed?.Invoke();
        }

        void UpdateHotbar()
        {
            if (SingleControllerEnabled || !CanUseHand(GetMoveHand()) ||
                (!BlockiverseRuntimeState.AllowWorldInput && !BeltAvailable))
                return;

            if (cachedHotbarNextAction != null && cachedHotbarNextAction.WasPressedThisFrame())
                hotbarNextPressed?.Invoke();

            if (cachedHotbarPreviousAction != null && cachedHotbarPreviousAction.WasPressedThisFrame())
                hotbarPreviousPressed?.Invoke();
        }

        bool TryFindAction(string mapName, string actionName, out InputAction action)
        {
            action = null;

            if (inputActions == null)
                return false;

            InputActionMap map = inputActions.FindActionMap(mapName, throwIfNotFound: false);
            action = map?.FindAction(actionName, throwIfNotFound: false);
            return action != null;
        }

        void EnsureHeadPoseDriver()
        {
            Camera camera = GetComponent<XROrigin>()?.Camera;

            if (camera == null)
                camera = GetComponentInChildren<Camera>(true);

            if (headPoseDriver == null)
            {
                if (camera != null)
                    headPoseDriver = camera.GetComponent<TrackedPoseDriver>();

                if (headPoseDriver == null)
                    headPoseDriver = GetComponentInChildren<TrackedPoseDriver>(true);

                if (headPoseDriver == null && camera != null)
                    headPoseDriver = camera.gameObject.AddComponent<TrackedPoseDriver>();
            }

            ConfigureHeadPoseDriverActions(headPoseDriver);
            EnableHeadPoseDriver();
        }

        void EnsureFoveatedRenderingController()
        {
            if (foveatedRenderingController == null)
                foveatedRenderingController = GetComponent<BlockiverseFoveatedRenderingController>();

            if (foveatedRenderingController == null)
                foveatedRenderingController = gameObject.AddComponent<BlockiverseFoveatedRenderingController>();
        }

        void EnsureControllerPoseDrivers()
        {
            leftAnchor = rightAnchor = null;
            foreach (BlockiverseControllerAnchor anchor in GetComponentsInChildren<BlockiverseControllerAnchor>(true))
            {
                TrackedPoseDriver driver = anchor.GetComponent<TrackedPoseDriver>();

                if (driver == null)
                    driver = anchor.gameObject.AddComponent<TrackedPoseDriver>();

                ConfigureControllerPoseDriverActions(driver, anchor.Role);
                driver.enabled = true;
                anchor.Configure(anchor.Role, driver);
                if (anchor.Role == BlockiverseControllerRole.Left)
                    leftAnchor = anchor;
                else
                    rightAnchor = anchor;
            }
        }

        void RemoveStaleControllerRayOrigins()
        {
            Transform cameraOffset = ResolveCameraOffset();

            if (cameraOffset == null)
                return;

            RemoveStaleChild(cameraOffset, LeftAimPoseName);
            RemoveStaleChild(cameraOffset, RightAimPoseName);
            RemoveStaleChild(cameraOffset, LeftRayOriginName);
            RemoveStaleChild(cameraOffset, RightRayOriginName);
        }

        Transform ResolveCameraOffset()
        {
            XROrigin origin = GetComponent<XROrigin>();

            if (origin != null && origin.CameraFloorOffsetObject != null)
                return origin.CameraFloorOffsetObject.transform;

            Transform cameraOffset = transform.Find("Camera Offset");

            if (cameraOffset != null)
                return cameraOffset;

            Camera camera = origin != null && origin.Camera != null
                ? origin.Camera
                : GetComponentInChildren<Camera>(true);

            return camera != null && camera.transform.parent != null
                ? camera.transform.parent
                : null;
        }

        static void RemoveStaleChild(Transform parent, string childName)
        {
            Transform stale = parent != null ? parent.Find(childName) : null;

            if (stale != null)
            {
                if (Application.isPlaying)
                    Destroy(stale.gameObject);
                else
                    DestroyImmediate(stale.gameObject);
            }
        }

        void EnsureXriLocomotionProviders()
        {
            XROrigin origin = GetComponent<XROrigin>();

            if (origin == null)
                return;

            if (comfortSettings == null)
                comfortSettings = GetComponent<BlockiverseComfortSettings>();

            if (comfortSettings == null)
                comfortSettings = gameObject.AddComponent<BlockiverseComfortSettings>();

            if (bodyTransformer == null)
                bodyTransformer = GetComponent<XRBodyTransformer>();

            if (bodyTransformer == null)
                bodyTransformer = gameObject.AddComponent<XRBodyTransformer>();

            // XRI's mediator delegates to this same transformer once Awake has run.
            // Assigning through the mediator during our Awake can precede its own.
            if (bodyTransformer.xrOrigin != origin)
                bodyTransformer.xrOrigin = origin;

            if (locomotionMediator == null)
                locomotionMediator = GetComponent<LocomotionMediator>();

            if (locomotionMediator == null)
                locomotionMediator = gameObject.AddComponent<LocomotionMediator>();

            if (teleportationProvider == null)
                teleportationProvider = GetComponent<TeleportationProvider>();

            if (teleportationProvider == null)
                teleportationProvider = gameObject.AddComponent<BlockiverseTeleportationProvider>();

            if (continuousMoveProvider == null)
                continuousMoveProvider = GetComponent<ContinuousMoveProvider>();

            if (continuousMoveProvider == null)
                continuousMoveProvider = gameObject.AddComponent<ContinuousMoveProvider>();

            if (snapTurnProvider == null)
                snapTurnProvider = GetComponent<SnapTurnProvider>();

            if (snapTurnProvider == null)
                snapTurnProvider = gameObject.AddComponent<SnapTurnProvider>();

            if (continuousTurnProvider == null)
                continuousTurnProvider = GetComponent<ContinuousTurnProvider>();

            if (continuousTurnProvider == null)
                continuousTurnProvider = gameObject.AddComponent<ContinuousTurnProvider>();

            // A CharacterController gives the body a collision capsule so gravity/jumping land on the
            // voxel terrain; XRBodyTransformer auto-creates a CharacterControllerBodyManipulator when it
            // sees one. GravityProvider must exist before JumpProvider (JumpProvider disables itself in
            // Awake if it cannot find a GravityProvider), so add them in that order.
            if (characterController == null)
                characterController = GetComponent<CharacterController>();

            if (characterController == null)
                characterController = gameObject.AddComponent<CharacterController>();

            ConfigureCharacterController(characterController);

            // Own the collision capsule: XRI's stock manipulator would resize it to the tracked
            // camera height every move, making the player's size depend on who is wearing the
            // headset and silently undoing crouch.
            if (playerBodyManipulator == null)
            {
                playerBodyManipulator = ScriptableObject.CreateInstance<BlockiversePlayerBodyManipulator>();
                playerBodyManipulator.name = "Blockiverse Player Body Manipulator";
            }

            playerBodyManipulator.Configure(
                BlockiversePlayerBodyManipulator.DefaultStandingCapsuleHeight,
                BlockiversePlayerBodyManipulator.DefaultCrouchCapsuleHeight);
            playerBodyManipulator.UseRealPlayerHeight = comfortSettings != null && comfortSettings.RealPlayerHeightEnabled;
            bodyTransformer.constrainedBodyManipulator = playerBodyManipulator;

            if (gravityProvider == null)
                gravityProvider = GetComponent<GravityProvider>();

            if (gravityProvider == null)
                gravityProvider = gameObject.AddComponent<GravityProvider>();

            if (jumpProvider == null)
                jumpProvider = GetComponent<JumpProvider>();

            if (jumpProvider == null)
                jumpProvider = gameObject.AddComponent<JumpProvider>();

            // After GravityProvider, so the swim provider finds it and can register itself as an
            // IGravityController on enable. GravityProvider only auto-populates that list once,
            // from components already present, so a provider added later is never consulted.
            if (swimProvider == null)
                swimProvider = GetComponent<BlockiverseSwimProvider>();

            if (swimProvider == null)
                swimProvider = gameObject.AddComponent<BlockiverseSwimProvider>();

            if (heightReset == null)
                heightReset = GetComponent<BlockiverseHeightReset>();

            if (heightReset == null)
                heightReset = gameObject.AddComponent<BlockiverseHeightReset>();

            heightReset.Configure(origin, comfortSettings);

            ConfigureXriLocomotionProviders();
        }

        void ConfigureXriLocomotionProviders()
        {
            XROrigin origin = GetComponent<XROrigin>();

            if (bodyTransformer != null && bodyTransformer.xrOrigin != origin)
                bodyTransformer.xrOrigin = origin;

            if (teleportationProvider != null)
            {
                teleportationProvider.mediator = locomotionMediator;
                teleportationProvider.delayTime = 0.0f;
            }

            if (continuousMoveProvider != null)
            {
                continuousMoveProvider.mediator = locomotionMediator;
                continuousMoveProvider.forwardSource = origin != null && origin.Camera != null
                    ? origin.Camera.transform
                    : transform;
                continuousMoveProvider.enableStrafe = true;
                continuousMoveProvider.enableFly = false;
            }

            if (snapTurnProvider != null)
            {
                snapTurnProvider.mediator = locomotionMediator;
                snapTurnProvider.enableTurnLeftRight = true;
                snapTurnProvider.enableTurnAround = true;
                snapTurnProvider.delayTime = 0.0f;
            }

            if (continuousTurnProvider != null)
            {
                continuousTurnProvider.mediator = locomotionMediator;
                continuousTurnProvider.turnSpeed = DefaultContinuousTurnSpeed;
            }

            if (gravityProvider != null)
            {
                gravityProvider.mediator = locomotionMediator;
                gravityProvider.enabled = true;
                gravityProvider.useGravity = true;
                gravityProvider.useLocalSpaceGravity = true;
                gravityProvider.sphereCastLayerMask = GetVoxelTerrainLayerMask();
                gravityProvider.sphereCastTriggerInteraction = QueryTriggerInteraction.Ignore;
            }

            if (swimProvider != null)
            {
                // LocomotionProvider.OnEnable disables itself when it has no mediator, and
                // AddComponent runs OnEnable before this line, so the mediator assignment has to be
                // followed by an explicit re-enable exactly as the jump provider gets one below.
                swimProvider.mediator = locomotionMediator;
                swimProvider.Configure(this, null, gravityProvider, GetComponent<BlockiverseGaitCycle>(), null);
                swimProvider.enabled = true;
            }

            if (jumpProvider != null)
            {
                jumpProvider.mediator = locomotionMediator;
                jumpProvider.jumpHeight = DefaultJumpHeightMeters;
                jumpProvider.disableGravityDuringJump = false;
                jumpProvider.unlimitedInAirJumps = false;
                jumpProvider.inAirJumpCount = 0;
            }

            ConfigureXriProviderInputs();
            SubscribeLocomotionFeedback();
            // Providers may be fresh instances; force a settings re-push past the change gate.
            comfortApplied = false;
            ApplyComfortSettingsToProviders();
        }

        void ConfigureXriProviderInputs()
        {
            if (SingleControllerEnabled)
            {
                ConfigureSingleControllerProviders();
                BlockiverseXrUiInputConfigurator.ConfigureForRig(this);
                return;
            }

            if (continuousMoveProvider != null)
            {
                BlockiverseControllerRole moveHand = GetMoveHand();
                bool hasLeftMove = TryFindAction(
                    BlockiverseInputActionNames.LeftHandMap,
                    BlockiverseInputActionNames.Move,
                    out InputAction leftMove);
                bool hasRightMove = TryFindAction(
                    BlockiverseInputActionNames.RightHandMap,
                    BlockiverseInputActionNames.Move,
                    out InputAction rightMove);

                continuousMoveProvider.leftHandMoveInput = CreateVector2ActionReader(
                    continuousMoveProvider.leftHandMoveInput,
                    "Left Hand Move",
                    moveHand == BlockiverseControllerRole.Left && hasLeftMove
                        ? leftMove
                        : null);
                continuousMoveProvider.rightHandMoveInput = CreateVector2ActionReader(
                    continuousMoveProvider.rightHandMoveInput,
                    "Right Hand Move",
                    moveHand == BlockiverseControllerRole.Right && hasRightMove
                        ? rightMove
                        : null);
            }

            ConfigureTurning();

            if (jumpProvider != null)
                jumpProvider.jumpInput = jump;

            BlockiverseXrUiInputConfigurator.ConfigureForRig(this);
        }

        // Re-wire ray readers from the live InputActionAsset every run. These
        // XRInputButtonReaders are serialized on the ray interactors with embedded direct actions whose
        // map-owned bindings are lost on serialization, which is why UI clicks and teleport-select silently
        // fail. Pointing them at the live actions (InputActionReference) restores the bindings at runtime.
        void EnsureRayInteractorInputs()
        {
            leftInteractionRay = null;
            rightInteractionRay = null;
            RemoveStaleControllerRayOrigins();

            foreach (BlockiverseLocomotionRayMediator rayMediator in GetComponentsInChildren<BlockiverseLocomotionRayMediator>(true))
            {
                if (rayMediator.Hand == BlockiverseControllerRole.Left) leftMediator = rayMediator;
                else rightMediator = rayMediator;
                string mapName = GetControllerMapName(rayMediator.Hand);
                Transform rayOrigin = EnsureControllerRayOrigin(rayMediator.transform, rayMediator.Hand, mapName);
                BlockiverseControllerAnchor anchor = rayMediator.GetComponent<BlockiverseControllerAnchor>();
                XRRayInteractor interactionRay = rayMediator.InteractionRay;

                if (interactionRay != null)
                {
                    CacheInteractionRay(rayMediator.Hand, interactionRay);
                    BlockiverseRayDefaults.ConfigureInteractionRay(
                        interactionRay,
                        rayOrigin,
                        MaskFor(rayMediator.Hand));
                    ConfigureRayLineVisual(interactionRay);
                    if (Application.isPlaying)
                        BlockiverseRayDefaults.StylePointer(interactionRay);
                    interactionRay.uiPressInput = CreateButtonActionReader(
                        interactionRay.uiPressInput,
                        "UI Press",
                        TryFindAction(mapName, BlockiverseInputActionNames.UiPress, out InputAction uiPress)
                            ? uiPress
                            : null);
                // The turn stick scrolls the list under either ray, once per frame.
                interactionRay.uiScrollInput = CreateVector2ActionReader(interactionRay.uiScrollInput, "UI Scroll", null);
                }

                XRRayInteractor teleportRay = rayMediator.TeleportRay;

                if (teleportRay != null)
                {
                    // Includes fluid: the teleport ray stops at the water surface and lands the
                    // player treading, instead of passing through to the seabed. Without water in
                    // this mask, XRRayInteractor breaks at the first hit with no registered
                    // interactable and teleporting anywhere near water fails outright.
                    BlockiverseRayDefaults.ConfigureTeleportRay(
                        teleportRay,
                        rayOrigin,
                        GetVoxelTargetingLayerMask());
                    ConfigureRayLineVisual(teleportRay);
                    teleportRay.selectInput = CreateButtonActionReader(
                        teleportRay.selectInput,
                        "Teleport Select",
                        TryFindAction(mapName, BlockiverseInputActionNames.TeleportSelect, out InputAction teleportSelect)
                            ? teleportSelect
                            : null);
                }

                rayMediator.Configure(this, comfortSettings, interactionRay, teleportRay, rayMediator.Hand, anchor);
            }

            if (Application.isPlaying && TryGetComponent(out BlockiverseCreativeInputBridge bridge))
                bridge.InvalidateInteractionRayCache();
        }

        // The controller transform rides the OpenXR grip pose; Meta's system pointer rides the aim
        // pose. The ray origin is a controller child that BlockiverseAimPoseRayOrigin keeps on the
        // aim pose (grip->aim is a rigid per-controller offset), with a fixed fallback offset until
        // the first tracked sample arrives.
        Transform EnsureControllerRayOrigin(Transform controller, BlockiverseControllerRole role, string mapName)
        {
            if (controller == null)
                return null;

            Transform rayOrigin = controller.Find(ControllerRayOriginName);

            if (rayOrigin == null)
            {
                GameObject rayOriginObject = new(ControllerRayOriginName);
                rayOriginObject.transform.SetParent(controller, false);
                rayOrigin = rayOriginObject.transform;
            }

            BlockiverseAimPoseRayOrigin aimOrigin = rayOrigin.GetComponent<BlockiverseAimPoseRayOrigin>();

            if (aimOrigin == null)
                aimOrigin = rayOrigin.gameObject.AddComponent<BlockiverseAimPoseRayOrigin>();

            if (!aimOrigin.UsingAimPose)
            {
                rayOrigin.SetLocalPositionAndRotation(
                    BlockiverseAimPoseRayOrigin.ResolveFallbackLocalPosition(role),
                    BlockiverseAimPoseRayOrigin.ResolveFallbackLocalRotation(role));
            }

            TryFindAction(mapName, BlockiverseInputActionNames.Position, out InputAction gripPosition);
            TryFindAction(mapName, BlockiverseInputActionNames.Rotation, out InputAction gripRotation);
            TryFindAction(mapName, BlockiverseInputActionNames.TrackingState, out InputAction trackingState);
            TryFindAction(mapName, BlockiverseInputActionNames.AimPosition, out InputAction aimPosition);
            TryFindAction(mapName, BlockiverseInputActionNames.AimRotation, out InputAction aimRotation);
            aimOrigin.Configure(role, gripPosition, gripRotation, trackingState, aimPosition, aimRotation);
            return rayOrigin;
        }

        static void ConfigureRayLineVisual(XRRayInteractor ray)
        {
            BlockiverseRayDefaults.ConfigureLineVisual(ray);
        }

        void CacheInteractionRay(BlockiverseControllerRole hand, XRRayInteractor interactionRay)
        {
            if (hand == BlockiverseControllerRole.Left)
                leftInteractionRay = interactionRay;
            else
                rightInteractionRay = interactionRay;
        }

        static string GetControllerMapName(BlockiverseControllerRole role)
        {
            return role == BlockiverseControllerRole.Left
                ? BlockiverseInputActionNames.LeftHandMap
                : BlockiverseInputActionNames.RightHandMap;
        }

        static BlockiverseControllerRole OppositeHand(BlockiverseControllerRole role) =>
            role == BlockiverseControllerRole.Left
                ? BlockiverseControllerRole.Right
                : BlockiverseControllerRole.Left;

        bool Swapped => comfortSettings != null && comfortSettings.SwapSticks;
        BlockiverseControllerRole SingleHand => comfortSettings != null
            ? comfortSettings.SingleControllerHand : BlockiverseControllerRole.Right;

        BlockiverseControllerRole GetTurnHand() =>
            ControllerScheme.TurnHand(Swapped, SingleControllerEnabled, SingleHand);

        BlockiverseControllerRole GetMoveHand() =>
            ControllerScheme.MoveHand(Swapped, SingleControllerEnabled, SingleHand);

        // Solid voxel terrain only — deliberately excludes fluid. This is the mask gravity uses for
        // its ground sphere-cast, and widening it to include fluid is what made the player walk on
        // water: GravityProvider resolves "grounded" with a PhysicsScene.SphereCast, and scene
        // queries ignore Collider.excludeLayers, so a fluid collider in this mask reads as ground.
        static LayerMask GetVoxelTerrainLayerMask()
        {
            if (cachedTerrainLayerMask.HasValue)
                return cachedTerrainLayerMask.Value;

            int terrainLayer = LayerMask.NameToLayer(BlockiverseProject.InteractionLayerName);
            cachedTerrainLayerMask = terrainLayer >= 0
                ? (LayerMask)(1 << terrainLayer)
                : (LayerMask)BlockiverseProject.InteractionLayerMask;
            return cachedTerrainLayerMask.Value;
        }

        // Terrain plus fluid: what rays are allowed to target. Block place/mine and drink/bucket
        // fill need to hit water, and the teleport ray needs to land on the surface rather than
        // punch through to the seabed.
        static LayerMask GetVoxelTargetingLayerMask()
        {
            if (cachedTargetingLayerMask.HasValue)
                return cachedTargetingLayerMask.Value;

            int fluidLayer = LayerMask.NameToLayer(BlockiverseProject.FluidLayerName);
            int fluidMask = fluidLayer >= 0 ? 1 << fluidLayer : BlockiverseProject.FluidLayerMask;
            cachedTargetingLayerMask = (LayerMask)(GetVoxelTerrainLayerMask().value | fluidMask);
            return cachedTargetingLayerMask.Value;
        }

        static LayerMask GetVrUiRaycastLayerMask()
        {
            return GetVoxelTargetingLayerMask();
        }

        // The INTERACTION ray only. Terrain + fluid + passable vegetation, so a plant can be aimed
        // at and harvested even though it lives on the passable layer and no longer contributes to
        // the chunk collider.
        //
        // Deliberately NOT folded into GetVrUiRaycastLayerMask: that helper also feeds the teleport
        // ray, and a teleport arc must pass THROUGH grass to land on the ground beneath it
        // (vegetation ruleset §4a.4). The two rays want different answers, which is the entire
        // reason this is a second method.


        static LayerMask GetVoxelInteractionRaycastLayerMask()
        {
            int passableLayer = LayerMask.NameToLayer(BlockiverseProject.PassableLayerName);
            int passableMask = passableLayer >= 0 ? 1 << passableLayer : BlockiverseProject.PassableLayerMask;
            return (LayerMask)(GetVoxelTargetingLayerMask().value | passableMask);
        }

        public const float BodyRadiusMeters = 0.3f;

        public static void ConfigureCharacterController(CharacterController controller)
        {
            if (controller == null)
                return;

            // The CharacterControllerBodyManipulator rewrites height/center each move from the camera, so
            // these are starting values; radius/slope/step define how the capsule clears voxel edges.
            controller.radius = BodyRadiusMeters;
            // A stationary, neutrally buoyant player may not move for many frames.
            // Start at the same height that XRI applies on first motion.
            controller.height = BlockiversePlayerBodyManipulator.DefaultStandingCapsuleHeight;
            controller.center = Vector3.up * (controller.height * .5f);
            controller.slopeLimit = 45.0f;
            controller.stepOffset = 0.3f;
            controller.skinWidth = 0.02f;
            controller.minMoveDistance = 0.0f;
        }

        void ApplyComfortSettingsToProviders()
        {
            BlockiverseLocomotionMode mode = comfortSettings != null
                ? comfortSettings.LocomotionMode
                : BlockiverseLocomotionMode.Teleport;
            bool smoothTurn = comfortSettings != null && comfortSettings.SmoothTurnEnabled;
            float moveSpeed = comfortSettings != null
                ? comfortSettings.ContinuousMoveSpeed
                : DefaultContinuousMoveSpeed;
            bool sprintActive = SprintActive;
            bool swimming = SwimLocomotionActive;
            bool flying = CreativeFlightLocomotionActive;
            float swimSpeedFactor = BlockiverseSwimMotion.HorizontalSpeedFactor(
                swimProvider != null ? swimProvider.State : SwimState.Dry,
                swimProvider != null ? swimProvider.Family : default);
            float resolvedMoveSpeed = ResolveHorizontalMoveSpeed(moveSpeed, sprintActive && !swimming, flying) * swimSpeedFactor;
            float continuousTurnSpeed = comfortSettings != null
                ? comfortSettings.ContinuousTurnSpeed
                : DefaultContinuousTurnSpeed;
            float snapTurnDegrees = comfortSettings != null
                ? comfortSettings.SnapTurnDegrees
                : DefaultSnapTurnDegrees;
            BlockiverseControllerRole turnHand = GetTurnHand();
            bool controlHandChanged =
                !comfortApplied ||
                turnHand != lastTurnHand ||
                lastSingleController != SingleControllerEnabled;

            // Update runs hot; only push to the providers when a comfort value actually changed
            // (ConfigureXriLocomotionProviders resets comfortApplied so reconfigures re-push).
            if (comfortApplied &&
                mode == lastLocomotionMode &&
                smoothTurn == lastSmoothTurn &&
                Mathf.Approximately(moveSpeed, lastMoveSpeed) &&
                Mathf.Approximately(continuousTurnSpeed, lastContinuousTurnSpeed) &&
                Mathf.Approximately(snapTurnDegrees, lastSnapTurnDegrees) &&
                sprintActive == lastSprintActive &&
                swimming == lastSwimming &&
                flying == lastFlying &&
                Mathf.Approximately(swimSpeedFactor, lastSwimSpeedFactor) &&
                !controlHandChanged)
            {
                return;
            }

            comfortApplied = true;
            lastLocomotionMode = mode;
            lastSmoothTurn = smoothTurn;
            lastMoveSpeed = moveSpeed;
            lastContinuousTurnSpeed = continuousTurnSpeed;
            lastSnapTurnDegrees = snapTurnDegrees;
            lastTurnHand = turnHand;
            lastSingleController = SingleControllerEnabled;
            lastSprintActive = sprintActive;
            lastSwimming = swimming;
            lastFlying = flying;
            lastSwimSpeedFactor = swimSpeedFactor;

            if (controlHandChanged)
                ConfigureXriProviderInputs();

            bool isGlide = mode == BlockiverseLocomotionMode.Glide;
            bool locomotionAllowed = !LocomotionSuppressed && !creativeFlightLocomotionActive;

            if (continuousMoveProvider != null)
            {
                continuousMoveProvider.moveSpeed = resolvedMoveSpeed;
                continuousMoveProvider.enabled = !LocomotionSuppressed && (isGlide || flying);
            }

            if (snapTurnProvider != null)
            {
                snapTurnProvider.turnAmount = snapTurnDegrees;
                snapTurnProvider.enableTurnAround = true;
                snapTurnProvider.debounceTime = 0;
            }

            if (continuousTurnProvider != null)
            {
                continuousTurnProvider.turnSpeed = continuousTurnSpeed;
            }

            UpdateTurnProviderEnabledState();

            if (gravityProvider != null)
            {
                gravityProvider.enabled = true;
                gravityProvider.useGravity = locomotionAllowed;
                gravityProvider.useLocalSpaceGravity = true;
                gravityProvider.sphereCastLayerMask = GetVoxelTerrainLayerMask();
                gravityProvider.sphereCastTriggerInteraction = QueryTriggerInteraction.Ignore;
            }

            // Up jumps on land in either movement style. Swim and flight own it otherwise.
            if (jumpProvider != null)
                jumpProvider.enabled = locomotionAllowed && !swimming;
        }

        void UpdateTurnProviderEnabledState()
        {
            bool smoothTurn = comfortSettings != null && comfortSettings.SmoothTurnEnabled;
            bool suppressTurnForUi = ScrollOwnsStick;
            bool turnAround = turnInput.manualValue.y < 0;
            bool enableSnapTurn = !LocomotionSuppressed && (!smoothTurn || turnAround) && !suppressTurnForUi;
            bool enableContinuousTurn = !LocomotionSuppressed && smoothTurn && !turnAround && !suppressTurnForUi;

            if (snapTurnProvider != null && snapTurnProvider.enabled != enableSnapTurn)
                snapTurnProvider.enabled = enableSnapTurn;

            if (continuousTurnProvider != null && continuousTurnProvider.enabled != enableContinuousTurn)
                continuousTurnProvider.enabled = enableContinuousTurn;
        }

        // XRI sends world-space UI Toolkit events from its 3D hit on the UIDocument
        // collider. The legacy EventSystem query alone misses that hit, letting the
        // same press select a slot and act on the world.
        public static bool RayTargetsUi(XRRayInteractor ray) =>
            BlockiverseRayDefaults.ReadHit(ray).OnPanel;

        void Step(Vector2 direction)
        {
            var state = swimProvider != null ? swimProvider.State : SwimState.Dry;
            bool surfaced = state == SwimState.Surfaced;
            if ((surfaced || (state != SwimState.Swimming && IsGrounded)) &&
                teleportationProvider != null && teleportationProvider.isActiveAndEnabled &&
                VoxelTeleportationArea.TryStep(characterController, direction,
                    surfaced ? swimProvider.Submersion.SurfaceY : null, out var destination) &&
                teleportationProvider.QueueTeleportRequest(new TeleportRequest
                {
                    destinationPosition = destination,
                    matchOrientation = MatchOrientation.None,
                    requestTime = Time.time
                })) return;
            GetHapticsForRole(GetMoveHand())?.SendPattern(BlockiverseHapticPattern.TeleportRefused);
        }

        void SubscribeLocomotionFeedback()
        {
            if (!Application.isPlaying)
                return;

            ResolveControllerHaptics();

            if (teleportationProvider != null)
            {
                teleportEndedHandler ??= _ => PlayTeleportCue();
                teleportationProvider.locomotionEnded -= teleportEndedHandler;
                teleportationProvider.locomotionEnded += teleportEndedHandler;
            }

            if (snapTurnProvider != null)
            {
                snapTurnEndedHandler ??= _ => PlaySnapTurnHaptic();
                snapTurnProvider.locomotionEnded -= snapTurnEndedHandler;
                snapTurnProvider.locomotionEnded += snapTurnEndedHandler;
            }
        }

        void UnsubscribeLocomotionFeedback()
        {
            if (teleportationProvider != null && teleportEndedHandler != null)
                teleportationProvider.locomotionEnded -= teleportEndedHandler;
            if (snapTurnProvider != null && snapTurnEndedHandler != null)
                snapTurnProvider.locomotionEnded -= snapTurnEndedHandler;
        }

        void EnableHeadPoseDriver()
        {
            if (headPoseDriver == null)
                return;

            headPoseDriver.enabled = true;
        }

        void DisableTrackedPoseDrivers()
        {
            foreach (TrackedPoseDriver driver in GetComponentsInChildren<TrackedPoseDriver>(true))
                driver.enabled = false;

            if (headPoseDriver != null)
                headPoseDriver.enabled = false;
        }

        void PlayTeleportCue()
        {
            if (!isActiveAndEnabled || LocomotionSuppressed)
                return;
            Coach.Did(Lesson.Move);
            BlockiverseRigPlacement.NotifyRelocation(transform);
            if (gravityProvider != null)
                gravityProvider.ResetFallForce();
            if (swimProvider != null)
                swimProvider.NotifyTeleport();
            if (TryGetComponent(out BlockiverseLocomotionFeedback footsteps) && footsteps.isActiveAndEnabled)
                footsteps.PlayTeleportArrival();

            GetHapticsForRole(GetMoveHand())?.SendPattern(BlockiverseHapticPattern.TeleportLand);
        }

        void PlaySnapTurnHaptic()
        {
            Coach.Did(Lesson.Turn);
            ResolveControllerHaptics();
            GetHapticsForRole(GetTurnHand())?.SendPattern(BlockiverseHapticPattern.SnapTurn);
        }

        void ResolveControllerHaptics()
        {
            if (leftControllerHaptics != null && rightControllerHaptics != null)
                return;

            foreach (BlockiverseControllerHaptics haptics in GetComponentsInChildren<BlockiverseControllerHaptics>(true))
            {
                if (haptics.Role == BlockiverseControllerRole.Left && leftControllerHaptics == null)
                    leftControllerHaptics = haptics;
                else if (haptics.Role == BlockiverseControllerRole.Right && rightControllerHaptics == null)
                    rightControllerHaptics = haptics;
            }
        }

        BlockiverseControllerHaptics GetHapticsForRole(BlockiverseControllerRole role)
        {
            ResolveControllerHaptics();
            return role == BlockiverseControllerRole.Left ? leftControllerHaptics : rightControllerHaptics;
        }

        static bool HasBinding(InputActionProperty property, string expectedPath)
        {
            InputAction action = property.action;

            if (action == null)
                return false;

            foreach (InputBinding binding in action.bindings)
            {
                if (binding.effectivePath == expectedPath || binding.path == expectedPath)
                    return true;
            }

            return false;
        }
    }
}
