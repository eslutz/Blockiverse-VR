using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Short notices, resident speech and coaching share one passive surface.
    // All timeouts use real time, including during temporary session pauses.
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/StatusToast.uxml",
        1200, 320, UiToolkitPlacementProfile.Caption, NonInteractive = true)]
    public sealed partial class StatusToastController : UiToolkitScreenController
    {
        // uGUI serialized default (statusMessageSeconds).
        public const float StatusMessageSeconds = 2.5f;

        // A message the player must not miss outlives an ordinary one, rather than merely being
        // harder to displace.
        public const float CriticalMessageSeconds = 5.0f;

        // How a message reads, and how hard it is to displace. Severity and priority are ONE
        // concept deliberately: two would let a caller ask for a low-priority error, which has no
        // coherent meaning and would only ever be a bug.
        //
        // The four non-info values are the visual language's four signals (ADR 0010 §8) and carry
        // the same meanings here — moss confirmed, ochre refused-try-differently, oxide
        // rejected-this-will-not-work. Base.uss already defines a stripe for each, so the styling
        // costs no new rules.
        //
        public enum StatusSeverity
        {
            Info = 0,
            Confirmed = 10,
            Refused = 20,
            Rejected = 30,
            Critical = 40,
        }

        // Base.uss — zeroes the root's background and borders without touching display.
        const string UnpaintedClass = "hs-screen--unpainted";

        // Every class this controller can apply, so all of them can be removed before one is
        // added. Removing only "the previous one" leaves a stale stripe the first time a path
        // forgets to record what it set.
        static readonly string[] SeverityClasses =
        {
            "hs-status--confirmed",
            "hs-status--refused",
            "hs-status--rejected",
        };

        StatusSeverity activeSeverity = StatusSeverity.Info;

        static class Keys
        {
            public const string InventoryFull = "ui.status.survival.inventory_full";
            public const string ToolTooWeak = "ui.status.survival.tool_too_weak";
            public const string HarvestRejected = "ui.status.survival.harvest_rejected";
        }

        Label toastLabel;
        IInteractionAim pointer;
        MultiplayerSurvivalSync subscribedSync;
        SurvivalFeedbackBridge feedback;
        SurvivalVitalsRuntime vitals;
        string pendingText = string.Empty;
        string pendingSubtitleKey;
        string instruction = string.Empty;
        Lesson? coaching;
        float statusVisibleUntil;

        public override string ScreenId => MenuActions.GameplayHudScreen;

        public string CurrentStatusText => pendingText;

        // Public event seam: EditMode tests drive it directly; the survival sync subscribes
        // it at show time.
        public void OnCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            if (result.PendingHostValidation || result.IsDuplicate) return;
            if (result.Accepted)
            {
                if (result.CommandKind is SurvivalCommandKind.PickupItem or SurvivalCommandKind.CollectItem &&
                    result.Item.Count > 0 && ItemRegistry.Default.TryGet(result.Item.ItemId, out var item))
                    ShowTimedStatus($"+{result.Item.Count} {item.Name}", StatusSeverity.Confirmed);
                return;
            }

            string message = result.HarvestFailureReason switch
            {
                BlockHarvestFailureReason.SupportingFixture => "Take down the fixture above first.",
                BlockHarvestFailureReason.KeeperFixture => "This lamp belongs to the Wickkeepers.",
                BlockHarvestFailureReason.InventoryFull => UiText.Get(Keys.InventoryFull),
                BlockHarvestFailureReason.InsufficientTool => UiText.Get(Keys.ToolTooWeak),
                _ when result.FailureReason == SurvivalCommandFailureReason.InventoryFull =>
                    UiText.Get(Keys.InventoryFull),
                _ when result.FailureReason == SurvivalCommandFailureReason.HarvestRejected => UiText.Get(Keys.HarvestRejected),
                _ => AimText.Refused(result.FailureReason)
            };

            ShowTimedStatus(message);
        }

        // Harvest rejections are Refused: the player can change something — empty a slot, bring a
        // better tool — and try again. That is what separates ochre from oxide in this palette.
        public void ShowTimedStatus(string message) =>
            ShowTimedStatus(message, StatusSeverity.Refused);

        public void ShowTimedStatus(string message, StatusSeverity severity)
        {
            // Equal severity replaces: the newest message of the same weight is the relevant one.
            // Lower is dropped while something heavier is still on screen.
            bool showing = statusVisibleUntil > 0f && !string.IsNullOrEmpty(pendingText);

            if (showing && severity < activeSeverity)
                return;

            activeSeverity = severity;
            SetStatusText(message);

            float seconds = severity == StatusSeverity.Critical
                ? CriticalMessageSeconds
                : StatusMessageSeconds;

            statusVisibleUntil = Time.unscaledTime + Mathf.Max(0.1f, seconds);
        }

        // Info deliberately has no stripe — the plate's neutral surface already says "nothing
        // happened", and one of four scarce signal colours should not be spent saying it.
        public static string ClassFor(StatusSeverity severity) => severity switch
        {
            StatusSeverity.Confirmed => "hs-status--confirmed",
            StatusSeverity.Refused => "hs-status--refused",
            StatusSeverity.Rejected => "hs-status--rejected",
            StatusSeverity.Critical => "hs-status--rejected",
            _ => null,
        };

        public void SetStatusText(string message)
        {
            pendingSubtitleKey = null;
            pendingText = message ?? string.Empty;
            ApplyDisplay();
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;
            toastLabel = Require<Label>(root, "bv-toast-label", ref allFound);
            words = Require<Label>(root, "bv-words", ref allFound);
            microphone = Require<JournalSymbol>(root, "bv-microphone", ref allFound);
            speechBox = Require<VisualElement>(root, "bv-caption", ref allFound);
            if (!allFound) return false;
            words.enableRichText = toastLabel.enableRichText = false;
            captionSize = -1;
            SetRecording(false);
            ShowWords("", 0);
            ApplyDisplay();
            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
        }

        protected override void OnUnregisterCallbacks()
        {
        }

        protected override void OnDetach()
        {
            toastLabel = words = null;
            microphone = null;
            speechBox = null;
        }

        protected override void OnShown()
        {
            SubscribeSync();
            BindCaptions();
        }

        protected override void OnHidden()
        {
            ClearCaptions();
            UnsubscribeSync();
            coaching = null;
            instruction = string.Empty;

            statusVisibleUntil = 0f;
            activeSeverity = StatusSeverity.Info;
            SetStatusText(string.Empty);
        }

        void OnDestroy()
        {
            UnsubscribeSync();
        }

        void LateUpdate()
        {
            if (!IsVisible) return;
            UpdateCaptions();
            var coach = MenuController?.Controls?.Coach;
            Lesson? next = coach == null || coach.Target.HasValue ? null : coach.Showing;
            if (coaching != next)
            {
                coaching = next;
                instruction = CoachingText.For(next, FindRigComponent<BlockiverseComfortSettings>());
                ApplyDisplay();
            }
        }

        void Update()
        {
            if (statusVisibleUntil <= 0f || Time.unscaledTime < statusVisibleUntil)
                return;

            statusVisibleUntil = 0f;
            // Drop back to Info as the message clears. Nothing is showing, so the priority gate in
            // ShowTimedStatus does not consult this — but leaving it pinned at Critical means the
            // day someone adds a producer that checks severity outside that gate, it reads a
            // severity for a message that expired minutes ago.
            activeSeverity = StatusSeverity.Info;
            SetStatusText(string.Empty);
        }

        void ApplyDisplay()
        {
            if (toastLabel == null)
                return;

            toastLabel.text = string.IsNullOrEmpty(pendingText) ? instruction : pendingText;
            bool empty = string.IsNullOrEmpty(toastLabel.text);

            toastLabel.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;

            // An empty toast must not leave its opaque plate sitting in the player's view. Paint is
            // suppressed rather than display, because SetVisible owns display on this element via
            // an inline style that no USS rule can override.
            Root?.EnableInClassList(UnpaintedClass, empty);

            // Clear all of them, then add at most one. Removing only the previously-applied class
            // would leave a stale stripe behind the first time a path forgets to record what it set.
            foreach (string severityClass in SeverityClasses)
                toastLabel.RemoveFromClassList(severityClass);

            if (empty)
                return;

            string active = ClassFor(activeSeverity);

            if (!string.IsNullOrEmpty(active))
                toastLabel.AddToClassList(active);
        }

        void SubscribeSync()
        {
            UnsubscribeSync();

            pointer = Host?.PointerSource;
            if (pointer != null) pointer.AimFeedback += OnAimFeedback;
            feedback = FindRigComponent<SurvivalFeedbackBridge>();
            if (feedback != null) feedback.ToastRequested += ShowSubtitle;
            GameTextTable.Ready += RefreshSubtitle;
            vitals = FindNetworkComponent<SurvivalVitalsRuntime>();
            if (vitals != null) vitals.VitalWarningRaised += Warn;
            subscribedSync = FindNetworkComponent<MultiplayerSurvivalSync>();
            if (subscribedSync != null)
            {
                subscribedSync.CommandFeedback += OnCommandFeedback;
                subscribedSync.RestFeedback += ShowRest;
            }
        }

        void OnAimFeedback(InteractionAim aim)
        {
            if (!string.IsNullOrEmpty(aim.Response))
                ShowTimedStatus(aim.Response, aim.Refused ? StatusSeverity.Refused : StatusSeverity.Confirmed);
            else if (aim.Decision.Trigger == UseVerb.Identify && aim.Context.Actor is { } animal)
            {
                var name = NpcCatalog.Get(animal.Kind).Name;
                bool recorded = subscribedSync != null && subscribedSync.Journal?.Knows(animal.Kind) == true;
                ShowTimedStatus(recorded ? UiText.Get("ui.aim.recorded", ("name", name)) : name, StatusSeverity.Info);
            }
            else ShowTimedStatus(AimText.Reason(aim), StatusSeverity.Refused);
        }

        void ShowSubtitle(string message)
        {
            ShowTimedStatus(message, StatusSeverity.Info);
            if (pendingText == message && activeSeverity == StatusSeverity.Info)
                pendingSubtitleKey = feedback.LastToastKey;
        }

        void RefreshSubtitle(UnityEngine.Localization.Locale _)
        {
            if (pendingSubtitleKey == null || statusVisibleUntil <= Time.unscaledTime) return;
            pendingText = UiText.Get(pendingSubtitleKey);
            ApplyDisplay();
        }

        void ShowRest(RestNotice notice) => ShowTimedStatus(AimText.Rest(notice), StatusSeverity.Info);

        void Warn(VitalWarning warning)
        {
            if (((warning.Half | warning.Quarter) & Vital.Air) != 0)
            {
                ShowTimedStatus(UiText.Get(warning.Critical ? "ui.warning.airCritical" : "ui.warning.airLow"),
                    warning.Critical ? StatusSeverity.Critical : StatusSeverity.Refused);
                return;
            }
            string message = FormatWarning(warning.Quarter, "ui.warning.quarter");
            string half = FormatWarning(warning.Half, "ui.warning.half");
            if (message.Length == 0) message = half;
            else if (half.Length > 0) message += "\n" + half;
            ShowTimedStatus(message, warning.Critical ? StatusSeverity.Critical : StatusSeverity.Refused);
        }

        static string FormatWarning(Vital flags, string key)
        {
            if (flags == Vital.None) return string.Empty;
            string names = string.Empty;
            void Add(Vital bit, string id)
            {
                if ((flags & bit) == 0) return;
                if (names.Length > 0) names += " · ";
                names += UiText.Get(id);
            }
            Add(Vital.Health, "ui.warning.health");
            Add(Vital.Food, "ui.warning.food");
            Add(Vital.Water, "ui.warning.water");
            Add(Vital.Stamina, "ui.warning.stamina");
            return UiText.Get(key, ("names", names));
        }

        void UnsubscribeSync()
        {
            if (pointer != null) pointer.AimFeedback -= OnAimFeedback;
            pointer = null;
            if (feedback != null) feedback.ToastRequested -= ShowSubtitle;
            GameTextTable.Ready -= RefreshSubtitle;
            feedback = null;
            if (vitals != null) vitals.VitalWarningRaised -= Warn;
            vitals = null;
            if (subscribedSync == null)
                return;

            subscribedSync.CommandFeedback -= OnCommandFeedback;
            subscribedSync.RestFeedback -= ShowRest;
            subscribedSync = null;
        }
    }
}
