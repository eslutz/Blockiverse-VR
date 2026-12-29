using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Survival.GardenCatalog;
using B = Blockiverse.Voxel.BlockRegistry;
using K = Blockiverse.Survival.GardenKind;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        readonly Dictionary<BlockPosition, GardenPlot> beds = new();
        readonly HashSet<BlockPosition> stakes = new();
        readonly List<BlockPosition> uprooted = new();
        long nextBedTick;
        public IReadOnlyCollection<GardenPlot> Gardens => beds.Values;
        public bool HasBed(BlockPosition floor) => beds.ContainsKey(floor);
        public bool HasCover(BlockPosition floor, K kind) =>
            beds.TryGetValue(floor, out var plot) && plot.kind == kind && plot.stage >= 2;

        GardenPlot[] ExportBeds()
        {
            var result = new GardenPlot[beds.Count];
            int i = 0;
            foreach (var bed in beds.Values) result[i++] = bed.Copy();
            return result;
        }

        void Insert(GardenPlot bed)
        {
            beds.Add(bed.Floor, bed);
            if (bed.kind != K.WaterproofStakeLamp) return;
            stakes.Add(Up(bed.Floor));
            lightCache.Clear();
        }

        void RemoveBed(BlockPosition floor)
        {
            if (beds.Remove(floor, out var bed) && bed.kind == K.WaterproofStakeLamp)
            {
                stakes.Remove(Up(floor));
                lightCache.Clear();
            }
        }

        int StakeLight(BlockPosition cell, int light)
        {
            foreach (BlockPosition source in stakes)
            {
                int d = Distance2(source, cell);
                if (d >= LightSources.Stake.Radius * LightSources.Stake.Radius) continue;
                int value = LightSources.Stake.Gameplay((float)Math.Sqrt(d));
                if (value > light && nav.Clear(source, cell, true)) light = value;
            }
            return light;
        }

        bool RoomForFruit(BlockPosition p)
        {
            for (int side = 0; side < 4; side++)
            {
                var q = Offset(p, side == 0 ? 1 : side == 1 ? -1 : 0, 0, side == 2 ? 1 : side == 3 ? -1 : 0);
                if (beds.ContainsKey(q) || At(world, Up(q)) != B.Air) continue;
                if (At(world, q) == B.TendedSoil || NaturalSoil(At(world, q))) return true;
            }
            return false;
        }

        bool SuitableAt(GardenDefinition d, BlockPosition floor, bool wild)
        {
            int light = d.Plant ? LightAt(Up(floor)) : 0;
            return Suitable(world, floor, d, light, wild) &&
                (d.Kind != K.GoldcapSquash || RoomForFruit(floor));
        }

        // World changes never mint items. Keep drained beds dormant and remove a
        // detached plant before it can be collected from an unrelated substrate.
        bool Attached(GardenPlot plot) => Attached(plot, Get(plot.kind), At(world, plot.Floor));

        static bool Attached(GardenPlot plot, GardenDefinition def, BlockId floor)
        {
            if (def.Decoration)
                return B.Default.TryGet(floor, out var material) && material.IsSolid;
            return plot.wild && def.Group == GardenGroup.Soil ? NaturalSoil(floor) : def.Matches(floor);
        }

        void GrowBeds()
        {
            if (now < nextBedTick) return;
            nextBedTick = now + 20;
            uprooted.Clear();
            foreach (var plot in beds.Values)
            {
                // ADR 0013: a bed in an unloaded frontier column is paused, not uprooted. Its
                // substrate reads as air until the column returns.
                var p = plot.Floor;
                if (!world.Contains(p)) continue;
                var d = Get(plot.kind);
                if (!Attached(plot, d, world.GetBlock(p))) { uprooted.Add(p); continue; }
                if (plot.nextCheck > now || plot.stage >= Mature) continue;
                // Staggered, absolute checkpoints are saved, so reloading never
                // rerolls a failed stage or advances a crop in a drained bed.
                long due = plot.nextCheck;
                plot.nextCheck = now + world.GrowthIntervalTicks;
                if (!SuitableAt(d, p, plot.wild)) continue;
                double chance = d.Aquatic ? .76 : d.Kind == K.Brushbean && !FarmingService.HasFreshwaterNearby(world, p) ? .36 : .64;
                if (plot.compost || DeterministicHash.UnitRoll(world.Seed, p.X, p.Y, p.Z, (int)d.Kind, due) < chance)
                {
                    plot.stage++;
                    plot.compost = false;
                }
            }
            foreach (var p in uprooted) RemoveBed(p);
        }

        public void NearbyBeds(BlockPosition viewer, List<GardenView> output)
        {
            output.Clear();
            // Keep the nearest beds in a dense garden. No global owner data and
            // no allocations in the normal, unsaturated snapshot path.
            int maximum = 32 * 32, farthest = -1;
            foreach (var b in beds.Values)
            {
                var floor = b.Floor;
                int distance = Distance2(floor, viewer);
                if (distance > maximum || !Attached(b)) continue;
                var def = Get(b.kind);
                BlockId v = At(world, Up(floor));
                if (v != B.Air && !FluidBlocks.IsFluid(v)) continue;
                int depth = Depth(world, floor, v);
                bool dormant = def.Aquatic && (depth < def.MinDepth || depth > def.MaxDepth ||
                    v != (def.Group == GardenGroup.Brine ? B.Brine : B.Freshwater));
                var view = new GardenView(floor, b.kind, b.stage, (byte)Math.Min(depth, MaxDepth), b.destination,
                    (byte)((b.wild ? 1 : 0) | (b.pegged ? 2 : 0) | (b.compost ? 4 : 0) | (dormant ? 8 : 0)));
                if (farthest == -1) output.Add(view);
                else output[farthest] = view;
                if (output.Count != MaxVisible) continue;
                maximum = -1;
                for (int i = 0; i < output.Count; i++)
                {
                    int n = Distance2(viewer, output[i].Floor);
                    if (n > maximum) { maximum = n; farthest = i; }
                }
            }
        }

        public NpcResult Tend(NpcPlayer player, BlockPosition floor)
        {
            Inventory bag = player.Bag;
            int slot = player.EquippedSlot;
            if (bag == null || slot < 0 || slot >= bag.HotbarSlotCount || !world.Contains(floor) ||
                !world.Contains(Up(floor)) || !world.Contains(player.Feet) ||
                Distance2(player.Feet, floor) > 36 || !nav.Clear(Up(player.Feet), Up(floor)))
                return NpcResult.No("Move within reach of the bed.");
            var profile = Profile(player.Key);
            if (profile == null) return NpcResult.No("Wait for the journal.");
            ItemStack held = bag.GetSlot(slot);
            if (beds.TryGetValue(floor, out var plot))
            {
                if (!Attached(plot)) { RemoveBed(floor); return NpcResult.No("This bed has lost its anchor."); }
                return TendExisting(player, profile, plot, held);
            }
            if (held.ItemId == ItemId.GardenKit)
            {
                if (beds.Count + 3 > MaxBeds) return NpcResult.No("The garden is full.");
                var rows = new[] { K.Copperroot, K.Brushbean, K.Loomflax };
                int dx = Math.Abs(player.ForwardZ) >= Math.Abs(player.ForwardX) ? 1 : 0;
                for (int i = -1; i <= 1; i++)
                {
                    var at = Offset(floor, i * dx, 0, i * (1 - dx));
                    if (HasBed(at) || !SuitableAt(Get(rows[i + 1]), at, false) ||
                        Distance2(player.Feet, at) > 36 || !nav.Clear(Up(player.Feet), Up(at)))
                        return NpcResult.No("Aim at the center of three free, moist beds in sunlight.");
                }
                for (int i = -1; i <= 1; i++)
                {
                    var at = Offset(floor, i * dx, 0, i * (1 - dx));
                    Insert(new GardenPlot { x = at.X, y = at.Y, z = at.Z, kind = rows[i + 1],
                        nextCheck = now + world.GrowthIntervalTicks });
                }
                bag.SetSlot(slot, held.WithCount(held.Count - 1));
                return NpcResult.Yes("Three beds planted.", true);
            }
            if (!TryStock(held.ItemId, out K kind)) return NpcResult.No("Select a cutting, seed, or marker first.");
            if (beds.Count >= MaxBeds) return NpcResult.No("The garden is full.");
            var def = Get(kind);
            if (!SuitableAt(def, floor, false))
                return NpcResult.No(def.Decoration ? "Choose a clear anchor." :
                    "Check the ground, water depth, light and growing space in the Field Journal.");
            var fresh = new GardenPlot
            {
                x = floor.X, y = floor.Y, z = floor.Z, kind = kind,
                plantedBy = kind == K.BrookRibbon ? player.Key : null,
                stage = (byte)(def.Plant ? 0 : Mature),
                nextCheck = now + world.GrowthIntervalTicks
            };
            if (kind == K.RouteBoard && !NextDestination(profile, fresh))
                return NpcResult.No("Meet a resident to learn a route first.");
            Insert(fresh);
            bag.SetSlot(slot, held.WithCount(held.Count - 1));
            if (kind == K.BrookRibbon)
            {
                profile.gardenProgress |= 2;
                ProfileChanged?.Invoke(profile.key);
            }
            return NpcResult.Yes(def.Plant ? "Rooted. Give it time to grow." : "Marker set.", true);
        }

        static bool NextDestination(NpcProfile profile, GardenPlot plot)
        {
            for (int i = 0; i < NpcCatalog.PeopleCount; i++)
            {
                int index = (plot.destination + i) % NpcCatalog.PeopleCount;
                NpcKind resident = NpcCatalog.Residents[index];
                if ((profile.seen & (1UL << (int)resident)) == 0) continue;
                plot.destination = (byte)(index + 1);
                return true;
            }
            return false;
        }

        NpcResult TendExisting(NpcPlayer player, NpcProfile profile, GardenPlot plot, ItemStack held)
        {
            var d = Get(plot.kind);
            var bag = player.Bag;
            int slot = player.EquippedSlot;
            if (d.Plant && held.ItemId == ItemId.GardenCompost)
            {
                if (plot.compost || plot.stage >= Mature) return NpcResult.No("No more compost this stage.");
                plot.compost = true;
                bag.SetSlot(slot, held.WithCount(held.Count - 1));
                return NpcResult.Yes("Compost applied.", true);
            }
            if (d.Plant && held.ItemId == ItemId.PlantingPeg && !plot.pegged)
            {
                bag.SetSlot(slot, held.WithCount(held.Count - 1));
                plot.pegged = true;
                return NpcResult.Yes("Bed marked.", true);
            }
            // A second placement attempt must never uproot or harvest what
            // the player just planted, including a previously pegged bed.
            if (!held.IsEmpty && Special(held.ItemId))
                return NpcResult.No("This spot is already in use. Choose another anchor.");
            if (plot.kind == K.RouteBoard && held.IsEmpty)
            {
                if (!NextDestination(profile, plot)) return NpcResult.No("No known routes yet.");
                return NpcResult.Yes("Route to " + NpcCatalog.Get(NpcCatalog.Residents[plot.destination - 1]).Name);
            }
            ItemRegistry.Default.TryGet(held.ItemId, out var item);
            var tool = item?.ToolClass ?? HarvestToolKind.Hand;
            if (plot.pegged && tool == HarvestToolKind.Mallet)
            {
                if (!bag.TryAddAll(new ItemStack(ItemId.PlantingPeg, 1))) return NpcResult.No("Make room for the peg.");
                plot.pegged = false;
                return NpcResult.Yes("Marker recovered.", true);
            }
            if (d.Decoration && !(held.IsEmpty || tool == HarvestToolKind.Mallet) ||
                d.Tool != HarvestToolKind.Hand && (tool != d.Tool || item.ToolTier < d.Tier))
                return NpcResult.No(d.Decoration ? "Use a mallet to lift the marker." : "Use " + d.Tool + " of the required tier.");
            if (plot.stage < Mature) return NpcResult.No("This bed is still growing.");
            if (d.Aquatic)
            {
                BlockId water = d.Group == GardenGroup.Freshwater ? B.Freshwater : B.Brine;
                int depth = Depth(world, plot.Floor, water);
                if (depth < d.MinDepth || depth > d.MaxDepth) return NpcResult.No("Restore the water before clipping.");
            }
            if (d.Kind == K.LakePearl && Depth(world, plot.Floor, B.Freshwater) == 0)
                return NpcResult.No("Gather pearls in still freshwater.");
            bool regrow = d.Regrows || plot.wild && d.Plant;
            var copy = bag.Copy();
            bool floatPod = d.Kind == K.CrownBladderweed && Drop != null;
            if ((!floatPod && !copy.TryAddAll(new ItemStack(d.Product, 1))) ||
                d.Plant && !copy.TryAddAll(new ItemStack(d.Stock, d.Regrows || plot.wild ? 1 : 2)) ||
                !regrow && plot.pegged && !copy.TryAddAll(new ItemStack(ItemId.PlantingPeg, 1)))
                return NpcResult.No("Make room for the harvest and planting stock.");
            if (d.Tool != HarvestToolKind.Hand)
                copy.SetSlot(slot, held.Durability > 1 ? held.WithDurability(held.Durability - 1) : ItemStack.Empty);
            bag.RestoreFrom(copy);
            if (regrow)
            {
                plot.stage = 1;
                plot.nextCheck = now + world.GrowthIntervalTicks;
            }
            else RemoveBed(plot.Floor);
            if (floatPod) Drop(player, new ItemStack(d.Product, 1), Up(plot.Floor, Depth(world, plot.Floor, B.Brine) + 1));
            if (plot.wild && d.Aquatic || d.Kind == K.BrookRibbon && plot.plantedBy == player.Key)
            {
                profile.gardenProgress |= plot.wild ? 1 : 4;
                ProfileChanged?.Invoke(profile.key);
            }
            return NpcResult.Yes(d.Decoration ? "Marker recovered." : "Gathered " + ItemRegistry.Default.Get(d.Product).Name + ".", true);
        }
    }
}
