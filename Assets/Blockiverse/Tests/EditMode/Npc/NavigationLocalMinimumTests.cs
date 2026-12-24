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
