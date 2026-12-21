using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Voxel;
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
