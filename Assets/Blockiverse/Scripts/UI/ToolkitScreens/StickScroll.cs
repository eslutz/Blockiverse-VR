using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // UI Toolkit supplies a pointer id for each tracked ray. The last ray to
    // enter a list wins. Its exit restores the remaining pointer's list.
    internal sealed class StickScroll
    {
        readonly List<(UiToolkitScreenController owner, int pointer, VisualElement target)> hovered = new(2);
        public void Reset() => hovered.Clear();

        public void Over(UiToolkitScreenController owner, int pointer, VisualElement target)
        {
            Out(owner, pointer);
            // A ScrollView's thumb is itself a Slider. Stick movement over
            // its gutter scrolls that view. Ordinary sliders retain drag ownership.
            var scroller = target?.GetFirstAncestorOfType<Scroller>();
            if (scroller != null) target = scroller;
            while (target != null && target is not (ScrollView or Slider or SliderInt))
                target = target.parent;
            if (target != null)
                hovered.Add((owner, pointer, target));
        }

        public void Out(UiToolkitScreenController owner, int pointer) => Remove(owner, pointer);
        public void Clear(UiToolkitScreenController owner) => Remove(owner, null);
        void Remove(UiToolkitScreenController owner, int? pointer)
        {
            for (int i = hovered.Count - 1; i >= 0; --i)
                if (hovered[i].owner == owner && (!pointer.HasValue || hovered[i].pointer == pointer))
                    hovered.RemoveAt(i);
        }

        public bool Tick(Vector2 axis, float seconds)
        {
            while (hovered.Count > 0)
            {
                int index = hovered.Count - 1;
                var (owner, _, target) = hovered[index];
                if (owner == null || !owner.AcceptsInput || target.panel == null ||
                    target.resolvedStyle.display == DisplayStyle.None)
                {
                    hovered.RemoveAt(index);
                    continue;
                }

                if (target is ScrollView list && axis.sqrMagnitude > .24f * .24f)
                {
                    float delta = 850 * Mathf.Clamp(seconds, 0f, .05f);
                    if (list.mode == ScrollViewMode.Horizontal)
                        list.horizontalScroller.value += delta * (Mathf.Abs(axis.x) > Mathf.Abs(axis.y) ? axis.x : -axis.y);
                    else
                    {
                        list.verticalScroller.value -= delta * axis.y;
                        if (list.mode == ScrollViewMode.VerticalAndHorizontal)
                            list.horizontalScroller.value += delta * axis.x;
                    }
                }
                // Sliders consume turning too. Adjust them by pointing and dragging.
                return true;
            }
            return false;
        }
    }
}
