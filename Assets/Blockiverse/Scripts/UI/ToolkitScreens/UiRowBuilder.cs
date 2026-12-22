using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    /// <summary>
    /// Retain unchanged controls in dynamic UI Toolkit rows. Detaching a hovered element
    /// drops its pointer target, even when the replacement has the same label and bounds.
    /// Each parent passed to Next owns only rows managed by this builder.
    /// </summary>
    internal sealed class UiRowBuilder
    {
        readonly Dictionary<VisualElement, int> counts = new();
        readonly List<VisualElement> parents = new();

        public void Begin()
        {
            foreach (var parent in parents) counts[parent] = 0;
        }

        public T Next<T>(VisualElement parent, object key = null) where T : VisualElement, new()
        {
            var container = parent.contentContainer;
            if (!counts.TryGetValue(container, out int index)) parents.Add(container);
            counts[container] = index + 1;
            if (index < container.childCount)
            {
                var existing = container[index];
                if (existing.GetType() == typeof(T) && Equals(existing.userData, key)) return (T)existing;
                container.RemoveAt(index);
            }
            var row = new T { userData = key };
            container.Insert(index, row);
            return row;
        }

        public void End()
        {
            for (int i = parents.Count - 1; i >= 0; i--)
            {
                var parent = parents[i];
                int used = counts[parent];
                while (parent.childCount > used) parent.RemoveAt(parent.childCount - 1);
                if (used != 0) continue;
                counts.Remove(parent);
                parents.RemoveAt(i);
            }
        }

        public void Clear()
        {
            Begin();
            End();
        }
    }
}
