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
        // navigation keep using UiBoundAction and Move / Split.
        const float DragThreshold = 16;
        int pointer = -1, pressedSlot = -1;
        uint ignoredClicks;
        Vector2 down;
        ulong pressedRevision;
        bool dragging;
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
            pressedSlot = slot;
            pressedHand = hand;
            down = e.localPosition;
            pressedRevision = inventory.Revision;
        }

        bool CurrentPress(out bool held)
        {
            held = false;
            return AcceptsInput && CanAct && inventory.Revision == pressedRevision && Read(pressedHand, out held);
        }

        Vector2 InRoot(IEventHandler receiver, Vector3 local)
        {
            if (receiver is not VisualElement node || node == Root) return local;
            return Root.worldTransform.inverse.MultiplyPoint3x4(node.worldTransform.MultiplyPoint3x4(local));
        }

        void Drag(PointerMoveEvent e)
        {
            if (pointer < 0 || pointer != e.pointerId || editing == Edit.Equip) return;
            if (!CurrentPress(out bool held)) { CancelGesture(); return; }
            if (!held) return; // the release is still queued
            Vector2 at = InRoot(e.currentTarget, e.localPosition);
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
                ghost.style.display = DisplayStyle.Flex;
            }
            ghost.style.left = at.x - 37;
            ghost.style.top = at.y - 37;
            int slot = slots.SlotAt(Root, at);
            if (destination != slot)
            {
                destination = slot;
                Refresh();
            }
            e.StopPropagation();
        }

        void Release(PointerUpEvent e)
        {
            if (pointer < 0 || pointer != e.pointerId) return;
            if (!CurrentPress(out bool held) || held) { CancelGesture(); return; }
            int source = pressedSlot;
            if (editing == Edit.Equip)
            {
                ignoredClicks |= 1u << pointer;
                ClearPress();
                if (slots.SlotAt(Root, InRoot(e.currentTarget, e.localPosition)) == source)
                    PreviewHand(pressedHand == Hand.Left, source);
                return;
            }
            if (!dragging) { ClearPress(); return; }
            int slot = slots.SlotAt(Root, InRoot(e.currentTarget, e.localPosition));
            // Commit exactly the last visible preview. A remote inventory
            // change or a release away from the preview is a cancellation.
            bool valid = slot >= 0 && slot == destination && sourceSlot == source &&
                inventory.PreviewMove(source, slot, quantity) != InventoryMove.Refused;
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
            bool discard = dragging || editing == Edit.Equip;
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
            if (!CanAct || editing != Edit.None || Selected.IsEmpty || SelectedSlotIndex >= inventory.HotbarSlotCount)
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

        public void PreviewHand(bool left, int slot)
        {
            if (editing != Edit.Equip || !CanAct || !ValidSource || slot < 0 ||
                slot >= inventory.HotbarSlotCount || inventory.GetSlot(slot).IsEmpty) return;
            if (left) previewLeft = slot;
            else previewRight = slot;
            // Preview the transfer too. A slot cannot be claimed twice.
            if (previewLeft == previewRight)
            {
                if (left) previewRight = -1;
                else previewLeft = -1;
            }
            Refresh();
        }

        void ApplyEquip()
        {
            // UI dispatch can precede Update on the disconnection frame.
            CheckGesture();
            if (editing != Edit.Equip) return;
            int left = previewLeft, right = previewRight;
            ulong revision = sourceRevision;
            ResetTransfer();
            if (survivalSync.TryEquipPair(revision, previousLeft, previousRight, left, right))
                PlayUiFeedback(BlockiverseAudioCue.UiSwap);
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
