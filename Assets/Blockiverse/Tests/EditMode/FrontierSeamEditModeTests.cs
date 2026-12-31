using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    // ADR 0013 review fixes: fixtures deferred into unloaded columns keep both cells, a loaded
    // column's crops and saplings are tracked, and no simulation crosses the core/frontier seam.
    public sealed class FrontierSeamEditModeTests
    {
        const int Seed = 6401;

        static VoxelWorld CoreWorld() => new VoxelWorld(new WorldBounds(64, 128, 64), 16, Seed);

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void GroundThenTrunkThenCrossColumnCrownPublishAcrossBudgetedGuestAndHostFrames(
            bool guest, bool crownFirst) => CheckFrontierTree(guest, crownFirst, false);

        [TestCase(false, true)]
        [TestCase(true, false)]
        public void DiagonalCrownStillWaitsForTerrainOnApproachAndReturn(
            bool guest, bool crownFirst) => CheckFrontierTree(guest, crownFirst, true);

        static void CheckFrontierTree(bool guest, bool crownFirst, bool diagonal)
        {
            var world = new VoxelWorld(new WorldBounds(16, 32, 16), 16, Seed) { SimulatesFrontier = !guest };
            var owner = new GameObject("Tree publication");
            var viewer = new GameObject("Viewer in canopy layer");
            var atlas = new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32, false) { name = BlockVisualAtlas.AuthoredAtlasName };
            var material = new Material(Shader.Find("Sprites/Default")) { mainTexture = atlas };
            try
            {
                viewer.transform.position = new Vector3(-15.5f, 18f, 8.5f);
                var renderer = owner.AddComponent<VoxelWorldRenderer>();
                renderer.VisualRebuildBudget = renderer.ColliderRebuildBudget = 1;
                renderer.Configure(world, BlockRegistry.Default, material, -1,
                    deferInitialRebuild: true, localViewer: viewer.transform);
                var ground = new ChunkCoordinate(-2, 0, 0);
                var trunk = new ChunkCoordinate(-2, 1, 0);
                int crownZ = diagonal ? 1 : 0;
                var crown = new ChunkCoordinate(-1, 1, crownZ);
                var baseCell = new BlockPosition(-17, 15, diagonal ? 15 : 8);
                long retired = 0;
                for (int visit = 0; visit < 2; visit++)
                {
                    // View the canopy first on approach, then come from the other side
                    // after eviction. Both columns can change priority on the return.
                    if (diagonal)
                        viewer.transform.position = visit == 0
                            ? new Vector3(-15.5f, 18, 16.5f)
                            : new Vector3(-28.5f, 17, 4.5f);
                    foreach (int x in crownFirst ? new[] { -1, -2 } : new[] { -2, -1 })
                    {
                        int z = x == -2 ? 0 : crownZ;
                        world.LoadFrontierColumn(x, z);
                        if (x == -2)
                        {
                            world.SetBlock(baseCell, BlockRegistry.MeadowTurf, false);
                            world.SetBlock(new BlockPosition(-17, 16, baseCell.Z), BlockRegistry.BranchwoodLog, false);
                            world.SetBlock(new BlockPosition(-17, 17, baseCell.Z), BlockRegistry.Leafmoss, false);
                        }
                        else world.SetBlock(new BlockPosition(-16, 17, diagonal ? 16 : 8), BlockRegistry.Leafmoss, false);
                        renderer.FrontierColumnLoaded(x, z);
                    }
                    Assert.That(renderer.ChunkRevisions(crown).generation, Is.GreaterThan(retired));
                    int frames = 0;
                    while (renderer.PendingVisualRebuildCount != 0 || renderer.PendingColliderRebuildCount != 0)
                    {
                        Assert.That(++frames, Is.LessThan(16));
                        int pending = renderer.PendingVisualRebuildCount;
                        renderer.RebuildDirty();
                        Assert.That(pending - renderer.PendingVisualRebuildCount, Is.LessThanOrEqualTo(1));
                        var soil = renderer.ChunkRevisions(ground);
                        var tree = renderer.ChunkRevisions(trunk);
                        var leaves = renderer.ChunkRevisions(crown);
                        Assert.That(soil.generation, Is.EqualTo(tree.generation));
                        if (tree.visual != 0)
                        {
                            Assert.That(soil.visual, Is.GreaterThan(0).And.LessThan(tree.visual));
                            Assert.That(soil.solid, Is.EqualTo(soil.visual));
                        }
                        if (leaves.visual != 0)
                        {
                            Assert.That(tree.visual, Is.GreaterThan(0).And.LessThan(leaves.visual));
                            Assert.That(owner.transform.Find("Chunk -2,0,0").GetComponent<MeshCollider>().sharedMesh,
                                Is.Not.Null);
                        }
                    }
                    long first = renderer.ChunkRevisions(crown).visual;
                    Assert.That(first, Is.GreaterThan(0));
                    world.SetBlock(baseCell, BlockRegistry.Graystone);
                    renderer.RebuildDirty();
                    Assert.That(renderer.ChunkRevisions(crown).visual, Is.EqualTo(first),
                        "The last complete crown remains until its updated footing can publish.");
                    Assert.That(owner.transform.Find($"Chunk -1,1,{crownZ}").GetComponent<MeshRenderer>().enabled, Is.True);
                    retired = renderer.ChunkRevisions(crown).generation;
                    foreach (int x in new[] { -1, -2 })
                    {
                        int z = x == -2 ? 0 : crownZ;
                        world.UnloadFrontierColumn(x, z);
                        renderer.FrontierColumnUnloaded(x, z);
                    }
                    Assert.That(renderer.ChunkRevisions(crown).generation, Is.Zero);
                    Assert.That(renderer.ChunkRevisions(ground).solid, Is.Zero);
                }
            }
            finally
            {
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(viewer);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(atlas);
            }
        }

        [TestCase(383, false)]
        [TestCase(383, true)]
        [TestCase(-1, false)]
        [TestCase(-1, true)]
        public void BothBedCellsSurviveAClientReloadAcrossTheCoreBoundary(int z, bool remove)
        {
            var world = new VoxelWorld(new WorldBounds(384, 128, 384), 16, Seed);
            var streamer = new FrontierStreamer(world, Seed);
            int column = z < 0 ? -1 : 24;
            var head = new BlockPosition(8, 126, z);
            var foot = new BlockPosition(8, 126, z + 1);
            streamer.LoadNow(0, column);
            // The host broadcasts the head once. The guest normally keeps no log of core edits.
            world.ApplyPlayerEdit(new BlockChange(head, BlockRegistry.Air, BlockRegistry.WoodenBed), trackChange: remove);
            if (remove)
                world.ApplyPlayerEdit(new BlockChange(head, BlockRegistry.WoodenBed, BlockRegistry.Air), trackChange: false);
            streamer.UnloadAll();
            streamer.LoadNow(0, column);
            Assert.That(world.GetBlock(head), Is.EqualTo(remove ? BlockRegistry.Air : BlockRegistry.WoodenBed));
            Assert.That(world.GetBlock(foot), Is.EqualTo(remove ? BlockRegistry.Air : BlockRegistry.WoodenBedFoot));
        }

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

        [Test]
        public void AStateOnlyCellKeepsItsBlockWhenItsColumnUnloads()
        {
            var world = CoreWorld();
            var streamer = new FrontierStreamer(world, Seed);
            streamer.LoadNow(-1, 1);
            var leaf = new BlockPosition(-8, 100, 20);
            // Break a generated leaf and put one back: the delta reverts, the state stays.
            world.SetBlock(leaf, BlockRegistry.Leafmoss, trackChange: false);
            world.SetBlockState(leaf, BlockState.Persistent);
            Assert.That(world.HasBlockChange(leaf), Is.False);

            streamer.UnloadAll();
            Assert.That(world.HasBlockChange(leaf), Is.True, "the save can still name the block there");
            foreach (var change in world.GetChangedBlocks())
                if (change.Position == leaf)
                    Assert.That(change.NewBlock, Is.EqualTo(BlockRegistry.Leafmoss));
            Assert.That(world.GetBlockState(leaf), Is.EqualTo(BlockState.Persistent));

            streamer.LoadNow(-1, 1);
            Assert.That(world.GetBlock(leaf), Is.EqualTo(BlockRegistry.Leafmoss));
        }

        [Test]
        public void RestingReservoirWakesAfterAnEditAndQuenchesHeatFromAbove()
        {
            var world = CoreWorld();
            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            world.LoadFrontierColumn(-1, 0);
            for (int x = -16; x < 0; x++)
            for (int z = 0; z < 16; z++)
            for (int y = 0; y <= 10; y++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Freshwater, false);

            fluid.TrackFrontierColumn(world, -1, 0);
            Assert.That(fluid.ActiveCellCount, Is.Zero);
            var hot = new BlockPosition(-5, 11, 7);
            world.SetBlock(hot, BlockRegistry.Emberflow, false);
            fluid.TrackFrontierColumn(world, -1, 0);
            world.BlockChanged += c => fluid.OnBlockChanged(world, c);
            var hole = new BlockPosition(-8, 8, 8);
            world.SetBlock(hole, BlockRegistry.Air);
            fluid.Tick(world, 10);
            Assert.That(world.GetBlock(hot), Is.EqualTo(BlockRegistry.BlackBasalt));
            Assert.That(FluidBlocks.IsFreshwater(world.GetBlock(hole)), Is.True);
        }

        [Test]
        public void LargeSectionPalettesDoNotAliasTheFirstEntryOrMissHighIndices()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            for (int i = 0; i < 90; i++)
                world.SetBlock(new BlockPosition(-16 + i % 16, 2, i / 16), new BlockId(1000 + i), false);
            var found = new System.Collections.Generic.List<BlockPosition>();
            var wanted = new System.Collections.Generic.HashSet<BlockId> { new(1000), new(1064), new(1089) };
            world.CollectColumnBlockPositions(-1, 0, wanted, found);
            Assert.That(found, Is.EqualTo(new[]
            {
                new BlockPosition(-16, 2, 0), new BlockPosition(-16, 2, 4), new BlockPosition(-7, 2, 5)
            }));
        }

        [Test]
        public void ARestoredFrontierStreamResumesWhenItsColumnLoads()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            for (int x = -16; x < 0; x++)
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(x, 9, z), BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(-8, 10, 8), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(-7, 10, 8), FluidBlocks.FlowOf(FluidFamily.Freshwater), trackChange: false);

            // As after reopening a save: Configure scans only the core.
            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            Assert.That(fluid.ActiveCellCount, Is.EqualTo(0));

            fluid.TrackFrontierColumn(world, -1, 0);
            Assert.That(fluid.ActiveCellCount, Is.GreaterThan(0), "the stream is live again");
            world.BlockChanged += c => fluid.OnBlockChanged(world, c);
            for (long tick = 5; tick <= 100; tick += 5) fluid.Tick(world, tick);
            Assert.That(world.GetBlock(new BlockPosition(-9, 10, 8)), Is.Not.EqualTo(BlockRegistry.Air), "and it spreads");
        }

        [Test]
        public void ASaveOutInTheFrontierResumesThere()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(64, 128, 64, 16, Seed);
            var saved = new SavedPlayerState { PositionX = -300.5f, PositionY = 72f, PositionZ = 40.2f };
            Assert.That(WorldSaveGeneration.ResumeRegion(settings, saved), Is.EqualTo(new BlockPosition(-301, 72, 40)));
            var beyond = new SavedPlayerState { PositionX = 99999f, PositionY = 72f, PositionZ = 0f };
            Assert.That(WorldSaveGeneration.ResumeRegion(settings, beyond), Is.EqualTo(settings.SpawnPosition));
        }

        [Test]
        public void CropLightBesideTheSeamIsTheSameWhetherOrNotTheFrontierIsLoaded()
        {
            // A roofed nook at the core's west edge, open only toward the frontier.
            var host = CoreWorld();
            var client = CoreWorld();
            host.LoadFrontierColumn(-1, 0);
            var nook = new BlockPosition(0, 10, 8);
            foreach (var world in new[] { host, client })
                foreach (var wall in new[] { new BlockPosition(0, 11, 8), new BlockPosition(0, 9, 8),
                             new BlockPosition(1, 10, 8), new BlockPosition(0, 10, 7), new BlockPosition(0, 10, 9) })
                    world.SetBlock(wall, BlockRegistry.MeadowTurf, trackChange: false);
            // The host has loaded solid ground on the far side of the seam; the client has nothing there.
            host.SetBlock(new BlockPosition(-1, 10, 8), BlockRegistry.MeadowTurf, trackChange: false);

            float hostLight = VoxelLightSampler.SampleSkyExposure(host, BlockRegistry.Default, nook, simulation: true);
            float clientLight = VoxelLightSampler.SampleSkyExposure(client, BlockRegistry.Default, nook, simulation: true);
            Assert.That(hostLight, Is.EqualTo(clientLight));
            Assert.That(VoxelLightSampler.SampleSkyExposure(host, BlockRegistry.Default, nook),
                Is.Not.EqualTo(VoxelLightSampler.SampleSkyExposure(client, BlockRegistry.Default, nook)),
                "presentation light still sees what is loaded; only the simulation is seam-stable");
        }

        [Test]
        public void AFelledFrontierTreesCanopyDecays()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            var log = new BlockPosition(-8, 20, 8);
            var leaf = new BlockPosition(-7, 21, 8);
            world.SetBlock(log, BlockRegistry.BranchwoodLog, trackChange: false);
            world.SetBlock(leaf, BlockRegistry.Leafmoss, trackChange: false);

            var vegetation = new VegetationService();
            vegetation.TickLeafDecay(world, 120); // seeds the core; this leaf is in the frontier
            world.SetBlock(log, BlockRegistry.Air, trackChange: false);
            vegetation.MarkLeafDecayCandidates(world, log);
            vegetation.TickLeafDecay(world, 120);
            Assert.That(world.GetBlock(leaf), Is.EqualTo(BlockRegistry.Air), "felling marks the frontier canopy");

            // A canopy restored without its tree (the column reloaded after the felling).
            world.SetBlock(leaf, BlockRegistry.Leafmoss, trackChange: false);
            vegetation.TrackFrontierColumn(world, -1, 0);
            vegetation.TickLeafDecay(world, 120);
            Assert.That(world.GetBlock(leaf), Is.EqualTo(BlockRegistry.Air), "loading a column checks its leaves");
        }

        [Test]
        public void ARegionEditRefusesASelectionThatCrossesAnUnloadedColumn()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            var edits = new WorldEditService();
            // Both corners are loaded; the cell (-1, 10, 16) is in column (-1, 1), which is not.
            var result = edits.Fill(world, new BlockPosition(-1, 10, 15), new BlockPosition(0, 10, 16), BlockRegistry.MeadowTurf);
            Assert.That(result, Is.EqualTo(WorldEditResult.OutOfBounds));
            world.LoadFrontierColumn(-1, 1);
            Assert.That(edits.Fill(world, new BlockPosition(-1, 10, 15), new BlockPosition(0, 10, 16), BlockRegistry.MeadowTurf),
                Is.EqualTo(WorldEditResult.Success));
        }

        [TestCase(17, 25)]
        [TestCase(-1, -15)]
        public void VerticalSectionsMatchPointReadsThroughPartialRoofAndEmptySpace(int x, int z)
        {
            var world = new VoxelWorld(new WorldBounds(32, 51, 32), 16, Seed);
            if (x < 0) world.LoadFrontierColumn(-1, -1);
            world.SetBlock(new BlockPosition(x, 15, z), BlockRegistry.Graystone, false);
            world.SetBlock(new BlockPosition(x, 16, z), BlockRegistry.Freshwater, false);
            world.SetBlock(new BlockPosition(x, 50, z), BlockRegistry.Graystone, false);
            var blocks = new BlockId[VoxelWorld.StorageSectionHeight];
            for (int section = 0; section < 4; section++)
            {
                int count = world.ReadVerticalSection(x, section, z, blocks);
                int expected = section == 2 ? 0 : section == 3 ? 3 : 16;
                Assert.That(count, Is.EqualTo(expected));
                for (int i = 0; i < count; i++)
                    Assert.That(blocks[i], Is.EqualTo(world.GetBlock(new BlockPosition(x, section * 16 + i, z))));
            }
            Assert.That(world.ReadVerticalSection(-32, 0, z, blocks), Is.Zero);
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            Assert.That(sky.HasSkyAccess(new BlockPosition(x, 49, z)), Is.False);
            Assert.That(sky.HasSkyAccess(new BlockPosition(x, 50, z)), Is.True);
            Assert.That(sky.HasSkyAccess(new BlockPosition(x, 1, z + 1)), Is.True);
        }

        [Test]
        public void BorderFeedersRecoverAllFourFacesAcrossSectionsAndPartialRoof()
        {
            var world = new VoxelWorld(new WorldBounds(16, 35, 16), 16, Seed);
            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            world.LoadFrontierColumn(-2, -2);
            var seams = new[]
            {
                (source: new BlockPosition(-33, 15, -22), flow: new BlockPosition(-32, 15, -22)),
                (source: new BlockPosition(-16, 16, -22), flow: new BlockPosition(-17, 16, -22)),
                (source: new BlockPosition(-22, 31, -33), flow: new BlockPosition(-22, 31, -32)),
                (source: new BlockPosition(-22, 34, -16), flow: new BlockPosition(-22, 34, -17))
            };
            foreach (var (source, flow) in seams)
            {
                world.LoadFrontierColumn(source.X >> 4, source.Z >> 4);
                world.SetBlock(source, BlockRegistry.Freshwater, false);
                world.SetBlock(flow, FluidBlocks.FlowOf(FluidFamily.Freshwater), false);
            }
            fluid.TrackFrontierColumn(world, -2, -2);
            foreach (var seam in seams)
                Assert.That(world.FlowLevel(seam.flow), Is.EqualTo(FluidBlocks.FlowDistance(FluidFamily.Freshwater) - 1));
        }

        [Test]
        public void ASourceBesideALoadingColumnWakesAndFlowsIntoIt()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            // A source at the east edge of column (-1, 0), walled in on every side but the west,
            // where column (-2, 0) is not loaded yet.
            var source = new BlockPosition(-16, 20, 8);
            foreach (var wall in new[] { new BlockPosition(-16, 19, 8), new BlockPosition(-15, 20, 8),
                         new BlockPosition(-16, 20, 7), new BlockPosition(-16, 20, 9) })
                world.SetBlock(wall, BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(source, BlockRegistry.Freshwater, trackChange: false);

            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            fluid.TrackFrontierColumn(world, -1, 0);
            world.BlockChanged += c => fluid.OnBlockChanged(world, c);
            for (long tick = 5; tick <= 50; tick += 5) fluid.Tick(world, tick);
            Assert.That(fluid.ActiveCellCount, Is.EqualTo(0), "dormant against the unloaded column");

            // The column loads silently (no change events), as streaming does.
            world.LoadFrontierColumn(-2, 0);
            var west = new BlockPosition(-17, 20, 8);
            fluid.TrackFrontierColumn(world, -2, 0);
            for (long tick = 55; tick <= 150; tick += 5) fluid.Tick(world, tick);
            Assert.That(FluidBlocks.IsFluid(world.GetBlock(west)), Is.True, "loading the column wakes it");
        }

        [Test]
        public void DrainingBesideAnUnloadedColumnDoesNotReadIt()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            world.LoadFrontierColumn(-2, 0);
            for (int x = -32; x < 0; x++)
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(x, 19, z), BlockRegistry.MeadowTurf, trackChange: false);
            var source = new BlockPosition(-14, 20, 8);
            world.SetBlock(source, BlockRegistry.Freshwater, trackChange: false);

            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            fluid.TrackFrontierColumn(world, -1, 0);
            fluid.TrackFrontierColumn(world, -2, 0);
            world.BlockChanged += c => fluid.OnBlockChanged(world, c);
            for (long tick = 5; tick <= 200; tick += 5) fluid.Tick(world, tick);
            Assert.That(FluidBlocks.IsFluid(world.GetBlock(new BlockPosition(-17, 20, 8))), Is.True,
                "the stream crosses into column (-2, 0)");

            // The far column unloads with cached levels; then the source is taken away.
            world.UnloadFrontierColumn(-2, 0);
            Assert.DoesNotThrow(() =>
            {
                world.SetBlock(source, BlockRegistry.Air);
                for (long tick = 205; tick <= 400; tick += 5) fluid.Tick(world, tick);
            });
        }

        [Test]
        public void AnUnloadedContainerIsKnownByItsRecordedBlock()
        {
            var world = CoreWorld();
            var basket = new BlockPosition(-8, 20, 8);
            world.RecordUnloadedChange(basket, BlockRegistry.ReedBasket);
            Assert.That(world.TryGetKnownBlock(basket, out var block), Is.True);
            Assert.That(block, Is.EqualTo(BlockRegistry.ReedBasket));
            Assert.That(ContainerInventoryStore.SlotCountFor(block), Is.EqualTo(8));
            Assert.That(world.TryGetKnownBlock(new BlockPosition(-8, 21, 8), out _), Is.False);
        }

        [Test]
        public void ABedWhoseFootIsInAnUnloadedColumnLandsWithoutThrowing()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            // A bed at Z=15 has its foot at Z=16, in column (-1, 1), which this peer has not loaded.
            var head = new BlockPosition(-8, 20, 15);
            Assert.DoesNotThrow(() =>
                world.ApplyPlayerEdit(new BlockChange(head, BlockRegistry.Air, BlockRegistry.WoodenBed), trackChange: false));
            Assert.That(world.GetBlock(head), Is.EqualTo(BlockRegistry.WoodenBed));

            world.LoadFrontierColumn(-1, 1);
            world.ReapplyChanges(-1, 1);
            Assert.That(world.GetBlock(new BlockPosition(-8, 20, 16)), Is.EqualTo(BlockRegistry.WoodenBedFoot),
                "the foot waited for its column");
        }

        [Test]
        public void UndoAfterItsColumnUnloadsWaitsInsteadOfThrowing()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            var edits = new WorldEditService();
            var cell = new BlockPosition(-8, 20, 8);
            Assert.That(edits.Fill(world, cell, cell, BlockRegistry.MeadowTurf), Is.EqualTo(WorldEditResult.Success));

            world.UnloadFrontierColumn(-1, 0);
            Assert.That(edits.Undo(world), Is.EqualTo(WorldEditResult.OutOfBounds));

            world.LoadFrontierColumn(-1, 0);
            world.ReapplyChanges(-1, 0);
            Assert.That(edits.Undo(world), Is.EqualTo(WorldEditResult.Success), "the entry was kept");
            Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.Air));
            world.UnloadFrontierColumn(-1, 0);
            Assert.That(edits.Redo(world), Is.EqualTo(WorldEditResult.OutOfBounds));
        }

        [Test]
        public void ASightRayThroughAnUnloadedColumnIsBlocked()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            // Both ends are loaded; the corner cell (-1, 70, 16) is in column (-1, 1), which is not.
            bool clear = true;
            Assert.DoesNotThrow(() => clear = NpcNavigation.Clear(world, BlockRegistry.CreateDefault(),
                new BlockPosition(-1, 70, 15), new BlockPosition(0, 70, 16)));
            Assert.That(clear, Is.False);
        }

        [Test]
        public void AStreamCutOffWhileItsColumnWasUnloadedDrainsWhenItReturns()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, 0);
            world.LoadFrontierColumn(-2, 0);
            // A tracked basin floor, walled on every side, running across both columns.
            for (int x = -32; x < 0; x++)
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(x, 19, z), BlockRegistry.MeadowTurf);
            var source = new BlockPosition(-15, 20, 8);
            world.SetBlock(source, BlockRegistry.Freshwater);

            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            fluid.TrackFrontierColumn(world, -1, 0);
            fluid.TrackFrontierColumn(world, -2, 0);
            world.BlockChanged += c => fluid.OnBlockChanged(world, c);
            long tick = 0;
            for (int i = 0; i < 60; i++) fluid.Tick(world, tick += 5);
            var fed = new BlockPosition(-18, 20, 8);
            Assert.That(FluidBlocks.IsFlow(world.GetBlock(fed)), Is.True, "the stream reaches column (-2, 0)");

            // Away: the far column unloads, and its inlet is removed and sealed next door.
            world.UnloadFrontierColumn(-2, 0);
            world.SetBlock(source, BlockRegistry.Air);
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(-16, 20, z), BlockRegistry.MeadowTurf);
            for (int i = 0; i < 60; i++) fluid.Tick(world, tick += 5);

            world.LoadFrontierColumn(-2, 0);
            world.ReapplyChanges(-2, 0);
            Assert.That(FluidBlocks.IsFlow(world.GetBlock(fed)), Is.True, "the stranded water came back with the column");
            fluid.TrackFrontierColumn(world, -2, 0);
            for (int i = 0; i < 120; i++) fluid.Tick(world, tick += 5);
            Assert.That(world.GetBlock(fed), Is.EqualTo(BlockRegistry.Air), "with no source left it drains");
        }

        [Test]
        public void AGuestKeepsVisibleWaterLevelsWithoutQueuingFrontierSimulation()
        {
            var world = CoreWorld();
            world.SimulatesFrontier = false;
            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            world.LoadFrontierColumn(-1, 0);
            var source = new BlockPosition(-1, 22, 8);
            var falling = new BlockPosition(-1, 21, 8);
            world.SetBlock(source, BlockRegistry.Freshwater);
            world.SetBlock(falling, FluidBlocks.FlowOf(FluidFamily.Freshwater));
            fluid.TrackFrontierColumn(world, -1, 0);
            Assert.That(world.FlowLevel(falling), Is.Positive);
            Assert.That(fluid.ActiveCellCount, Is.Zero);
            world.BlockChanged += c => fluid.OnBlockChanged(world, c);
            world.SetBlock(new BlockPosition(-1, 20, 8), FluidBlocks.FlowOf(FluidFamily.Freshwater));
            world.LoadFrontierColumn(-2, 0);
            fluid.TrackFrontierColumn(world, -2, 0);
            Assert.That(fluid.ActiveCellCount, Is.Zero);
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void CascadesOnlySprayIntoLoadedSpaceAtTheFrontier(FluidFamily family)
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, -1);
            world.LoadFrontierColumn(-2, -1);
            var lip = new BlockPosition(-16, 5, -8);
            var pool = new BlockPosition(-16, 4, -8);
            var landing = new BlockPosition(-17, 4, -8);
            var eye = new Vector3(-16.5f, 6, -8);
            var field = new CascadeImpacts();
            var group = family == FluidFamily.Emberflow ? field.Embers : field.Water;
            world.BindFlowLevels(new System.Collections.Generic.Dictionary<BlockPosition, int> { [lip] = 1 });
            world.SetBlock(lip, FluidBlocks.SourceOf(family));
            world.SetBlock(pool, FluidBlocks.SourceOf(family));
            world.SetBlock(landing, FluidBlocks.SourceOf(family));
            field.Sample(world, eye);
            Assert.That(field.Any, Is.False, "Static pools are silent.");
            world.SetBlock(lip, FluidBlocks.FlowOf(family));
            field.Sample(world, eye);
            Assert.That(group.Count, Is.EqualTo(1));
            Assert.That(group.Nearest.Value.Family, Is.EqualTo(family));
            world.UnloadFrontierColumn(-2, -1);
            field.Sample(world, eye);
            Assert.That(field.Any, Is.False);
        }

        [Test]
        public void GeneratedMineralsOnlyRefreshTheLocalSeam()
        {
            // The frontier cap visible at the end of the seed 6401 night walk.
            // Count requested layers before the renderer coalesces neighbouring arrivals.
            var world = new VoxelWorld(new WorldBounds(384, 128, 384), 16, Seed);
            var stream = new FrontierStreamer(world, Seed);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            var queue = new ChunkRebuildQueue(world, null, index);
            int requests = 0, distant = 0;
            stream.ColumnLoaded += (x, z) =>
            {
                index.LoadColumn(x, z);
                queue.MarkColumn(x, z);
                foreach (var c in queue.DrainDirtyChunks())
                {
                    ++requests;
                    if (Mathf.Abs(c.X - x) > 1 || Mathf.Abs(c.Z - z) > 1) ++distant;
                }
            };
            for (int dz = 6; dz <= 10; dz++)
            for (int dx = -10; dx <= 10; dx++)
                if (dx * dx + dz * dz <= 100) stream.LoadNow(11 + dx, 18 + dz);

            TestContext.WriteLine($"{world.FrontierColumnCount} columns, {index.Count} sources, {requests} requests, {distant} beyond seam");
            Assert.That(index.Count, Is.Positive);
            Assert.That(requests, Is.Positive);
            Assert.That(distant, Is.Zero, "Short mineral and fluid light cannot cross a full column");

            // Compare every probe box against a full range query. No discarded
            // voxel may be inside the radius of any probe in the box.
            var full = new List<BlockPosition>();
            var nearby = new List<BlockPosition>();
            int considered = 0, retained = 0;
            const int r = VoxelLightSampler.MaxEmitterReachDistance;
            foreach (var (x, z) in world.FrontierColumns())
            for (int y = 0; y < world.Bounds.Height; y += 16)
            {
                var min = new BlockPosition(16 * x - 4, y - 4, 16 * z - 4);
                var max = min + new BlockPosition(23, 23, 23);
                full.Clear();
                nearby.Clear();
                index.CollectInRange(min + new BlockPosition(-r, -r, -r), max + new BlockPosition(r, r, r), full);
                index.CollectVisualSources(min, max, nearby);
                considered += full.Count;
                retained += nearby.Count;
                int cursor = 0;
                foreach (var p in full)
                {
                    if (cursor < nearby.Count && p == nearby[cursor]) { cursor++; continue; }
                    int Gap(int v, int lo, int hi) => Mathf.Max(0, Mathf.Max(lo - v - 1, v - hi - 1));
                    int dx = Gap(p.X, min.X, max.X), dy = Gap(p.Y, min.Y, max.Y), dz = Gap(p.Z, min.Z, max.Z);
                    int radius = LightSources.Get(world.GetBlock(p)).Radius;
                    if (dx * dx + dy * dy + dz * dz <= radius * radius)
                        Assert.Fail($"Missing light {p} within reach of {min} to {max}");
                }
                Assert.That(cursor, Is.EqualTo(nearby.Count), "Preserve source order");
            }
            TestContext.WriteLine($"Generated light candidates {retained} of {considered}");
            Assert.That(retained, Is.Positive.And.LessThan(considered));
            queue.Detach();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyLightsThatReachPastTheSeamRefreshTheSecondRing(bool fromWest)
        {
            var world = CoreWorld();
            int column = fromWest ? -1 : 4;
            int first = fromWest ? 0 : 3, second = fromWest ? 1 : 2;
            world.LoadFrontierColumn(column, 1);
            var source = new BlockPosition(fromWest ? -1 : 64, 64, 24);
            world.SetBlock(source, BlockRegistry.StaropalGeode);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            var queue = new ChunkRebuildQueue(world, null, index);
            var target = new ChunkCoordinate(second, 4, 1);
            void Check(bool reaches)
            {
                queue.MarkColumn(column, 1);
                var dirty = queue.DrainDirtyChunks();
                Assert.That(dirty, Does.Contain(new ChunkCoordinate(first, 0, 0)), "Diagonal seam, bottom layer");
                Assert.That(dirty, Does.Contain(new ChunkCoordinate(first, 7, 2)), "Diagonal seam, top layer");
                if (reaches) Assert.That(dirty, Does.Contain(target), "Light across a full intervening column");
                else Assert.That(dirty, Has.No.Member(target), "Outside the short light's reach");
                Assert.That(dirty, Has.No.Member(new ChunkCoordinate(second, 4, 3)), "Beyond the sphere, inside its box");
            }

            Check(false);
            // Replacing one active emitter with another preserves its index membership.
            world.SetBlock(source, BlockRegistry.EverlightLantern);
            queue.DrainDirtyChunks();
            Check(true);
            world.SetBlock(source, BlockRegistry.Glowwick);
            queue.DrainDirtyChunks();
            Check(false);
            world.UnloadFrontierColumn(column, 1);
            Check(false);
            index.UnloadColumn(column, 1);
            Assert.That(index.Count, Is.Zero);
            queue.Detach();
        }

        [Test]
        public void LoadingAndReleasingACornerLampRefreshesItsFullLightRange()
        {
            var world = new VoxelWorld(new WorldBounds(384, 128, 384), 16, Seed);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            var queue = new ChunkRebuildQueue(world, null, index);
            var lamp = new BlockPosition(384, 65, 384);
            var near = new ChunkCoordinate(23, 4, 23);
            var far = new ChunkCoordinate(22, 4, 23);
            var outside = new ChunkCoordinate(21, 4, 23);
            world.LoadFrontierColumn(24, 24);
            world.SetBlock(lamp, BlockRegistry.LumenLamp);
            world.UnloadFrontierColumn(24, 24);
            index.UnloadColumn(24, 24);
            queue.DrainDirtyChunks();
            world.LoadFrontierColumn(24, 24);
            world.ReapplyChanges(24, 24);
            index.LoadColumn(24, 24);
            Assert.That(index.Contains(lamp), Is.True);
            queue.MarkColumn(24, 24);
            var dirty = queue.DrainDirtyChunks();
            Assert.That(dirty, Does.Contain(near));
            Assert.That(dirty, Does.Contain(far));
            Assert.That(dirty, Has.No.Member(outside));
            world.UnloadFrontierColumn(24, 24);
            queue.MarkColumn(24, 24);
            index.UnloadColumn(24, 24);
            dirty = queue.DrainDirtyChunks();
            Assert.That(dirty, Does.Contain(near));
            Assert.That(dirty, Does.Contain(far));
            Assert.That(dirty, Has.No.Member(outside));
            Assert.That(dirty, Has.No.Member(new ChunkCoordinate(24, 4, 24)));
            queue.Detach();
        }

        [Test]
        public void RepeatedWetTripsRetainOnlyTheLoadedWindow()
        {
            var world = CoreWorld();
            var fluid = new FluidFlowService();
            fluid.Configure(world, Seed);
            int peak = 0;
            long tick = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                long bytes = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 1; i <= 64; i++)
                {
                    world.LoadFrontierColumn(-i, 0);
                    for (int z = 0; z < 16; z++)
                    {
                        var source = new BlockPosition(-i * 16, 20, z);
                        world.SetBlock(source, BlockRegistry.Freshwater, false);
                        world.SetBlock(source + new BlockPosition(0, -1, 0), FluidBlocks.FlowOf(FluidFamily.Freshwater), false);
                    }
                    fluid.TrackFrontierColumn(world, -i, 0);
                    peak = System.Math.Max(peak, fluid.ActiveCellCount);
                    world.UnloadFrontierColumn(-i, 0);
                    fluid.UntrackFrontierColumn(-i, 0);
                    fluid.Tick(world, tick += 20);
                }
                timer.Stop();
                long heapDelta = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() - bytes;
                TestContext.WriteLine($"Wet route {pass + 1} / 64 columns, {timer.Elapsed.TotalMilliseconds:F2} ms, " +
                    $"{heapDelta} bytes change in managed heap, peak {peak} active cells, {fluid.ActiveCellCount} remaining.");
                Assert.That(fluid.ActiveCellCount, Is.Zero);
                Assert.That(world.HasSupportedFlows, Is.False);
                Assert.That(peak, Is.InRange(1, 32));
            }
        }

        [Test]
        public void RebindingLightingIndexesIncludesExistingFrontierAndForgetsRetiredColumns()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-1, -1);
            var lamp = new BlockPosition(-8, 8, -8);
            world.SetBlock(lamp, BlockRegistry.Glowwick);
            world.SetBlock(new BlockPosition(-8, 12, -8), BlockRegistry.Graystone);
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
            Assert.That(index.Contains(lamp), Is.True);
            Assert.That(sky.HasSkyAccess(lamp), Is.False);
            world.UnloadFrontierColumn(-1, -1);
            index.Rebuild();
            sky.Rebuild();
            Assert.That(index.Contains(lamp), Is.False);
            Assert.That(sky.HasSkyAccess(lamp), Is.True);
        }

        [Test]
        public void RestoredFrontierLightSlotsMatchTheSharedIndexWithoutRelightingSubmergedWicks()
        {
            var world = CoreWorld();
            var index = new VoxelEmitterIndex(world, BlockRegistry.Default);
            var host = new GameObject("Shared frontier emitters");
            try
            {
                var lights = host.AddComponent<GlowwickLightManager>();
                lights.Configure(world, BlockRegistry.Default, sharedEmitters: index);
                world.LoadFrontierColumn(-1, -1);
                var lamp = new BlockPosition(-16, 8, -16);
                var wick = new BlockPosition(-1, 8, -1);
                world.SetBlock(lamp, BlockRegistry.LumenLamp);
                world.SetBlock(wick, BlockRegistry.Glowwick);
                world.SetBlock(new BlockPosition(-1, 9, -1), BlockRegistry.Freshwater);
                world.UnloadFrontierColumn(-1, -1);
                lights.UnloadColumn(-1, -1);
                world.LoadFrontierColumn(-1, -1);
                world.ReapplyChanges(-1, -1);
                index.LoadColumn(-1, -1);
                lights.LoadColumn(-1, -1);
                Assert.That(index.Count, Is.EqualTo(1));
                Assert.That(lights.ActiveEmitterCount, Is.EqualTo(index.Count));
                Assert.That(lights.IsTrackingEmitter(lamp), Is.True);
                Assert.That(lights.IsTrackingEmitter(wick), Is.False);
                world.UnloadFrontierColumn(-1, -1);
                lights.UnloadColumn(-1, -1);
                Assert.That(lights.ActiveEmitterCount, Is.Zero);
                Assert.That(index.Count, Is.EqualTo(1), "Only the world owner may retire the shared bucket.");
                index.UnloadColumn(-1, -1);
                Assert.That(index.Count, Is.Zero);
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [Test]
        public void UnloadingAColumnFreesItsEmitterBuckets()
        {
            var world = CoreWorld();
            var index = new VoxelEmitterIndex(world, BlockRegistry.CreateDefault());
            int baseline = index.BucketCount;
            world.LoadFrontierColumn(-1, 0);
            world.SetBlock(new BlockPosition(-8, 20, 8), BlockRegistry.Glowwick, trackChange: false);
            index.LoadColumn(-1, 0);
            Assert.That(index.BucketCount, Is.EqualTo(baseline + 1));

            world.UnloadFrontierColumn(-1, 0);
            index.UnloadColumn(-1, 0);
            Assert.That(index.BucketCount, Is.EqualTo(baseline), "the bucket is released, not just emptied");
        }

        [Test]
        public void ARestoredFrontierMirrorIsRegisteredWhenItsColumnLoads()
        {
            var world = CoreWorld();
            var host = new GameObject("Frontier Mirror Manager");
            try
            {
                var mirrors = host.AddComponent<BlockiverseMirrorSurfaceManager>();
                mirrors.Configure(world, BlockRegistry.CreateDefault());
                var pane = new BlockPosition(-8, 20, 8);
                world.RecordUnloadedChange(pane, BlockRegistry.MirrorPane);
                world.LoadFrontierColumn(-1, 0);
                world.ReapplyChanges(-1, 0);
                Assert.That(mirrors.MirrorCount, Is.EqualTo(0), "no event announced it");

                mirrors.LoadColumn(-1, 0);
                Assert.That(mirrors.MirrorCount, Is.EqualTo(1));
                mirrors.UnloadColumn(-1, 0);
                Assert.That(mirrors.MirrorCount, Is.EqualTo(0));
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void WeatherIsSampledUnderTheFrontierRoofThePlayerIsUnder()
        {
            var world = CoreWorld();
            world.LoadFrontierColumn(-2, 0);
            Assert.That(WeatherFeedbackController.HeadCell(world, new Vector3(-20.5f, 70.5f, 8.5f)),
                Is.EqualTo(new BlockPosition(-21, 70, 8)), "a loaded frontier head is sampled where it is");
            Assert.That(WeatherFeedbackController.HeadCell(world, new Vector3(-40.5f, 70.5f, 8.5f)),
                Is.EqualTo(new BlockPosition(0, 70, 8)), "an unloaded one still clamps to the core");
        }
    }
}
