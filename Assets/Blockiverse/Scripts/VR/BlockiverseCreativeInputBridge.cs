using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Blockiverse.VR
{
    /// <summary>
    /// Drives creative block break/place from the native controller ray interactor.
    /// Targeting uses the interactor's current 3D raycast hit; break/place are suppressed while
    /// the ray is over UI (see <see cref="BlockiverseInputRig.RayTargetsUi"/>) or while the
    /// interactor is disabled (e.g. teleport aiming), so menus and locomotion never break blocks.
    /// </summary>
    public sealed partial class BlockiverseCreativeInputBridge : MonoBehaviour, IBlockiverseCreativeInputBridge, INpcPointer
    {
        [SerializeField] BlockiverseInputRig inputRig;
        [SerializeField] XRRayInteractor interactionRay;
        [SerializeField] XRRayInteractor leftInteractionRay;
        [SerializeField] XRRayInteractor rightInteractionRay;
        [SerializeField] LineRenderer interactionLineRenderer;
        [SerializeField] XRInteractorLineVisual interactionLineVisual;
        [SerializeField] CreativeInteractionController interactionController;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        BlockiverseGroundItemPresenter groundPresenter;
        BlockiverseEquippedToolPresenter equipment;
        SceneBinding<CreativeInteractionController> controllerBinding;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        SceneBinding<BlockiverseAudioCuePlayer> audioBinding;
        SceneBinding<BlockiverseVfxCuePlayer> vfxBinding;
        Transform boundHead;
        int directPickupFrame = -1;
        int miningSlot;
        string miningItem;

        UnityAction breakAction;
        UnityAction breakReleasedAction;
        UnityAction placeAction;
        UnityAction blockEditingToggleAction;
        bool capturedLineRendererDefault;
        bool lineRendererDefaultEnabled;
        bool capturedLineVisualDefault;
        bool lineVisualDefaultEnabled;
        bool lineVisualDefaultOverrideLineLength;
        float lineVisualDefaultLength;

        // A partly wired rig may stay that way throughout a one-controller session.
        const float RayRetrySeconds = 0.25f;
        readonly List<BlockiverseLocomotionRayMediator> rayMediators = new(2);
        float nextRayScanTime;
        bool hasHandRays;
        bool interactionRaysResolved;
        int interactionRayDiscoveryCount;

        // Hold-to-mine (§7.3): survival break is a timed hold on a fixed target. ToolHit cues +
        // chip VFX play on a cadence while held; releasing or losing the target cancels; the
        // harvest submits when the block's work time elapses. Creative break stays instant.
        const float MineHitCueIntervalSeconds = 0.4f;

        BlockiverseAudioCuePlayer audioCuePlayer;
        BlockiverseVfxCuePlayer vfxCuePlayer;
        bool mining;
        bool miningStartedByToggle;
        BlockPosition miningTarget;
        float miningElapsedSeconds;
        float miningRequiredSeconds;
        float nextMineCueTime;

        public XRRayInteractor InteractionRay => interactionRay;

        // Diagnostics/test seam: number of interaction-ray discovery passes that have run. After the
        // first successful resolve this stays constant until the cache is invalidated, proving the VR
        // hot path no longer re-scans (and re-allocates) every frame.
        public int InteractionRayDiscoveryCount => interactionRayDiscoveryCount;

        public event Action<BlockPosition, float, float> MiningProgressChanged;
        public event Action MiningProgressCleared;
        public BlockPosition? HarvestTarget { get; private set; }

        public void Configure(
            BlockiverseInputRig rig,
            XRRayInteractor ray,
            CreativeInteractionController controller,
            MultiplayerSurvivalSync sync = null)
        {
            Unbind();
            if (sync != null)
                syncBinding.Assign(ref survivalSync, sync);
            inputRig = rig;
            SetInteractionRay(ray);
            hasHandRays = false;
            InvalidateInteractionRayCache();
            interactionLineRenderer = null;
            interactionLineVisual = null;
            capturedLineRendererDefault = false;
            capturedLineVisualDefault = false;
            controllerBinding.Assign(ref interactionController, controller);
            if (!isActiveAndEnabled)
            {
                // Prefab authoring and inactive controllers still need a populated ray cache.
                // Do not take ownership of live input callbacks until OnEnable.
                RefreshActiveInteractionRay();
                return;
            }
            Bind();
            ApplyInteractionRayVisualState();
        }

        void OnEnable() => Bind();

        Transform pointerDot;
        bool showPointer;
        Transform RayOrigin => interactionRay.rayOriginTransform != null ? interactionRay.rayOriginTransform : interactionRay.transform;

        void LateUpdate()
        {
            var anchor = inputRig != null ? inputRig.AnchorFor(inputRig.ActiveUiHand) : null;
            bool overUi = IsInteractionRayOverUi();
            bool actorHit = PointedNpc.HasValue && !overUi && WorldActionReady;
            Vector3 point = npcHitPoint;
            bool valid = actorHit;
            if (!showPointer || interactionRay == null || !interactionRay.isActiveAndEnabled ||
                interactionLineRenderer == null || (inputRig != null && inputRig.InputSuspended) ||
                (anchor != null && !anchor.IsTracked) ||
                (!actorHit && !interactionRay.TryGetHitInfo(out point, out _, out _, out valid)))
            {
                if (pointerDot != null) pointerDot.gameObject.SetActive(false);
                return;
            }

            if (pointerDot == null)
            {
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = "Pointer hit";
                dot.GetComponent<Collider>().enabled = false;
                var renderer = dot.GetComponent<Renderer>();
                renderer.sharedMaterial = interactionLineRenderer.sharedMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                BlockiverseRayDefaults.SetPointerTint(renderer, Color.white);
                pointerDot = dot.transform;
                pointerDot.SetParent(transform, false);
            }
            var towardHand = RayOrigin.position - point;
            float diameter = Mathf.Clamp(towardHand.magnitude * .009f, .006f, .034f);
            if (valid || overUi) diameter *= 1.25f;
            pointerDot.localScale = Vector3.one * diameter;
            pointerDot.position = point + towardHand.normalized * (.51f * diameter);
            pointerDot.gameObject.SetActive(true);
        }

        void OnDisable()
        {
            if (pointerDot != null) pointerDot.gameObject.SetActive(false);
            if (inputRig != null) inputRig.Sitting = false;
            RestoreInteractionRayVisuals();
            HarvestTarget = null;
            if (interactionController != null)
                interactionController.HidePreview();
            if (groundPresenter != null)
                groundPresenter.Hide();
            Unbind();
        }

        void Update()
        {
            UpdateSeat();
            RefreshActiveInteractionRay();

            PointedNpc = null;
            if (interactionController == null)
            {
                ApplyInteractionRayVisualState();
                HarvestTarget = null;
                ResetSwings();
                CancelMining();
                if (groundPresenter != null)
                    groundPresenter.Hide();
                return;
            }

            // The highlight is now the answer to "what will the trigger do", so it appears only
            // while the grip is selecting place/use. Breaking shows the bare ray, which is less
            // visual noise for the more common action.
            // Resolved UNCONDITIONALLY, before any modifier check. TickMining below needs the
            // target whichever verb the trigger is currently on, and short-circuiting this behind
            // PlaceModifierActive left it unassigned while breaking — which the compiler caught,
            // but which would also have stopped mining from tracking its target.
            bool hasTarget = TryGetTarget(out BlockPosition target, out Vector3 normal);
            long groundTarget = FindPickup(directOnly: !PlaceModifierActive);
            if (groundPresenter != null)
                groundPresenter.ShowNearby(SurvivalInteractionActive ? survivalSync.VisibleGroundItems : null,
                    inputRig != null && inputRig.HeadPoseDriver != null ? inputRig.HeadPoseDriver.transform : null,
                    groundTarget);

            if (groundTarget == 0 && TryPointAtNpc(out var npc, out npcHitPoint))
            {
                PointedNpc = npc;
                hasTarget = false;
            }
            ApplyInteractionRayVisualState();

            if (PlaceModifierActive && hasTarget && groundTarget == 0)
            {
                bool survival = SurvivalInteractionActive && survivalSync != null;
                BlockId? equipped = survival ? survivalSync.EquippedPlacementBlock : null;
                if (survival && (!equipped.HasValue || survivalSync.UseOpensStorageOrStation(target)))
                {
                    // A tool that acts ON the block — stripping a log with an Axe, tilling soil.
                    // Highlighting the empty cell NEXT to it would point at the wrong place
                    // entirely, which is the trap in reusing a placement preview for every "use".
                    interactionController.UpdatePreviewAtTarget(target);
                }
                else
                {
                    interactionController.UpdatePreview(target, normal, equipped);
                }
            }
            else
            {
                interactionController.HidePreview(hasTarget ? target : null);
            }

            HarvestTarget = SurvivalInteractionActive && hasTarget && !PlaceModifierActive
                ? target : null;
            if (SwingEnabled)
            {
                CancelMining();
                TickSwing();
            }
            else
            {
                ResetSwings();
                TickMining(HarvestTarget.HasValue, target);
            }
        }

        // Advances an active mine action: hold mode cancels when the trigger is released; toggle
        // mode keeps mining until the started target is lost, blocked, completed, or toggled off.
        void TickMining(bool hasTarget, BlockPosition currentTarget)
        {
            if (!mining)
                return;

            if (!BlockiverseRuntimeState.AllowWorldInput || (inputRig != null && !inputRig.CanUseToolHand))
            {
                CancelMining();
                return;
            }

            bool stillHeld = miningStartedByToggle || inputRig == null || inputRig.IsBreakHeld;
            bool stillAimed = hasTarget && currentTarget == miningTarget;

            if (!stillHeld || !stillAimed || !SurvivalInteractionActive ||
                survivalSync.SelectedHotbarSlotIndex != miningSlot || survivalSync.LocalEquippedItemId != miningItem)
            {
                CancelMining();
                return;
            }

            miningElapsedSeconds += Time.deltaTime;
            RaiseMiningProgress();

            if (miningElapsedSeconds < miningRequiredSeconds && Time.time >= nextMineCueTime)
            {
                nextMineCueTime = Time.time + MineHitCueIntervalSeconds;
                PlayMineStrikeFeedback();
            }

            if (miningElapsedSeconds >= miningRequiredSeconds)
            {
                mining = false;
                miningStartedByToggle = false;
                MiningProgressCleared?.Invoke();
                survivalSync.TrySubmitHarvest(miningTarget, out _);
            }
        }

        void CancelMining()
        {
            bool wasMining = mining;
            mining = false;
            miningStartedByToggle = false;

            if (wasMining)
                MiningProgressCleared?.Invoke();
        }

        void PlayMineStrikeFeedback()
        {
            audioBinding.Resolve(this, ref audioCuePlayer);
            vfxBinding.Resolve(this, ref vfxCuePlayer);

            var worldCenter = new Vector3(miningTarget.X + 0.5f, miningTarget.Y + 0.5f, miningTarget.Z + 0.5f);
            BlockiverseAudioCue cue = interactionController != null &&
                                      interactionController.TryGetBlock(miningTarget, out BlockId targetBlock)
                ? BlockiverseBlockFeedbackCues.ToolHitForBlock(BlockRegistry.Default, targetBlock)
                : BlockiverseAudioCue.ToolHitSoft;
            if (audioCuePlayer != null)
                audioCuePlayer.PlayCueAt(cue, worldCenter);
            if (vfxCuePlayer != null)
                vfxCuePlayer.PlayCue(BlockiverseVfxCue.BlockChipBurst, worldCenter);
        }

        void Bind()
        {
            DiscoverDependencies();
            if (survivalSync != null)
                survivalSync.SwingProgress += OnSwingProgress;
            ApplyPlayerOccupancyPredicate();

            if (inputRig == null)
                return;

            EnsureActions();
            inputRig.BreakPressed.RemoveListener(breakAction);
            inputRig.BreakReleased.RemoveListener(breakReleasedAction);
            inputRig.PlacePressed.RemoveListener(placeAction);
            inputRig.BlockEditingTogglePressed.RemoveListener(blockEditingToggleAction);
            inputRig.BreakPressed.AddListener(breakAction);
            inputRig.BreakReleased.AddListener(breakReleasedAction);
            inputRig.PlacePressed.AddListener(placeAction);
            inputRig.BlockEditingTogglePressed.AddListener(blockEditingToggleAction);
        }

        void Unbind()
        {
            PointedNpc = null;
            if (survivalSync != null)
                survivalSync.SwingProgress -= OnSwingProgress;
            ResetSwings();
            CancelMining();
            if (interactionController != null)
                interactionController.ReleasePlayerOccupancy(IsLocalPlayerOccupyingBlock);
            if (survivalSync != null)
                survivalSync.ReleaseLocalInput(IsCrouching, boundHead);
            boundHead = null;
            if (inputRig == null)
                return;

            EnsureActions();
            inputRig.BreakPressed.RemoveListener(breakAction);
            inputRig.BreakReleased.RemoveListener(breakReleasedAction);
            inputRig.PlacePressed.RemoveListener(placeAction);
            inputRig.BlockEditingTogglePressed.RemoveListener(blockEditingToggleAction);
        }

        void EnsureActions()
        {
            breakAction ??= TryBreakTarget;
            breakReleasedAction ??= OnBreakReleased;
            // The grip no longer places on press — it selects what the trigger does. It still
            // cancels an in-flight mine, because pressing it means the player changed their mind
            // about what they were doing to that block.
            placeAction ??= OnPlaceModifierPressed;
            blockEditingToggleAction ??= ToggleBlockEditing;
        }

        void DiscoverDependencies()
        {
            if (inputRig == null)
                inputRig = GetComponentInParent<BlockiverseInputRig>();
            groundPresenter = GetComponent<BlockiverseGroundItemPresenter>();
            equipment = GetComponent<BlockiverseEquippedToolPresenter>();
            RefreshActiveInteractionRay();
            DiscoverInteractionRayVisuals();
            controllerBinding.Resolve(this, ref interactionController);
            syncBinding.Resolve(this, ref survivalSync);
            if (comfortSettings == null)
                comfortSettings = GetComponentInParent<BlockiverseComfortSettings>(true);
        }

        bool IsCrouching() => inputRig != null && inputRig.CrouchActive;

        void ApplyPlayerOccupancyPredicate()
        {
            if (interactionController != null)
                interactionController.ConfigurePlayerOccupancy(IsLocalPlayerOccupyingBlock);

            if (survivalSync != null)
            {
                survivalSync.ConfigureLocalCrouchStateProvider(IsCrouching);
                if (inputRig != null && inputRig.HeadPoseDriver != null)
                {
                    boundHead = inputRig.HeadPoseDriver.transform;
                    survivalSync.ConfigureLocalTrackedHead(boundHead);
                }
            }
        }

        bool IsLocalPlayerOccupyingBlock(BlockPosition targetPosition)
        {
            Transform head = inputRig != null && inputRig.HeadPoseDriver != null
                ? inputRig.HeadPoseDriver.transform
                : inputRig != null
                    ? inputRig.transform
                    : null;

            if (head == null)
                return false;

            BlockPosition headPosition = CreativeInteractionController.ToBlockPosition(head.position);
            return CreativeInteractionController.IsPlayerOccupyingBlock(
                targetPosition,
                headPosition,
                inputRig != null && inputRig.CrouchActive);
        }

        // The current interaction mode for this player (resolved from the survival sync).
        public PlayerModeState CurrentMode =>
            survivalSync != null ? survivalSync.CurrentMode : PlayerModeState.Creative;
        public bool CanToggleSurvivalCreativeMode =>
            survivalSync != null && survivalSync.CanToggleMode;

        // Flips between survival and creative interaction. Invoked by the mode-toggle menu action.
        public bool ToggleSurvivalCreativeMode()
        {
            if (!isActiveAndEnabled)
                return false;
            DiscoverDependencies();
            return survivalSync != null && survivalSync.ToggleMode();
        }

        bool SurvivalInteractionActive => survivalSync != null && survivalSync.CurrentMode == PlayerModeState.Survival;
        bool UseToggleToMine => comfortSettings != null && comfortSettings.ToggleToMineEnabled;

        void DiscoverInteractionRayVisuals()
        {
            if (interactionRay == null)
                return;

            if (interactionLineRenderer == null)
                interactionRay.TryGetComponent(out interactionLineRenderer);

            CaptureLineRendererDefault();

            if (interactionLineVisual == null)
                interactionRay.TryGetComponent(out interactionLineVisual);

            CaptureLineVisualDefault();
        }

        // Forces the next resolve to re-scan the rig for its interaction rays. Call this whenever the
        // rig hierarchy changes (controllers added/removed, rays re-wired) so the cache stays correct.
        public void InvalidateInteractionRayCache()
        {
            leftInteractionRay = null;
            rightInteractionRay = null;
            interactionRaysResolved = false;
            nextRayScanTime = float.NegativeInfinity;
        }

        void DiscoverInteractionRays()
        {
            // Use Unity's null comparison here. A destroyed interactor can still have a
            // managed reference when a controller is removed or replaced.
            if (interactionRaysResolved && leftInteractionRay != null && rightInteractionRay != null)
                return;

            if (inputRig != null)
            {
                if (leftInteractionRay == null)
                    leftInteractionRay = inputRig.LeftInteractionRay;
                if (rightInteractionRay == null)
                    rightInteractionRay = inputRig.RightInteractionRay;
            }

            if (leftInteractionRay == null || rightInteractionRay == null)
            {
                hasHandRays |= leftInteractionRay != null || rightInteractionRay != null;
                if (!interactionRaysResolved && Time.unscaledTime < nextRayScanTime)
                    return;

                nextRayScanTime = Time.unscaledTime + RayRetrySeconds;
                GetComponentsInChildren(true, rayMediators);
                foreach (BlockiverseLocomotionRayMediator mediator in rayMediators)
                {
                    if (mediator == null || mediator.InteractionRay == null)
                        continue;

                    if (mediator.Hand == BlockiverseControllerRole.Left)
                    {
                        if (leftInteractionRay == null)
                            leftInteractionRay = mediator.InteractionRay;
                    }
                    else if (rightInteractionRay == null)
                    {
                        rightInteractionRay = mediator.InteractionRay;
                    }
                }
                rayMediators.Clear();
            }

            interactionRayDiscoveryCount++;
            interactionRaysResolved = leftInteractionRay != null && rightInteractionRay != null;
            hasHandRays |= leftInteractionRay != null || rightInteractionRay != null;
        }

        void RefreshActiveInteractionRay()
        {
            DiscoverInteractionRays();
            if (inputRig != null && hasHandRays)
            {
                // A missing tool ray must never turn a trigger press into an off-hand action.
                SetInteractionRay(inputRig.ActiveUiHand == BlockiverseControllerRole.Left
                    ? leftInteractionRay : rightInteractionRay);
                return;
            }

            if (hasHandRays)
                SetInteractionRay(rightInteractionRay != null ? rightInteractionRay : leftInteractionRay);
        }

        void SetInteractionRay(XRRayInteractor ray)
        {
            // Drop managed wrappers for destroyed Unity objects as well.
            XRRayInteractor liveRay = ray != null ? ray : null;
            if (ReferenceEquals(interactionRay, liveRay))
                return;

            CancelMining();
            RestoreInteractionRayVisuals();
            PointedNpc = null;
            showPointer = false;
            interactionRay = liveRay;
            interactionLineRenderer = null;
            interactionLineVisual = null;
            capturedLineRendererDefault = false;
            capturedLineVisualDefault = false;
        }

        void RestoreInteractionRayVisuals()
        {
            if (interactionLineRenderer != null && interactionLineVisual == null && capturedLineRendererDefault)
                interactionLineRenderer.enabled = lineRendererDefaultEnabled;
            if (interactionLineVisual != null && capturedLineVisualDefault)
                interactionLineVisual.enabled = lineVisualDefaultEnabled;
            RestoreInteractionRayLengthState();
        }

        void CaptureLineRendererDefault()
        {
            if (capturedLineRendererDefault || interactionLineRenderer == null)
                return;

            lineRendererDefaultEnabled = interactionLineRenderer.enabled;
            capturedLineRendererDefault = true;
        }

        void CaptureLineVisualDefault()
        {
            if (capturedLineVisualDefault || interactionLineVisual == null)
                return;

            lineVisualDefaultEnabled = interactionLineVisual.enabled;
            lineVisualDefaultOverrideLineLength = interactionLineVisual.overrideInteractorLineLength;
            lineVisualDefaultLength = interactionLineVisual.lineLength;
            capturedLineVisualDefault = true;
        }

        // True when the grip is selecting "place/use" rather than "break".
        bool PlaceModifierActive => inputRig != null && inputRig.PlaceModifierActive;

        void TryBreakTarget()
        {
            if (directPickupFrame == Time.frameCount)
                return;

            // One trigger, two verbs. The grip picks which, so the player never has to remember
            // which button does what — only whether they are holding the modifier.
            if (PlaceModifierActive)
            {
                TryPlaceTarget();
                return;
            }

            if (UseNpcRay()) return;

            if (!TryGetTarget(out BlockPosition target, out _))
                return;

            // Survival mode: hold-to-mine or toggle-to-mine starts a timed action whose harvest
            // submits when the block's work time elapses, even when output will spill to
            // the ground. A missing harvest rule submits for immediate rejection feedback.
            if (SurvivalInteractionActive)
            {
                if (SwingEnabled) return;
                if (mining && miningStartedByToggle && target == miningTarget)
                {
                    CancelMining();
                    return;
                }

                if (survivalSync.TryEvaluateHarvestWorkSeconds(target, out float requiredSeconds) &&
                    requiredSeconds > 0f)
                {
                    StartMining(target, requiredSeconds, UseToggleToMine);
                    return;
                }

                survivalSync.TrySubmitHarvest(target, out _);
            }
            else
            {
                interactionController.TryBreakBlock(target);
            }
        }

        void OnPlaceModifierPressed()
        {
            if (mining)
                CancelMining();
            if (!PlaceModifierActive)
                return;
            long id = FindPickup(directOnly: true);
            if (id == 0)
                return;
            directPickupFrame = Time.frameCount;
            survivalSync.TrySubmitPickup(id, out _);
        }

        bool WorldActionAllowed => WorldActionReady && !IsInteractionRayOverUi();

        bool WorldActionReady => isActiveAndEnabled && interactionController != null &&
            (!syncBinding.HasBound || survivalSync != null) && BlockiverseRuntimeState.AllowWorldInput &&
            interactionController.BlockEditingEnabled && (inputRig == null || inputRig.CanUseToolHand) &&
            !BlockiverseKeyboardHandVisibilityController.KeyboardVisible && interactionRay != null && interactionRay.isActiveAndEnabled;

        long FindPickup(bool directOnly)
        {
            if (!SurvivalInteractionActive || groundPresenter == null || !groundPresenter.isActiveAndEnabled ||
                survivalSync.VisibleGroundItems.Count == 0 ||
                inputRig == null || inputRig.HeadPoseDriver == null || !WorldActionAllowed)
                return 0;
            if (equipment == null)
                equipment = inputRig.GetComponent<BlockiverseEquippedToolPresenter>();
            BlockiverseControllerAnchor hand = equipment != null ? equipment.ToolHand : null;
            if (hand == null || !hand.IsTracked ||
                !inputRig.TryGetActiveInteractionRayPose(out Vector3 origin, out Vector3 direction))
                return 0;
            float range = interactionRay.TryGetCurrent3DRaycastHit(out RaycastHit hit)
                ? hit.distance : interactionRay.maxRaycastDistance;
            return BlockiverseGroundItemPresenter.FindTarget(survivalSync.VisibleGroundItems,
                inputRig.HeadPoseDriver.transform.position, hand.transform.position,
                new Ray(origin, direction), range, directOnly);
        }

        // Whether "use" acts on the aimed block instead of the cell beside it. Creative placement
        // is always adjacent; a survival tool with no block to place acts on the target.
        void OnBreakReleased()
        {
            if (!miningStartedByToggle)
                CancelMining();
        }

        void StartMining(BlockPosition target, float requiredSeconds, bool startedByToggle)
        {
            mining = true;
            miningStartedByToggle = startedByToggle;
            miningTarget = target;
            miningSlot = survivalSync.SelectedHotbarSlotIndex;
            miningItem = survivalSync.LocalEquippedItemId;
            miningElapsedSeconds = 0f;
            miningRequiredSeconds = requiredSeconds;
            nextMineCueTime = Time.time;
            RaiseMiningProgress();
        }

        void RaiseMiningProgress()
        {
            if (miningRequiredSeconds <= 0f)
                return;

            MiningProgressChanged?.Invoke(
                miningTarget,
                miningElapsedSeconds,
                miningRequiredSeconds);
        }

        BlockPosition? occupiedSeat;

        void UpdateSeat()
        {
            if (inputRig == null) return;
            var seat = survivalSync != null ? survivalSync.LocalSeat : null;
            inputRig.Sitting = seat.HasValue;
            if (!seat.HasValue) { occupiedSeat = null; return; }
            var origin = inputRig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            if (origin == null || origin.Camera == null) return;
            var p = seat.Value;
            var eye = origin.Camera.transform.position;
            var center = new Vector3(p.X + .5f, p.Y + .5f, p.Z + .5f);
            if (occupiedSeat == seat)
            {
                // A physical step or locomotion off the seat also stands up.
                if (Vector3.ProjectOnPlane(eye - center, Vector3.up).sqrMagnitude > .64f)
                    survivalSync.LeaveFurniture();
                return;
            }
            // Move the XR origin once. Never animate the tracked head, change
            // viewing direction, or drag a player back after they step away.
            var controller = inputRig.CharacterController;
            bool enabled = controller != null && controller.enabled;
            if (enabled) controller.enabled = false;
            try
            {
                center.y += origin.CameraInOriginSpaceHeight;
                if (origin.MoveCameraToWorldLocation(center)) occupiedSeat = seat;
                else survivalSync.LeaveFurniture();
            }
            finally { if (enabled) controller.enabled = true; }
        }

        void TryPlaceTarget()
        {
            if (survivalSync != null && survivalSync.LocalResting)
            {
                survivalSync.LeaveFurniture();
                return;
            }
            long id = FindPickup(directOnly: false);
            if (id != 0)
            {
                survivalSync.TrySubmitPickup(id, out _);
                return;
            }
            if (UseNpcRay(inspectOnly: true)) return;
            if (!TryGetTarget(out BlockPosition target, out Vector3 normal))
            {
                if (WorldActionAllowed && SurvivalInteractionActive && survivalSync.EquippedItemIsConsumable &&
                    survivalSync.LocalToolHandTracked)
                    survivalSync.TrySubmitUseConsumable(out _);
                return;
            }

            // Survival mode: use the held item authoritatively — place the held block into the adjacent
            // cell, or (Axe held on a branchwood_log) strip the log into smooth_branchwood. The sync
            // decides based on the held item. Creative mode: free placement of the selected catalog block.
            if (SurvivalInteractionActive)
            {
                BlockPosition placement = interactionController.ResolvePlacementPosition(target, normal);
                survivalSync.TrySubmitUse(target, placement, out _);
            }
            else
            {
                interactionController.TryPlaceBlock(target, normal);
            }
        }

        void ToggleBlockEditing()
        {
            if (interactionController == null)
                return;

            interactionController.ToggleBlockEditingEnabled();
            ApplyInteractionRayVisualState();
        }

        bool TryGetTarget(out BlockPosition target, out Vector3 normal)
        {
            target = default;
            normal = Vector3.up;

            if (!WorldActionAllowed)
                return false;

            if (!interactionRay.TryGetCurrent3DRaycastHit(out RaycastHit hit) || hit.collider == null)
                return false;

            // The interaction ray deliberately includes the fluid layer -- drink, bucket fill and
            // teleport-onto-water all need to hit a water surface. For BLOCK EDITING that made a
            // lake behave like a wall: the ray stopped dead on the surface, so the only place you
            // could put a block was on top of the water.
            //
            // Re-cast past it on the solid-only mask rather than narrowing the shared mask, which
            // would break teleport-onto-water (shipped) and the two fluid use verbs.
            bool usingFluid = PlaceModifierActive && SurvivalInteractionActive && survivalSync.EquippedItemTargetsFluid;
            if (!usingFluid && IsFluidHit(hit) && TryRaycastPastFluid(out RaycastHit solidHit))
                hit = solidHit;

            VoxelChunkTarget chunkTarget = hit.collider.GetComponentInParent<VoxelChunkTarget>();

            if (chunkTarget == null || !chunkTarget.TryGetHitBlock(hit, out target))
                return false;

            normal = hit.normal;
            return true;
        }

        static bool IsFluidHit(RaycastHit hit) =>
            hit.collider != null && hit.collider.gameObject.layer == BlockiverseProject.FluidLayerIndex;

        // Same origin, direction and reach as the interactor's own cast, minus the fluid layer, so
        // the builder targets whatever the water is sitting on.
        bool TryRaycastPastFluid(out RaycastHit hit)
        {
            hit = default;

            Transform origin = interactionRay != null ? interactionRay.rayOriginTransform : null;

            if (origin == null)
                return false;

            return Physics.Raycast(
                new Ray(origin.position, origin.forward),
                out hit,
                interactionRay.maxRaycastDistance,
                BlockiverseProject.VoxelGroundLayerMask,
                QueryTriggerInteraction.Ignore);
        }

        void ApplyInteractionRayVisualState()
        {
            DiscoverInteractionRayVisuals();

            bool worldInputAllowed = BlockiverseRuntimeState.AllowWorldInput;
            bool blockEditingVisible = interactionController == null || interactionController.BlockEditingEnabled;
            // Keep the interactor alive for aiming, grip use and menus.
            // Only its beam is optional during ordinary survival play.
            bool showBeam = !SurvivalInteractionActive || (comfortSettings != null && comfortSettings.SurvivalPointerEnabled);
            bool actorHit = PointedNpc.HasValue && WorldActionAllowed;
            bool shouldShow = !worldInputAllowed || IsInteractionRayOverUi() || actorHit || (blockEditingVisible && showBeam);
            // XRI turns the renderer off on deactivation and for frames without a valid line.
            // The authored line visual supplies the persistent pointer preference.
            showPointer = shouldShow && (interactionLineVisual != null
                ? lineVisualDefaultEnabled : !capturedLineRendererDefault || lineRendererDefaultEnabled);

            if (interactionLineVisual != null)
                interactionLineVisual.enabled = showPointer;
            if (interactionLineRenderer != null)
                interactionLineRenderer.enabled = showPointer;

            RestoreInteractionRayLengthState();
            if (showPointer && actorHit && interactionLineVisual != null)
            {
                interactionLineVisual.overrideInteractorLineLength = true;
                interactionLineVisual.lineLength = Vector3.Distance(RayOrigin.position, npcHitPoint);
            }

            if ((!worldInputAllowed || !blockEditingVisible) && interactionController != null)
                interactionController.HidePreview();
        }

        void RestoreInteractionRayLengthState()
        {
            if (interactionLineVisual == null || !capturedLineVisualDefault)
                return;

            interactionLineVisual.overrideInteractorLineLength = lineVisualDefaultOverrideLineLength;
            interactionLineVisual.lineLength = lineVisualDefaultLength;
        }

        bool IsInteractionRayOverUi() => BlockiverseInputRig.RayTargetsUi(interactionRay);
    }
}
