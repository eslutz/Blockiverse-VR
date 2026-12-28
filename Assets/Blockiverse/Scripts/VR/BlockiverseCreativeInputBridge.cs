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
    /// The focused hand samples one ray. Both grips address the same belt and
    /// keep their own items and feedback through delayed host acknowledgements.
    /// </summary>
    public sealed partial class BlockiverseCreativeInputBridge : MonoBehaviour, IBlockiverseCreativeInputBridge,
        IInteractionAim, ITeleportOccupancy
    {
        bool ITeleportOccupancy.Occupied(in PlayerCapsule destination) =>
            survivalSync != null && survivalSync.IntersectsOtherPlayer(destination);

        [SerializeField] BlockiverseInputRig inputRig;
        [SerializeField] XRRayInteractor interactionRay;
        [SerializeField] XRRayInteractor leftInteractionRay;
        [SerializeField] XRRayInteractor rightInteractionRay;
        [SerializeField] CreativeInteractionController interactionController;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] BlockiverseComfortSettings comfortSettings;
        BlockiverseGroundItemPresenter groundPresenter;
        BlockiverseEquippedToolPresenter equippedPresenter;
        int lastFoodFrame = -1;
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

        void OnEnable()
        {
            Bind();
            Application.onBeforeRender += RefreshPanelPointers;
        }

        void Bind()
        {
            DiscoverDependencies();
            if (inputRig != null)
            {
                inputRig.TryGetComponent(out equippedPresenter);
                inputRig.WorldEntered += OnWorldEntered;
                inputRig.PointerChanged += FocusChanged;
                inputRig.UseHeldFood = UseHeldFood;
            }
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
                interactionController.EditFeedback += EditFinished;
                interactionController.PendingEditsReset += ClearEdits;
            }
            ApplyPlayerOccupancyPredicate();
        }

        void OnDisable()
        {
            Application.onBeforeRender -= RefreshPanelPointers;
            if (inputRig != null)
            {
                inputRig.SetSeated(false);
                inputRig.Resting = false;
            }
            if (interactionController != null) interactionController.HidePreview();
            if (groundPresenter != null) groundPresenter.Hide();
            Unbind();
        }

        void Unbind()
        {
            if (inputRig != null)
            {
                inputRig.WorldEntered -= OnWorldEntered;
                inputRig.PointerChanged -= FocusChanged;
                inputRig.UseHeldFood = null;
            }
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
                interactionController.EditFeedback -= EditFinished;
                interactionController.PendingEditsReset -= ClearEdits;
                interactionController.ReleasePlayerOccupancy(IsLocalPlayerOccupyingBlock);
            }
            boundHead = null;
            OnWorldEntered();
        }

        void FocusChanged(Role hand)
        {
            if (survivalSync != null) survivalSync.SetHandFocus(hand == Role.Left);
            CancelMining();
            left.Reset();
            right.Reset();
        }

        bool UseHeldFood(Role hand)
        {
            bool isLeft = hand == Role.Left;
            if (!SurvivalInteractionActive || !survivalSync.HoldsConsumable(isLeft)) return false;
            InvalidateFoodApproach();
            int slot = survivalSync.HandSlot(isLeft);
            var press = new Press(inputRig, hand, ++pressOrder, UseVerb.Eat);
            inputRig.PressingHand = hand;
            try { Complete(press, survivalSync.TrySubmitUseConsumable(out var sent, slot), sent); }
            finally { inputRig.PressingHand = null; }
            return true; // A refused bite cannot fall through to another action.
        }

        void InvalidateFoodApproach()
        {
            lastFoodFrame = Time.frameCount;
            left.Approach = right.Approach = default;
        }

        // The slot, stack and tracking generation belong to one approach.
        // Equipping near the face or returning from UI never starts a dwell.
        internal struct FoodApproach
        {
            public const float Dwell = .35f;
            int slot;
            ulong revision;
            uint generation;
            float start, previous;
            bool armed, dwelling;

            public bool Step(float distance, float now, int selected, ulong current, uint tracking)
            {
                if (selected != slot || current != revision || generation != tracking ||
                    now - previous > .25f || !float.IsFinite(distance)) this = default;
                previous = now;
                slot = selected;
                revision = current;
                generation = tracking;
                if (distance >= .23f) armed = true;
                if (!armed || !float.IsFinite(distance) || distance > .12f)
                {
                    dwelling = false;
                    return false;
                }
                if (!dwelling)
                {
                    dwelling = true;
                    start = now;
                }
                if (now - start < Dwell) return false;
                this = default;
                return true;
            }
        }

        void ApproachMouth(Hand hand, Transform head)
        {
            bool isLeft = hand.Role == Role.Left;
            if (head == null || equippedPresenter == null || !SurvivalInteractionActive ||
                !inputRig.CanApproachMouth(hand.Role) || lastFoodFrame == Time.frameCount ||
                !survivalSync.CanEatHeldFood(isLeft) ||
                !equippedPresenter.TryFoodContact(isLeft, survivalSync.HandItem(isLeft), out var contact))
            {
                hand.Approach = default;
                return;
            }
            var mouth = head.TransformPoint(new Vector3(0, -.09f, .065f));
            if (hand.Approach.Step(Vector3.Distance(contact, mouth), Time.unscaledTime, survivalSync.HandSlot(isLeft),
                survivalSync.LocalInventory.Revision, inputRig.InteractionGeneration(hand.Role)))
                UseHeldFood(hand.Role);
            else hand.Aim.FoodContact = contact;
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
            if (inputRig != null && survivalSync != null)
                survivalSync.SetHandFocus(inputRig.ActingHand == Role.Left);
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
            // Dispatch explicit presses first, so one action cannot also
            // complete a mouth gesture on the same input sample.
            ApproachMouth(right, head);
            ApproachMouth(left, head);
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

            // Publish the mark with the same sample used for actions and previews.
            DrawPointer(right, head);
            DrawPointer(left, head);
#if UNITY_EDITOR || DEBUG
            right.TracePointer(inputRig);
            left.TracePointer(inputRig);
#endif
        }

        void Attend(in InteractionAim aim)
        {
            if (aim.Decision.Trigger == UseVerb.Visit && aim.Context.Actor is { } actor)
                population.Attend(actor.Id, false, false);
        }

        // After late wrist placement and controller pose updates, refresh
        // only the passive marks. Never dispatch a second press or recast.
        [BeforeRenderOrder(200)]
        void RefreshPanelPointers()
        {
            if (inputRig == null) return;
            var eye = inputRig.HeadPoseDriver != null ? inputRig.HeadPoseDriver.transform : null;
            Refresh(right);
            Refresh(left);

            void Refresh(Hand hand)
            {
                if (!hand.Aim.Context.OverUi) return;
                if (!inputRig.CanPoint(hand.Role) || !hand.PanelHit.TryPanelPoint(hand.Ray, out var point))
                {
                    hand.Reticle.Hide();
                    return;
                }
                hand.Reticle.Draw(hand.Ray, hand.Role, eye != null ? eye : hand.Origin, point, false);
            }
        }

        void DrawPointer(Hand hand, Transform eye)
        {
            if (hand.Ray == null || !hand.Ray.isActiveAndEnabled || inputRig == null ||
                !inputRig.CanPoint(hand.Role) || hand.Aim.HitPoint is not { } point)
            {
                hand.Reticle.Hide();
                return;
            }
            var decision = hand.Aim.Decision;
            bool actionable = decision.Trigger != UseVerb.None || decision.Grip != TakeVerb.None;
            hand.Reticle.Draw(hand.Ray, hand.Role, eye != null ? eye : hand.Origin, point, actionable);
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
            populationBinding.Resolve(this, ref population);
            if (comfortSettings == null)
                comfortSettings = GetComponentInParent<BlockiverseComfortSettings>(true);
        }

        bool IsCrouching() => inputRig != null && inputRig.CrouchActive;

        void ApplyPlayerOccupancyPredicate()
        {
            if (interactionController != null)
                interactionController.ConfigurePlayerOccupancy(IsLocalPlayerOccupyingBlock, IsLocalPlayerOccupyingShape);

            if (survivalSync != null)
            {
                survivalSync.ConfigureLocalCrouchStateProvider(IsCrouching);
                if (inputRig != null)
                    survivalSync.ConfigureLocalSeat(() => inputRig.StandingClearance, StandOnFloor);
                if (inputRig != null && inputRig.HeadPoseDriver != null)
                {
                    boundHead = inputRig.HeadPoseDriver.transform;
                    survivalSync.ConfigureLocalTrackedHead(boundHead);
                }
            }
        }

        bool IsLocalPlayerOccupyingBlock(BlockPosition targetPosition) =>
            IsLocalPlayerOccupyingShape(targetPosition, default, 0);

        bool IsLocalPlayerOccupyingShape(BlockPosition targetPosition, BlockId block, int state)
        {
            Transform head = inputRig != null && inputRig.HeadPoseDriver != null
                ? inputRig.HeadPoseDriver.transform
                : inputRig != null
                    ? inputRig.transform
                    : null;

            if (head == null)
                return false;

            return BlockiverseNetworkAvatarRig.LocalCapsule(head.position,
                inputRig.CharacterController, IsCrouching()).Intersects(targetPosition, block, state);
        }

        // The current interaction mode for this player (resolved from the survival sync).
        public PlayerModeState CurrentMode =>
            survivalSync != null ? survivalSync.CurrentMode : PlayerModeState.Creative;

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
