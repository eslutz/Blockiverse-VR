using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Selection is persistent. Names belong only to a live ray or navigation focus.
    // Register directly on the slots so no tooltip collider or synthetic ray is needed.
    sealed class JournalSlotNames
    {
        readonly List<VisualElement> slots = new();
        VisualElement root;
        Label label;
        Func<int, string> nameForIndex;
        // A second ray can enter before the first one leaves. The most recent
        // ray owns the label until it exits, then the other ray can resume.
        readonly List<(int pointer, int slot)> points = new(2);
        const string HighlightClass = "hs-slot--active";
        int focused = -1;
        float textWidth;

        public void Bind(Label tooltip, Func<int, string> resolve, VisualElement floatingRoot = null)
        {
            Unbind();
            root = floatingRoot;
            label = tooltip;
            nameForIndex = resolve;
            Clear();
        }

        public void Add(VisualElement slot)
        {
            slots.Add(slot);
            if (slot == null)
                return;
            slot.focusable = true;
            slot.RegisterCallback<PointerEnterEvent>(OnEnter);
            slot.RegisterCallback<PointerLeaveEvent>(OnLeave);
            slot.RegisterCallback<PointerCancelEvent>(OnCancel);
            slot.RegisterCallback<FocusInEvent>(OnFocus);
            slot.RegisterCallback<FocusOutEvent>(OnBlur);
        }

        public void Unbind()
        {
            Clear();
            foreach (VisualElement slot in slots)
            {
                if (slot == null)
                    continue;
                slot.UnregisterCallback<PointerEnterEvent>(OnEnter);
                slot.UnregisterCallback<PointerLeaveEvent>(OnLeave);
                slot.UnregisterCallback<PointerCancelEvent>(OnCancel);
                slot.UnregisterCallback<FocusInEvent>(OnFocus);
                slot.UnregisterCallback<FocusOutEvent>(OnBlur);
            }
            slots.Clear();
            root = null;
            label = null;
            nameForIndex = null;
        }

        void OnEnter(PointerEnterEvent evt)
        {
            int index = slots.IndexOf(evt.currentTarget as VisualElement);
            if (index < 0)
                return;
            RemovePointer(evt.pointerId);
            points.Add((evt.pointerId, index));
            UpdateHighlight(index);
            Refresh();
        }

        void OnLeave(PointerLeaveEvent evt)
        {
            if (RemovePointer(evt.pointerId, evt.currentTarget as VisualElement))
                Refresh();
        }

        void OnCancel(PointerCancelEvent evt)
        {
            if (RemovePointer(evt.pointerId))
                Refresh();
        }

        bool RemovePointer(int pointer, VisualElement expected = null)
        {
            for (int i = points.Count - 1; i >= 0; i--)
            {
                var point = points[i];
                if (point.pointer != pointer || (expected != null && slots[point.slot] != expected))
                    continue;
                if (focused == point.slot)
                    focused = -1;
                points.RemoveAt(i);
                UpdateHighlight(point.slot);
                return true;
            }
            return false;
        }

        // A hidden world panel can miss PointerLeave. The native hover pseudo-state
        // then lasts until the ray moves again. Give the label and the rim the same
        // lifetime, while preserving both hands' live highlights.
        void UpdateHighlight(int index)
        {
            if (index < 0)
                return;
            bool active = focused == index;
            for (int i = 0; !active && i < points.Count; i++)
                active = points[i].slot == index;
            slots[index]?.EnableInClassList(HighlightClass, active);
        }

        void OnFocus(FocusInEvent evt)
        {
            int previous = focused;
            focused = slots.IndexOf(evt.currentTarget as VisualElement);
            UpdateHighlight(previous);
            UpdateHighlight(focused);
            Refresh();
        }

        void OnBlur(FocusOutEvent evt)
        {
            if (focused >= 0 && slots[focused] == evt.currentTarget)
            {
                int previous = focused;
                focused = -1;
                UpdateHighlight(previous);
                Refresh();
            }
        }

        public void Clear()
        {
            if (focused >= 0)
                slots[focused]?.RemoveFromClassList(HighlightClass);
            foreach (var point in points)
                slots[point.slot]?.RemoveFromClassList(HighlightClass);
            points.Clear();
            focused = -1;
            Refresh();
        }

        public void Refresh()
        {
            if (label == null)
                return;
            int index = points.Count > 0 ? points[points.Count - 1].slot : focused;
            string text = index >= 0 ? nameForIndex(index) : string.Empty;
            bool show = !string.IsNullOrEmpty(text);
            if (show && root != null && label.panel != null && (text != label.text || textWidth <= 0))
            {
                float measured = label.MeasureTextSize(text, 0, VisualElement.MeasureMode.Undefined,
                    0, VisualElement.MeasureMode.Undefined).x;
                // Horizontal paper padding, borders and text rasterization allowance.
                textWidth = float.IsFinite(measured) && measured > 0 ? Mathf.Ceil(measured) + 42f : 0f;
            }
            label.text = text ?? string.Empty;
            label.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show || root == null || !float.IsFinite(root.layout.width))
                return;

            VisualElement slot = slots[index];
            Vector2 top = slot.ChangeCoordinatesTo(root, new Vector2(slot.layout.width * 0.5f, 0));
            // Keep long names and the first/last slots inside the panel's sides.
            const float maxWidth = 424f;
            float width = textWidth > 0 ? Mathf.Min(maxWidth, textWidth) : maxWidth;
            float half = Mathf.Min(width, root.layout.width) * 0.5f;
            float center = Mathf.Clamp(top.x, half, root.layout.width - half);
            label.parent.style.left = center - half;
            label.parent.style.width = half * 2;
            label.parent.style.bottom = root.layout.height - top.y + 10f;
        }
    }
}
