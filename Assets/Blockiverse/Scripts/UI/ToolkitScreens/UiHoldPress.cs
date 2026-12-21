using System;
using Blockiverse.Core;
using UnityEngine;
using UnityEngine.UIElements;
using Hand = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    /// <summary>A press belongs to one tracked controller and one UI Toolkit pointer.
    /// Only a real release over the same control commits. Cancellation always releases capture.</summary>
    internal sealed class UiHoldPress : IDisposable
    {
        readonly Button button;
        readonly IControllerContext controls;
        readonly Action begin;
        readonly Action<bool> end;
        Hand hand;
        int pointer = -1;
        int released = -1;

        public bool Holding => pointer >= 0;

        public UiHoldPress(Button button, IControllerContext controls, Action begin, Action<bool> end)
        {
            this.button = button;
            this.controls = controls;
            this.begin = begin;
            this.end = end;
            button.clickable = null;
            button.RegisterCallback<PointerDownEvent>(Down);
            button.RegisterCallback<PointerMoveEvent>(Move);
            button.RegisterCallback<PointerUpEvent>(Up);
            button.RegisterCallback<PointerCancelEvent>(Cancel);
            button.RegisterCallback<PointerCaptureOutEvent>(Lost);
            button.RegisterCallback<DetachFromPanelEvent>(Detach);
        }

        void Down(PointerDownEvent e)
        {
            if (Holding || !button.enabledInHierarchy || e.button != 0 || e.pointerId < 0 ||
                controls == null || !button.ContainsPoint(e.localPosition)) return;
            bool left = controls.TryReadUiPress(Hand.Left, out bool l) && l;
            bool right = controls.TryReadUiPress(Hand.Right, out bool r) && r;
            // Never associate a press with a hand by XR registration order.
            if (left == right) return;
            hand = left ? Hand.Left : Hand.Right;
            pointer = e.pointerId;
            released = -1;
            button.CapturePointer(pointer);
            begin();
        }

        void Move(PointerMoveEvent e)
        {
            if (e.pointerId == pointer && !button.ContainsPoint(e.localPosition)) Finish(false);
        }

        void Up(PointerUpEvent e)
        {
            if (e.pointerId == pointer && e.button == 0)
                Finish(button.ContainsPoint(e.localPosition) && controls.TryReadUiPress(hand, out bool held) && !held);
        }

        void Cancel(PointerCancelEvent e) { if (e.pointerId == pointer) Finish(false); }
        void Lost(PointerCaptureOutEvent e) { if (e.pointerId == pointer) Finish(false); }
        void Detach(DetachFromPanelEvent _) => Finish(false);

        public void Tick()
        {
            if (!Holding) return;
            if (button.panel == null || !button.enabledInHierarchy || !controls.TryReadUiPress(hand, out bool held))
            {
                Finish(false);
                return;
            }
            // UI Toolkit can deliver Up later in this frame. A missing Up is a cancellation.
            if (released >= 0 && (held || released != Time.frameCount)) Finish(false);
            else if (!held) released = Time.frameCount;
        }

        public void Abort() => Finish(false);

        void Finish(bool commit)
        {
            if (!Holding) return;
            int id = pointer;
            pointer = -1;
            if (button.HasPointerCapture(id)) button.ReleasePointer(id);
            end(commit);
        }

        public void Dispose()
        {
            Finish(false);
            button.UnregisterCallback<PointerDownEvent>(Down);
            button.UnregisterCallback<PointerMoveEvent>(Move);
            button.UnregisterCallback<PointerUpEvent>(Up);
            button.UnregisterCallback<PointerCancelEvent>(Cancel);
            button.UnregisterCallback<PointerCaptureOutEvent>(Lost);
            button.UnregisterCallback<DetachFromPanelEvent>(Detach);
        }
    }
}
