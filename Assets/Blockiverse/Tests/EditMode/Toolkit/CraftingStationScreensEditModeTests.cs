using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    public sealed class CraftingScreenEditModeTests
    {
        const string DocumentPath = "Assets/Blockiverse/UI/Documents/CraftingScreen.uxml";

        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        CraftingScreenController CreateAttachedController(out VisualElement root)
        {
            var gameObject = new GameObject("Crafting Screen Under Test");
            objectsToDestroy.Add(gameObject);
            CraftingScreenController controller = gameObject.AddComponent<CraftingScreenController>();

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DocumentPath);
            Assert.That(tree, Is.Not.Null, $"Document failed to load: {DocumentPath}");

            root = tree.Instantiate();
            controller.AttachForTest(root);
            return controller;
        }

        [Test]
        public void AttachBindsEveryElementAndAnEmptyTreeRefusesToBind()
        {
            CraftingScreenController controller = CreateAttachedController(out _);

            Assert.That(controller.IsBound, Is.True,
                "Every named element in CraftingScreen.uxml must resolve.");
            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1),
                "Attach must leave exactly one callback registration.");

            // Negative control: a controller that returned true from OnAttach without
            // querying anything would also 'pass' the real document — it must fail here.
            bool previous = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var strayObject = new GameObject("Empty Tree Control");
                objectsToDestroy.Add(strayObject);
                CraftingScreenController stray = strayObject.AddComponent<CraftingScreenController>();
                stray.AttachForTest(new VisualElement());
                Assert.That(stray.IsBound, Is.False,
                    "An empty tree has none of the screen's elements; IsBound must be false.");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = previous;
            }
        }

        [Test]
        public void EmptyFiltersExplainTheNextActionAndShowAllKeepsSelections()
        {
            var screen = CreateAttachedController(out var root);
            screen.Bind(CraftingRecipeBook.Default, new Inventory());
            var help = root.Q("bv-craft-help");
            var message = root.Q<Label>("bv-empty-recipes");
            Assert.That(help.style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(message.text, Does.Contain("materials"));
            Assert.That(root.Q<Button>("bv-show-all"), Is.Not.Null);
            screen.Filter(CraftingStation.MendBench, true);
            Assert.That(message.text, Does.Contain("filter"));
            screen.ShowAll();
            Assert.That(help.style.display.value, Is.EqualTo(DisplayStyle.None));
            Assert.That(screen.VisibleRecipes, Has.Count.EqualTo(CraftingRecipeBook.Default.All.Count));
            screen.TogglePin(ItemId.WorkPlank);
            Assert.That(screen.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.False);
            screen.ShowAll();
            Assert.That(screen.VisibleRecipes[0].Output.ItemId, Is.EqualTo(ItemId.WorkPlank));
        }

        [Test]
        public void CanMakeNowFindsARecipeWithoutAnyPagingAndShowsAllRecipesOnRequest()
        {
            var controller = CreateAttachedController(out var root);
            var inventory = new Inventory();
            inventory.SetSlot(0, new ItemStack(ItemId.WorkPlank, 8));
            inventory.SetSlot(1, new ItemStack(ItemId.FiberCord, 2));
            var book = CraftingRecipeBook.Default;
            controller.Bind(book, inventory);
            Assert.That(root.Q<Label>("bv-crafting-status").text, Is.EqualTo("Ready"));
            Assert.That(root.Q("bv-page-next"), Is.Null);
            Assert.That(root.Q<ListView>("bv-recipes"), Is.Not.Null);
            var rows = controller.VisibleRecipes;
            Assert.That(rows.Any(r => r.Output.ItemId == ItemId.BuildTable), Is.True);
            Assert.That(rows.All(r => controller.CanCraft(r.Output.ItemId)), Is.True);
            int ready = rows.Count;
            controller.Filter(null, false);
            Assert.That(rows.Count, Is.EqualTo(book.All.Count));
            Assert.That(rows.Take(ready).All(r => controller.CanCraft(r.Output.ItemId)), Is.True);
            Assert.That(rows.Skip(ready).Any(r => controller.CanCraft(r.Output.ItemId)), Is.False);
            Assert.That(controller.TryCraftByOutput(ItemId.BuildTable).Succeeded, Is.True);
            Assert.That(inventory.CountOf(ItemId.BuildTable), Is.EqualTo(1));
        }

        [Test]
        public void FiltersCoverTheBookAndTimedRecipesStayReferenceOnly()
        {
            var controller = CreateAttachedController(out var root);
            var book = CraftingRecipeBook.Default;
            controller.Bind(book, new Inventory());
            Assert.That(root.Query<Button>(className: "craft-category").ToList(), Has.Count.EqualTo(7));
            var visited = new HashSet<ItemId>();
            foreach (var station in book.All.Select(r => r.RequiredStation).Distinct())
            {
                controller.Filter(station, false);
                foreach (var recipe in controller.VisibleRecipes)
                {
                    Assert.That(recipe.RequiredStation, Is.EqualTo(station));
                    Assert.That(visited.Add(recipe.Output.ItemId), Is.True);
                }
            }
            Assert.That(visited.Count, Is.EqualTo(book.All.Count));
            controller.SetAvailableStations(CraftingStationSet.Of(CraftingStation.ClayKiln));
            Assert.That(controller.CanCraft(ItemId.FiredBrick), Is.False);
            controller.TogglePin(ItemId.FiredBrick);
            controller.Filter(CraftingStation.None, true);
            Assert.That(controller.VisibleRecipes[0].Output.ItemId, Is.EqualTo(ItemId.FiredBrick));
        }

        [Test]
        public void RepairFollowsTheBeltAndDoesNotConsumeMaterialsDuringPreview()
        {
            var controller = CreateAttachedController(out var root);
            var bag = new Inventory();
            var tool = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe).WithDurability(5);
            var material = MendBenchRepair.RepairMaterialForTier(ItemRegistry.Default.Get(tool.ItemId).ToolTier);
            bag.SetSlot(0, tool);
            bag.SetSlot(12, new ItemStack(material, 1));
            controller.Bind(CraftingRecipeBook.Default, bag);
            Assert.That(root.Q("bv-repair-row").style.display.value, Is.EqualTo(DisplayStyle.None));
            controller.SetAvailableStations(CraftingStationSet.Of(CraftingStation.MendBench));
            Assert.That(root.Q("bv-repair-row").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(root.Q<Button>("bv-repair").enabledSelf, Is.True);
            Assert.That(bag.CountOf(material), Is.EqualTo(1));
            Assert.That(controller.TryRepairHeldTool(), Is.True);
            Assert.That(bag.GetSlot(0).Durability, Is.GreaterThan(5));
            Assert.That(bag.CountOf(material), Is.Zero);
            Assert.That(root.Q<Button>("bv-repair").enabledSelf, Is.False);
        }

        [Test]
        public void RecipeRowAndDetailAgreeWhenOnlyTheConsumedStackCanMakeRoom()
        {
            var screen = CreateAttachedController(out VisualElement root);
            ItemRegistry registry = ItemRegistry.CreateDefault();
            Inventory inventory = new(registry);
            for (int i = 1; i < inventory.SlotCount; i++)
                inventory.SetSlot(i, new ItemStack(ItemId.Graystone, 1));
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 2));
            screen.Bind(CraftingRecipeBook.CreateDefault(registry), inventory, registry, CraftingStation.None);
            Assert.That(screen.CanCraft(ItemId.WorkPlank), Is.False);
            Assert.That(inventory.GetSlot(0).Count, Is.EqualTo(2), "Preview spent materials.");
            Assert.That(screen.VisibleRecipes.Any(r => r.Output.ItemId == ItemId.WorkPlank), Is.False);

            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            screen.Refresh();
            Assert.That(screen.VisibleRecipes.Any(r => r.Output.ItemId == ItemId.WorkPlank), Is.True);
            Assert.That(screen.CanCraft(ItemId.WorkPlank), Is.True);
            Assert.That(inventory.GetSlot(0).Count, Is.EqualTo(1));
        }

        [Test]
        public void FilteringClearsReceiptsWithoutLosingThePin()
        {
            var controller = CreateAttachedController(out VisualElement root);
            var inventory = new Inventory(ItemRegistry.Default);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            controller.Bind(CraftingRecipeBook.Default, inventory);
            var receipt = root.Q<Label>("bv-crafting-status");
            controller.TogglePin(ItemId.Glowwick);
            Assert.That(controller.VisibleRecipes[0].Output.ItemId, Is.EqualTo(ItemId.Glowwick));
            Assert.That(controller.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.True);
            Assert.That(receipt.ClassListContains("hs-status--confirmed"), Is.True);
            controller.Filter(CraftingStation.BuildTable, false);
            Assert.That(receipt.text, Is.Empty);
            Assert.That(receipt.ClassListContains("hs-status--confirmed"), Is.False);
            Assert.That(controller.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.False);
            Assert.That(receipt.ClassListContains("hs-status--refused"), Is.True);
            controller.Filter(null, true);
            Assert.That(receipt.text, Is.Empty);
            Assert.That(receipt.ClassListContains("hs-status--refused"), Is.False);
            Assert.That(controller.VisibleRecipes[0].Output.ItemId, Is.EqualTo(ItemId.Glowwick));
            Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.EqualTo(6));
        }

        [Test]
        public void CraftRefusedBeforeRecipeEvaluationPreservesTheCommandReasonAndPin()
        {
            var controller = CreateAttachedController(out var root);
            var owner = new GameObject("Creative world after a mode change");
            objectsToDestroy.Add(owner);
            owner.SetActive(false);
            var world = owner.AddComponent<CreativeWorldManager>();
            world.SetGameMode(WorldGameMode.Creative);
            var sync = owner.AddComponent<MultiplayerSurvivalSync>();
            sync.Configure(null, null, world);
            sync.AcceptWorldMode();
            var inventory = sync.LocalInventory;
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            controller.ConfigureSurvivalSync(sync);
            controller.Bind(CraftingRecipeBook.Default, inventory);
            sync.RecipePin.Pin(ItemId.WorkPlank);
            int changes = 0;
            controller.CraftingChanged += () => changes++;

            var result = controller.TryCraftByOutput(ItemId.WorkPlank);

            Assert.That(sync.LastCommandResult.FailureReason, Is.EqualTo(SurvivalCommandFailureReason.GameModeRejected));
            Assert.That(result.Succeeded, Is.False);
            Assert.That(result.FailureReason, Is.EqualTo(CraftingFailureReason.CommandRejected));
            Assert.That(result.FailedItemId, Is.EqualTo(ItemId.WorkPlank));
            Assert.That(root.Q<Label>("bv-crafting-status").text, Does.Contain(UiText.Get("ui.refused.game_mode_rejected")));
            Assert.That(changes, Is.Zero);
            Assert.That(sync.RecipePin.HasPin, Is.True);
            Assert.That(inventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1));
            Assert.That(inventory.CountOf(ItemId.WorkPlank), Is.Zero);
        }

        // Matrix §4 item 2 through a real (offline) MultiplayerSurvivalSync: the host path
        // resolves immediately, so Accepted mutates the authoritative inventory and raises
        // CraftingChanged; a host rejection raises nothing and reports the failure. The
        // pending outcome (sentToHost) needs a live client-only network session and is not
        // reachable in EditMode — its acceptedOrPending mapping is ported line-for-line from
        // the uGUI panel.
        [Test]
        public void AuthoritativeCraftRaisesTheDomainEventOnlyOnAccepted()
        {
            CraftingScreenController controller = CreateAttachedController(out VisualElement root);
            ItemRegistry registry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(registry);

            var syncObject = new GameObject("Survival Sync Under Test");
            objectsToDestroy.Add(syncObject);
            MultiplayerSurvivalSync sync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            sync.Configure(null, null, null, registry, recipeBook);

            Inventory inventory = sync.LocalInventory;
            inventory.SetSlot(0, new ItemStack(ItemId.WorkPlank, 8));
            inventory.SetSlot(1, new ItemStack(ItemId.FiberCord, 2));

            controller.ConfigureSurvivalSync(sync);
            controller.Bind(recipeBook, inventory, registry, CraftingStation.None);

            int craftingChangedCount = 0;
            controller.CraftingChanged += () => craftingChangedCount++;

            CraftingResult accepted = controller.TryCraftByOutput(ItemId.BuildTable);

            Assert.That(accepted.Succeeded, Is.True);
            Assert.That(craftingChangedCount, Is.EqualTo(1));
            Assert.That(inventory.CountOf(ItemId.BuildTable), Is.EqualTo(1),
                "The accepted command must have mutated the sync's authoritative inventory.");
            Label status = root.Q<Label>("bv-crafting-status");
            Assert.That(status.text, Is.EqualTo("Crafted Build Table x1"));
            Assert.That(status.ClassListContains("hs-status--confirmed"), Is.True);

            // Storage Crate requires the Build Table station; with no station in reach the
            // screen claims None (never a substitute) and the host rejects MissingStation.
            CraftingResult rejected = controller.TryCraftByOutput(ItemId.StorageCrate);

            Assert.That(rejected.Succeeded, Is.False);
            Assert.That(rejected.FailureReason, Is.EqualTo(CraftingFailureReason.MissingStation));
            Assert.That(craftingChangedCount, Is.EqualTo(1),
                "A rejected command must not raise the domain event.");
            Assert.That(status.text, Is.EqualTo("Cannot craft Storage Crate: Missing Station"));
            Assert.That(status.ClassListContains("hs-status--refused"), Is.True);
            Assert.That(status.ClassListContains("hs-status--confirmed"), Is.False);
        }
    }

    // Matrix row 20: the station screen mirrors a SmeltingStationModel and exposes the
    // IsOpenAt/CloseView seam BlockiverseMenuController drives when the backing station block
    // is removed (the frontend half of StationPanelClosesWhenOpenStationIsRemoved; the
    // controller half is covered by MenuFrontendSeamEditModeTests).
    public sealed class StationScreenEditModeTests
    {
        const string DocumentPath = "Assets/Blockiverse/UI/Documents/StationScreen.uxml";

        [Test]
        public void WellsComeFromTimedIngredientsAndFuelsForTheCurrentStation()
        {
            const CraftingStation kiln = CraftingStation.ClayKiln, forge = CraftingStation.BellowsForge;
            Assert.That(StationTransfer.Destinations(kiln, ItemId.ResinKnot), Is.EqualTo(StationWell.Either));
            Assert.That(StationTransfer.Destinations(forge, ItemId.Embercoal), Is.EqualTo(StationWell.Either));
            Assert.That(StationTransfer.Destinations(kiln, ItemId.Embercoal), Is.EqualTo(StationWell.Fuel));
            Assert.That(StationTransfer.Destinations(forge, ItemId.ResinKnot), Is.EqualTo(StationWell.Fuel));
            Assert.That(StationTransfer.Destinations(forge, ItemId.RawRustcore), Is.EqualTo(StationWell.Input));
            Assert.That(StationTransfer.Destinations(kiln, ItemId.RawRustcore), Is.EqualTo(StationWell.None));
            Assert.That(StationTransfer.Destinations(kiln, ItemId.None), Is.EqualTo(StationWell.None));
            Assert.That(StationTransfer.Destinations(kiln, ItemId.FlintPickaxe), Is.EqualTo(StationWell.None));
            Assert.That(StationTransfer.Destinations(CraftingStation.BuildTable, ItemId.WorkPlank), Is.EqualTo(StationWell.None));
            foreach (var recipe in CraftingRecipeBook.Default.All)
            {
                if (recipe.TimeTicks <= 0) continue;
                foreach (var ingredient in recipe.AggregatedIngredients)
                    Assert.That(StationTransfer.Destinations(recipe.RequiredStation, ingredient.ItemId) & StationWell.Input,
                        Is.EqualTo(StationWell.Input), ingredient.ItemId.Value);
            }
        }

        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        StationScreenController CreateAttachedController(out VisualElement root)
        {
            var gameObject = new GameObject("Station Screen Under Test");
            objectsToDestroy.Add(gameObject);
            StationScreenController controller = gameObject.AddComponent<StationScreenController>();

            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DocumentPath);
            Assert.That(tree, Is.Not.Null, $"Document failed to load: {DocumentPath}");

            root = tree.Instantiate();
            controller.AttachForTest(root);
            return controller;
        }

        [Test]
        public void AttachBindsEveryElementAndAnEmptyTreeRefusesToBind()
        {
            StationScreenController controller = CreateAttachedController(out VisualElement root);

            Assert.That(controller.IsBound, Is.True,
                "Every named element in StationScreen.uxml must resolve.");
            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1));
            Assert.That(controller.IsOpen, Is.False);
            Assert.That(root.Q<Label>("bv-station-title").text, Is.EqualTo("Station"),
                "The never-opened default title renders through UiText — blank means OnAttach did nothing.");

            bool previous = LogAssert.ignoreFailingMessages;
            LogAssert.ignoreFailingMessages = true;
            try
            {
                var strayObject = new GameObject("Empty Tree Control");
                objectsToDestroy.Add(strayObject);
                StationScreenController stray = strayObject.AddComponent<StationScreenController>();
                stray.AttachForTest(new VisualElement());
                Assert.That(stray.IsBound, Is.False,
                    "An empty tree has none of the screen's elements; IsBound must be false.");
            }
            finally
            {
                LogAssert.ignoreFailingMessages = previous;
            }
        }

        [Test]
        public void OpenRendersTheBoundModelAndScopesIsOpenAtToThePosition()
        {
            StationScreenController controller = CreateAttachedController(out VisualElement root);
            ItemRegistry registry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(registry);
            var model = new SmeltingStationModel(CraftingStation.ClayKiln, 2, recipeBook, registry);
            Assert.That(model.TryDepositInput(new ItemStack(ItemId.ClayLump, 2)), Is.True);
            var position = new BlockPosition(2, 1, 2);

            controller.ConfigureItemRegistry(registry);
            Assert.That(controller.IsOpenAt(position), Is.False,
                "Positive control: nothing is open before Open.");

            controller.Open(model, position);

            Assert.That(controller.IsOpen, Is.True);
            Assert.That(controller.OpenPosition, Is.EqualTo(position));
            Assert.That(controller.IsOpenAt(position), Is.True);
            Assert.That(controller.IsOpenAt(new BlockPosition(9, 3, 9)), Is.False,
                "Removing a DIFFERENT station block must not read as this screen's station.");

            Assert.That(root.Q<Label>("bv-station-title").text, Is.EqualTo("Clay Kiln"));
            Assert.That(root.Q<Label>("bv-station-input-1-label").text, Is.EqualTo("x2"));
            Assert.That(root.Q<Label>("bv-station-input-2-label").text, Is.Empty);
            Assert.That(root.Q<Button>("bv-station-input-2").style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(root.Q<Button>("bv-station-input-3").style.display.value, Is.EqualTo(DisplayStyle.None),
                "The third input is only available at the forge.");
            Assert.That(root.Q<Label>("bv-station-fuel-label").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-station-output-label").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-slot-name").text, Is.Empty);
            Assert.That(root.Q<Label>("bv-station-status").text, Is.EqualTo("Idle"));

            VisualElement progress = root.Q("bv-station-progress");
            Assert.That(progress.pickingMode, Is.EqualTo(PickingMode.Ignore));
            Assert.That(progress.style.width.value.value, Is.Zero);
            Assert.That(root.Q<Label>("bv-station-progress-label").text, Is.EqualTo("No fuel"));

            controller.Open(model, position, "Old Kiln");
            Assert.That(root.Q<Label>("bv-station-title").text, Is.EqualTo("Old Kiln"),
                "An explicit display title overrides the station-type name, like the uGUI Open.");
        }

        [Test]
        public void CloseViewClosesTheOpenStation()
        {
            StationScreenController controller = CreateAttachedController(out _);
            ItemRegistry registry = ItemRegistry.CreateDefault();
            var model = new SmeltingStationModel(CraftingStation.ClayKiln, 1, itemRegistry: registry);
            var position = new BlockPosition(2, 1, 2);

            controller.ConfigureItemRegistry(registry);
            controller.Open(model, position);
            Assert.That(controller.IsOpen, Is.True, "Positive control: CloseView must have something to close.");

            controller.CloseView();

            Assert.That(controller.IsOpen, Is.False);
            Assert.That(controller.IsOpenAt(position), Is.False,
                "After the close-on-removed path runs, the same position no longer reads as open.");
        }
    }
}
