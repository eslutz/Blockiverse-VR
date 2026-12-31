using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class CommuteTests
    {
        internal static void EnableDoorPassage(NpcSimulation sim, VoxelWorld world)
        {
            var host = BlockMutationAuthority.CreateHost(world, BlockRegistry.Default);
            sim.OpenEntrance = p => host.TryCommit(new BlockMutationRequest(0, p,
                BlockRegistry.DoorleafOpen, BlockRegistry.Doorleaf)).Accepted;
            sim.CloseEntrance = p => host.TryCommit(new BlockMutationRequest(0, p,
                BlockRegistry.Doorleaf, BlockRegistry.DoorleafOpen)).Accepted;
        }

        [TestCase(2)]
        [TestCase(15)]
        [TestCase(16)]
        public void VerticalClearanceReadsLiveSupportAcrossChunkSeams(int y)
        {
            var world = new VoxelWorld(new WorldBounds(16, 32, 16), 16, 6401);
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            var core = new BlockPosition(1, y, 5);
            Assert.That(nav.Walkable(new BlockPosition(1, 0, 5)), Is.False);
            Assert.That(nav.Walkable(new BlockPosition(1, 31, 5)), Is.False);
            world.SetBlock(Offset(core, 0, -1, 0), BlockRegistry.WorkPlank, false);
            Assert.That(nav.Walkable(core), Is.True);
            world.SetBlock(Offset(core, 0, 1, 0), BlockRegistry.Graystone, false);
            Assert.That(nav.Walkable(core), Is.False);

            var cell = new BlockPosition(17, y, 5);
            var floor = Offset(cell, 0, -1, 0);
            var head = Offset(cell, 0, 1, 0);
            Assert.That(nav.Walkable(cell), Is.False);
            world.LoadFrontierColumn(1, 0);
            world.SetBlock(floor, BlockRegistry.MeadowTurf, false);
            Assert.That(nav.Walkable(cell), Is.True);
            world.SetBlock(floor, BlockRegistry.StorageCrate);
            Assert.That(nav.Walkable(cell), Is.False);
            world.SetBlock(floor, BlockRegistry.WorkPlank);
            Assert.That(nav.Walkable(cell), Is.True);
            world.SetBlock(head, BlockRegistry.Graystone, false);
            Assert.That(nav.Walkable(cell), Is.False);
            world.SetBlock(head, BlockRegistry.Air, false);
            world.SetBlock(cell, BlockRegistry.Doorleaf, false);
            Assert.That(nav.Walkable(cell), Is.False);
            world.SetBlock(cell, BlockRegistry.DoorleafOpen, false);
            Assert.That(nav.Walkable(cell), Is.True);
            var replacement = new VoxelWorld(world.Bounds, 16, 6401);
            replacement.LoadFrontierColumn(1, 0);
            world.AdoptFrontierColumn(replacement, 1, 0);
            Assert.That(nav.Walkable(cell), Is.False);
            world.ReapplyChanges(1, 0);
            Assert.That(nav.Walkable(cell), Is.True);
            world.UnloadFrontierColumn(1, 0);
            Assert.That(nav.Walkable(cell), Is.False);
        }

        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 15;
        }

        [TestCase(123)]
        [TestCase(42)]
        [TestCase(6401)]
        [TestCase(56502658)]
        [TestCase(-1926648)]
        public void FourDaysOfWorkAcrossSettlements(int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, seed);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            var sim = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, new Daylight());
            EnableDoorPassage(sim, world);
            sim.Advance(0, .05f, System.Array.Empty<NpcPlayer>());
            var staff = sim.Actors.Where(a => a.kind.Worker() || a.kind.Named()).ToArray();
            var observers = Observer(settings.SpawnPosition);
            const int length = WorldConstants.TicksPerDay;
            for (int day = 0; day < 4; day++)
            {
                int batches = 0, handoffs = 0;
                for (int tick = 0; tick < length; tick += NpcSimulation.Period)
                {
                    if (!sim.Advance(day * length + tick, SimulationTime.SolarPhase(tick), observers)) continue;
                    batches += sim.LastDecision.Batches;
                    handoffs += sim.LastDecision.Handoffs;
                }
                Assert.That(batches, Is.EqualTo(staff.Sum(a => a.Copy().workshop.completed)));
                Assert.That(handoffs, Is.EqualTo(3));
                Assert.That(sim.Day, Is.EqualTo(day));
                Assert.That(sim.Save().TryValidate(world.Bounds, out var why), Is.True, why);
                foreach (var actor in staff)
                {
                    if (actor.kind == NpcKind.Kate) continue; // Guard duty has no product.
                    var job = actor.Copy().workshop;
                    string message = $"Seed {seed}, day {day}, {actor.kind} at {actor.Feet}";
                    Assert.That(job.completed, Is.Positive, message);
                    if (actor.kind is NpcKind.Caretaker or NpcKind.Porter or NpcKind.Salvager)
                        Assert.That(job.handedOff, Is.True, message);
                    if (actor.kind != NpcKind.Ben) continue;
                    int Count(ItemId id) => job.stock.Where(s => s.item == id.Value).Sum(s => s.count);
                    Assert.That(Count(ItemId.RouteBoard), Is.EqualTo(job.completed), message);
                    Assert.That(Count(ItemId.WorkPlank), Is.EqualTo(4 - 2 * job.completed), message);
                }
            }
        }

        [TestCase(192, 6401, 9000)]
        [TestCase(128, 6401, 2000)]
        [TestCase(256, 56502658, 9000)]
        public void OtherTravellersDoNotCancelTheGardenMeeting(int width, int seed, int start)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            var sim = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, new Daylight());
            EnableDoorPassage(sim, world);
            Assert.That(preset.Sites.TryFind(WorldSites.Village, out var village), Is.True);
            var group = Observer(Offset(village, 0, 0, 8));
            var morning = start == 9000 ? Observer(settings.SpawnPosition) : group;
            // Let the full cast work first. Starting at dusk misses opposing
            // commuters and grazers already on the one-cell footbridges.
            for (int t = 0; t <= start; t += NpcSimulation.Period)
                sim.Advance(t, (start == 9000 ? .065f : .28f) + Time(t), morning);

            var clara = sim.Actors.Single(a => a.kind == NpcKind.Clara);
            var della = sim.Actors.Single(a => a.kind == NpcKind.Della);
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            for (int t = NpcSimulation.Period; t < 4000; t += NpcSimulation.Period)
            {
                var before = clara.Feet;
                sim.Advance(start + t, .44f + Time(t), group);
                AssertStep(nav, before, clara.Feet, group[0].Feet);
                if (Distance2(clara.Feet, della.Feet) <= 9 && Distance2(clara.Feet, village) <= 36 &&
                    clara.action == NpcAction.Talk && della.action == NpcAction.Talk) return;
            }
            Assert.Fail($"Missed the evening meeting. Clara at {clara.Feet}, Della at {della.Feet}.");
        }

        [TestCase(128, 6401, NpcKind.Clara)]
        [TestCase(128, -1879881927, NpcKind.Iri)]
        [TestCase(256, -1253254618, NpcKind.Ben)]
        public void PeopleCanGetBackFromTheOtherSideOfTown(int width, int seed, NpcKind kind)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            Assert.That(sites.TryFind(WorldSites.Village, out var village), Is.True);
            Assert.That(sites.TryFind(WorldSites.Market, out var market), Is.True);
            Assert.That(sites.TryFind(WorldSites.Landing, out var landing), Is.True);
            Assert.That(sites.TryFind(WorldSites.Dock, out var dock), Is.True);
            var goal = kind == NpcKind.Ben ? dock : Offset(market, kind == NpcKind.Clara ? 10 : 0, 0,
                kind == NpcKind.Clara ? -9 : -10);
            var group = Observer(Offset(goal, 0, 0, 3));
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            EnableDoorPassage(sim, world);
            sim.Advance(0, .25f, group);
            var actor = sim.Actors.Single(a => a.kind == kind);
            if (kind == NpcKind.Clara) actor.Feet = Offset(village, 1, 0, 3);
            if (kind == NpcKind.Ben) actor.Feet = Offset(landing, 2, 0, -1);
            float phase = kind == NpcKind.Ben ? .315f : kind == NpcKind.Clara ? .63f : .62f;
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            for (int t = NpcSimulation.Period; t < 4500; t += NpcSimulation.Period)
            {
                var before = actor.Feet;
                sim.Advance(t, phase + Time(t), group);
                AssertStep(nav, before, actor.Feet, group[0].Feet);
                if (Distance2(actor.Feet, goal) <= 16) return;
            }
            Assert.Fail($"{kind} stopped at {actor.Feet} on the way to {goal}.");
        }

        static float Time(int ticks) => (float)ticks / WorldConstants.TicksPerDay;

        static NpcPlayer[] Observer(BlockPosition spot) => new[] { new NpcPlayer("local", spot, new Inventory()) };

        static void AssertStep(NpcNavigation nav, BlockPosition before, BlockPosition after, BlockPosition observer)
        {
            if (before == after) return;
            Assert.That(after, Is.Not.EqualTo(observer));
            Assert.That(nav.Step(before, after.X - before.X, after.Z - before.Z, out var at) && at == after,
                Is.True, $"Illegal move from {before} to {after}");
        }
    }
}
