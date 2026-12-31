using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;
using Hand = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    public sealed partial class InventoryScreenController
    {
        // Capture only after intent is clear. Ordinary taps and accessible
        // navigation keep using UiBoundAction.
        const float DragThreshold = 16;
        int pointer = -1, pressedSlot = -1;
        uint ignoredClicks;
        Vector2 down;
        ulong pressedRevision;
        bool dragging;
        int releasedFrame = -1;
        Hand pressedHand;
        VisualElement ghost, countControls, handChoices;
        Label leftChoice, rightChoice;
        Button equip;
        int previousLeft, previousRight, previewLeft, previewRight;
        bool trackLeft, trackRight;
        IControllerContext Controls => MenuController != null ? MenuController.Controls : null;
        IEquipPointers EquipPointers => Controls as IEquipPointers;

        void BindDirectInput()
        {
            // Captured controls can receive moves and releases at target
            // without bubbling to the document. Register on both endpoints.
            slots.BindPlayerCapture(Drag, Release, Cancel, LostCapture, true);
            Root.RegisterCallback<PointerDownEvent>(Press, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerMoveEvent>(Drag, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerUpEvent>(Release, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
            Root.RegisterCallback<PointerCaptureOutEvent>(LostCapture);
            Root.RegisterCallback<ClickEvent>(RejectConsumed, TrickleDown.TrickleDown);
            if (equip != null) equip.clicked += BeginEquip;
        }

        void UnbindDirectInput()
        {
            slots.BindPlayerCapture(Drag, Release, Cancel, LostCapture, false);
            Root.UnregisterCallback<PointerDownEvent>(Press, TrickleDown.TrickleDown);
            Root.UnregisterCallback<PointerMoveEvent>(Drag, TrickleDown.TrickleDown);
            Root.UnregisterCallback<PointerUpEvent>(Release, TrickleDown.TrickleDown);
            Root.UnregisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
            Root.UnregisterCallback<PointerCaptureOutEvent>(LostCapture);
            Root.UnregisterCallback<ClickEvent>(RejectConsumed, TrickleDown.TrickleDown);
            if (equip != null) equip.clicked -= BeginEquip;
        }

        bool Read(Hand hand, out bool held)
        {
            held = false;
            return Controls != null && Controls.TryReadUiPress(hand, out held);
        }

        protected override void QueueControlContact(VisualElement control, bool activated, Vector3 documentPosition)
        {
            if (editing != Edit.Equip)
            {
                base.QueueControlContact(control, activated, documentPosition);
                return;
            }
            // Slot clicks have an unambiguous physical trigger in Release.
            // Do not also send the synthetic Toolkit click to the owner.
            if (activated && slots.PlayerSlot(control) >= 0) return;
            // Pointer IDs are recycled. Match a hover against the two live XRI
            // contacts in document space instead of assuming a device ID order.
            var pointers = EquipPointers;
            var toControl = control.worldTransform.inverse;
            bool left = TryReadPanelPoint(pointers, Hand.Left, out var l) &&
                control.ContainsPoint(toControl.MultiplyPoint3x4(l));
            bool right = TryReadPanelPoint(pointers, Hand.Right, out var r) &&
                control.ContainsPoint(toControl.MultiplyPoint3x4(r));
            if (!left && !right) return;
            float dl = (l - documentPosition).sqrMagnitude, dr = (r - documentPosition).sqrMagnitude;
            if (left && right && Mathf.Approximately(dl, dr)) return;
            QueueContact(activated, left && (!right || dl < dr) ? Hand.Left : Hand.Right);
        }

        void RejectConsumed(ClickEvent e)
        {
            if (e.pointerId < 0 || (ignoredClicks & 1u << e.pointerId) == 0) return;
            e.StopImmediatePropagation();
        }

        void Press(PointerDownEvent e)
        {
            ignoredClicks &= ~(1u << e.pointerId);
            if (!CanAct || !AcceptsInput || editing is not (Edit.None or Edit.Equip)) return;
            int slot = slots.PlayerSlot(e.target as VisualElement);
            if (slot < 0 && editing != Edit.Equip) return;
            // Pointer IDs are transient. Attribute the press to a physical
            // trigger edge and reject ambiguous overlapping presses.
            bool left = Read(Hand.Left, out bool l) && l;
            bool right = Read(Hand.Right, out bool r) && r;
            var hand = left ? Hand.Left : Hand.Right;
            if (pointer >= 0 || left == right ||
                editing == Edit.Equip && slot < 0 && EquipPointers?.PointerHand != hand)
            {
                if (editing == Edit.Equip || pointer >= 0)
                {
                    ignoredClicks |= 1u << e.pointerId;
                    e.StopImmediatePropagation();
                }
                return;
            }
            if (slot < 0 || inventory.GetSlot(slot).IsEmpty) return;
            pointer = e.pointerId;
            if (editing == Edit.None) QueueContact(true, hand);
            pressedSlot = slot;
            pressedHand = hand;
            down = TryPoint(out var at) ? at : (Vector2)e.localPosition;
            pressedRevision = inventory.Revision;
        }

        bool CurrentPress(out bool held)
        {
            held = false;
            return AcceptsInput && CanAct && inventory.Revision == pressedRevision && Read(pressedHand, out held);
        }

        bool TryPoint(out Vector2 position)
        {
            position = default;
            if (!TryReadPanelPoint(EquipPointers, pressedHand, out var hit)) return false;
            position = Root.worldTransform.inverse.MultiplyPoint3x4(hit);
            return true;
        }

        void Drag(PointerMoveEvent e)
        {
            if (pointer < 0 || pointer != e.pointerId || editing == Edit.Equip) return;
            if (!CurrentPress(out bool held)) { CancelGesture(); return; }
            if (!held) return; // the release is still queued
            FollowPointer();
            if (dragging) e.StopPropagation();
        }

        // Capturing a Toolkit pointer changes which target receives events.
        // On Quest those events can stop at a well or a non-pickable label
        // even though the original XRI contact continues to move.
        void LateUpdate()
        {
            if (editing == Edit.Carry)
            {
                if (!ValidSource || !AcceptsInput) { CancelTransfer(); return; }
                bool visible = TryPoint(out var position);
                ghost.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
                if (visible)
                {
                    ghost.style.left = position.x - 37;
                    ghost.style.top = position.y - 37;
                }
                return;
            }
            if (pointer < 0) return;
            if (!CurrentPress(out bool held)) { CancelGesture(); return; }
            if (held)
            {
                if (editing != Edit.Equip) FollowPointer();
            }
            else if (releasedFrame < 0) releasedFrame = Time.frameCount;
            else if (Time.frameCount > releasedFrame) LoseRelease(); // no PointerUp arrived
        }

        // Equip stays open for the other hand, so drop only the lost press. The slot
        // may still hold Toolkit's capture and would swallow the next press.
        void LoseRelease()
        {
            if (editing != Edit.Equip) { CancelGesture(); return; }
            int id = pointer;
            ignoredClicks |= 1u << id;
            ClearPress();
            Root.panel?.ReleasePointer(id);
        }

        void FollowPointer()
        {
            if (!TryPoint(out var at))
            {
                if (dragging)
                {
                    ghost.style.display = DisplayStyle.None;
                    AimAt(-1);
                }
                return;
            }
            if (!dragging)
            {
                if ((down - at).sqrMagnitude < DragThreshold * DragThreshold) return;
                if (pressedSlot < inventory.HotbarSlotCount) InspectBeltSlot(pressedSlot);
                else { backpackSelection = pressedSlot; Refresh(); }
                BeginMove();
                if (editing != Edit.Move) { CancelGesture(); return; }
                dragging = true;
                ignoredClicks |= 1u << pointer;
                Root.CapturePointer(pointer);
                slots.HighlightMoves(inventory, sourceSlot, quantity);
                JournalItemArt.Apply(ghost, JournalItemArt.Resolve(iconLibrary, Selected.ItemId));
            }
            ghost.style.display = DisplayStyle.Flex;
            ghost.style.left = at.x - 37;
            ghost.style.top = at.y - 37;
            AimAt(slots.SlotAt(Root, at));
        }

        void AimAt(int slot)
        {
            if (destination != slot)
            {
                destination = slot;
                Refresh();
            }
        }

        void Release(PointerUpEvent e)
        {
            if (pointer < 0 || pointer != e.pointerId) return;
            if (!CurrentPress(out bool held) || held) { CancelGesture(); return; }
            int source = pressedSlot;
            int slot = TryPoint(out var at) ? slots.SlotAt(Root, at) : -1;
            if (editing == Edit.Equip)
            {
                ignoredClicks |= 1u << pointer;
                ClearPress();
                if (slot == source)
                {
                    PreviewHand(pressedHand == Hand.Left, source);
                    QueueContact(true, pressedHand);
                }
                return;
            }
            if (!dragging) { ClearPress(); return; }
            // Sample the releasing hand again: a fast release may have no
            // intervening move event. Off-grid or stale releases still cancel.
            bool valid = slot >= 0 && sourceSlot == source &&
                inventory.PreviewMove(source, slot, quantity) != InventoryMove.Refused;
            if (valid) AimAt(slot);
            ClearPress();
            if (valid) ConfirmTransfer();
            else CancelTransfer();
            e.StopPropagation();
        }

        void Cancel(PointerCancelEvent e)
        {
            if (pointer == e.pointerId) CancelGesture();
        }

        void LostCapture(PointerCaptureOutEvent e)
        {
            if (pointer == e.pointerId && (e.target == Root || !dragging)) CancelGesture();
        }

        void ClearPress()
        {
            int id = pointer;
            releasedFrame = -1;
            pointer = pressedSlot = -1;
            if (!dragging) return;
            dragging = false;
            ghost.style.display = DisplayStyle.None;
            slots.HighlightMoves(null, -1, 0);
            if (Root.HasPointerCapture(id)) Root.ReleasePointer(id);
        }

        void CancelGesture()
        {
            if (pointer >= 0) ignoredClicks |= 1u << pointer;
            bool discard = dragging || editing is Edit.Equip or Edit.Carry;
            ClearPress();
            if (discard) CancelTransfer();
        }

        protected override void OnInputRevoked() => CancelGesture();

        void CheckGesture()
        {
            if (pointer >= 0 && !CurrentPress(out _)) CancelGesture();
            if (editing != Edit.Equip) return;
            bool left = Read(Hand.Left, out _);
            bool right = Read(Hand.Right, out _);
            if (trackLeft && !left || trackRight && !right) CancelGesture();
            else { trackLeft = left; trackRight = right; }
        }

        public void BeginEquip()
        {
            if (!CanAct || editing != Edit.None || Selected.IsEmpty || inspectedRevision != inventory.Revision)
                return;
            previousLeft = previewLeft = survivalSync.HandSlot(true);
            previousRight = previewRight = survivalSync.HandSlot(false);
            Begin(Edit.Equip);
            EquipPointers?.SetEquipPointers(true);
            trackLeft = Read(Hand.Left, out _);
            trackRight = Read(Hand.Right, out _);
        }

        bool SameHands => IsLiveInventory && previousLeft == survivalSync.HandSlot(true) &&
            previousRight == survivalSync.HandSlot(false);

        bool committingHands;
        public void PreviewHand(bool left, int slot)
        {
            if (editing != Edit.Equip || !CanAct || !ValidSource || slot < 0 ||
                slot >= inventory.SlotCount || inventory.GetSlot(slot).IsEmpty) return;
            if (slot >= inventory.HotbarSlotCount)
            {
                int inspected = backpackSelection;
                backpackSelection = slot;
                if (DestinationForEquip(left) < 0)
                {
                    backpackSelection = inspected;
                    ReportStatus("ui.status.inventory.failed");
                    PlayUiFeedback(BlockiverseAudioCue.ToolWrong);
                    return;
                }
                // The inventory revision changes while moving a stack to the belt.
                // Bind the dual rays to the resulting hand pair only after acceptance.
                ResetTransfer();
                resumeEquipAfterMove = true;
                Equip(left);
                return;
            }
            int l = left ? slot : previousLeft == slot ? -1 : previousLeft;
            int r = !left ? slot : previousRight == slot ? -1 : previousRight;
            if (l == previousLeft && r == previousRight) return;
            bool applied;
            committingHands = true;
            try { applied = survivalSync.TryEquipPair(sourceRevision, previousLeft, previousRight, l, r); }
            finally { committingHands = false; }
            if (applied)
            {
                previousLeft = previewLeft = l;
                previousRight = previewRight = r;
                sourceRevision = inventory.Revision;
                PlayUiFeedback(BlockiverseAudioCue.UiSwap);
            }
            else ReportStatus("ui.status.inventory.failed");
            Refresh();
        }

        string HandPreview(bool left)
        {
            int slot = left ? previewLeft : previewRight;
            string name = slot >= 0 && itemRegistry.TryGet(inventory.GetSlot(slot).ItemId, out var item)
                ? item.Name : UiText.Get("ui.pack.empty");
            return UiText.Get(left ? "ui.guide.left" : "ui.guide.right") + " · " + name;
        }
    }
}
