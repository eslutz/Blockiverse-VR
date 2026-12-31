using System;
using System.Collections.Generic;
using Role = Blockiverse.Core.BlockiverseControllerRole;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    /// <summary>
    /// Resolves feedback to the controller that submitted each request. The two network
    /// channels allocate independent IDs, and their lifecycle events bound these maps.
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
        readonly Dictionary<uint, (Role hand, uint generation)> edits = new();
        readonly Dictionary<uint, (Role hand, uint generation)> commands = new();
        bool subscribed;
        bool subscribedToSurvival;
        bool subscribedToVitals;
        struct Contact
        {
            public int Frame;
            public uint Generation;
            public bool Activation;
        }
        Contact leftContact = new() { Frame = -1 }, rightContact = new() { Frame = -1 };
        int leftClickFrame = -1, rightClickFrame = -1;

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
            SendPattern(BlockiverseHapticPattern.UiTick, recipient: inputRig?.UiFeedbackHand);
        }

        public void PlayCraftResult(bool succeeded) =>
            SendPattern(succeeded ? BlockiverseHapticPattern.CraftSuccess : BlockiverseHapticPattern.CraftFail, ui: true);

        public void PlayUiClick()
        {
            UiClickRequested?.Invoke();
            SendPattern(BlockiverseHapticPattern.UiClick, ui: true, click: true);
        }

        // Toolkit dispatches Leave and Enter separately. Resolve them once
        // after dispatch, giving the screen's own activation cue precedence.
        public void QueueUiContact(bool activated, Role? hand = null)
        {
            if (!isActiveAndEnabled || inputRig == null) return;
            Role recipient = hand ?? inputRig.PointerHand;
            if (!inputRig.CanPoint(recipient)) return;
            ref Contact contact = ref (recipient == Role.Left ? ref leftContact : ref rightContact);
            uint generation = inputRig.InteractionGeneration(recipient);
            if (contact.Frame != Time.frameCount || contact.Generation != generation) contact.Activation = false;
            contact.Frame = Time.frameCount;
            contact.Generation = generation;
            contact.Activation |= activated;
        }

        void LateUpdate()
        {
            Deliver(ref leftContact, Role.Left);
            Deliver(ref rightContact, Role.Right);
        }

        void Deliver(ref Contact contact, Role contactHand)
        {
            if (contact.Frame < 0) return;
            int frame = contact.Frame;
            contact.Frame = -1;
            if (inputRig == null || !inputRig.CanDeliver(contactHand, contact.Generation) ||
                !inputRig.CanPoint(contactHand) || ClickAt(contactHand) >= frame) return;
            bool activation = contact.Activation;
            if (activation) UiClickRequested?.Invoke();
            else UiTickRequested?.Invoke();
            SendPattern(activation ? BlockiverseHapticPattern.UiClick : BlockiverseHapticPattern.UiTick,
                recipient: contactHand, click: activation);
        }

        int ClickAt(Role hand) => hand == Role.Left ? leftClickFrame : rightClickFrame;

        void MarkClick(Role hand)
        {
            if (hand == Role.Left) leftClickFrame = Time.frameCount;
            else rightClickFrame = Time.frameCount;
        }

        void OnEnable()
        {
            DiscoverDependencies();
            Subscribe();
        }

        void OnDisable()
        {
            leftContact.Frame = rightContact.Frame = leftClickFrame = rightClickFrame = -1;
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
                interactionController.LocalEditSubmitted += RememberEdit;
                interactionController.EditFeedback += OnEditFeedback;
                interactionController.PendingEditsReset += edits.Clear;
                subscribed = true;
            }

            if (!subscribedToSurvival && survivalSync != null)
            {
                survivalSync.CommandSubmitted += RememberCommand;
                survivalSync.CommandRetired += RetireCommand;
                survivalSync.CommandFeedback += OnSurvivalCommandFeedback;
                subscribedToSurvival = true;
            }

            SubscribeVitals();
        }

        void Unsubscribe()
        {
            if (subscribed && interactionController != null)
            {
                interactionController.LocalEditSubmitted -= RememberEdit;
                interactionController.EditFeedback -= OnEditFeedback;
                interactionController.PendingEditsReset -= edits.Clear;
            }
            edits.Clear();
            subscribed = false;

            if (subscribedToSurvival && survivalSync != null)
            {
                survivalSync.CommandSubmitted -= RememberCommand;
                survivalSync.CommandRetired -= RetireCommand;
                survivalSync.CommandFeedback -= OnSurvivalCommandFeedback;
            }
            commands.Clear();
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
        void RememberEdit(uint id) => Remember(edits, id);
        void RetireCommand(uint id) => commands.Remove(id);

        // Screens may emit feedback from the reply even if the command has
        // no world pattern. Keep the origin until every listener has returned.
        void RememberCommand(uint id, SurvivalCommandKind _)
        {
            Remember(commands, id);
            // A command owns the completion cue, even when the reply takes
            // several frames. Avoid a speculative click on top of that result.
            if (!commands.TryGetValue(id, out var origin)) return;
            ref Contact contact = ref (origin.hand == Role.Left ? ref leftContact : ref rightContact);
            if (contact.Frame == Time.frameCount && contact.Activation && contact.Generation == origin.generation)
                contact.Frame = -1;
        }

        void Remember(Dictionary<uint, (Role hand, uint generation)> pending, uint id)
        {
            if (inputRig == null || id == 0) return;
            Role hand = inputRig.PressingHand ?? (BlockiverseRuntimeState.AllowWorldInput
                ? inputRig.ActingHand : inputRig.UiFeedbackHand);
            if (inputRig.CanUseHand(hand))
                pending[id] = (hand, inputRig.InteractionGeneration(hand));
        }

        static BlockiverseHapticPattern? PatternFor(SurvivalCommandKind kind) => kind switch
        {
            SurvivalCommandKind.HarvestResource => BlockiverseHapticPattern.BlockBreak,
            SurvivalCommandKind.PickupItem => BlockiverseHapticPattern.Pickup,
            SurvivalCommandKind.DropItem or SurvivalCommandKind.UseConsumable => BlockiverseHapticPattern.UiClick,
            SurvivalCommandKind.PlaceBlock or SurvivalCommandKind.Refuel or SurvivalCommandKind.SurfacePath or SurvivalCommandKind.StripLog or SurvivalCommandKind.TillSoil
                or SurvivalCommandKind.PlantSeed => BlockiverseHapticPattern.BlockPlace,
            _ => null
        };

        void OnSurvivalCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            if (result.Accepted && PatternFor(result.CommandKind) is { } pattern)
                SendPattern(pattern, requestId: result.RequestId,
                    click: result.CommandKind is SurvivalCommandKind.DropItem or SurvivalCommandKind.UseConsumable);
        }

        void OnEditFeedback(uint id, bool accepted, BlockChange change)
        {
            var pattern = change.NewBlock == BlockRegistry.Air
                ? BlockiverseHapticPattern.BlockBreak : BlockiverseHapticPattern.BlockPlace;
            if (id == 0)
            {
                if (accepted) SendPattern(pattern);
                return;
            }
            if (edits.Remove(id, out var origin) && accepted && inputRig != null &&
                inputRig.CanDeliver(origin.hand, origin.generation))
                SendPattern(pattern, recipient: origin.hand);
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

        void SendPattern(BlockiverseHapticPattern pattern, bool ui = false, Role? recipient = null,
            uint requestId = 0, bool click = false)
        {
            if (!isActiveAndEnabled || (inputRig != null && inputRig.InputSuspended))
                return;
            if (ui && survivalSync != null) requestId = survivalSync.FeedbackRequestId;
            if (requestId != 0)
            {
                if (!commands.TryGetValue(requestId, out var origin) || inputRig == null ||
                    !inputRig.CanDeliver(origin.hand, origin.generation)) return;
                recipient = origin.hand;
            }
            Role? role = recipient ?? (ui && inputRig != null ? inputRig.UiFeedbackHand : null);
            if (role.HasValue && inputRig != null)
            {
                if (!inputRig.CanUseHand(role.Value)) return;
                if (click && ui && requestId == 0 && ClickAt(role.Value) == Time.frameCount) return;
                if (click || ui) MarkClick(role.Value);
            }
            PatternRequested?.Invoke(pattern);

            BlockiverseControllerHaptics receiver = role.HasValue && inputRig != null
                ? role.Value == Role.Left ? inputRig.LeftControllerHaptics : inputRig.RightControllerHaptics
                : DominantHandHaptics;
            if (receiver == null)
                return;

            receiver.SendPattern(pattern, feedbackSettings);
        }
    }
}
