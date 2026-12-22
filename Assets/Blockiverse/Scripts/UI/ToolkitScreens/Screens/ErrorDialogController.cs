using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // UI Toolkit port of the error modal (uGUI: the "Error Dialog" BlockiverseActionMenu).
    // BlockiverseMenuController.ShowError pushes the (already localized) title with the
    // close-only action list via SetActionMenu and the message via SetScreenStatus; this
    // screen renders both and dispatches action ids verbatim (MenuActions.ErrorClose pops
    // the modal in the menu controller).
    [UiToolkitScreen(MenuActions.ErrorModal, "Assets/Blockiverse/UI/Documents/ErrorDialog.uxml",
        600, 460, UiToolkitPlacementProfile.Menu)]
    public sealed class ErrorDialogController : UiToolkitScreenController, IUiToolkitActionMenuScreen, IUiToolkitStatusScreen
    {
        Label titleLabel;
        Label messageLabel;
        VisualElement actionsContainer;

        // Last pushes, kept so a SetActionMenu/SetStatus that lands before Attach (or across
        // a panel rebuild) renders on the next OnAttach. The uGUI menu kept this state in
        // persistent serialized components; UI Toolkit element trees are rebuilt behind the
        // controller.
        string pendingTitle;
        string pendingMessage;
        IReadOnlyList<MenuAction> pendingActions;

        readonly UiActionButtons buttons = new();

        public override string ScreenId => MenuActions.ErrorModal;

        // Ordered ids of the rendered buttons (mirrors BlockiverseActionMenu.ActionIds).
        public IReadOnlyList<string> RenderedActionIds => buttons.Ids;

        public void SetActionMenu(string title, IReadOnlyList<MenuAction> actions)
        {
            if (actions == null)
                throw new ArgumentNullException(nameof(actions));

            pendingTitle = title;
            pendingActions = actions;
            RenderMenu();
        }

        public void SetStatus(string message)
        {
            pendingMessage = message;

            if (messageLabel != null)
                messageLabel.text = message ?? string.Empty;
        }

        // Click seam shared by the ClickEvent callbacks and the EditMode tests: ClickEvent
        // delivery needs a live panel, which EditMode never builds, so tests invoke this
        // directly (mirrors driving BlockiverseActionMenu via onClick.Invoke()).
        public void InvokeRenderedAction(int index)
        {
            if (index < 0 || index >= buttons.Ids.Count)
                return;

            string actionId = buttons.Ids[index];
            if (string.IsNullOrEmpty(actionId))
                return;

            // Same cue at the same moment as BlockiverseActionMenu.InvokeActionAt; the
            // show/hide cues stay with the host's visibility transitions.
            PlayUiFeedback(BlockiverseAudioCue.UiCancel);
            DispatchAction(actionId);
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;
            titleLabel = Require<Label>(root, "bv-error-title", ref allFound);
            messageLabel = Require<Label>(root, "bv-error-message", ref allFound);
            actionsContainer = Require<VisualElement>(root, "bv-error-actions", ref allFound);

            if (messageLabel != null && pendingMessage != null)
                messageLabel.text = pendingMessage;

            return allFound;
        }

        protected override void OnRegisterCallbacks() => RenderMenu();

        protected override void OnUnregisterCallbacks() => buttons.Clear();

        protected override void OnDetach()
        {
            titleLabel = null;
            messageLabel = null;
            actionsContainer = null;
        }

        void RenderMenu()
        {
            if (pendingActions == null)
                return;

            if (titleLabel != null)
                titleLabel.text = pendingTitle ?? string.Empty;

            if (actionsContainer == null)
                return;

            buttons.Render(actionsContainer, pendingTitle, pendingActions, "bv-error-action-", InvokeRenderedAction);
        }
    }
}
