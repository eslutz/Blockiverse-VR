using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Networking
{
    public enum UseVerb
    {
        None, Select, ApplyTool, Strike, Visit, Feed, Care, Identify,
        RecoverPack, MarkExit, RestoreHearth, Sleep, Sit, PlantGarden, Gather, Compost,
        Tend, Retrieve, ChangeRoute, OpenDoor, CloseDoor, OpenContainer, OpenStation,
        DrinkWater, Strip, Till, Plant, Fill, Pour, Eat, Drink, Bandage, Place, DirtPath, GravelPath, StonePath, RemovePath, Refuel
    }

    public enum TakeVerb { None, Stop, PickUp, Mine, Break }

    public enum UseHint
    {
        None, PanelOpen, MoveCloser, Retreating, NeedsStriker, Recovering, Working,
        HostileNear, EmptyHandDrinks, NoBenefit, NeedsWater, CannotPlace,
        StandFirst, Growing, NeedsTool, RestoreWater, Occupied, AlreadyFed,
        Sleeping, Sitting, Resting, Walking, Carrying, Watching, Speaking, Idle,
        Eating, Reading, Fishing, Sweeping, Waving, Pointing, Playing, Celebrating, NeedsFuel
    }

    // The caller snapshots one hand, including occlusion and reach. No scene
    // objects or mutable world references cross the preview/command boundary.
    public struct UseContext
    {
        public bool Suspended, OverUi, PanelOpen, Creative, Armed;
        public ItemStack Held;
        public BlockPosition Target, TakeTarget, Placement;
        public BlockId? Block, Solid, SelectedBlock;
        public int GroundState;
        public bool CanSurface, PathPreview, MirroredFuel;
        public bool CanPlace, EmptyCell, SpaceAbove, WaterAvailable, WaterInFront;
        public RestOutcome Rest;
        public bool Resting, OutsideStationReach, NoBenefit, Mining, CannotMine;
        public long Drop;
        public NpcView? Actor;
        public int DistanceSquared;
        public bool CoolingDown, Fleeing, HostileNear, OutsideReach;
        public GardenView? Garden;
        public UseVerb Site;
    }

    public readonly struct UseDecision
    {
        public readonly UseVerb Trigger;
        public readonly TakeVerb Grip;
        public readonly UseHint Hint;
        public UseDecision(UseVerb use, TakeVerb take, UseHint hint = UseHint.None)
        {
            Trigger = use;
            Grip = take;
            Hint = hint;
        }

        public bool HasGhost => Trigger is UseVerb.Place or UseVerb.Pour or UseVerb.DirtPath or UseVerb.GravelPath or UseVerb.StonePath or UseVerb.RemovePath;
    }

    public static class UseVerbResolver
    {
        public static UseHint Activity(NpcView actor) => actor.Action switch
        {
            NpcAction.Sleep => UseHint.Sleeping,
            NpcAction.Sit => UseHint.Sitting,
            NpcAction.Rest => UseHint.Resting,
            NpcAction.Walk or NpcAction.Guide or NpcAction.Follow => UseHint.Walking,
            NpcAction.Carry => UseHint.Carrying,
            NpcAction.Watch or NpcAction.Guard or NpcAction.Warn => UseHint.Watching,
            NpcAction.Talk => UseHint.Speaking,
            NpcAction.Work or NpcAction.Dig => UseHint.Working,
            NpcAction.Eat => UseHint.Eating,
            NpcAction.Read => UseHint.Reading,
            NpcAction.Fish => UseHint.Fishing,
            NpcAction.Sweep => UseHint.Sweeping,
            NpcAction.Wave => UseHint.Waving,
            NpcAction.Point => UseHint.Pointing,
            NpcAction.Play => UseHint.Playing,
            NpcAction.Celebrate => UseHint.Celebrating,
            _ => UseHint.Idle
        };

        public static UseDecision Resolve(in UseContext c)
        {
            if (c.Suspended) return default;
            if (c.OverUi) return new(UseVerb.Select, TakeVerb.None);
            if (c.PanelOpen) return new(UseVerb.None, TakeVerb.None, UseHint.PanelOpen);

            var take = c.Mining ? TakeVerb.Stop : c.Drop != 0 ? TakeVerb.PickUp :
                !c.Solid.HasValue || c.CannotMine ? TakeVerb.None :
                c.Creative ? TakeVerb.Break : TakeVerb.Mine;
            var use = ResolveTrigger(c, out var hint);
            return new(use, take, hint);
        }

        static UseVerb ResolveTrigger(in UseContext c, out UseHint hint)
        {
            hint = UseHint.None;
            if (c.Creative && c.Armed)
            {
                if (c.PathPreview && !c.CanSurface) { hint = UseHint.CannotPlace; return UseVerb.None; }
                return c.Block.HasValue ? UseVerb.ApplyTool : UseVerb.None;
            }
            var held = c.Held;
            var id = held.IsEmpty ? ItemId.None : held.ItemId;
            // Deliberate feeding is a use of the food in this hand. All other food
            // gestures resolve here, so the hint and the action cannot disagree.
            bool feeding = c.Actor is { } animal && animal.Kind.Domestic() &&
                !c.OutsideReach && c.DistanceSquared <= 9 && NpcCatalog.Food(animal.Kind) == id;
            if (!c.Creative && !feeding && ConsumableEffects.IsFood(id))
                return Consumable(c, id, ref hint);
            if (!c.Creative && c.Actor is { } actor)
            {
                var kind = actor.Kind;
                if (c.OutsideReach || c.DistanceSquared > 9)
                    hint = UseHint.MoveCloser;
                else if (kind.Worker()) hint = Activity(actor);
                else if (kind.Hostile())
                {
                    switch (StrikeRules.Check(true, c.Fleeing, actor.Action, actor.Light,
                        c.DistanceSquared, c.CoolingDown, held))
                    {
                        case StrikeRefusal.None: return UseVerb.Strike;
                        case StrikeRefusal.Retreating: hint = UseHint.Retreating; break;
                        case StrikeRefusal.Recovering: hint = UseHint.Recovering; break;
                        case StrikeRefusal.TooFar: hint = UseHint.MoveCloser; break;
                        default: hint = UseHint.NeedsStriker; break;
                    }
                }
                else if (kind.Named())
                {
                    if (actor.Action == NpcAction.Sleep) hint = UseHint.Sleeping;
                    return UseVerb.Visit;
                }
                else if (kind.Domestic())
                {
                    if (id != NpcCatalog.Food(kind)) return UseVerb.Care;
                    if (!actor.Fed && (!actor.Tamed || actor.Mine)) return UseVerb.Feed;
                    hint = actor.Fed ? UseHint.AlreadyFed : UseHint.Occupied;
                    return UseVerb.Care;
                }
                else return UseVerb.Identify;

                // A creature shields the block behind it, never a useful consumable.
                return Consumable(c, id, ref hint);
            }
            if (!c.Creative && c.Site is UseVerb.RecoverPack or UseVerb.MarkExit or UseVerb.RestoreHearth)
            {
                if (!c.OutsideReach) return c.Site;
                hint = UseHint.MoveCloser;
                return UseVerb.None;
            }

            if (c.Block is { } block && !c.OutsideReach)
            {
                if (Furniture.IsDoor(block))
                    return Furniture.IsOpen(block) ? UseVerb.CloseDoor : UseVerb.OpenDoor;
                if (c.Creative) return Placement(c, ref hint);
                if ((block == BlockRegistry.Lantern &&
                        LanternFuel.TryAdd(c.GroundState, LanternSupplies.Charge(id), out _)) ||
                    (block == BlockRegistry.Fireplace &&
                        FireplaceFuel.TryAdd(c.GroundState, LanternSupplies.FireplaceCharge(id), out _)))
                    return UseVerb.Refuel;
                if (block == BlockRegistry.Fireplace && !FireplaceFuel.Lit(c.GroundState))
                {
                    hint = UseHint.NeedsFuel;
                    return UseVerb.None;
                }

                if (c.HostileNear && FieldGear.Power(id) > 0)
                {
                    hint = UseHint.HostileNear;
                    return UseVerb.None;
                }
                bool bed = Furniture.IsBed(block);
                bool seat = Furniture.IsSeat(block);
                bool container = ContainerInventoryStore.IsContainerBlock(block);
                bool station = StationProximity.TryGetStationForBlock(block, out _);
                if (bed || seat || container || station)
                {
                    if (c.OutsideStationReach) { hint = UseHint.MoveCloser; return UseVerb.None; }
                    if (c.Resting && (bed || seat)) { hint = UseHint.StandFirst; return UseVerb.None; }
                    if (bed || seat) return bed ? UseVerb.Sleep : UseVerb.Sit;
                    return container ? UseVerb.OpenContainer : UseVerb.OpenStation;
                }

                ItemRegistry.Default.TryGet(id, out var item);
                var tool = item?.ToolClass ?? HarvestToolKind.Hand;
                if (c.Garden is { } garden)
                    return Garden(garden, id, tool, item?.ToolTier ?? 0, ref hint);
                if (FluidBlocks.IsFreshwater(block) && held.IsEmpty) return UseVerb.DrinkWater;
                if (c.WaterInFront && !held.IsEmpty && id != ItemId.EmptyBucket)
                    hint = UseHint.EmptyHandDrinks;
                if (GardenCatalog.Special(id)) return UseVerb.PlantGarden;
                if (id == ItemId.GravelPath || id == ItemId.StonePath || tool == HarvestToolKind.Spade && BlockState.CanSurface(block))
                {
                    var old = BlockState.Surface(c.GroundState);
                    var next = PathAction(id, old);
                    if (!c.CanSurface || old == next) { hint = UseHint.CannotPlace; return UseVerb.None; }
                    return next switch
                    {
                        PathSurface.Dirt => UseVerb.DirtPath,
                        PathSurface.Gravel => UseVerb.GravelPath,
                        PathSurface.Stone => UseVerb.StonePath,
                        _ => UseVerb.RemovePath
                    };
                }
                if (BlockUseRules.CanStrip(tool, block)) return UseVerb.Strip;
                if (BlockUseRules.CanTill(tool, block, c.WaterAvailable)) return UseVerb.Till;
                if (tool == HarvestToolKind.Tiller && FarmingService.IsTillableBlock(block))
                    hint = UseHint.NeedsWater;
                if (BlockUseRules.CanPlant(id, block, c.SpaceAbove, out _)) return UseVerb.Plant;
                if (BlockUseRules.CanFill(id, block, out _)) return UseVerb.Fill;
                if (BlockUseRules.CanPour(id, c.EmptyCell && c.CanPlace, out _)) return UseVerb.Pour;
            }
            else if (c.OutsideReach)
                hint = UseHint.MoveCloser;
            else if (c.WaterInFront && !held.IsEmpty)
                hint = UseHint.EmptyHandDrinks;

            if (c.Creative) return UseVerb.None;
            var consume = Consumable(c, id, ref hint);
            if (consume != UseVerb.None) return consume;
            return c.SelectedBlock.HasValue && c.Block.HasValue && !c.OutsideReach
                ? Placement(c, ref hint) : UseVerb.None;
        }

        internal static PathSurface PathAction(ItemId item, PathSurface old) =>
            item == ItemId.GravelPath ? PathSurface.Gravel :
            item == ItemId.StonePath ? PathSurface.Stone :
            old == PathSurface.None ? PathSurface.Dirt : PathSurface.None;

        static UseVerb Garden(GardenView garden, ItemId id, HarvestToolKind tool, int tier, ref UseHint hint)
        {
            var plant = GardenCatalog.Get(garden.Kind);
            if (plant.Plant && id == ItemId.GardenCompost && !garden.Compost && garden.Stage < GardenCatalog.Mature)
                return UseVerb.Compost;
            if (plant.Plant && id == ItemId.PlantingPeg && !garden.Pegged) return UseVerb.Tend;
            if (GardenCatalog.Special(id)) { hint = UseHint.Occupied; return UseVerb.None; }
            if (garden.Kind == GardenKind.RouteBoard && id.IsNone) return UseVerb.ChangeRoute;
            if (garden.Pegged && tool == HarvestToolKind.Mallet) return UseVerb.Retrieve;
            if (garden.Dormant) { hint = UseHint.RestoreWater; return UseVerb.None; }
            if (garden.Stage < GardenCatalog.Mature) { hint = UseHint.Growing; return UseVerb.None; }
            if (plant.Decoration && !id.IsNone && tool != HarvestToolKind.Mallet ||
                plant.Tool != HarvestToolKind.Hand && (tool != plant.Tool || tier < plant.Tier))
            {
                hint = UseHint.NeedsTool;
                return UseVerb.None;
            }
            return plant.Decoration ? UseVerb.Retrieve : UseVerb.Gather;
        }

        static UseVerb Consumable(in UseContext c, ItemId id, ref UseHint hint)
        {
            if (id.IsNone || !ItemRegistry.Default.TryGet(id, out var item) || item.Kind != ItemKind.Consumable)
                return UseVerb.None;
            if (c.NoBenefit) { hint = UseHint.NoBenefit; return UseVerb.None; }
            if (id == ItemId.FieldBandage) return UseVerb.Bandage;
            return id == ItemId.CleanWaterFlask ? UseVerb.Drink : UseVerb.Eat;
        }

        static UseVerb Placement(in UseContext c, ref UseHint hint)
        {
            if (c.SelectedBlock.HasValue && c.CanPlace) return UseVerb.Place;
            if (c.SelectedBlock.HasValue) hint = UseHint.CannotPlace;
            return UseVerb.None;
        }
    }
}
