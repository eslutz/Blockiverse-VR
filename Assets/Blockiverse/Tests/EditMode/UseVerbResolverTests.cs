using System.Collections.Generic;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;
using I = Blockiverse.Survival.ItemId;

namespace Blockiverse.Tests.EditMode
{
    public sealed class UseVerbResolverTests
    {
        static ItemStack Holding(I id) => ItemRegistry.Default.CreateItemStack(id);

        static UseContext At(BlockId block, I id = default) => new()
        {
            Held = id.IsNone ? default : Holding(id),
            Block = block, Solid = FluidBlocks.IsFluid(block) ? null : block
        };

        static NpcView Actor(NpcKind kind, byte flags = 0, byte light = 0) =>
            new(1, kind, default, NpcAction.Idle, 0, 0, 10, flags, light);

        [Test]
        public void PathSurfacesUseTriggerWhileGripStillMinesTheUnderlyingBlock()
        {
            var c = At(B.MeadowTurf, I.FlintSpade);
            c.CanSurface = true;
            Check(c, UseVerb.DirtPath, TakeVerb.Mine);
            c.GroundState = BlockState.PathState(PathSurface.Dirt);
            Check(c, UseVerb.RemovePath, TakeVerb.Mine);
            c.Held = Holding(I.GravelPath);
            Check(c, UseVerb.GravelPath, TakeVerb.Mine);
            c.GroundState = BlockState.PathState(PathSurface.Gravel);
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.CannotPlace);
            c.Held = Holding(I.StonePath);
            Check(c, UseVerb.StonePath, TakeVerb.Mine);
            c.Held = Holding(I.FlintSpade);
            c.CanSurface = false;
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.CannotPlace);
            Check(At(B.WorkPlank, I.FlintSpade), UseVerb.None, TakeVerb.Mine);
        }

        [Test]
        public void HeldFoodDoesNotOpenAContainerOrFallThroughOnRefusal()
        {
            var c = At(B.Doorleaf, I.BerryCluster);
            Check(c, UseVerb.Eat, TakeVerb.Mine);
            c.NoBenefit = true;
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.NoBenefit);
            c.OverUi = true;
            Check(c, UseVerb.Select, TakeVerb.None);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InputOwnershipPrecedesToolsItemsAndTargets(bool creative)
        {
            var c = At(B.Doorleaf);
            c.Creative = creative;
            c.Armed = true;
            c.OverUi = c.PanelOpen = c.Suspended = true;
            c.Mining = true;
            Check(c, UseVerb.None, TakeVerb.None);
            c.Suspended = false;
            Check(c, UseVerb.Select, TakeVerb.None);
            c.OverUi = false;
            Check(c, UseVerb.None, TakeVerb.None, UseHint.PanelOpen);
            c.PanelOpen = false;
            c.Mining = false;
            Check(c, creative ? UseVerb.ApplyTool : UseVerb.OpenDoor, creative ? TakeVerb.Break : TakeVerb.Mine);
            c.Armed = false;
            Check(c, UseVerb.OpenDoor, creative ? TakeVerb.Break : TakeVerb.Mine);
            c.Block = B.TrapHatchOpen;
            Check(c, UseVerb.CloseDoor, creative ? TakeVerb.Break : TakeVerb.Mine);
            c.SelectedBlock = B.LooseLoam;
            c.Block = c.Solid = B.Graystone;
            Check(c, UseVerb.None, creative ? TakeVerb.Break : TakeVerb.Mine, UseHint.CannotPlace);
            c.CanPlace = true;
            Check(c, UseVerb.Place, creative ? TakeVerb.Break : TakeVerb.Mine);
            c.Block = c.Solid = B.Bedroll;
            Check(c, creative ? UseVerb.Place : UseVerb.Sleep, creative ? TakeVerb.Break : TakeVerb.Mine);
            c.Block = c.Solid = null;
            Check(c, UseVerb.None, TakeVerb.None);
        }

        [Test]
        public void GripResolvesIndependentlyAndOnlyMinesSolidCells()
        {
            var c = At(B.Freshwater);
            Check(c, UseVerb.DrinkWater, TakeVerb.None);
            c.Solid = B.Graystone;
            Check(c, UseVerb.DrinkWater, TakeVerb.Mine);
            c.CannotMine = true;
            Check(c, UseVerb.DrinkWater, TakeVerb.None);
            c.Drop = 19;
            Check(c, UseVerb.DrinkWater, TakeVerb.PickUp);
            c.Mining = true;
            Check(c, UseVerb.DrinkWater, TakeVerb.Stop);
            c.Drop = 0;
            c.Solid = null;
            Check(c, UseVerb.DrinkWater, TakeVerb.Stop);
            c.Mining = false;
            c.Block = B.LooseLoam;
            c.Held = Holding(I.FlintTiller);
            c.WaterInFront = c.WaterAvailable = true;
            Check(c, UseVerb.Till, TakeVerb.None, UseHint.EmptyHandDrinks);
        }

        [Test]
        public void FixturesWinOverHeldItemsAndOnlyDoorsInterruptCombat()
        {
            var cases = new Dictionary<BlockId, UseVerb>
            {
                [B.Bedroll] = UseVerb.Sleep, [B.WoodenBedFoot] = UseVerb.Sleep, [B.Stool] = UseVerb.Sit,
                [B.Bench] = UseVerb.Sit, [B.ToolRack] = UseVerb.OpenContainer, [B.StorageCrate] = UseVerb.OpenContainer,
                [B.BuildTable] = UseVerb.OpenStation, [B.ClayKiln] = UseVerb.OpenStation
            };
            foreach (var pair in cases)
            {
                var c = At(pair.Key, I.FieldBandage);
                Check(c, pair.Value, TakeVerb.Mine);
                c.OutsideStationReach = true;
                Check(c, UseVerb.None, TakeVerb.Mine, UseHint.MoveCloser);
                c.OutsideStationReach = false;
                c.Held = Holding(I.BronzeStriker);
                Check(c, pair.Value, TakeVerb.Mine);
                c.HostileNear = true;
                Check(c, UseVerb.None, TakeVerb.Mine, UseHint.HostileNear);
                c.Block = B.Doorleaf;
                Check(c, UseVerb.OpenDoor, TakeVerb.Mine);
            }
            var seated = At(B.Bench);
            seated.Resting = true;
            Check(seated, UseVerb.None, TakeVerb.Mine, UseHint.StandFirst);
            seated.Block = B.ToolRack;
            Check(seated, UseVerb.OpenContainer, TakeVerb.Mine);
        }

        [Test]
        public void ActorsAndSitesWinBeforeWorldUseAndCombatSharesTheHostChecks()
        {
            var c = new UseContext { Actor = Actor(NpcKind.Nell), Held = Holding(I.FieldBandage) };
            Check(c, UseVerb.Visit, TakeVerb.None);
            c.Actor = Actor(NpcKind.Porter);
            Check(c, UseVerb.Bandage, TakeVerb.None, UseHint.Idle);
            c.Actor = Actor(NpcKind.Siftfoot);
            Check(c, UseVerb.Identify, TakeVerb.None);
            c.Actor = Actor(NpcKind.Tuftback);
            Check(c, UseVerb.Care, TakeVerb.None);
            c.Held = Holding(I.GrainBundle);
            Check(c, UseVerb.Feed, TakeVerb.None);
            c.Actor = Actor(NpcKind.Tuftback, 16);
            Check(c, UseVerb.Care, TakeVerb.None, UseHint.AlreadyFed);
            c.Actor = Actor(NpcKind.Tuftback, 2);
            Check(c, UseVerb.Care, TakeVerb.None, UseHint.Occupied);
            c.Actor = Actor(NpcKind.Veilpaw);
            c.Held = Holding(I.FieldBandage);
            Check(c, UseVerb.Bandage, TakeVerb.None, UseHint.NeedsStriker);
            c.Held = Holding(I.BronzeStriker);
            c.DistanceSquared = 7;
            Check(c, UseVerb.None, TakeVerb.None, UseHint.MoveCloser);
            c.DistanceSquared = 6;
            Check(c, UseVerb.Strike, TakeVerb.None);
            c.CoolingDown = true;
            Check(c, UseVerb.None, TakeVerb.None, UseHint.Recovering);
            c.Fleeing = true;
            Check(c, UseVerb.None, TakeVerb.None, UseHint.Retreating);
            c.CoolingDown = c.Fleeing = false;
            c.Actor = Actor(NpcKind.Veilpaw, light: NpcCatalog.Repel);
            Check(c, UseVerb.None, TakeVerb.None, UseHint.Retreating);
            c.Actor = null;
            foreach (var action in new[] { UseVerb.RecoverPack, UseVerb.MarkExit, UseVerb.RestoreHearth })
            {
                c.Site = action;
                c.OutsideReach = false;
                Check(c, action, TakeVerb.None);
                c.OutsideReach = true;
                Check(c, UseVerb.None, TakeVerb.None, UseHint.MoveCloser);
            }
        }

        [TestCase(NpcAction.Read, UseHint.Reading)]
        [TestCase(NpcAction.Eat, UseHint.Eating)]
        [TestCase(NpcAction.Fish, UseHint.Fishing)]
        [TestCase(NpcAction.Sweep, UseHint.Sweeping)]
        [TestCase(NpcAction.Wave, UseHint.Waving)]
        [TestCase(NpcAction.Idle, UseHint.Idle)]
        [TestCase(NpcAction.Sleep, UseHint.Sleeping)]
        [TestCase(NpcAction.Sit, UseHint.Sitting)]
        [TestCase(NpcAction.Rest, UseHint.Resting)]
        [TestCase(NpcAction.Walk, UseHint.Walking)]
        [TestCase(NpcAction.Carry, UseHint.Carrying)]
        [TestCase(NpcAction.Work, UseHint.Working)]
        [TestCase(NpcAction.Talk, UseHint.Speaking)]
        public void WorkerRoleCannotReplaceCurrentActivity(NpcAction action, UseHint hint)
        {
            var c = new UseContext
            {
                Actor = new NpcView(1, NpcKind.Lamptender, default, action, 0, 0, 10, 0)
            };
            Check(c, UseVerb.None, TakeVerb.None, hint);
            c.Held = Holding(I.BerryCluster);
            UseVerbResolver.Resolve(c);
            Assert.That(UseVerbResolver.Activity(c.Actor.Value), Is.EqualTo(hint));
        }

        [Test]
        public void TalkDoesNotHideANamedResidentsSleepState()
        {
            var context = new UseContext { Actor = new NpcView(1, NpcKind.Nell, default, NpcAction.Sleep, 0, 0, 10, 0) };
            Check(context, UseVerb.Visit, TakeVerb.None, UseHint.Sleeping);
            context.Actor = new NpcView(1, NpcKind.Nell, default, NpcAction.Idle, 0, 0, 10, 0);
            Check(context, UseVerb.Visit, TakeVerb.None);
        }

        [Test]
        public void ToolsBucketsAndConsumablesRequireValidConditions()
        {
            Check(At(B.BranchwoodLog, I.FlintAxe), UseVerb.Strip, TakeVerb.Mine);
            var c = At(B.LooseLoam, I.FlintTiller);
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.NeedsWater);
            c.WaterAvailable = true;
            Check(c, UseVerb.Till, TakeVerb.Mine);
            c = At(B.TendedSoil, I.MeadowSeed);
            Check(c, UseVerb.None, TakeVerb.Mine);
            c.SpaceAbove = true;
            Check(c, UseVerb.Plant, TakeVerb.Mine);
            Check(At(B.Freshwater, I.EmptyBucket), UseVerb.Fill, TakeVerb.None);
            Check(At(B.Brine, I.EmptyBucket), UseVerb.Fill, TakeVerb.None);
            c = At(B.Graystone, I.FreshwaterBucket);
            c.CanPlace = true;
            Check(c, UseVerb.None, TakeVerb.Mine);
            c.EmptyCell = true;
            Check(c, UseVerb.Pour, TakeVerb.Mine);
            c = new UseContext { Held = Holding(I.FieldBandage) };
            Check(c, UseVerb.Bandage, TakeVerb.None);
            c.Held = Holding(I.CleanWaterFlask);
            Check(c, UseVerb.Drink, TakeVerb.None);
            c.Held = Holding(I.RoastedSquash);
            Check(c, UseVerb.Eat, TakeVerb.None);
            c.NoBenefit = true;
            Check(c, UseVerb.None, TakeVerb.None, UseHint.NoBenefit);
        }

        [Test]
        public void GardenVerbsRespectPlantStageOwnershipOfTheCellAndTools()
        {
            var c = At(B.TendedSoil, I.CopperrootSeed);
            Check(c, UseVerb.PlantGarden, TakeVerb.Mine);
            c.Garden = new GardenView(default, GardenKind.Brushbean, 0, 0, 0, 0);
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.Occupied);
            c.Held = Holding(I.GardenCompost);
            Check(c, UseVerb.Compost, TakeVerb.Mine);
            c.Held = Holding(I.PlantingPeg);
            Check(c, UseVerb.Tend, TakeVerb.Mine);
            c.Held = default;
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.Growing);
            c.Garden = new GardenView(default, GardenKind.Brushbean, GardenCatalog.Mature, 0, 0, 0);
            Check(c, UseVerb.Gather, TakeVerb.Mine);
            c.Garden = new GardenView(default, GardenKind.Copperroot, GardenCatalog.Mature, 0, 0, 0);
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.NeedsTool);
            c.Held = Holding(I.FlintSpade);
            Check(c, UseVerb.Gather, TakeVerb.Mine);
            c.Held = default;
            c.Garden = new GardenView(default, GardenKind.RouteBoard, GardenCatalog.Mature, 0, 0, 0);
            Check(c, UseVerb.ChangeRoute, TakeVerb.Mine);
            c.Held = Holding(I.FlintMallet);
            Check(c, UseVerb.Retrieve, TakeVerb.Mine);
            c.Garden = new GardenView(default, GardenKind.Copperroot, 0, 0, 0, 8);
            Check(c, UseVerb.None, TakeVerb.Mine, UseHint.RestoreWater);
        }

        static void Check(UseContext context, UseVerb trigger, TakeVerb grip, UseHint reason = UseHint.None)
        {
            var got = UseVerbResolver.Resolve(context);
            Assert.That((got.Trigger, got.Grip, got.Hint), Is.EqualTo((trigger, grip, reason)),
                $"Block {context.Block}, item {context.Held.ItemId}, actor {context.Actor?.Kind}");
            Assert.That(got.HasGhost, Is.EqualTo(trigger is UseVerb.Place or UseVerb.Pour or
                UseVerb.DirtPath or UseVerb.GravelPath or UseVerb.StonePath or UseVerb.RemovePath));
        }
    }
}
