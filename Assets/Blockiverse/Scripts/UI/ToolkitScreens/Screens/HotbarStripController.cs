using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Index order matches the saved Belt and the host's ten selection slots.
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/HotbarStrip.uxml",
        445, 410, UiToolkitPlacementProfile.Wrist)]
    public sealed partial class HotbarStripController : UiToolkitScreenController
    {
        public const int SlotCount = 10;
        const string StripHiddenClass = "hb-strip--hidden";

        const string OccupiedClass = "hb-slot--occupied";
        const string SelectedClass = "hb-slot--selected";
        const string CountHiddenClass = "hb-slot__count--hidden";

        VisualElement strip;

        readonly VisualElement[] slots = new VisualElement[SlotCount];
        readonly VisualElement[] slotIcons = new VisualElement[SlotCount];
        readonly Label[] slotCounts = new Label[SlotCount];

        // Render-diff, one entry per slot.
        readonly ItemStack[] lastStacks = new ItemStack[SlotCount];
        readonly bool[] lastValid = new bool[SlotCount];

        MultiplayerSurvivalSync survivalSync;
        BlockiverseItemIconLibrary iconLibrary;
        ItemRegistry itemRegistry;
        Inventory inventory;

        int lastSelectedRendered = int.MinValue;

        bool hasHotbar;

        readonly EventCallback<ClickEvent>[] slotClickCallbacks = new EventCallback<ClickEvent>[SlotCount];

        public override string ScreenId => MenuActions.GameplayHudScreen;

        protected override bool AcceptsInputNow => launcher.Open;

        // The sync is the authority whenever there IS one — it clamps to its own hotbar size, and
        // rendering what was asked for rather than what was accepted is how a HUD ends up showing a
        // slot the domain does not consider held.
        //
        // The local fallback covers the window before a sync exists (the strip attaches with the
        // HUD, which can happen first). Without it, cycling in that window was silently inert: the
        // player pressed a face button and nothing moved, with nothing logged.
        public int SelectedSlotIndex =>
            Creative && blocks != null ? blocks.RecentIndex :
            survivalSync != null ? survivalSync.SelectedHotbarSlotIndex : localSelectedIndex;

        int localSelectedIndex;

        public void ConfigureIconLibrary(BlockiverseItemIconLibrary targetIconLibrary)
        {
            iconLibrary = targetIconLibrary;
            InvalidateRenderCache();
            Refresh();
        }

        // Test seam: bind an inventory directly rather than discovering a sync from the scene.
        public void BindForTest(Inventory targetInventory, ItemRegistry registry = null)
        {
            inventory = targetInventory;
            itemRegistry = registry ?? ItemRegistry.Default;
            InvalidateRenderCache();
            Refresh();
        }

        // ── Selection ────────────────────────────────────────────────────────

        public void SelectNext() => Cycle(1);

        public void SelectPrevious() => Cycle(-1);

        void Cycle(int delta)
        {
            if (Creative)
            {
                int before = SelectedSlotIndex;
                if (blocks != null) blocks.StepRecent(delta);
                if (SelectedSlotIndex != before) InteractionLearning.Complete(Lesson.Belt);
                Refresh();
                return;
            }
            int count = inventory != null ? inventory.HotbarSlotCount : 0;

            if (count <= 0)
                return;

            // Double modulo: C# % keeps the sign of the dividend, so decrementing past zero would
            // otherwise land on a negative index.
            int next = ((SelectedSlotIndex + delta) % count + count) % count;
            SelectSlot(next);
            PlayFeedback(BlockiverseAudioCue.UiSlot);
        }

        public void SelectSlot(int slotIndex)
        {
            if (Creative)
            {
                int before = SelectedSlotIndex;
                if (blocks != null) blocks.SelectRecent(slotIndex);
                if (SelectedSlotIndex != before) InteractionLearning.Complete(Lesson.Belt);
                Refresh();
                return;
            }
            if (inventory == null || inventory.HotbarSlotCount <= 0)
                return;

            int clamped = Mathf.Clamp(slotIndex, 0, inventory.HotbarSlotCount - 1);

            if (clamped != SelectedSlotIndex) InteractionLearning.Complete(Lesson.Belt);
            localSelectedIndex = clamped;

            if (survivalSync != null)
                survivalSync.SetSelectedHotbarSlot(clamped);

            Refresh();
        }

        // ── Lifecycle ────────────────────────────────────────────────────────

        protected override void OnAwake() => BindFromScene();

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            BindWrist(root, ref allFound);
            strip = Require<VisualElement>(root, "bv-hotbar-strip", ref allFound);
            Label tooltip = Require<Label>(root, "bv-slot-name", ref allFound);
            SlotNames.Bind(tooltip, SlotName, floatingRoot: Root);

            for (int i = 0; i < SlotCount; i++)
            {
                string prefix = $"bv-hotbar-slot-{i}";
                slots[i] = Require<VisualElement>(root, prefix, ref allFound);
                SlotNames.Add(slots[i]);
                slotIcons[i] = Require<VisualElement>(root, prefix + "-icon", ref allFound);
                slotCounts[i] = Require<Label>(root, prefix + "-count", ref allFound);
            }

            // Brand-new element instances: repaint from the bound inventory, not the cache.
            InvalidateRenderCache();
            Refresh();
            return allFound;
        }

        // One ClickEvent per slot, the same array-of-callbacks/Unregister-before-clear pattern
        // InventoryScreenController uses for its own slots — old callbacks are unregistered before
        // a rebuild so the registration balance cannot drift across re-attaches. Cycling still
        // arrives from Input Actions through SelectNext/SelectPrevious; this is the second, faster
        // path the report calls out ("Most selection should happen through controller Input
        // Actions", picking an arbitrary slot by ray is the on-demand case). The inventory
        // subscription is keyed on the sync instance in BindFromScene rather than on attach,
        // because it must survive the tree being rebuilt.
        string SlotName(int index)
        {
            if (Creative && blocks != null && index >= 0 && index < blocks.Recent.Count)
                return Blockiverse.Voxel.BlockRegistry.Default.Get(blocks.Recent[index]).Name;
            if (!hasHotbar || inventory == null || index >= inventory.HotbarSlotCount)
                return string.Empty;
            ItemStack stack = inventory.GetSlot(index);
            return !stack.IsEmpty && itemRegistry.TryGet(stack.ItemId, out ItemDefinition item)
                ? item.Name : string.Empty;
        }

        protected override void OnRegisterCallbacks()
        {
            tiles[0].clicked += FirstTile;
            tiles[1].clicked += SecondTile;
            tiles[2].clicked += MenuTile;
            for (int i = 0; i < SlotCount; i++)
            {
                if (slots[i] == null)
                    continue;

                int slotIndex = i;
                slotClickCallbacks[i] = _ =>
                {
                    if (MenuController != null && (!launcher.Open || !AcceptsInput)) return;
                    PlayFeedback(BlockiverseAudioCue.UiSlot);
                    SelectSlot(slotIndex);
                };
                slots[i].RegisterCallback(slotClickCallbacks[i]);
                slots[i].RegisterCallback<NavigationSubmitEvent>(OnSubmit);
            }
        }

        void OnSubmit(NavigationSubmitEvent evt)
        {
            int index = System.Array.IndexOf(slots, evt.currentTarget as VisualElement);
            if (index < 0 || !hasHotbar)
                return;
            SelectSlot(index);
            PlayFeedback(BlockiverseAudioCue.UiSlot);
            evt.StopPropagation();
        }

        protected override void OnUnregisterCallbacks()
        {
            if (tiles[0] != null) tiles[0].clicked -= FirstTile;
            if (tiles[1] != null) tiles[1].clicked -= SecondTile;
            if (tiles[2] != null) tiles[2].clicked -= MenuTile;
            for (int i = 0; i < SlotCount; i++)
            {
                if (slots[i] == null || slotClickCallbacks[i] == null)
                    continue;

                slots[i].UnregisterCallback(slotClickCallbacks[i]);
                slots[i].UnregisterCallback<NavigationSubmitEvent>(OnSubmit);
                slotClickCallbacks[i] = null;
            }
        }

        protected override void OnDetach()
        {
            Dismiss();
            popup = strip = null;

            for (int i = 0; i < SlotCount; i++)
            {
                slots[i] = null;
                slotIcons[i] = null;
                slotCounts[i] = null;
            }
        }

        protected override void OnShown()
        {
            BindFromScene();
            Refresh();
        }

        void OnDestroy() => UnbindSelectionAndInventory();

        void UnbindSelectionAndInventory()
        {
            if (survivalSync == null) return;
            survivalSync.RecipePin.PinnedRecipeChanged -= RefreshPin;
            survivalSync.LocalInventoryChanged -= OnLocalInventoryChanged;
            survivalSync.LocalHotbarSelectionChanged -= RefreshSelection;
        }

        // Re-run on every show so a replaced sync instance rebinds, mirroring the other screens'
        // BindFromScene. The subscription is stored against the exact instance it was made on, so a
        // later bind detaches the previous one instead of leaking it.
        void BindFromScene()
        {
            itemRegistry ??= ItemRegistry.Default;
            if (blocks == null) blocks = FindRigComponent<CreativeHotbar>();

            if (iconLibrary == null)
                iconLibrary = FindRigComponent<BlockiverseItemIconLibrary>();

            MultiplayerSurvivalSync sync =
                FindNetworkComponent<MultiplayerSurvivalSync>();

            if (!ReferenceEquals(sync, survivalSync))
            {
                UnbindSelectionAndInventory();
                survivalSync = sync;

                if (survivalSync != null)
                {
                    survivalSync.RecipePin.PinnedRecipeChanged += RefreshPin;
                    survivalSync.LocalInventoryChanged += OnLocalInventoryChanged;
                    survivalSync.LocalHotbarSelectionChanged += RefreshSelection;
                }
            }

            if (survivalSync != null)
                inventory = survivalSync.LocalInventory;

            InvalidateRenderCache();
        }

        void OnLocalInventoryChanged()
        {
            // The sync can REPLACE its inventory instance (an explicit Configure, or a host
            // snapshot adopting a restored save). Rebinding rather than trusting the captured
            // reference is what stops the strip rendering an inventory nothing writes to any more.
            if (survivalSync != null && !ReferenceEquals(inventory, survivalSync.LocalInventory))
            {
                inventory = survivalSync.LocalInventory;
                InvalidateRenderCache();
            }

            Refresh();
        }

        // ── Render ───────────────────────────────────────────────────────────

        public void Refresh()
        {
            if (slots[0] == null)
                return;

            hasHotbar = Creative ? blocks != null : inventory != null && inventory.HotbarSlotCount > 0;
            strip?.EnableInClassList(StripHiddenClass, !hasHotbar);
            RefreshInputCollider();
            RefreshPin();
            if (Creative && hasHotbar)
            {
                RefreshBlocks();
                return;
            }
            if (!hasHotbar)
            {
                SlotNames.Clear();
                return;
            }

            for (int i = 0; i < SlotCount; i++)
            {
                slots[i]?.SetEnabled(i < inventory.HotbarSlotCount);
                ItemStack stack = i < inventory.HotbarSlotCount
                    ? inventory.GetSlot(i)
                    : ItemStack.Empty;

                if (lastValid[i] && lastStacks[i].Equals(stack))
                    continue;

                lastStacks[i] = stack;
                lastValid[i] = true;
                ApplySlot(i, stack);
            }

            RefreshSelection();
            SlotNames.Refresh();
        }

        void RefreshSelection()
        {
            if (slots[0] == null) return;
            int selected = SelectedSlotIndex;

            if (selected == lastSelectedRendered)
                return;

            if (lastSelectedRendered >= 0 && lastSelectedRendered < SlotCount)
                slots[lastSelectedRendered]?.RemoveFromClassList(SelectedClass);

            if (selected >= 0 && selected < SlotCount)
                slots[selected]?.AddToClassList(SelectedClass);

            lastSelectedRendered = selected;
        }

        void ApplySlot(int index, ItemStack stack)
        {
            bool empty = stack.IsEmpty;

            slots[index]?.EnableInClassList(OccupiedClass, !empty);

            JournalItemArt.Apply(slotIcons[index], JournalItemArt.Resolve(iconLibrary, stack.ItemId));

            Label count = slotCounts[index];

            if (count == null)
                return;

            // A count of 1 is not drawn: ten slots each announcing "1" is noise, and the icon
            // already says the slot is occupied. The number only matters once it is a quantity.
            bool showCount = !empty && stack.Count > 1;

            if (showCount)
                count.text = UiText.Format(HotbarKeys.SlotCount, stack.Count);

            count.EnableInClassList(CountHiddenClass, !showCount);
        }

        void InvalidateRenderCache()
        {
            for (int i = 0; i < lastValid.Length; i++)
                lastValid[i] = false;

            if (lastSelectedRendered >= 0 && lastSelectedRendered < SlotCount)
                slots[lastSelectedRendered]?.RemoveFromClassList(SelectedClass);
            lastSelectedRendered = int.MinValue;
        }

        void PlayFeedback(BlockiverseAudioCue cue)
        {
            PlayUiFeedback(cue);
        }

        static class HotbarKeys
        {
            // Reuses the inventory's existing stack-count entry rather than adding a parallel one:
            // it is the same quantity in the same visual role, and two keys would be two things to
            // keep in sync for no gain.
            public const string SlotCount = "ui.common.stack_count";
        }
    }
}
