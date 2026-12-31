using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // Pins the shore-climb query. The failure this exists to prevent is a swimmer reaching a bank
    // and being pulled straight back in, because the swim state ends about a metre before their
    // feet clear the waterline and gravity resumes there.
    public sealed class FluidLedgeEditModeTests
    {
        const int GroundY = 3;

        [Test]
        public void WickkeeperTrailCrossingsKeepWaterAtTheWaterTableOrHaveRealSupport()
        {
            var registry = BlockRegistry.Default;
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, 6401);
            var preset = new SurvivalTerrainPreset(registry, settings);
            var world = preset.GenerateNewWorld();
            int wet = 0, supports = 0;
            // A public through-route also includes the inn and lodge floors. Check
            // every generated bridge cell, including the lane outside the NPC route.
            foreach (var deck in preset.Sites.CrossingDecks)
            {
                var feet = deck + new BlockPosition(0, 1, 0);
                Assert.That(world.GetBlock(deck), Is.EqualTo(BlockRegistry.WorkPlank), $"Deck missing at {deck}.");
                Assert.That(deck.Y + 1, Is.EqualTo(WorldConstants.SeaLevel), "Walkway must meet the top of the water.");
                Assert.That(world.GetBlock(feet), Is.EqualTo(BlockRegistry.Air));
                var below = new BlockPosition(feet.X, deck.Y - 1, feet.Z);
                var id = world.GetBlock(below);
                if (FluidBlocks.TryGetFamily(id, out var family) && FluidBlocks.IsWater(family))
                {
                    Assert.That(FluidSurface.CoveredCorner(world, registry, below.X, below.Y, below.Z, family), Is.True);
                    ++wet;
                }
                else
                {
                    Assert.That(registry.Get(id).IsSolid, Is.True, $"Void beneath deck at {deck}.");
                    ++supports;
                }
            }
            Assert.That(wet, Is.Positive);
            Assert.That(supports, Is.Positive);
            // The only other boards permitted on the centreline are inside
            // settlements (including the inn's floor above its cellar).
            int centerline = 0;
            foreach (var trail in preset.Sites.Trails)
            foreach (var feet in trail)
            {
                var floor = feet + new BlockPosition(0, -1, 0);
                if (world.GetBlock(floor) != BlockRegistry.WorkPlank) continue;
                var below = world.GetBlock(floor + new BlockPosition(0, -1, 0));
                if (!preset.Sites.InSettlement(feet) ||
                    FluidBlocks.TryGetFamily(below, out var family) && FluidBlocks.IsWater(family))
                {
                    Assert.That(feet.Y, Is.EqualTo(WorldConstants.SeaLevel), $"Raised water crossing at {floor}.");
                    Assert.That(preset.Sites.CrossingDecks, Does.Contain(floor));
                    centerline++;
                }
            }
            Assert.That(centerline, Is.Positive, "The integrated walk needs a waterline crossing on the NPC route.");
        }

        static (VoxelWorld world, BlockRegistry registry) CreatePool()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 24, 16), chunkSize: 16, seed: 1);

            // Stone floor, water above it up to y = 6, open air over the lot.
            for (int x = 0; x < 16; x++)
            {
                for (int z = 0; z < 16; z++)
                {
                    for (int y = 0; y <= GroundY; y++)
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);

                    for (int y = GroundY + 1; y <= 6; y++)
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater, trackChange: false);
                }
            }

            return (world, registry);
        }

        [Test]
        public void OpenWaterOffersNoLedge()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out _),
                Is.False,
                "Mid-lake there is nothing to climb onto -- water is not solid ground.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PathSurfacesWaterlineDeckHasADryLandingFromEitherWater(bool salt)
        {
            var (world, registry) = CreatePool();
            var water = salt ? BlockRegistry.Brine : BlockRegistry.Freshwater;
            var swimmer = new BlockPosition(8, 6, 8);
            var deck = new BlockPosition(9, 6, 8);
            world.SetBlock(swimmer, water);
            world.SetBlock(deck, BlockRegistry.WorkPlank);
            Assert.That(FluidLedge.TryResolveClimbOut(world, registry, swimmer, 1, 0, out var landing), Is.True);
            Assert.That(landing, Is.EqualTo(new BlockPosition(9, 7, 8)));
            Assert.That(world.GetBlock(landing), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(swimmer), Is.EqualTo(water));
        }

        [Test]
        public void ADeckSpanningMixedWaterIsClimbableWithoutReplacingEitherVolume()
        {
            var (world, registry) = CreatePool();
            var swimmer = new BlockPosition(8, 6, 8);
            var belowDeck = new BlockPosition(9, 6, 8);
            var deck = new BlockPosition(9, 7, 8);
            world.SetBlock(belowDeck, BlockRegistry.Brine);
            Assert.That(FluidLedge.TryResolveClimbOut(world, registry, swimmer, 1, 0, out _), Is.False);
            world.SetBlock(deck, BlockRegistry.WorkPlank);
            Assert.That(FluidLedge.TryResolveClimbOut(world, registry, swimmer, 1, 0, out var landing), Is.True);
            Assert.That(landing, Is.EqualTo(new BlockPosition(9, 8, 8)));
            Assert.That(world.GetBlock(belowDeck), Is.EqualTo(BlockRegistry.Brine));
            Assert.That(world.GetBlock(swimmer), Is.EqualTo(BlockRegistry.Freshwater));
            Assert.That(FluidSurface.CoveredCorner(world, registry, 9, 6, 8, FluidFamily.Freshwater), Is.True);
            Assert.That(FluidSurface.CoveredCorner(world, registry, 8, 6, 8, FluidFamily.Freshwater), Is.False);
        }

        [Test]
        public void ABankLevelWithTheWaterIsClimbable()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            // Raise one column to the water's own surface height.
            for (int y = GroundY + 1; y <= 6; y++)
                world.SetBlock(new BlockPosition(9, y, 8), BlockRegistry.Graystone, trackChange: false);

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out BlockPosition landing),
                Is.True);
            Assert.That(landing, Is.EqualTo(new BlockPosition(9, 7, 8)),
                "The player should land on top of the bank, not inside it.");
        }

        [Test]
        public void ABankOneBlockAboveTheWaterIsAlsoClimbable()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            for (int y = GroundY + 1; y <= 7; y++)
                world.SetBlock(new BlockPosition(9, y, 8), BlockRegistry.Graystone, trackChange: false);

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out BlockPosition landing),
                Is.True);
            Assert.That(landing, Is.EqualTo(new BlockPosition(9, 8, 8)));
        }

        [Test]
        public void ACliffTooHighToClimbIsRejected()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            // Three above the swimmer's feet -- past the reach, so it stays a wall.
            for (int y = GroundY + 1; y <= 9; y++)
                world.SetBlock(new BlockPosition(9, y, 8), BlockRegistry.Graystone, trackChange: false);

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out _),
                Is.False,
                "A high bank must stay a wall; a big automatic lift is a significant vection event.");
        }

        [Test]
        public void ALedgeWithoutHeadroomIsRejected()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            for (int y = GroundY + 1; y <= 6; y++)
                world.SetBlock(new BlockPosition(9, y, 8), BlockRegistry.Graystone, trackChange: false);

            // An overhang one cell above the landing: the two-block capsule would be wedged.
            var overhang = new BlockPosition(9, 8, 8);
            world.SetBlock(overhang, BlockRegistry.ClearpaneGlass, trackChange: false);
            Assert.That(FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out _),
                Is.False);
            world.SetBlock(overhang, BlockRegistry.MirrorPane, trackChange: false);
            Assert.That(FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out _),
                Is.False);
            world.SetBlock(overhang, BlockRegistry.Graystone, trackChange: false);

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out _),
                Is.False);
        }

        [Test]
        public void TheLowestClimbableSurfaceWins()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            // A step at water level with a taller block behind it. The player should be lifted the
            // smallest distance that gets them out, not the largest available.
            for (int y = GroundY + 1; y <= 6; y++)
                world.SetBlock(new BlockPosition(9, y, 8), BlockRegistry.Graystone, trackChange: false);

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 1, 0, out BlockPosition landing),
                Is.True);
            Assert.That(landing.Y, Is.EqualTo(7));
        }

        [Test]
        public void NoDirectionMeansNoClimb()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            for (int y = GroundY + 1; y <= 6; y++)
                world.SetBlock(new BlockPosition(9, y, 8), BlockRegistry.Graystone, trackChange: false);

            // The assist only ever fires while the player is actively pushing toward the bank.
            // That is what makes it redirected REQUESTED motion rather than motion nobody asked
            // for -- the distinction the comfort argument rests on.
            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(8, 6, 8), 0, 0, out _),
                Is.False);
        }

        [Test]
        public void OutOfBoundsColumnsAreSafe()
        {
            (VoxelWorld world, BlockRegistry registry) = CreatePool();

            Assert.That(
                FluidLedge.TryResolveClimbOut(world, registry, new BlockPosition(15, 6, 8), 1, 0, out _),
                Is.False,
                "Looking past the world edge must not throw or report a phantom ledge.");
        }
    }
}
