using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    /// <summary>
    /// For reusable controls whose command can change without replacing their visual element.
    /// A press belongs to the binding it began on. A pointer handoff cannot reuse the previous press.
    /// Navigation submits directly and still respects the control's enabled state.
    /// </summary>
    internal sealed class UiBoundAction<T>
    {
        readonly VisualElement control;
        readonly Action activate;
        Dictionary<int, uint> pressed;
        T binding;
        uint version;

        public UiBoundAction(VisualElement control, Action activate)
        {
            this.control = control;
            this.activate = activate;
            control.RegisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            control.RegisterCallback<DetachFromPanelEvent>(Detached);
            control.RegisterCallback<ClickEvent>(Click);
            control.RegisterCallback<NavigationSubmitEvent>(Submit);
        }

        public static UiBoundAction<T>[] Wire(IReadOnlyList<Button> controls, Action<int> onSelect)
        {
            var actions = new UiBoundAction<T>[controls.Count];
            for (int i = 0; i < controls.Count; ++i)
            {
                int index = i;
                if (controls[i] != null) actions[i] = new(controls[i], () => onSelect(index));
            }
            return actions;
        }

        public bool Matches(T current) => EqualityComparer<T>.Default.Equals(current, binding);

        public void Bind(T next)
        {
            if (Matches(next)) return;
            binding = next;
            ++version;
        }

        void Down(PointerDownEvent evt) => (pressed ??= new())[evt.pointerId] = version;

        void Detached(DetachFromPanelEvent _) => ++version;

        void Click(ClickEvent evt)
        {
            if (pressed != null && pressed.Remove(evt.pointerId, out var original) && original != version) return;
            if (control.enabledInHierarchy) activate();
        }

        void Submit(NavigationSubmitEvent evt)
        {
            evt.StopPropagation();
            if (control.enabledInHierarchy) activate();
        }

        public void Unbind()
        {
            control.UnregisterCallback<PointerDownEvent>(Down, TrickleDown.TrickleDown);
            control.UnregisterCallback<DetachFromPanelEvent>(Detached);
            control.UnregisterCallback<ClickEvent>(Click);
            control.UnregisterCallback<NavigationSubmitEvent>(Submit);
            pressed?.Clear();
        }
    }
}
