using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    // Review item 73: a walker inside a U-shaped wall whose goal lies behind the wall's back.
    // The worry was that a budgeted partial search ping-pongs between two cells forever without
    // ever reporting failure, so `stuck` never rises and nothing upstream picks a detour. These
    // tests pin what the search actually does before anyone changes it.
    public sealed class NavigationLocalMinimumTests
    {
        const int Size = 64;
        VoxelWorld world;
        readonly BlockPosition inside = new(19, 2, 20);
        readonly BlockPosition goal = new(44, 2, 20);

        [SetUp]
        public void Ready()
        {
            world = new VoxelWorld(new WorldBounds(Size, 16, Size), 16, 73);
            for (int x = 0; x < Size; x++)
            for (int z = 0; z < Size; z++)
                world.SetBlock(new BlockPosition(x, 1, z), B.MeadowTurf, false);
            // Back wall at x = 24 facing the goal, arms running back to x = 14, three blocks
            // high so nothing climbs it. The open side faces away from the goal.
            for (int y = 2; y <= 4; y++)
            {
                for (int z = 12; z <= 28; z++)
                    world.SetBlock(new BlockPosition(24, y, z), B.MeadowTurf, false);
                for (int x = 14; x <= 24; x++)
                {
                    world.SetBlock(new BlockPosition(x, y, 12), B.MeadowTurf, false);
                    world.SetBlock(new BlockPosition(x, y, 28), B.MeadowTurf, false);
                }
            }
        }

        [Test]
        public void FurnitureIsNotATerrainStepAndAPairedDoorHasNoCentralBarrier()
        {
            var nav = new NpcNavigation(world, B.Default);
            var target = NpcNavigation.Offset(inside, 1, 0, 0);
            foreach (var item in new[] { B.StorageCrate, B.BuildTable, B.Campfire, B.Stool,
                                         B.PantryJar, B.ReedBasket, B.Table, B.WoodenBed, B.Shelf })
            {
                world.SetBlock(target, item);
                Assert.That(nav.Step(inside, 1, 0, out _), Is.False, $"Climbed onto {item}");
                Assert.That(nav.Walkable(NpcNavigation.Offset(target, 0, 1, 0)), Is.False);
            }
            world.SetBlock(target, B.WorkPlank);
            Assert.That(nav.Step(inside, 1, 0, out var up) && up.Y == target.Y + 1);
            foreach (var at in new[] { inside, target })
            {
                world.SetBlock(at, B.DoorleafOpen);
                world.SetBlock(NpcNavigation.Offset(at, 0, 1, 0), B.DoorleafUpperOpen);
            }
            Assert.That(nav.Step(inside, 0, 1, out _) && nav.Step(target, 0, 1, out _));
            Assert.That(nav.Step(inside, 1, 0, out _), "Adjacent open leaves must meet on the outside.");
            Assert.That(nav.Step(inside, -1, 0, out _) || nav.Step(target, 1, 0, out _), Is.False);
        }

        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 15;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CommuterWaitsForAFullBodyYieldOrTakesTheOtherVerge(bool alternate)
        {
            // Nell's home is down a one-cell corridor. The first verge is
            // walkable, but a Tuftback cannot turn to fit in its narrow pocket.
            var map = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 123);
            for (int x = 1; x <= 14; x++)
            for (int z = 5; z <= 10; z++)
            {
                map.SetBlock(new BlockPosition(x, 0, z), B.MeadowTurf, false);
                if (z == 7 || x == 6 && z == 8 || alternate && z == 6 && x >= 5 && x <= 7) continue;
                for (int y = 1; y <= 2; y++)
                    map.SetBlock(new BlockPosition(x, y, z), B.Graystone, false);
            }
            var start = new BlockPosition(5, 1, 7);
            var lane = new BlockPosition(6, 1, 7);
            var visitor = new NpcPlayer("visitor", new BlockPosition(7, 1, 7), new Inventory());
            var actors = new[]
            {
                new NpcActor { id = 1, kind = NpcKind.Nell, Feet = start, Home = new BlockPosition(11, 1, 7),
                    hp = NpcCatalog.Get(NpcKind.Nell).Health },
                new NpcActor { id = 2, kind = NpcKind.Tuftback, Feet = lane, Home = lane,
                    hp = NpcCatalog.Get(NpcKind.Tuftback).Health }
            };
            var sim = new NpcSimulation(map, B.Default, new WorldSites(16, new int[256]), start, new Daylight(),
                new NpcSave { populated = true, actors = actors, nextId = 3, nextSpawn = 99999 });
            var walker = sim.Actors[0];
            var grazer = sim.Actors[1];
            grazer.nextDecision = 1000;
            sim.Advance(20, .75f, new[] { visitor });
            Assert.That(walker.Feet, Is.EqualTo(alternate ? lane : start));
            Assert.That(grazer.Feet, Is.EqualTo(alternate ? new BlockPosition(6, 1, 6) : lane));
            Assert.That(walker.Feet, Is.Not.EqualTo(grazer.Feet));
            Assert.That(sim.LastDecision.BlockedPaths, Is.EqualTo(alternate ? 0 : 1));
        }

        // A long animal reaches past its own cell. Follow live wandering through
        // one-cell passages and compare the resting capsule with every wall.
        [TestCase(NpcKind.Tuftback, false)]
        [TestCase(NpcKind.Tuftback, true)]
        [TestCase(NpcKind.Siftfoot, true)]
        [TestCase(NpcKind.Chimehorn, false)]
        [TestCase(NpcKind.Chimehorn, true)]
        [TestCase(NpcKind.IroncrestIbex, true)]
        [TestCase(NpcKind.Brambleback, true)]
        [TestCase(NpcKind.Sunpelt, true)]
        public void AnimalsKeepTheirWholeBodyClearInOneCellPassages(NpcKind kind, bool bend)
        {
            var map = new VoxelWorld(new WorldBounds(24, 16, 24), 16, 123);
            bool Free(int x, int z) => bend
                ? z == 10 && x >= 6 && x <= 14 || x == 14 && z >= 10 && z <= 18
                : z == 10 && x >= 4 && x <= 19;
            for (int x = 0; x < 24; x++)
            for (int z = 0; z < 24; z++)
            {
                map.SetBlock(new BlockPosition(x, 0, z), B.MeadowTurf, false);
                if (!Free(x, z))
                    for (int y = 1; y <= 3; y++) map.SetBlock(new BlockPosition(x, y, z), B.Graystone, false);
            }
            var start = new BlockPosition(10, 1, 10);
            var actor = new NpcActor { id = 1, kind = kind, Feet = start, Home = start, hp = NpcCatalog.Get(kind).Health };
            var sim = new NpcSimulation(map, B.Default, new WorldSites(24, new int[576]), start, new Daylight(),
                new NpcSave { populated = true, actors = new[] { actor }, nextId = 2, nextSpawn = 9999999 });
            // Early morning, when the dawn and dusk species are also abroad.
            // An observer on top of the walls keeps the animal active without startling it.
            var watcher = new[] { new NpcPlayer("watcher", new BlockPosition(18, 4, 18), new Inventory()) };
            var body = new NpcFootprint(kind, NpcAction.Idle);
            var visited = new HashSet<BlockPosition>();
            var animal = sim.Actors[0];
            for (int tick = 4; tick < 12000; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .1f, watcher);
                visited.Add(animal.Feet);
                Assert.That(Free(animal.Feet.X, animal.Feet.Z), Is.True);
                NpcFootprint.Heading(animal.facing, out int hx, out int hz);
                float unit = 1f / (float)System.Math.Sqrt(hx * hx + hz * hz);
                float half = System.Math.Max(0, body.Length * .5f - body.Radius);
                for (int i = 0; i <= 8; i++)
                {
                    float along = body.Forward - half + half * 2 * i / 8f;
                    float px = animal.Feet.X + .5f + hx * unit * along, pz = animal.Feet.Z + .5f + hz * unit * along;
                    for (int x = (int)System.Math.Floor(px) - 1; x <= (int)System.Math.Floor(px) + 1; x++)
                    for (int z = (int)System.Math.Floor(pz) - 1; z <= (int)System.Math.Floor(pz) + 1; z++)
                    {
                        if (Free(x, z)) continue;
                        float dx = px - System.Math.Clamp(px, x, x + 1), dz = pz - System.Math.Clamp(pz, z, z + 1);
                        Assert.That(System.Math.Sqrt(dx * dx + dz * dz), Is.GreaterThan(body.Radius - .02f),
                            $"{kind} at {animal.Feet} facing {animal.facing} enters the wall at {x},{z} on tick {tick}.");
                    }
                }
            }
            TestContext.WriteLine($"{kind} bend={bend} visited {visited.Count}: {string.Join(" ", visited)}");
            Assert.That(visited.Count, Is.GreaterThan(3), "The passage must not trap the animal.");
        }

        static NpcSimulation Animals(VoxelWorld map, NpcKind kind, BlockPosition at, string owner = null) =>
            new(map, B.Default, new WorldSites(map.Bounds.Width, new int[map.Bounds.Width * map.Bounds.Depth]), at,
                new Daylight(), new NpcSave
                {
                    populated = true, nextId = 2, nextSpawn = 9999999,
                    actors = new[]
                    {
                        new NpcActor
                        {
                            id = 1, kind = kind, Feet = at, Home = at, hp = NpcCatalog.Get(kind).Health,
                            owner = owner, feeds = owner == null ? 0 : 2, following = owner != null
                        }
                    },
                    players = owner == null ? new NpcProfile[0] : new[] { new NpcProfile { key = owner } }
                });

        // Mining under a long animal can leave only a hole that is too narrow for
        // its body. It steps aside, or falls when it has nowhere else to stand.
        [TestCase(NpcKind.Tuftback, false)]
        [TestCase(NpcKind.Tuftback, true)]
        [TestCase(NpcKind.Chimehorn, false)]
        [TestCase(NpcKind.Sunpelt, false)]
        public void MiningTheFloorNeverLeavesALongAnimalInTheAir(NpcKind kind, bool penned)
        {
            var at = new BlockPosition(40, 2, 40);
            world.SetBlock(new BlockPosition(40, 0, 40), B.Graystone, false);
            if (penned)
                foreach (var (x, z) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                for (int y = 0; y < 3; y++) world.SetBlock(NpcNavigation.Offset(at, x, y, z), B.Graystone, false);
            var sim = Animals(world, kind, at);
            var animal = sim.Actors[0];
            var miner = new[] { new NpcPlayer("miner", new BlockPosition(40, 2, 45), new Inventory()) };
            sim.Advance(4, .1f, miner);
            var under = NpcNavigation.Offset(animal.Feet, 0, -1, 0);
            world.SetBlock(NpcNavigation.Offset(under, 0, -1, 0), B.Graystone, false);
            world.SetBlock(under, B.Air);
            for (int tick = 8; tick < 80; tick += NpcSimulation.Period) sim.Advance(tick, .1f, miner);
            var nav = new NpcNavigation(world, B.Default);
            Assert.That(nav.Walkable(animal.Feet), Is.True, $"{kind} hangs at {animal.Feet}.");
            Assert.That(animal.Feet.Y, Is.EqualTo(penned ? 1 : 2));
            if (!penned) Assert.That(nav.TryFace(animal.Feet, kind, animal.facing, out byte clear) && clear == animal.facing);
        }

        // Rear and muzzle pass over the edge of a step. Neither may stop a pet
        // on narrow stairs or turn it sideways between two terraces.
        [TestCase(true)]
        [TestCase(false)]
        public void PetsTakeStairsHeadFirstInBothDirections(bool narrow)
        {
            var map = new VoxelWorld(new WorldBounds(32, 16, 32), 16, 123);
            int Floor(int x) => System.Math.Clamp(17 - x, 4, 8);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
            for (int y = 0; y < (narrow && z != 16 ? 12 : Floor(x)); y++)
                map.SetBlock(new BlockPosition(x, y, z), B.Graystone, false);
            var top = new BlockPosition(6, 8, 16);
            var sim = Animals(map, NpcKind.Tuftback, top, "owner");
            var pet = sim.Actors[0];
            int tick = 0, steps = 0;
            foreach (var goal in new[] { new BlockPosition(17, 4, 16), new BlockPosition(3, 8, 16) })
            {
                // Facing the pet keeps it in view, so it can only arrive on foot.
                var owner = new[] { new NpcPlayer("owner", goal, new Inventory(), forwardX: goal.X > 10 ? -1 : 1, forwardZ: 0) };
                for (int end = tick + 600; tick < end && NpcNavigation.Distance2(pet.Feet, goal) > 4;)
                {
                    var before = pet.Feet;
                    sim.Advance(tick += NpcSimulation.Period, .3f, owner);
                    if (pet.Feet.Y == before.Y) continue;
                    steps++;
                    Assert.That(NpcNavigation.Distance2(new BlockPosition(pet.Feet.X, before.Y, pet.Feet.Z), before), Is.EqualTo(1));
                    Assert.That(pet.facing, Is.EqualTo(NpcNavigation.Facing(before, pet.Feet)), $"Sideways at {pet.Feet}.");
                }
                Assert.That(NpcNavigation.Distance2(pet.Feet, goal), Is.LessThanOrEqualTo(4), $"Stopped at {pet.Feet}.");
            }
            Assert.That(steps, Is.EqualTo(8));
        }

        // A rigid long body cannot turn in a one-cell corner. Its owner still gets it back.
        [Test]
        public void APetStoppedByATightCornerRejoinsOutOfSight()
        {
            var map = new VoxelWorld(new WorldBounds(32, 16, 32), 16, 123);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
            {
                bool free = z == 6 && x >= 4 && x <= 14 || x == 14 && z >= 6 && z < 14 || z >= 14 && z < 30 && x > 4 && x < 24;
                for (int y = 0; y < (free ? 1 : 4); y++) map.SetBlock(new BlockPosition(x, y, z), B.Graystone, false);
            }
            var sim = Animals(map, NpcKind.Tuftback, new BlockPosition(6, 1, 6), "owner");
            var pet = sim.Actors[0];
            var owner = new[] { new NpcPlayer("owner", new BlockPosition(14, 1, 24), new Inventory(), forwardX: 0, forwardZ: 1) };
            for (int tick = 4; tick < 1600; tick += NpcSimulation.Period) sim.Advance(tick, .3f, owner);
            Assert.That(NpcNavigation.Distance2(pet.Feet, owner[0].Feet), Is.LessThan(100), $"Left at {pet.Feet}.");
        }

        [Test]
        public void LongBodiesFaceAlongTheWallOnEitherSide()
        {
            var nav = new NpcNavigation(world, B.Default);
            foreach (int side in new[] { -1, 1 })
            {
                var at = new BlockPosition(24 + side, 2, 20);
                byte into = (byte)(side < 0 ? 2 : 6);
                Assert.That(nav.TryFace(at, NpcKind.Tuftback, into, out byte turn));
                Assert.That(turn, Is.EqualTo(0).Or.EqualTo(4));
                Assert.That(nav.TryFace(at, NpcKind.Nell, into, out var forward) && forward == into);
                world.SetBlock(new BlockPosition(24, 2, 20), B.Air);
                world.SetBlock(new BlockPosition(24, 3, 20), B.Air);
                Assert.That(nav.TryFace(at, NpcKind.Tuftback, into, out forward) && forward == into);
                world.SetBlock(new BlockPosition(24, 2, 20), B.MeadowTurf);
                world.SetBlock(new BlockPosition(24, 3, 20), B.MeadowTurf);
            }
        }

        [Test]
        public void ASmallSearchReportsFailureInsteadOfPingPonging()
        {
            var nav = new NpcNavigation(world, B.Default);
            var at = inside;
            var seen = new Dictionary<BlockPosition, int>();
            int stuck = 0;
            for (int i = 0; i < 60 && stuck == 0; i++)
            {
                // The same budget a walking creature uses in NpcSimulation.Move.
                if (!nav.Next(at, goal, out var step, budget: 84))
                {
                    stuck++;
                    break;
                }
                Assert.That(step, Is.Not.EqualTo(at));
                seen[step] = seen.TryGetValue(step, out int n) ? n + 1 : 1;
                Assert.That(seen[step], Is.LessThanOrEqualTo(2),
                    $"The walker is oscillating through {step} without the search ever failing.");
                at = step;
            }
            Assert.That(stuck, Is.GreaterThan(0),
                "At the back of the U the search must fail so `stuck` rises and a detour is chosen.");
            Assert.That(at.X, Is.LessThan(24), "The walker never passes through the wall.");
        }

        [Test]
        public void LongCorridorSharesSearchSlotsWithoutLosingCellsOrReusingOldSteps()
        {
            // Cells 32 steps apart on X share a bucket. Block the direct route at one
            // end, then swap it on the same workspace to exercise both chains.
            var nav = new NpcNavigation(world, B.Default);
            var from = new BlockPosition(3, 2, 44);
            var to = new BlockPosition(55, 2, 44);
            for (int round = 0; round < 4; round++)
            {
                var step = new BlockPosition(from.X + 1, 2, 44);
                var blocked = new HashSet<BlockPosition> { step };
                Assert.That(nav.Next(from, to, out var around, blocked, budget: 380), Is.True);
                Assert.That(around, Is.Not.EqualTo(step));
                Assert.That(nav.Next(from, to, out var direct, budget: 380), Is.True);
                Assert.That(direct, Is.EqualTo(step));
                Assert.That(nav.Next(to, from, out var back, budget: 380), Is.True);
                Assert.That(back, Is.EqualTo(new BlockPosition(54, 2, 44)));
            }
        }

        // The interior (about 135 cells) is larger than the 84-node creature budget but the whole
        // detour fits the 384-node workspace, so a full search must find the way out.
        [Test]
        public void AFullSearchWalksOutAroundTheWall()
        {
            var nav = new NpcNavigation(world, B.Default);
            var at = inside;
            for (int i = 0; i < 200 && at != goal; i++)
            {
                Assert.That(nav.Next(at, goal, out var step, budget: 4000), Is.True, $"Lost the way at {at}.");
                at = step;
            }
            Assert.That(at, Is.EqualTo(goal));
        }
    }
}
