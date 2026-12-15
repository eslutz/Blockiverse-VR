using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        public const int LightPathCount = 3;

        public static string Objective(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => "At dusk or night, light three places along the camp path.",
            NpcQuest.Forge => "Bring four fired bricks to the ruined kiln yard. Restore the hearth there.",
            NpcQuest.Beneath => "Visit the ruined kiln yard, then the underground survey point.",
            NpcQuest.Home => "Befriend two tuftbacks with grain. Pair them at home and wait for a birth at dawn.",
            NpcQuest.Light => "Visit the kiln yard with a glass shard. Bring two glass shards and a lumen crystal to Clara.",
            NpcQuest.Rescue => "Light the three markers beside the kiln yard and meet the salvage crew there at night.",
            _ => "Light the three garden markers at Mossroot, then meet Clara or Della there in the evening."
        };

        public static BlockPosition Marker(BlockPosition center, NpcQuest quest, int index) =>
            quest == NpcQuest.Lanterns ? Offset(center, 5 * (index - 1), 0, 3) :
            quest == NpcQuest.Rescue ? Offset(center, -4 + index * 4, 0, 4) :
            Offset(center, -4 + index * 4, 0, -3);

        public static string Offer(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "1 resin knot → 3 glowwicks",
            NpcKind.Bram => "2 clay lumps → 1 fired brick",
            NpcKind.Iri => "1 glass shard → 2 spark flares",
            NpcKind.Della => "2 reed fibers → 1 grain bundle",
            NpcKind.Clara => "2 glass shards → 1 clearpane glass",
            _ => "1 fiber cord → 1 field bandage"
        };

        static NpcResult Trade(NpcKind kind, Inventory bag)
        {
            var (cost, count, output, quantity) = kind switch
            {
                NpcKind.Nell => (ItemId.ResinKnot, 1, ItemId.Glowwick, 3),
                NpcKind.Bram => (ItemId.ClayLump, 2, ItemId.FiredBrick, 1),
                NpcKind.Iri => (ItemId.GlassShard, 1, ItemId.SparkFlare, 2),
                NpcKind.Della => (ItemId.ReedFiber, 2, ItemId.GrainBundle, 1),
                NpcKind.Clara => (ItemId.GlassShard, 2, ItemId.ClearpaneGlass, 1),
                _ => (ItemId.FiberCord, 1, ItemId.FieldBandage, 1)
            };
            var staged = bag.Copy();
            if (!staged.Remove(cost, count)) return NpcResult.No("You need " + count + " × " + ItemRegistry.Default.Get(cost).Name + ".");
            if (!staged.TryAddAll(new ItemStack(output, quantity))) return NpcResult.No("Make room in your pack.");
            bag.RestoreFrom(staged);
            return NpcResult.Yes("Traded for " + quantity + " × " + ItemRegistry.Default.Get(output).Name + ".", true);
        }

        public static string Destination(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => WorldSites.Shelter,
            NpcQuest.Lanterns or NpcQuest.Home => WorldSites.Village,
            _ => WorldSites.Kiln
        };

        public static bool HasLightPath(NpcQuest quest) =>
            quest == NpcQuest.Lanterns || quest == NpcQuest.Sundown || quest == NpcQuest.Rescue;

        // Generated lamps and carried light never substitute for the three placed path lights.
        public static bool MarkerLit(VoxelWorld world, BlockPosition marker)
        {
            for (int x = -1; x <= 1; x++)
            for (int z = -1; z <= 1; z++)
            for (int y = -1; y <= 2; y++)
            {
                var at = Offset(marker, x, y, z);
                if (!world.Bounds.Contains(at) || !world.HasBlockChange(at)) continue;
                var b = world.GetBlock(at);
                if (b != BlockRegistry.Glowwick && b != BlockRegistry.LumenLamp &&
                    b != BlockRegistry.Campfire && b != BlockRegistry.SparkFlare) continue;
                if (b == BlockRegistry.Glowwick && at.Y + 1 < world.Bounds.Height &&
                    FluidBlocks.IsFluid(world.GetBlock(Offset(at, 0, 1, 0)))) continue;
                return true;
            }
            return false;
        }

        bool ThreeLights(BlockPosition center, NpcQuest quest)
        {
            for (int i = 0; i < LightPathCount; i++)
                if (!MarkerLit(world, Marker(center, quest, i))) return false;
            return true;
        }

        void Observe(NpcPlayer player, NpcProfile p)
        {
            int oldSeen = p.seen, oldObjectives = p.objectives, oldProgress = p.trailProgress, oldSlot = p.bodySlot;
            if (p.bodySlot >= 0 && (player.Bag == null || p.bodySlot >= player.Bag.SlotCount ||
                FieldGear.GuardPercent(player.Bag.GetSlot(p.bodySlot).ItemId) == 0)) p.bodySlot = -1;
            foreach (var a in actors)
            {
                if (p.Knows(a.kind) || a.kind.Worker() || Distance2(a.Feet, player.Feet) > (a.kind.Named() ? 16 : 100)) continue;
                if (nav.Clear(Offset(player.Feet, 0, 1, 0), Offset(a.Feet, 0, 1, 0), true)) p.seen |= 1 << (int)a.kind;
            }
            if (Distance2(player.Feet, yard) <= 9 * 9)
            {
                if (p.Started(NpcQuest.Beneath)) p.trailProgress |= 1;
                if (p.Started(NpcQuest.Light) && player.Bag?.CountOf(ItemId.GlassShard) > 0) p.Mark(NpcQuest.Light);
                if (p.Started(NpcQuest.Rescue) && !p.Achieved(NpcQuest.Rescue) &&
                    WorldConstants.IsNight(phase) && ThreeLights(yard, NpcQuest.Rescue))
                {
                    foreach (var a in actors)
                        if (a.kind == NpcKind.Salvager && Distance2(player.Feet, a.Feet) <= 25)
                        {
                            p.Mark(NpcQuest.Rescue);
                            p.rescuedAt = now;
                            a.action = NpcAction.Celebrate;
                            a.nextMove = now + 40;
                            break;
                        }
                }
            }
            if ((p.trailProgress & 1) != 0 && cellar != default && Distance2(player.Feet, cellar) <= 16)
                p.Mark(NpcQuest.Beneath);
            if (p.Started(NpcQuest.Sundown) && !p.Achieved(NpcQuest.Sundown) &&
                (phase >= 0.46f || phase < 0.05f) && Distance2(player.Feet, camp) <= 100 && ThreeLights(camp, NpcQuest.Sundown))
                p.Mark(NpcQuest.Sundown);
            if (p.Started(NpcQuest.Lanterns) && !p.Achieved(NpcQuest.Lanterns) && GardenHours(phase) &&
                Distance2(player.Feet, village) <= 144 && ThreeLights(village, NpcQuest.Lanterns))
                p.Mark(NpcQuest.Lanterns);
            if (oldSeen != p.seen || oldObjectives != p.objectives || oldProgress != p.trailProgress || oldSlot != p.bodySlot)
                ProfileChanged?.Invoke(p.key);
        }

        public NpcResult Request(NpcPlayer player, int id, NpcRequest request)
        {
            if (player.Bag == null || !world.Bounds.Contains(player.Feet) || request > NpcRequest.Restore ||
                !profiles.TryGetValue(player.Key, out var p)) return NpcResult.No("Wait for the world to be ready.");
            if (request == NpcRequest.EquipGuard)
            {
                if (id < -1 || id >= player.Bag.SlotCount || (id >= 0 &&
                    (FieldGear.GuardPercent(player.Bag.GetSlot(id).ItemId) == 0 || player.Bag.GetSlot(id).Durability < 1)))
                    return NpcResult.No("Choose a guard in your pack.");
                p.bodySlot = id;
                ProfileChanged?.Invoke(p.key);
                return NpcResult.Yes(id < 0 ? "Guard removed." : "Guard equipped.");
            }
            if (request == NpcRequest.Restore)
            {
                if (!p.Started(NpcQuest.Forge) || p.Achieved(NpcQuest.Forge) || Distance2(player.Feet, yard) > 36)
                    return NpcResult.No("Visit the ruined kiln yard with Bram’s task active.");
                if (player.Bag.CountOf(ItemId.FiredBrick) < 4) return NpcResult.No("Bring four fired bricks.");
                var hearth = Offset(yard, 0, 0, -2);
                if (!world.Bounds.Contains(hearth) || Distance2(player.Feet, hearth) > 9 ||
                    !nav.Clear(Offset(player.Feet, 0, 1, 0), hearth) ||
                    (world.GetBlock(hearth) != BlockRegistry.ClayKiln &&
                    (world.GetBlock(hearth) != BlockRegistry.Air || RestoreKiln == null || !RestoreKiln(player, hearth))))
                    return NpcResult.No("Move within three blocks and clear the hearth at " + hearth + ".");
                player.Bag.Remove(ItemId.FiredBrick, 4);
                p.Mark(NpcQuest.Forge);
                ProfileChanged?.Invoke(p.key);
                return NpcResult.Yes("Hearth restored. Return to Bram.", true);
            }
            foreach (var a in actors)
            {
                if (a.id != id || a.kind.Worker()) continue;
                if (Distance2(a.Feet, player.Feet) > NpcCatalog.Reach * NpcCatalog.Reach ||
                    !nav.Clear(Offset(player.Feet, 0, 1, 0), Offset(a.Feet, 0, 1, 0))) break;
                p.seen |= 1 << (int)a.kind;
                if (request == NpcRequest.Strike)
                {
                    lightCache.Clear();
                    return Strike(a, player, p);
                }
                var result = a.kind.Animal() ? Care(a, player, p, request) : a.kind.Named() ?
                    Talk(a, player, p, request) : NpcResult.No("Keep your distance.");
                if (result.Accepted) ProfileChanged?.Invoke(p.key);
                return result;
            }
            return NpcResult.No("Move closer and keep a clear line of sight.");
        }

        NpcResult Talk(NpcActor a, NpcPlayer player, NpcProfile p, NpcRequest request)
        {
            int index = (int)a.kind;
            if (request == NpcRequest.Trade) return Trade(a.kind, player.Bag);
            if (request == NpcRequest.Quest) return Quest(p, (NpcQuest)index, player);
            if (request == NpcRequest.Together && (a.kind == NpcKind.Della || a.kind == NpcKind.Clara))
                return Quest(p, NpcQuest.Lanterns, player);
            if (request == NpcRequest.Mend && a.kind == NpcKind.Bram)
            {
                var repair = MendBenchRepair.TryRepair(ItemRegistry.Default, player.Bag, player.EquippedSlot, CraftingStation.MendBench);
                return repair.Succeeded ? NpcResult.Yes("Good as a new morning.", true) :
                    NpcResult.No("Select worn gear and bring its matching material.");
            }
            if (a.kind == NpcKind.Kate)
            {
                if (request == NpcRequest.Invite)
                {
                    if (p.trust[index] < 2 || a.restUntil > now && a.action != NpcAction.Talk ||
                        !string.IsNullOrEmpty(a.owner) || p.expeditionDay == day)
                        return NpcResult.No("Friends can invite Kate once a day when she’s rested and free.");
                    a.owner = player.Key;
                    p.expeditionDay = day;
                    a.following = true;
                    a.endTrip = now + 3600;
                    a.restUntil = 0;
                    return NpcResult.Yes("Three minutes. You choose the road. I’ll keep up.");
                }
                if (request == NpcRequest.Dismiss && a.owner == player.Key)
                {
                    a.owner = null;
                    a.following = false;
                    return NpcResult.Yes("See you back on the road.");
                }
                if (request == NpcRequest.Friendly || request == NpcRequest.Neutral)
                {
                    p.banter = request == NpcRequest.Friendly ? BanterChoice.Friendly : BanterChoice.Neutral;
                    return NpcResult.Yes("Of course. I’m glad we’re on the same team.");
                }
                if (request == NpcRequest.Flirt && player.Adult && p.banter != BanterChoice.Friendly)
                {
                    p.banter = BanterChoice.Playful;
                    return Speak(a.kind, p, true);
                }
            }
            if (request != NpcRequest.Talk) return NpcResult.No("That option isn’t available.");
            a.action = NpcAction.Talk;
            a.facing = (byte)Facing(a.Feet, player.Feet);
            a.restUntil = Math.Max(a.restUntil, now + 60);
            if (p.conversationDay[index] != day)
            {
                p.conversationDay[index] = day;
                p.trust[index] = Math.Min(4, p.trust[index] + 1);
            }
            return Speak(a.kind, p, player.Adult);
        }

        NpcResult Quest(NpcProfile p, NpcQuest quest, NpcPlayer player)
        {
            if (p.Done(quest)) return NpcResult.Yes("You’ve already finished " + NpcCatalog.QuestTitle(quest) + ".");
            if (quest == NpcQuest.Lanterns && (!p.Done(NpcQuest.Home) || !p.Done(NpcQuest.Light)))
                return NpcResult.No("Help both Clara and Della with their own stories first.");
            if (!p.Started(quest))
            {
                p.accepted |= 1 << (int)quest;
                return NpcResult.Yes(Objective(quest));
            }
            Observe(player, p);
            if (!p.Achieved(quest)) return NpcResult.No(Objective(quest));
            if (quest == NpcQuest.Lanterns && (!GardenHours(phase) || Distance2(player.Feet, village) > 144))
                return NpcResult.No("Meet us in the village garden this evening.");
            var staged = player.Bag.Copy();
            if (quest == NpcQuest.Light && (!staged.Remove(ItemId.GlassShard, 2) || !staged.Remove(ItemId.LumenCrystal, 1)))
                return NpcResult.No("Bring two glass shards and a lumen crystal.");
            ItemStack gift = quest switch
            {
                NpcQuest.Sundown => new(ItemId.Glowwick, 6),
                NpcQuest.Forge => new(ItemId.BronzeBar, 2),
                NpcQuest.Beneath => new(ItemId.SparkFlare, 5),
                NpcQuest.Home => new(ItemId.GrainBundle, 5),
                NpcQuest.Light => new(ItemId.LumenLamp, 2),
                NpcQuest.Rescue => new(ItemId.FieldBandage, 4),
                _ => new(ItemId.LumenLamp, 4)
            };
            if (!staged.TryAddAll(gift)) return NpcResult.No("Make room for your reward.");
            player.Bag.RestoreFrom(staged);
            p.completed |= 1 << (int)quest;
            if (quest == NpcQuest.Lanterns)
            {
                p.trust[(int)NpcKind.Clara] = p.trust[(int)NpcKind.Della] = 4;
                return NpcResult.Yes("We met on this walk. Now every garden lantern carries a little of that evening.", true);
            }
            p.trust[(int)quest] = Math.Min(4, p.trust[(int)quest] + 2);
            return NpcResult.Yes("Complete! Received " + gift.Count + " × " + ItemRegistry.Default.Get(gift.ItemId).Name + ".", true);
        }
    }
}
