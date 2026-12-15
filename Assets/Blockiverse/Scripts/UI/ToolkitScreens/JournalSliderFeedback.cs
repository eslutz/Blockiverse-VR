using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Play on the first real value change of a drag. A press on an unmoved thumb,
    // programmatic refreshes and hover stay silent. Keyboard changes are discrete.
    sealed class JournalSliderFeedback
    {
        readonly Dictionary<int, Slider> dragging = new();
        readonly HashSet<Slider> sounded = new();
        VisualElement root;
        Action play;

        public void Bind(VisualElement screen, Action feedback)
        {
            Unbind();
            root = screen;
            play = feedback;
            root.RegisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCaptureOutEvent>(OnCaptureOut, TrickleDown.TrickleDown);
            root.RegisterCallback<ChangeEvent<float>>(OnChanged);
        }

        public void Unbind()
        {
            Clear();
            if (root == null)
                return;
            root.UnregisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerCaptureOutEvent>(OnCaptureOut, TrickleDown.TrickleDown);
            root.UnregisterCallback<ChangeEvent<float>>(OnChanged);
            root = null;
            play = null;
        }

        public void Clear()
        {
            dragging.Clear();
            sounded.Clear();
        }

        void OnDown(PointerDownEvent evt)
        {
            End(evt.pointerId);
            var target = evt.target as VisualElement;
            var slider = target as Slider ?? target?.GetFirstAncestorOfType<Slider>();
            if (slider != null)
                dragging[evt.pointerId] = slider;
        }

        void OnChanged(ChangeEvent<float> evt)
        {
            if (evt.target is Slider slider && (!dragging.ContainsValue(slider) || sounded.Add(slider)))
                play();
        }

        void OnUp(PointerUpEvent evt) => End(evt.pointerId);
        void OnCancel(PointerCancelEvent evt) => End(evt.pointerId);
        void OnCaptureOut(PointerCaptureOutEvent evt) => End(evt.pointerId);

        void End(int pointerId)
        {
            if (dragging.Remove(pointerId, out var slider) && !dragging.ContainsValue(slider))
                sounded.Remove(slider);
        }
    }
}
