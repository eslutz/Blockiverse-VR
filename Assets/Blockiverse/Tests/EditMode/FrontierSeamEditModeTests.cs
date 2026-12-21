using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // ADR 0013 review fixes: fixtures deferred into unloaded columns keep both cells, a loaded
    // column's crops and saplings are tracked, and no simulation crosses the core/frontier seam.
    public sealed class FrontierSeamEditModeTests
    {
        const int Seed = 6401;

        static VoxelWorld CoreWorld() => new VoxelWorld(new WorldBounds(64, 128, 64), 16, Seed);

        [Test]
        public void ADeferredBedEditKeepsBothCellsWhenItsColumnLoads()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed);
            int surface = new FrontierGenerator(Seed, 128).SurfaceY(-8, 20);
            var head = new BlockPosition(-8, surface + 1, 20);
            Assert.That(world.Contains(head), Is.False, "the column is not loaded yet");

            // A remote player's bed, broadcast as one edit for its head cell.
            world.RecordUnloadedPlayerEdit(new BlockChange(head, BlockRegistry.Air, BlockRegistry.WoodenBed));
            streamer.LoadNow(-1, 1);

            Assert.That(world.GetBlock(head), Is.EqualTo(BlockRegistry.WoodenBed));
            Assert.That(world.GetBlock(head + new BlockPosition(0, 0, 1)), Is.EqualTo(BlockRegistry.WoodenBedFoot),
                "the companion cell lands with the column");

            // Removing it while the column is unloaded removes both halves too.
            streamer.UnloadAll();
            world.RecordUnloadedPlayerEdit(new BlockChange(head, BlockRegistry.WoodenBed, BlockRegistry.Air));
            streamer.LoadNow(-1, 1);
            Assert.That(world.GetBlock(head), Is.Not.EqualTo(BlockRegistry.WoodenBed));
            Assert.That(world.GetBlock(head + new BlockPosition(0, 0, 1)), Is.Not.EqualTo(BlockRegistry.WoodenBedFoot));
        }

        [Test]
        public void CropsAndSaplingsInALoadedColumnAreTracked()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed);
            streamer.LoadNow(-1, 1);
            int surface = new FrontierGenerator(Seed, 128).SurfaceY(-8, 20);
            world.SetBlock(new BlockPosition(-8, surface + 1, 20), BlockRegistry.GrainStalk);
            world.SetBlock(new BlockPosition(-4, surface + 1, 24), BlockRegistry.Sapling);

            // As after a save is reopened: the services start empty and the column loads later.
            streamer.UnloadAll();
            var farming = new FarmingService();
            var vegetation = new VegetationService();
            streamer.LoadNow(-1, 1);
            farming.TrackFrontierColumn(world, -1, 1);
            vegetation.TrackFrontierColumn(world, -1, 1);

            Assert.That(farming.TrackedCropCount, Is.EqualTo(1));
            Assert.That(vegetation.TrackedSaplingCount, Is.EqualTo(1));
            farming.TrackFrontierColumn(world, -1, 1);
            Assert.That(farming.TrackedCropCount, Is.EqualTo(1), "tracking a column again adds nothing");
        }

        [Test]
        public void SimulationsSeeOnlyTheirOwnSideOfTheSeam()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            var core = new BlockPosition(0, 10, 8);
            var frontier = new BlockPosition(-1, 10, 8);
            Assert.That(world.SimSees(core, core + new BlockPosition(1, 0, 0)), Is.True);
            Assert.That(world.SimSees(frontier, frontier + new BlockPosition(-1, 0, 0)), Is.True);
            Assert.That(world.SimSees(core, frontier), Is.False);
            Assert.That(world.SimSees(frontier, core), Is.False);
            Assert.That(world.SimSees(core, new BlockPosition(0, 10, -1)), Is.False, "unloaded is never seen");

            // A frontier leaf is held by a frontier log, not by one across the seam.
            var leaf = new BlockPosition(-3, 12, 8);
            world.SetBlock(new BlockPosition(1, 12, 8), BlockRegistry.BranchwoodLog);
            Assert.That(VegetationService.HasNearbyLog(world, leaf, 4), Is.False);
            world.SetBlock(new BlockPosition(-5, 12, 8), BlockRegistry.BranchwoodLog);
            Assert.That(VegetationService.HasNearbyLog(world, leaf, 4), Is.True);
        }

        [Test]
        public void CoreFluidAtTheSeamSpreadsTheSameWhetherOrNotTheFrontierIsLoaded()
        {
            // The host has the frontier column loaded and a client does not. The source at x = 0
            // must decide the same way on both, so it never spreads across the seam.
            var host = CoreWorld();
            var client = CoreWorld();
            host.LoadFrontierColumn(-1, 0);
            foreach (var world in new[] { host, client })
                for (int x = -16; x < 16; x++)
                for (int z = 0; z < 16; z++)
                {
                    var floor = new BlockPosition(x, 9, z);
                    if (world.Contains(floor)) world.SetBlock(floor, BlockRegistry.MeadowTurf);
                }
            // A drop on the frontier side would pull the flow west if the seam were open.
            host.SetBlock(new BlockPosition(-1, 9, 8), BlockRegistry.Air);
            host.SetBlock(new BlockPosition(-1, 8, 8), BlockRegistry.Air);

            var hostFluid = new FluidFlowService();
            var clientFluid = new FluidFlowService();
            hostFluid.Configure(host, Seed);
            clientFluid.Configure(client, Seed);
            host.BlockChanged += c => hostFluid.OnBlockChanged(host, c);
            client.BlockChanged += c => clientFluid.OnBlockChanged(client, c);

            var source = new BlockPosition(0, 10, 8);
            host.SetBlock(source, BlockRegistry.Freshwater);
            client.SetBlock(source, BlockRegistry.Freshwater);
            for (long tick = 5; tick <= 200; tick += 5)
            {
                hostFluid.Tick(host, tick);
                clientFluid.Tick(client, tick);
            }

            Assert.That(host.GetBlock(new BlockPosition(-1, 10, 8)), Is.EqualTo(BlockRegistry.Air),
                "the core never flows into the frontier");
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            {
                var cell = new BlockPosition(x, 10, z);
                Assert.That(host.GetBlock(cell), Is.EqualTo(client.GetBlock(cell)), $"diverged at {cell}");
            }
            Assert.That(host.GetBlock(new BlockPosition(1, 10, 8)), Is.Not.EqualTo(BlockRegistry.Air), "it does spread east");
        }
    }
}
