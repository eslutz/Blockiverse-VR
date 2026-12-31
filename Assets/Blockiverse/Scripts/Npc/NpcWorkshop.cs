using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using I = Blockiverse.Survival.ItemId;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Npc
{
    [Serializable]
    public struct NpcStock
    {
        public string item;
        public int count, durability;
    }

    [Serializable]
    public struct NpcWorkshopState
    {
        public NpcStock[] stock;
        public int deliveryDay, completed, progress;
        public bool handedOff, checkedPath, greetedKate;
        public string firing;

        public NpcWorkshopState Copy()
        {
            var result = this;
            if (stock != null) result.stock = (NpcStock[])stock.Clone();
            return result;
        }

        internal bool Valid(NpcKind kind, int day)
        {
            // An absent kit is the pre-workshop snapshot shape. On an active
            // shift only the exact loaded kiln batch can resume without fuel.
            if ((checkedPath || greetedKate) && (kind != K.Nell || stock == null || stock.Length == 0)) return false;
            if (stock == null || stock.Length == 0)
                return deliveryDay == 0 && completed == 0 && progress == 0 && !handedOff && string.IsNullOrEmpty(firing);
            if (!kind.Named() && !kind.Worker() || stock.Length > NpcWorkshop.Capacity ||
                deliveryDay < 0 || deliveryDay > day || completed < 0 || completed > 2 || progress < 0) return false;
            foreach (var slot in stock)
            {
                if (!NpcJobs.Items.TryGetByCanonicalId(slot.item, out var def) || def.CanonicalId != slot.item ||
                    slot.count < 1 || slot.count > def.MaxStackSize || slot.durability < 0 ||
                    slot.durability > def.MaxDurability || def.MaxDurability > 0 && slot.durability == 0) return false;
            }
            if (string.IsNullOrEmpty(firing)) return progress < (kind == K.Clara ? 1 : NpcWorkshop.WorkTicks);
            return kind == K.Clara && completed < 2 &&
                (firing == I.GlassShard.Value || firing == I.ClearpaneGlass.Value) &&
                progress < CraftingRecipeBook.Default.GetByOutput(new I(firing)).TimeTicks;
        }
    }

    // Host-owned, separate from the player's containers and furnace slots.
    // A kiln load always contains exactly one recipe's ingredients. While the
    // load is in progress its inputs and fuel are absent from the loose stock.
    internal sealed class NpcWorkshop
    {
        public const int Capacity = 16;
        // Hands-on time for one batch at a station, about 20 seconds. The kiln
        // keeps its recipe's own firing time instead.
        public const int WorkTicks = 400;
        int handWork;
        public readonly NpcJobs.Job Job;
        public readonly Inventory Stock = new(NpcJobs.Items, Capacity, 0);
        readonly K kind;
        readonly SmeltingStationModel kiln;
        int deliveryDay;
        public int Completed { get; private set; }
        public bool HandedOff { get; private set; }
        public bool CheckedPath, GreetedKate;
        // Only completed rounds travel with a saved batch. Routes, claims and
        // pending retries must be evaluated against the live world on load.
        public string Duty, WorkerBlocker;
        public long RetryWork;
        public int FailedSide;
        public bool SkipInspection;
        // Nell is on her lantern round, and a blocked entrance forced a detour.
        public bool CheckingLights, Detouring;
        public long LastWork = -1;
        // Transient maintenance route. Re-acquire on load from the lamp's
        // saved fuel and the same tender's saved workshop supplies.
        public WorldGen.WorldSites.Site District;
        public BlockPosition? Lamp, FailedLamp;
        public BlockPosition ServiceStand;
        public long NextInspection, SkipUntil, FinishRefill, WalkUntil;
        public byte RefuelElapsed;
        public bool Firing => kiln?.IsActive == true;

        public NpcWorkshop(K kind, int day, NpcWorkshopState saved)
        {
            this.kind = kind;
            Job = NpcJobs.For(kind);
            if (kind == K.Clara)
                kiln = new SmeltingStationModel(CraftingStation.ClayKiln,
                    SmeltingStationModel.InputSlotCountFor(CraftingStation.ClayKiln));

            if (saved.stock == null || saved.stock.Length == 0)
            {
                foreach (var item in Job.Kit) Stock.TryAddAll(NpcJobs.Items.CreateItemStack(item));
                if (kind == K.Pondkeeper) Stock.TryAddAll(new ItemStack(I.PondBasket, 1));
                Supply(day);
                return;
            }
            int index = 0;
            foreach (var stack in saved.stock)
                Stock.SetSlot(index++, new ItemStack(new I(stack.item), stack.count).WithDurability(stack.durability));
            deliveryDay = saved.deliveryDay;
            Completed = saved.completed;
            HandedOff = saved.handedOff;
            CheckedPath = saved.checkedPath;
            GreetedKate = saved.greetedKate;
            if (kind != K.Clara) handWork = saved.progress;
            if (string.IsNullOrEmpty(saved.firing)) return;
            var recipe = CraftingRecipeBook.Default.GetByOutput(new I(saved.firing));
            var inputs = new ItemStack[kiln.InputSlotCount];
            for (int i = 0; i < recipe.AggregatedIngredients.Count; i++) inputs[i] = recipe.AggregatedIngredients[i];
            kiln.ApplyHostSnapshot(inputs, default, default, recipe, saved.progress);
        }

        public NpcWorkshopState Save()
        {
            int count = 0;
            for (int i = 0; i < Capacity; i++) if (!Stock.GetSlot(i).IsEmpty) count++;
            var slots = new NpcStock[count];
            int index = 0;
            for (int i = 0; i < Capacity; i++)
            {
                var s = Stock.GetSlot(i);
                if (!s.IsEmpty)
                    slots[index++] = new NpcStock { item = s.ItemId.Value, count = s.Count, durability = s.Durability };
            }
            return new NpcWorkshopState
            {
                stock = slots, deliveryDay = deliveryDay, completed = Completed, handedOff = HandedOff,
                checkedPath = CheckedPath, greetedKate = GreetedKate,
                firing = Firing ? kiln.ActiveRecipe.Output.ItemId.Value : string.Empty, progress = kiln?.ProgressTicks ?? handWork
            };
        }

        public bool Equipped()
        {
            foreach (var tool in Job.Kit) if (Stock.CountOf(tool) == 0) return false;
            return true;
        }

        // Dawn dispatch takes only the goods finished yesterday. The next
        // delivery tops up materials, never tools, final goods or trade bags.
        public void NewDay(int day)
        {
            if (day <= deliveryDay) return;
            if (Job.Product != null && Completed > 0)
            {
                void Ship(ItemStack item)
                {
                    int count = Math.Min(Stock.CountOf(item.ItemId), item.Count * Completed);
                    if (count > 0) Stock.Remove(item.ItemId, count);
                }
                Ship(Job.Product.Output);
                foreach (var extra in Job.Product.Byproducts) Ship(extra);
            }
            Supply(day);
        }

        void Supply(int day)
        {
            deliveryDay = day;
            Completed = 0;
            HandedOff = false;
            CheckedPath = GreetedKate = false;
            RetryWork = 0;
            FailedSide = 0;
            SkipInspection = CheckingLights = Detouring = false;
            Duty = WorkerBlocker = null;
            LastWork = -1;
            handWork = 0;
            void Fill(I id, int amount)
            {
                int missing = amount - Stock.CountOf(id);
                if (missing > 0) Stock.TryAddAll(new ItemStack(id, missing));
            }
            if (kind == K.Bram)
            {
                var pick = NpcJobs.Items.Get(I.FlintPickaxe);
                int slot = Stock.FindFirstSlot(pick.Id);
                if (slot < 0 || Stock.GetSlot(slot).Durability == pick.MaxDurability)
                {
                    // The crew exchanges a repaired pick for the next worn one.
                    var worn = new ItemStack(pick.Id, 1).WithDurability(
                        pick.MaxDurability - 2 * MendBenchRepair.RepairAmount(pick.MaxDurability));
                    if (slot < 0) Stock.TryAddAll(worn);
                    else Stock.SetSlot(slot, worn);
                }
                Fill(MendBenchRepair.RepairMaterialForTier(pick.ToolTier), 2);
            }
            else if (kind == K.Clara)
            {
                var shards = CraftingRecipeBook.Default.GetByOutput(I.GlassShard);
                var pane = Job.Product;
                int loads = 0;
                foreach (var input in pane.AggregatedIngredients)
                    if (input.ItemId == I.GlassShard)
                        loads = (input.Count * 2 + shards.Output.Count - 1) / shards.Output.Count;
                    else Fill(input.ItemId, input.Count * 2);
                foreach (var input in shards.AggregatedIngredients) Fill(input.ItemId, input.Count * loads);
                Fill(I.Embercoal, loads * Fuel(shards) + 2 * Fuel(pane));
            }
            else if (Job.Product != null)
                foreach (var input in Job.Product.AggregatedIngredients) Fill(input.ItemId, input.Count * 2);

            if (kind == K.Caretaker) Fill(I.GrainBundle, 2);
            if (kind == K.Porter) Fill(I.WorkPlank, 8);
            if (kind == K.Salvager) Fill(I.InkrootStem, 1);
            if (kind == K.Lamptender)
            {
                Fill(I.Glowwick, 2);
                Fill(I.LanternOil, 32);
            }
        }

        static int Fuel(CraftingRecipe recipe) =>
            SmeltingModel.FuelUnitsRequired(recipe.TimeTicks, I.Embercoal, recipe.RequiredStation);

        public bool Deliver(NpcWorkshop to, I item, int count)
        {
            if (HandedOff || Stock.CountOf(item) < count || !to.Stock.TryAddAll(new ItemStack(item, count))) return false;
            Stock.Remove(item, count);
            HandedOff = true;
            return true;
        }

        public enum WorkOutcome { Working, NoSupplies, OutputFull }

        public WorkOutcome Work(CraftingStation station, int ticks) =>
            TryWork(station, ticks, out bool full) ? WorkOutcome.Working : full ? WorkOutcome.OutputFull : WorkOutcome.NoSupplies;

        bool TryWork(CraftingStation station, int ticks, out bool full)
        {
            full = false;
            if (Completed >= 2 || !Equipped()) return false;
            if (kind == K.Clara)
            {
                if (station != CraftingStation.ClayKiln || !Firing && !LoadKiln()) return false;
                var reserved = kiln.ActiveRecipe.Output;
                if (Stock.GetAvailableCapacity(reserved) < reserved.Count)
                {
                    full = true;
                    return false;
                }
                kiln.Tick(ticks);
                if (kiln.IsActive) return true;
                var output = kiln.CollectOutput();
                Stock.Add(output);
                if (output.ItemId == I.GlassShard) return true;
            }
            else
            {
                // Check the batch can finish before spending the time on it.
                if (!CanFinish(station)) return false;
                handWork += ticks;
                if (handWork < WorkTicks) return true;
                handWork = 0;
            }
            if (kind == K.Clara) { }
            else if (kind == K.Bram)
            {
                if (!MendBenchRepair.TryRepair(NpcJobs.Items, Stock, Stock.FindFirstSlot(I.FlintPickaxe), station).Succeeded)
                    return false;
            }
            else if (kind == K.Lamptender)
            {
                if (Stock.CountOf(I.Glowwick) == 0) return false;
            }
            else if (kind == K.Porter)
            {
                if (HandedOff || Stock.CountOf(I.WorkPlank) < 8) return false;
            }
            else if (Job.Product == null || !CraftingService.TryCraft(Stock, Job.Product, station).Succeeded)
                return false;
            Completed++;
            return true;
        }

        bool CanFinish(CraftingStation station) => kind switch
        {
            K.Bram => Stock.FindFirstSlot(I.FlintPickaxe) >= 0 &&
                Stock.CountOf(MendBenchRepair.RepairMaterialForTier(NpcJobs.Items.Get(I.FlintPickaxe).ToolTier)) > 0,
            K.Lamptender => Stock.CountOf(I.Glowwick) > 0,
            K.Porter => !HandedOff && Stock.CountOf(I.WorkPlank) >= 8,
            _ => Job.Product != null && CraftingService.Preview(Stock, Job.Product, station).Succeeded
        };

        bool LoadKiln()
        {
            var recipe = Job.Product;
            foreach (var input in recipe.AggregatedIngredients)
                if (input.ItemId == I.GlassShard && Stock.CountOf(I.GlassShard) < input.Count)
                    recipe = CraftingRecipeBook.Default.GetByOutput(I.GlassShard);
            var trial = Stock.Copy();
            int fuel = Fuel(recipe);
            if (!trial.Remove(I.Embercoal, fuel)) return false;
            foreach (var ingredient in recipe.AggregatedIngredients)
                if (!trial.Remove(ingredient.ItemId, ingredient.Count)) return false;
            if (trial.GetAvailableCapacity(recipe.Output) < recipe.Output.Count) return false;

            for (int i = 0; i < kiln.InputSlotCount; i++)
                kiln.SetInput(i, i < recipe.AggregatedIngredients.Count ? recipe.AggregatedIngredients[i] : default);
            kiln.SetFuel(new ItemStack(I.Embercoal, fuel));
            if (!kiln.TryChoose(recipe.Output.ItemId) || kiln.ActiveRecipe != recipe) return false;
            Stock.RestoreFrom(trial);
            return true;
        }
    }
}
