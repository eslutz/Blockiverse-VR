using System;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    /// <summary>
    /// A screen's hotbar and the stacks it can take. The buttons are declared in the
    /// document. The displayed stacks are a read-only snapshot for hover and focus.
    /// Only the host's inventory commands can transfer them.
    /// </summary>
    sealed class JournalTransferSlots
    {
        const int HotbarCount = Inventory.DefaultHotbarSlotCount;
        readonly Button[] buttons;
        readonly VisualElement[] icons;
        readonly Label[] counts;
        readonly ItemStack[] stacks;
        Label tooltip;
        ItemRegistry registry;
        Action<int> select;
        Action<int> take;

        public JournalTransferSlots(int storageCount)
        {
            int count = HotbarCount + storageCount;
            buttons = new Button[count];
            icons = new VisualElement[count];
            counts = new Label[count];
            stacks = new ItemStack[count];
        }

        public bool Attach(VisualElement root, Func<int, string> storageId)
        {
            tooltip = root.Q<Label>("bv-slot-name");
            bool complete = tooltip != null;
            for (int i = 0; i < buttons.Length; i++)
            {
                string id = i < HotbarCount ? "bv-transfer-slot-" + (i + 1) : storageId(i - HotbarCount);
                buttons[i] = root.Q<Button>(id);
                icons[i] = buttons[i]?.Q(id + "-icon");
                counts[i] = buttons[i]?.Q<Label>(id + "-label");
                complete &= buttons[i] != null && icons[i] != null && counts[i] != null;
            }
            return complete;
        }

        public void Register(JournalSlotNames names, Action<int> selectSlot, Action<int> takeStack)
        {
            select = selectSlot;
            take = takeStack;
            names.Bind(tooltip, ItemName);
            for (int i = 0; i < buttons.Length; i++)
            {
                names.Add(buttons[i]);
                buttons[i]?.RegisterCallback<ClickEvent, int>(OnClick, i);
            }
        }

        public void Unregister()
        {
            foreach (Button button in buttons)
                button?.UnregisterCallback<ClickEvent, int>(OnClick);
            select = take = null;
        }

        public void Detach()
        {
            tooltip = null;
            Array.Clear(buttons, 0, buttons.Length);
            Array.Clear(icons, 0, icons.Length);
            Array.Clear(counts, 0, counts.Length);
            Array.Clear(stacks, 0, stacks.Length);
        }

        void OnClick(ClickEvent evt, int index)
        {
            if (index < HotbarCount)
                select(index);
            else
                take(index - HotbarCount);
        }

        string ItemName(int index)
        {
            ItemStack stack = stacks[index];
            return !stack.IsEmpty && registry.TryGet(stack.ItemId, out ItemDefinition item)
                ? item.Name : string.Empty;
        }

        public void DrawHotbar(MultiplayerSurvivalSync sync, ItemRegistry items, BlockiverseItemIconLibrary library, bool enabled)
        {
            registry = items ?? ItemRegistry.Default;
            Inventory inventory = sync != null ? sync.LocalInventory : null;
            for (int i = 0; i < HotbarCount; i++)
            {
                bool available = inventory != null && i < inventory.HotbarSlotCount;
                Draw(i, available ? inventory.GetSlot(i) : ItemStack.Empty, library, enabled && available);
                buttons[i]?.EnableInClassList("hs-button--selected", available && i == sync.SelectedHotbarSlotIndex);
            }
        }

        public void DrawStorage(int index, ItemStack stack, BlockiverseItemIconLibrary library, bool enabled,
            bool visible = true, bool keepSpace = false)
        {
            int i = HotbarCount + index;
            if (buttons[i] == null)
                return;
            if (keepSpace)
                buttons[i].style.visibility = visible ? Visibility.Visible : Visibility.Hidden;
            else
                buttons[i].style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            Draw(i, visible ? stack : ItemStack.Empty, library, visible && enabled);
        }

        void Draw(int i, ItemStack stack, BlockiverseItemIconLibrary library, bool enabled)
        {
            stacks[i] = stack;
            if (buttons[i] == null || icons[i] == null || counts[i] == null)
                return;
            var art = JournalItemArt.Resolve(library, stack.ItemId);
            JournalItemArt.Apply(icons[i], art);
            bool count = !stack.IsEmpty && (art.Sprite == null || stack.Count > 1);
            counts[i].text = count ? UiText.Format("ui.common.stack_count", stack.Count) : string.Empty;
            counts[i].style.display = count ? DisplayStyle.Flex : DisplayStyle.None;
            buttons[i].SetEnabled(enabled);
        }
    }
}
