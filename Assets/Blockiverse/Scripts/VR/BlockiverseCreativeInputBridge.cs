using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    /// <summary>
    /// Each hand samples its own ray. A single Belt, a single mining job and
    /// host acknowledgements are shared between them.
    /// </summary>
    public sealed partial class BlockiverseCreativeInputBridge : MonoBehaviour, IBlockiverseCreativeInputBridge, IInteractionAim
    {
        [SerializeField] BlockiverseInputRig inputRig;
        [SerializeField] XRRayInteractor interactionRay;
        [SerializeField] XRRayInteractor leftInteractionRay;
        [SerializeField] XRRayInteractor rightInteractionRay;
        [SerializeField] CreativeInteractionController interactionController;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        BlockiverseGroundItemPresenter groundPresenter;
        SurvivalVitalsRuntime localVitals;
        SceneBinding<CreativeInteractionController> controllerBinding;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        SceneBinding<BlockiverseAudioCuePlayer> audioBinding;
        SceneBinding<BlockiverseVfxCuePlayer> vfxBinding;
        BlockiverseAudioCuePlayer audioCuePlayer;
        BlockiverseVfxCuePlayer vfxCuePlayer;
        Transform boundHead;

        const float RayRetrySeconds = .25f;
        readonly List<BlockiverseLocomotionRayMediator> rayMediators = new(2);
        float nextRayScanTime;
        bool hasHandRays;
        bool interactionRaysResolved;
        int interactionRayDiscoveryCount;
        readonly Hand right = new(Role.Right), left = new(Role.Left);
        Hand For(Role hand) => hand == Role.Left ? left : right;
        public InteractionAim ReadAim(Role hand)
        {
            var aim = For(hand).Aim;
            if (aim.Context.Actor is { } actor && actor.Id == resultActor && Time.unscaledTime < resultUntil)
                aim.Response = resultText;
            return aim;
        }
        public XRRayInteractor RayFor(Role hand) => hand == Role.Left ? leftInteractionRay :
            rightInteractionRay != null || hasHandRays ? rightInteractionRay : interactionRay;
        public int InteractionRayDiscoveryCount => interactionRayDiscoveryCount;
        public event Action<InteractionAim> AimFeedback;
        public event Action<BlockPosition, float, float> MiningProgressChanged;
        public event Action MiningProgressCleared;
        public BlockPosition? HarvestTarget => swingCell ?? (mining ? miningTarget : right.Aim.Outline ?? left.Aim.Outline);

        public void Configure(BlockiverseInputRig rig, XRRayInteractor ray, CreativeInteractionController controller,
            MultiplayerSurvivalSync sync = null)
        {
            Unbind();
            if (sync != null) syncBinding.Assign(ref survivalSync, sync);
            inputRig = rig;
            interactionRay = ray;
            InvalidateInteractionRayCache();
            controllerBinding.Assign(ref interactionController, controller);
            if (isActiveAndEnabled) Bind();
            else DiscoverInteractionRays();
        }

        void OnEnable() => Bind();

        void Bind()
        {
            DiscoverDependencies();
            if (inputRig != null) inputRig.WorldEntered += OnWorldEntered;
            if (survivalSync != null)
            {
                survivalSync.SwingProgress += OnSwingProgress;
                survivalSync.SwingCompleted += ConfirmSwing;
                survivalSync.CommandFeedback += CommandFinished;
                survivalSync.NpcRequestFinished += NpcFinished;
                survivalSync.RestRequestFinished += RestFinished;
            }
            if (interactionController != null)
            {
                interactionController.LocalEditCompleted += EditFinished;
                interactionController.PendingEditsReset += ClearEdits;
            }
            ApplyPlayerOccupancyPredicate();
        }

        void OnDisable()
        {
            if (inputRig != null) inputRig.Sitting = inputRig.Resting = false;
            if (interactionController != null) interactionController.HidePreview();
            if (groundPresenter != null) groundPresenter.Hide();
            Unbind();
        }

        void Unbind()
        {
            if (inputRig != null) inputRig.WorldEntered -= OnWorldEntered;
            if (survivalSync != null)
            {
                survivalSync.SwingProgress -= OnSwingProgress;
                survivalSync.SwingCompleted -= ConfirmSwing;
                survivalSync.CommandFeedback -= CommandFinished;
                survivalSync.NpcRequestFinished -= NpcFinished;
                survivalSync.RestRequestFinished -= RestFinished;
                survivalSync.ReleaseLocalInput(IsCrouching, boundHead);
            }
            if (interactionController != null)
            {
                interactionController.LocalEditCompleted -= EditFinished;
                interactionController.PendingEditsReset -= ClearEdits;
                interactionController.ReleasePlayerOccupancy(IsLocalPlayerOccupyingBlock);
            }
            boundHead = null;
            OnWorldEntered();
        }

        void OnWorldEntered()
        {
            left.Reset();
            right.Reset();
            ResetSwings();
            CancelMining();
            ResetActions();
            occupiedSeat = null;
        }

        void Update()
        {
            ExpireActions();
            UpdateSeat();
            DiscoverInteractionRays();
            bool survival = SurvivalInteractionActive;
            var items = survival ? survivalSync.VisibleGroundItems : null;
            var head = inputRig != null && inputRig.HeadPoseDriver != null ? inputRig.HeadPoseDriver.transform : null;

            // A successful right press may change the stack or open a panel.
            // The left hand must observe that result, including on the same frame.
            ReadHand(right, head, items);
            ReadHand(left, head, items);
            if (population != null && BlockiverseRuntimeState.AllowWorldInput)
            {
                Attend(right.Aim);
                Attend(left.Aim);
            }
            TickMining();
            if (SwingEnabled && !mining && !tunnelling) TickSwing();
            else ResetSwings();
            UpdateProgress();
            UpdateCoaching(survival);
            if (groundPresenter != null)
                groundPresenter.ShowNearby(items, head, right.Aim.Context.Drop, left.Aim.Context.Drop);
            // A deliberate press always has the first opportunity to take an item.
            if (survival && items.Count > 0 && head != null && inputRig != null &&
                !inputRig.InputSuspended && BlockiverseRuntimeState.AllowWorldInput)
                survivalSync.CollectNearbyDrops(head.position, Time.unscaledTime);
            if (interactionController != null)
                interactionController.ShowHandPreviews(right.Aim, left.Aim);
        }

        void Attend(in InteractionAim aim)
        {
            if (aim.Decision.Trigger == UseVerb.Visit && aim.Context.Actor is { } actor)
                population.Attend(actor.Id, false, false);
        }

        void LateUpdate()
        {
            var eye = inputRig != null && inputRig.HeadPoseDriver != null ? inputRig.HeadPoseDriver.transform : null;
            var low = SurvivalInteractionActive && localVitals != null ? localVitals.LowVitals : Vital.None;
            DrawPointer(right, eye, low);
            DrawPointer(left, eye, low);
        }

        void DrawPointer(Hand hand, Transform eye, Vital low)
        {
            if (hand.Ray == null || !hand.Ray.isActiveAndEnabled || inputRig == null ||
                !inputRig.CanUseHand(hand.Role) || hand.Aim.HitPoint is not { } point)
            {
                hand.Reticle.Hide();
                return;
            }
            var decision = hand.Aim.Decision;
            bool actionable = decision.Trigger != UseVerb.None || decision.Grip != TakeVerb.None;
            hand.Reticle.Draw(hand.Ray, hand.Role, eye != null ? eye : hand.Origin, point, low, actionable);
        }

        void OnDestroy()
        {
            right.Release();
            left.Release();
        }

        void DiscoverDependencies()
        {
            if (inputRig == null) inputRig = GetComponentInParent<BlockiverseInputRig>();
            groundPresenter = GetComponent<BlockiverseGroundItemPresenter>();
            DiscoverInteractionRays();
            controllerBinding.Resolve(this, ref interactionController);
            syncBinding.Resolve(this, ref survivalSync);
            if (survivalSync != null) localVitals = survivalSync.GetComponent<SurvivalVitalsRuntime>();
            populationBinding.Resolve(this, ref population);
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

        public void InvalidateInteractionRayCache()
        {
            hasHandRays = false;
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
    }
}
