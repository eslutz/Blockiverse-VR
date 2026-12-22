using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    /// <summary>
    /// Plays controller haptics on the dominant hand in response to creative block mutations,
    /// mirroring <see cref="BlockiverseAudioCuePlayer"/> so feedback stays decoupled from edit logic.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockiverseInteractionHaptics : MonoBehaviour, IBlockiverseInteractionHaptics
    {
        [SerializeField] CreativeInteractionController interactionController;
        SceneBinding<CreativeInteractionController> controllerBinding;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] SurvivalVitalsRuntime vitalsRuntime;
        [SerializeField] BlockiverseControllerHaptics dominantHandHaptics;
        [SerializeField] BlockiverseFeedbackSettings feedbackSettings;

        BlockiverseInputRig inputRig;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        SceneBinding<SurvivalVitalsRuntime> vitalsBinding;
        bool subscribed;
        bool subscribedToSurvival;
        bool subscribedToVitals;

        public event Action UiTickRequested;
        public event Action UiClickRequested;
        public event Action<BlockiverseHapticPattern> PatternRequested;
        public CreativeInteractionController InteractionController => interactionController;
        public BlockiverseControllerHaptics DominantHandHaptics => inputRig == null
            ? dominantHandHaptics
            : inputRig.FeedbackHand == BlockiverseControllerRole.Left
                ? inputRig.LeftControllerHaptics
                : inputRig.RightControllerHaptics;
        public BlockiverseFeedbackSettings FeedbackSettings => feedbackSettings;

        public void Configure(CreativeInteractionController controller, BlockiverseControllerHaptics haptics)
        {
            Unsubscribe();
            controllerBinding.Assign(ref interactionController, controller);
            dominantHandHaptics = haptics;
            Subscribe();
        }

        public void ConfigureVitalsRuntime(SurvivalVitalsRuntime runtime)
        {
            UnsubscribeVitals();
            vitalsBinding.Assign(ref vitalsRuntime, runtime);
            SubscribeVitals();
        }

        public void ConfigureFeedbackSettings(BlockiverseFeedbackSettings settings)
        {
            feedbackSettings = settings;
        }

        public void PlayUiTick()
        {
            UiTickRequested?.Invoke();
            SendPattern(BlockiverseHapticPattern.UiTick, ui: true);
        }

        public void PlayCraftResult(bool succeeded) =>
            SendPattern(succeeded ? BlockiverseHapticPattern.CraftSuccess : BlockiverseHapticPattern.CraftFail, ui: true);

        public void PlayUiClick()
        {
            UiClickRequested?.Invoke();
            SendPattern(BlockiverseHapticPattern.UiClick, ui: true);
        }

        void OnEnable()
        {
            DiscoverDependencies();
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void DiscoverDependencies()
        {
            inputRig = GetComponentInParent<BlockiverseInputRig>();
            if (dominantHandHaptics == null)
                dominantHandHaptics = GetComponentInChildren<BlockiverseControllerHaptics>(true);

            if (feedbackSettings == null)
                feedbackSettings = GetComponent<BlockiverseFeedbackSettings>();

            controllerBinding.Resolve(this, ref interactionController);

            syncBinding.Resolve(this, ref survivalSync, FindObjectsInactive.Include);
            vitalsBinding.Resolve(this, ref vitalsRuntime, FindObjectsInactive.Include);
        }

        void Subscribe()
        {
            if (!isActiveAndEnabled)
                return;
            if (!subscribed && interactionController != null)
            {
                interactionController.BlockMutationApplied += OnBlockMutationApplied;
                subscribed = true;
            }

            if (!subscribedToSurvival && survivalSync != null)
            {
                survivalSync.CommandFeedback += OnSurvivalCommandFeedback;
                subscribedToSurvival = true;
            }

            SubscribeVitals();
        }

        void Unsubscribe()
        {
            if (subscribed && interactionController != null)
                interactionController.BlockMutationApplied -= OnBlockMutationApplied;
            subscribed = false;

            if (subscribedToSurvival && survivalSync != null)
                survivalSync.CommandFeedback -= OnSurvivalCommandFeedback;
            subscribedToSurvival = false;

            UnsubscribeVitals();
        }

        void SubscribeVitals()
        {
            if (!isActiveAndEnabled || subscribedToVitals || vitalsRuntime == null)
                return;

            vitalsRuntime.VitalWarningRaised += OnWarning;
            vitalsRuntime.LocalPlayerDamaged += OnLocalPlayerDamaged;
            vitalsRuntime.LocalPlayerLowHealth += OnLocalPlayerLowHealth;
            vitalsRuntime.LocalPlayerDied += OnLocalPlayerDied;
            subscribedToVitals = true;
        }

        void UnsubscribeVitals()
        {
            if (!subscribedToVitals || vitalsRuntime == null)
            {
                subscribedToVitals = false;
                return;
            }

            vitalsRuntime.VitalWarningRaised -= OnWarning;
            vitalsRuntime.LocalPlayerDamaged -= OnLocalPlayerDamaged;
            vitalsRuntime.LocalPlayerLowHealth -= OnLocalPlayerLowHealth;
            vitalsRuntime.LocalPlayerDied -= OnLocalPlayerDied;
            subscribedToVitals = false;
        }

        // Survival break/place resolve through the host-authoritative command channel rather
        // than the creative controller; mirror the same break/place buzz for them.
        void OnSurvivalCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            if (!result.Accepted)
                return;

            switch (result.CommandKind)
            {
                case SurvivalCommandKind.HarvestResource:
                    SendPattern(BlockiverseHapticPattern.BlockBreak);
                    break;
                case SurvivalCommandKind.PickupItem:
                    SendPattern(BlockiverseHapticPattern.Pickup);
                    break;
                case SurvivalCommandKind.DropItem:
                case SurvivalCommandKind.UseConsumable:
                    SendPattern(BlockiverseHapticPattern.UiClick);
                    break;
                case SurvivalCommandKind.PlaceBlock:
                case SurvivalCommandKind.StripLog:
                case SurvivalCommandKind.TillSoil:
                case SurvivalCommandKind.PlantSeed:
                    SendPattern(BlockiverseHapticPattern.BlockPlace);
                    break;
            }
        }

        void OnWarning(VitalWarning warning)
        {
            if (!isActiveAndEnabled || inputRig == null || inputRig.InputSuspended) return;
            var pattern = warning.Critical ? BlockiverseHapticPattern.LowHealth : BlockiverseHapticPattern.PlayerDamage;
            PatternRequested?.Invoke(pattern);
            if (inputRig.LeftControllerHaptics != null)
                inputRig.LeftControllerHaptics.SendPattern(pattern, feedbackSettings);
            if (inputRig.RightControllerHaptics != null)
                inputRig.RightControllerHaptics.SendPattern(pattern, feedbackSettings);
        }

        void OnLocalPlayerDamaged(HealthChangeResult result)
        {
            SendPattern(BlockiverseHapticPattern.PlayerDamage);
        }

        void OnLocalPlayerLowHealth(HealthChangeResult result)
        {
            SendPattern(BlockiverseHapticPattern.LowHealth);
        }

        void OnLocalPlayerDied()
        {
            SendPattern(BlockiverseHapticPattern.PlayerDeath);
        }

        void OnBlockMutationApplied(BlockChange change)
        {
            SendPattern(
                change.NewBlock == BlockRegistry.Air
                    ? BlockiverseHapticPattern.BlockBreak
                    : BlockiverseHapticPattern.BlockPlace);
        }

        void SendPattern(BlockiverseHapticPattern pattern, bool ui = false)
        {
            if (!isActiveAndEnabled || (inputRig != null && inputRig.InputSuspended))
                return;
            PatternRequested?.Invoke(pattern);

            BlockiverseControllerHaptics receiver = ui && inputRig != null
                ? inputRig.UiFeedbackHand == BlockiverseControllerRole.Left
                    ? inputRig.LeftControllerHaptics : inputRig.RightControllerHaptics
                : DominantHandHaptics;
            if (receiver == null)
                return;

            receiver.SendPattern(pattern, feedbackSettings);
        }
    }
}
