using System.Runtime.CompilerServices;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    /// <summary>
    /// Give a still-focused Quest field a new focus edge after its overlay was dismissed.
    /// UI Toolkit stays the sole owner of the system keyboard. Opening it ourselves
    /// races the native text input and can leave both hands and keyboard hidden.
    /// </summary>
    public static class ToolkitKeyboardField
    {
        static readonly EventCallback<PointerDownEvent> Handler = OnPointerDown;

        static readonly ConditionalWeakTable<TextField, IVisualElementScheduledItem> Pending = new();

        /// <summary>Idempotent: unregisters before registering, so an Attach/Detach imbalance
        /// across a screen re-attach cannot stack duplicate handlers.</summary>
        public static void Attach(TextField field)
        {
            if (field == null)
                return;

            Detach(field);
            field.RegisterCallback(Handler, TrickleDown.TrickleDown);
            field.RegisterCallback<DetachFromPanelEvent>(OnPanelDetached);
        }

        public static void Detach(TextField field)
        {
            if (field == null)
                return;

            CancelPending(field);
            field.UnregisterCallback(Handler, TrickleDown.TrickleDown);
            field.UnregisterCallback<DetachFromPanelEvent>(OnPanelDetached);
        }

        static void OnPanelDetached(DetachFromPanelEvent evt) => CancelPending((TextField)evt.currentTarget);

        internal static void CancelPending(TextField field)
        {
            if (!Pending.TryGetValue(field, out var request))
                return;

            Pending.Remove(field);
            request.Pause();
        }

        static void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.currentTarget is not TextField field)
                return;

            FocusController focus = field.focusController;

            if (focus == null)
                return;

            // Only intervene when the field ALREADY holds focus. A first tap works on its own, and
            // blurring an unfocused field would cancel the focus the framework is about to give it.
            bool alreadyFocused = focus.focusedElement == field
                || (focus.focusedElement is VisualElement focused && field.Contains(focused));

            if (!alreadyFocused)
                return;

            // Blur and focus in the same dispatch collapse into one event. Wait a frame
            // and yield to any other control the player chose in the meantime.
            CancelPending(field);
            Pending.Add(field, field.schedule.Execute(() =>
            {
                Pending.Remove(field);
                if (field.focusController == focus && focus.focusedElement == null && field.canGrabFocus)
                    field.Focus();
            }));
            field.Blur();
        }
    }
}
