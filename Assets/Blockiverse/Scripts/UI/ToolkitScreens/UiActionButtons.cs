using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // A press may span several frames. Keep a control attached when its action
    // stays the same, and retire it if the prompt or the action changes.
    internal sealed class UiActionButtons
    {
        readonly UiRowBuilder rows = new();
        readonly List<string> ids = new();
        readonly List<(Button button, EventCallback<ClickEvent> callback)> bindings = new();
        string prompt;

        public IReadOnlyList<string> Ids => ids;

        public void Render(VisualElement container, string title, IReadOnlyList<MenuAction> actions,
            string prefix, Action<int> activate, bool emphasizeFirst = false)
        {
            if (prompt != title) Clear();
            prompt = title;
            Unbind();
            rows.Begin();
            for (int i = 0; i < actions.Count; i++)
            {
                var action = actions[i];
                string label = action.Label;
                var button = rows.Next<Button>(container, action.ActionId + "\n" + label);
                button.name = prefix + i;
                button.text = label;
                button.AddToClassList("hs-button");
                button.EnableInClassList("hs-button--primary", emphasizeFirst && i == 0);
                int index = i;
                EventCallback<ClickEvent> callback = _ => activate(index);
                button.RegisterCallback(callback);
                ids.Add(action.ActionId);
                bindings.Add((button, callback));
            }
            rows.End();
        }

        void Unbind()
        {
            foreach (var (button, callback) in bindings) button.UnregisterCallback(callback);
            bindings.Clear();
            ids.Clear();
        }

        public void Clear()
        {
            Unbind();
            rows.Clear();
            prompt = null;
        }
    }
}
