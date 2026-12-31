using System;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Items, storage and stations share the same grid. A button always addresses the
    // underlying inventory index, even when all 44 player slots are on screen together.
    sealed class JournalTransferSlots
    {
        const int Belt = Inventory.DefaultHotbarSlotCount;
        const int Capacity = Inventory.DefaultSlotCount;

        sealed class Cell
        {
            public Button Button;
            public UiBoundAction<(ItemStack, int, int)> Command;
            public (ItemStack, int, int) Key;

            public void Bind(ItemStack stack, int slot, int selection)
            {
                Key = (stack, slot, selection);
                Command?.Bind(Key);
            }
            public VisualElement Icon;
            public Label Count;
            public ItemStack Stack;
            public Sprite Sprite;
            public Color Tint;
            public bool Drawn;
        }

        Cell[] cells;
        VisualElement storage;
        Func<int, string> storageName;
        JournalSlotNames activeNames;
        public int StorageCount => cells.Length - Capacity;
        Label tooltip;
        ItemRegistry registry;
        Action<int> select, take;
        Func<int, ItemStack, string> action;
        Func<bool, ItemStack, string> transfer;
        int beltCount = Belt;
        bool showDestinations;
        public void ShowDestinations(bool show) => showDestinations = show;

        public void BindPlayerCapture(EventCallback<PointerMoveEvent> drag, EventCallback<PointerUpEvent> release,
            EventCallback<PointerCancelEvent> cancel, EventCallback<PointerCaptureOutEvent> lost, bool bind)
        {
            for (int i = 0; i < Capacity; i++)
            {
                if (cells[i]?.Button is not { } button) continue;
                if (bind)
                {
                    button.RegisterCallback(drag, TrickleDown.TrickleDown);
                    button.RegisterCallback(release, TrickleDown.TrickleDown);
                    button.RegisterCallback(cancel, TrickleDown.TrickleDown);
                    button.RegisterCallback(lost);
                }
                else
                {
                    button.UnregisterCallback(drag, TrickleDown.TrickleDown);
                    button.UnregisterCallback(release, TrickleDown.TrickleDown);
                    button.UnregisterCallback(cancel, TrickleDown.TrickleDown);
                    button.UnregisterCallback(lost);
                }
            }
        }

        public int PlayerSlot(VisualElement target)
        {
            if (target == null) return -1;
            for (int i = 0; i < Capacity; ++i)
                if (cells[i]?.Button is { } button && button.enabledInHierarchy &&
                    (button == target || button.Contains(target))) return Index(i);
            return -1;
        }

        // Work in the actual 3D document plane. The captured event targets the
        // drag owner even when it is currently over a different well.
        public int SlotAt(VisualElement root, Vector2 position)
        {
            var world = root.worldTransform.MultiplyPoint3x4(position);
            for (int i = 0; i < Capacity; ++i)
                if (cells[i]?.Button is { } button && button.enabledInHierarchy &&
                    button.ContainsPoint(button.worldTransform.inverse.MultiplyPoint3x4(world)))
                    return Index(i);
            return -1;
        }

        public void HighlightMoves(Inventory inventory, int source, int count)
        {
            for (int i = 0; i < Capacity; ++i)
                cells[i]?.Button.EnableInClassList("inv-valid", inventory != null &&
                    inventory.PreviewMove(source, Index(i), count) != InventoryMove.Refused);
        }

        public bool ContainsButton(VisualElement target)
        {
            foreach (var cell in cells)
                if (cell != null && (target == cell.Button || cell.Button.Contains(target))) return true;
            return false;
        }

        public JournalTransferSlots(int storageCount = 0) => cells = new Cell[Capacity + storageCount];

        // Place wells in their named hosts, or use one wrapping container for ordinary storage.
        public bool Attach(VisualElement root, Func<int, string> storageId = null)
        {
            Detach();
            tooltip = root.Q<Label>("bv-slot-name");
            var backpack = root.Q("bv-pack-grid");
            var belt = root.Q("bv-belt");
            storage = root.Q("bv-storage-grid");
            storageName = storageId;
            if (tooltip == null || belt == null || backpack == null) return false;
            for (int i = 0; i < cells.Length; ++i)
            {
                string id;
                VisualElement host;
                if (i < Belt)
                {
                    host = belt;
                    id = (storageId == null ? "bv-slot-" : "bv-transfer-slot-") + (i + 1);
                }
                else if (i < Capacity)
                {
                    host = backpack;
                    id = "bv-pack-slot-" + (i - Belt + 1);
                }
                else
                {
                    id = storageId(i - Capacity);
                    host = storage ?? root.Q(id + "-well");
                    if (host == null) return false;
                }
                AddCell(i, host, id);
            }
            return true;
        }

        // Inventories (including saved lockers) describe their own size. Grow once on
        // demand and reuse the buttons, without making every panel pay for the largest save.
        public void EnsureStorage(int count)
        {
            if (storage == null || count <= StorageCount) return;
            int before = cells.Length;
            Array.Resize(ref cells, Capacity + count);
            for (int i = before; i < cells.Length; ++i)
            {
                AddCell(i, storage, storageName(i - Capacity));
                if (activeNames != null) RegisterCell(i);
            }
        }

        void AddCell(int i, VisualElement host, string id)
        {
            var cell = cells[i] = new Cell
            {
                Button = new Button { name = id },
                Icon = new VisualElement { name = id + "-icon", pickingMode = PickingMode.Ignore },
                Count = new Label { name = id + "-label", pickingMode = PickingMode.Ignore }
            };
            cell.Button.AddToClassList("hs-slot");
            cell.Button.AddToClassList("pack-slot");
            cell.Icon.AddToClassList("hs-slot__icon");
            cell.Count.AddToClassList("hs-slot__count");
            var pointer = new JournalSymbol { Symbol = JournalSymbol.Mark.Pointer };
            pointer.AddToClassList("hs-slot__pointer");
            cell.Button.Add(cell.Icon);
            cell.Button.Add(cell.Count);
            cell.Button.Add(pointer);
            host.Add(cell.Button);
        }

        public void Register(JournalSlotNames names, Action<int> packSlot, Action<int> storageSlot,
            Func<int, ItemStack, string> packAction, Func<bool, ItemStack, string> transferHint = null)
        {
            select = packSlot;
            take = storageSlot;
            action = packAction;
            transfer = transferHint;
            names.Bind(tooltip, Description);
            activeNames = names;
            for (int i = 0; i < cells.Length; i++) RegisterCell(i);
        }

        void RegisterCell(int index)
        {
            var button = cells[index]?.Button;
            activeNames.Add(button);
            if (button == null) return;
            var cell = cells[index];
            cell.Command = new(button, () => Activate(index));
            cell.Command.Bind(cell.Key);
        }

        public void Unregister()
        {
            activeNames = null;
            foreach (var cell in cells)
            {
                if (cell == null) continue;
                cell.Command?.Unbind();
                cell.Command = null;
            }
            select = take = null;
            action = null;
            transfer = null;
        }

        public void Detach()
        {
            tooltip = null;
            storage = null;
            storageName = null;
            foreach (var cell in cells) cell?.Button.RemoveFromHierarchy();
            Array.Clear(cells, 0, cells.Length);
        }

        public void Invalidate()
        {
            foreach (var cell in cells)
                if (cell != null) cell.Drawn = false;
        }

        int Index(int index) => index < Belt ? index < beltCount ? index : -1 : index - Belt + beltCount;

        void Activate(int index)
        {
            if (!cells[index].Button.enabledInHierarchy) return;
            if (index >= Capacity) take(index - Capacity);
            else if (Index(index) >= 0) select(Index(index));
        }

        string Description(int index)
        {
            ItemStack stack = cells[index].Stack;
            if (showDestinations && index >= Capacity)
                return cells[index].Button.ClassListContains("pack-slot--destination")
                    ? UiText.Get("ui.pack.put_here") : UiText.Get("ui.pack.cancel_choice");
            if (stack.IsEmpty || !registry.TryGet(stack.ItemId, out var item)) return string.Empty;
            if (transfer != null) return transfer(index >= Capacity, stack);
            string verb = index >= Capacity ? UiText.Get("ui.pack.take") : action?.Invoke(Index(index), stack);
            return string.IsNullOrEmpty(verb) ? item.Name : UiText.Get("ui.pack.intent", ("name", item.Name),
                ("action", verb));
        }

        public void DrawPack(Inventory inventory, ItemRegistry items, BlockiverseItemIconLibrary library,
            bool enabled, int held, int selected = -1, int worn = -1, int destination = -1)
        {
            registry = items ?? ItemRegistry.Default;
            beltCount = inventory?.HotbarSlotCount ?? Belt;
            for (int i = 0; i < Capacity; i++)
            {
                var cell = cells[i];
                if (cell == null) continue;
                int slot = Index(i);
                bool valid = inventory != null && slot >= 0 && slot < inventory.SlotCount;
                var stack = valid ? inventory.GetSlot(slot) : ItemStack.Empty;
                cell.Bind(stack, slot, selected);
                Draw(cell, stack, library, enabled && valid);
                cell.Button.EnableInClassList("hs-button--selected", valid && (slot == held || slot == selected));
                cell.Button.EnableInClassList("pack-slot--destination", valid && slot == destination);
                cell.Button.EnableInClassList("pack-slot--worn", valid && slot == worn && !stack.IsEmpty);
            }
        }

        public void DrawStorage(int index, ItemStack stack, BlockiverseItemIconLibrary library, bool enabled,
            bool visible = true, bool destination = false)
        {
            var cell = cells[Capacity + index];
            if (cell == null) return;
            cell.Button.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            cell.Button.EnableInClassList("pack-slot--destination", destination);
            cell.Bind(stack, index, showDestinations ? destination ? 1 : 0 : -1);
            Draw(cell, visible ? stack : ItemStack.Empty, library, visible && enabled);
        }

        static void Draw(Cell cell, ItemStack stack, BlockiverseItemIconLibrary library, bool enabled)
        {
            cell.Button.SetEnabled(enabled);
            var art = JournalItemArt.Resolve(library, stack.ItemId);
            if (cell.Drawn && cell.Stack.Equals(stack) && cell.Sprite == art.Sprite && cell.Tint == art.Tint) return;
            cell.Stack = stack;
            cell.Sprite = art.Sprite;
            cell.Tint = art.Tint;
            cell.Drawn = true;
            JournalItemArt.Apply(cell.Icon, art, hideMissing: true);
            bool count = !stack.IsEmpty && (art.Sprite == null || stack.Count > 1);
            cell.Count.text = count ? UiText.Format("ui.common.stack_count", stack.Count) : string.Empty;
            cell.Count.style.display = count ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
