using System.IO;
using System.Globalization;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WorldSaveEditModeTests
    {
        [Test]
        public void CreationRulesAndFirstJoinReceiptsSurviveEvenWithoutInventories()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var options = new WorldCreationOptions(StartingBiome.Highlands, StartingTime.Sunset,
                    hungerAndThirstEnabled: false, storyEnabled: false);
                var world = WorldSaveGeneration.GenerateNewWorld(WorldPresetIds.SurvivalTerrain, 6401, 192, 192, options).World;
                var bag = new Inventory();
                bag.SetSlot(0, new ItemStack(ItemId.Graystone, 3));
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(world, bag, "local_player"));
                Assert.That(bag.GetSlot(0).Count, Is.EqualTo(3));
                Assert.That(bag.GetSlot(1), Is.EqualTo(ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodSpade)));
                Assert.That(bag.GetSlot(2), Is.EqualTo(new ItemStack(ItemId.Glowwick, 1)));
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(world, new Inventory(), "guest"));
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(world, new Inventory(), "guest"), Is.False);
                service.Save(path, "Rules", world, gameMode: "survival", worldPreset: WorldPresetIds.SurvivalTerrain);
                var loaded = service.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                Assert.That(loaded.Data.CreationOptions.Packed, Is.EqualTo(world.CreationOptions.Packed));
                Assert.That(loaded.Data.StarterRecipients, Is.EquivalentTo(new[] { "local_player", "guest" }));
                var restored = WorldSaveGeneration.Regenerate(loaded.Data).World;
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(restored, new Inventory(), "guest"), Is.False);
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(restored, new Inventory(), "late"));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [Test]
        public void StarterLedgerStaysSmallEnoughToSaveAfterEndlessNewIdentities()
        {
            string path = CreateTempSavePath();
            try
            {
                const int extra = 10;
                string Identity(int i) => i.ToString("x8").PadRight(92, 'f');
                var world = CreateDefaultWorld();
                for (int i = 0; i < VoxelWorld.MaxStarterRecipients + extra; i++) world.AddStarterRecipient(Identity(i));
                Assert.That(world.StarterRecipients.Count, Is.EqualTo(VoxelWorld.MaxStarterRecipients));
                Assert.That(world.HasStarterRecipient(Identity(extra - 1)), Is.False);
                Assert.That(world.HasStarterRecipient(Identity(extra)), Is.True);

                var service = new WorldSaveService();
                service.Save(path, "Busy server", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                var loaded = service.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                var restored = CreateDefaultWorld();
                restored.RestoreStarterRecipients(loaded.Data.StarterRecipients);
                Assert.That(restored.StarterRecipients, Is.EqualTo(world.StarterRecipients));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [Test]
        public void LanternPostFacingAndDormantFuelSurviveReload()
        {
            string path = CreateTempSavePath();
            try
            {
                var world = CreateDefaultWorld();
                var service = new WorldSaveService();
                var post = new BlockPosition(5, world.Bounds.Height - 6, 6);
                var lamp = post + new BlockPosition(0, 1, 0);
                world.SetBlock(post + new BlockPosition(0, -1, 0), BlockRegistry.WorkPlank);
                world.SetBlock(post, BlockRegistry.LanternPost, true, 6);
                world.SetBlock(lamp, BlockRegistry.Lantern, true, LanternFuel.StarterState);
                LanternFuel.Advance(world, lamp, 300, 8);
                service.Save(path, "Lanterns", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                var loaded = CreateDefaultWorld();
                var save = service.Load(path);
                Assert.That(save.Success, Is.True, save.Error);
                save.ApplyTo(loaded);
                Assert.That(loaded.GetBlock(post), Is.EqualTo(BlockRegistry.LanternPost));
                Assert.That(loaded.GetBlockState(post), Is.EqualTo(6));
                Assert.That(loaded.GetBlock(lamp), Is.EqualTo(BlockRegistry.Lantern));
                Assert.That(loaded.GetBlockState(lamp), Is.EqualTo(LanternFuel.StarterState | LanternFuel.DaylightStandby));
                LanternFuel.Advance(loaded, lamp, 1, 6);
                Assert.That(loaded.GetBlockState(lamp), Is.EqualTo(
                    LanternFuel.Burn(LanternFuel.StarterState, 1, loaded.Difficulty, loaded.DayTicks)));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [Test]
        public void FireplaceSaveRestoresExactFuelAndDoesNotRelightSpentGeneratedHearths()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var world = CreateDefaultWorld();
                var lit = new BlockPosition(5, world.Bounds.Height - 6, 6);
                var spent = lit + new BlockPosition(2, 0, 0);
                var chimney = lit + new BlockPosition(0, 1, 0);
                world.SetBlock(lit, BlockRegistry.Fireplace, true, FireplaceFuel.FullState);
                world.SetBlock(chimney, BlockRegistry.Chimney);
                world.SetBlock(spent, BlockRegistry.Fireplace, false, FireplaceFuel.FullState);
                FireplaceFuel.Advance(world, lit, 123);
                FireplaceFuel.Advance(world, spent, int.MaxValue);
                service.Save(path, "Hearth", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                var loaded = CreateDefaultWorld();
                loaded.SetBlock(spent, BlockRegistry.Fireplace, false, FireplaceFuel.FullState);
                var emitters = new VoxelEmitterIndex(loaded, BlockRegistry.Default);
                loaded.BlockChanged += edit => emitters.ApplyChange(edit);
                var save = service.Load(path);
                Assert.That(save.Success, Is.True, save.Error);
                save.ApplyTo(loaded);
                Assert.That(loaded.GetBlockState(lit), Is.EqualTo(world.GetBlockState(lit)));
                Assert.That(loaded.GetBlock(chimney), Is.EqualTo(BlockRegistry.Chimney));
                Assert.That(loaded.GetBlockState(spent), Is.EqualTo(FireplaceFuel.EmptyState));
                Assert.That(emitters.Contains(lit), Is.True);
                Assert.That(emitters.Contains(spent), Is.False);
            }
            finally { DeleteIfExists(path); }
        }

        [Test]
        public void BerryGrowthResumesFromTheSavedPartialDay()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var world = CreateDefaultWorld();
                var bush = new BlockPosition(5, world.Bounds.Height - 6, 6);
                // A naturally generated bush has no block-change record.
                // Its partial interval state alone must survive the snapshot.
                world.SetBlock(bush, BlockRegistry.Berrybush_S2, trackChange: false);
                var farming = new FarmingService();
                farming.ConfigureDeterministicGrowth(world.Seed);
                farming.TrackCrop(bush);
                farming.TickGrowth(world, 0L);
                const int partialDay = SimulationTime.GrowthPeriodsPerDay - 1;
                long elapsed = partialDay * world.GrowthIntervalTicks;
                farming.TickGrowth(world, elapsed);
                Assert.That(world.GetBlockState(bush), Is.EqualTo(partialDay));
                service.Save(path, "Berries", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                var loaded = CreateDefaultWorld();
                var save = service.Load(path);
                Assert.That(save.Success);
                save.ApplyTo(loaded);
                Assert.That(loaded.GetBlock(bush), Is.EqualTo(BlockRegistry.Berrybush_S2));
                Assert.That(loaded.GetBlockState(bush), Is.EqualTo(partialDay));
                var resumed = new FarmingService();
                resumed.ConfigureDeterministicGrowth(loaded.Seed);
                resumed.ScanAndTrackCrops(loaded);
                resumed.TickGrowth(loaded, elapsed);
                resumed.TickGrowth(loaded, elapsed + loaded.GrowthIntervalTicks);
                Assert.That(loaded.GetBlock(bush), Is.EqualTo(BlockRegistry.Berrybush_S3));
                Assert.That(loaded.GetBlockState(bush), Is.Zero);
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [Test]
        public void StairFacingAndRemovedMiddlePieceSurviveReload()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var world = CreateDefaultWorld();
                var a = new BlockPosition(5, world.Bounds.Height - 6, 6);
                var middle = a + new BlockPosition(-1, 1, 0);
                var b = a + new BlockPosition(-2, 2, 0);
                world.SetBlock(a, BlockRegistry.WoodenStairs, true, 6);
                world.SetBlock(middle, BlockRegistry.WoodenStairs, true, 6);
                world.SetBlock(b, BlockRegistry.CutstoneStairs, true, 6);
                world.SetBlock(middle, BlockRegistry.Air);
                service.Save(path, "Stairs", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                var loaded = CreateDefaultWorld();
                var save = service.Load(path);
                Assert.That(save.Success);
                save.ApplyTo(loaded);
                Assert.That(loaded.GetBlock(a), Is.EqualTo(BlockRegistry.WoodenStairs));
                Assert.That(loaded.GetBlockState(a), Is.EqualTo(6));
                Assert.That(loaded.GetBlock(middle), Is.EqualTo(BlockRegistry.Air));
                Assert.That(loaded.GetBlockState(middle), Is.Zero);
                Assert.That(loaded.GetBlock(b), Is.EqualTo(BlockRegistry.CutstoneStairs));
                Assert.That(loaded.GetBlockState(b), Is.EqualTo(6));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [Test]
        public void IncompatibleModeIsRejectedBeforeWritingAndBeforeLoading()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var world = CreateDefaultWorld();
                Assert.Throws<System.ArgumentException>(() => service.Save(path, "Bad", world,
                    gameMode: "survival", worldPreset: WorldPresetIds.FlatBuilder));
                Assert.That(Directory.Exists(path), Is.False);
                service.Save(path, "Existing", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                string manifest = Path.Combine(path, "manifest.json");
                string incompatible = File.ReadAllText(manifest).Replace("\"creative\"", "\"survival\"");
                File.WriteAllText(manifest, incompatible);
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.True);
                Assert.That(service.Load(path).Success, Is.False);
                Assert.That(WorldSaveService.TryReadSaveInfo(path).Compatible, Is.False);
                Assert.That(File.ReadAllText(manifest), Is.EqualTo(incompatible));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        [TestCase(TerrainRevision.Original)]
        [TestCase(TerrainRevision.SpacedVegetation)]
        public void EarlierTerrainRevisionsStayListedButNeedAFreshWorld(TerrainRevision revision)
        {
            string root = Path.Combine(Path.GetTempPath(), $"blockiverse-terrain-{System.Guid.NewGuid():N}");
            string path = Path.Combine(root, "earlier.vxlworld");
            try
            {
                var world = CreateSurvivalWorld();
                world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Glowwick);
                var service = new WorldSaveService();
                service.Save(path, "Earlier", world);
                Assert.That(service.Load(path).Success, Is.True, "Only the revision may make this save incompatible.");
                string file = Path.Combine(path, "manifest.json");
                var manifest = JsonUtility.FromJson<VxlwManifest>(File.ReadAllText(file));
                manifest.TerrainRevision = revision;
                File.WriteAllText(file, JsonUtility.ToJson(manifest));
                var before = Directory.GetFiles(path, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);

                var result = service.Load(path);
                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Is.EqualTo(WorldSaveService.IncompatibleMap));
                Assert.That(WorldSaveService.EnumerateSaves(root).Single().Compatible, Is.False);
                Assert.Throws<IOException>(() => service.Save(path, "replacement", world));
                Assert.That(Directory.GetFiles(path, "*", SearchOption.AllDirectories), Is.EquivalentTo(before.Keys));
                foreach (var pair in before) Assert.That(File.ReadAllBytes(pair.Key), Is.EqualTo(pair.Value), pair.Key);
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }

        [TestCase(192, false)]
        [TestCase(256, false)]
        [TestCase(384, false)]
        [TestCase(512, false)]
        [TestCase(192, true)]
        public void PreStreamingSurvivalRequiresANewWorldWithoutTouchingTheSave(int size, bool flat)
        {
            string path = CreateTempSavePath();
            try
            {
                var world = new VoxelWorld(new WorldBounds(size, flat ? 64 : 128, size), 16, 6401,
                    flat ? TerrainRevision.Original : TerrainRevision.GradedSettlements);
                world.SetBlock(new BlockPosition(7, 10, 12), BlockRegistry.Glowwick);
                var service = new WorldSaveService();
                service.Save(path, "old map", world, gameMode: flat ? "creative" : "survival",
                    worldPreset: flat ? WorldPresetIds.FlatBuilder : WorldPresetIds.SurvivalTerrain);
                Assert.That(service.Load(path).Success, Is.True);
                var file = Path.Combine(path, "manifest.json");
                string current = File.ReadAllText(file);
                string beforePaths = current.Replace("\"PathLayoutVersion\"", "\"oldPathLayout\"");
                Assert.That(beforePaths, Is.Not.EqualTo(current));
                File.WriteAllText(file, beforePaths);
                Assert.That(service.Load(path).Success, Is.EqualTo(flat));
                Assert.That(File.ReadAllText(file), Is.EqualTo(beforePaths));
                File.WriteAllText(file, current);
                // The Alpha 48–51 manifest had no frontier limit or population fingerprint.
                File.WriteAllText(file, File.ReadAllText(file).Replace("\"FrontierLimit\"", "\"oldLimit\"")
                    .Replace("\"PopulationCatalogHash\"", "\"oldCatalog\""));
                var files = Directory.GetFiles(path, "*", SearchOption.AllDirectories);
                var before = files.ToDictionary(f => f, File.ReadAllBytes);
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.True);
                var result = service.Load(path);
                Assert.That(result.Success, Is.EqualTo(flat), result.Error);
                if (!flat)
                {
                    Assert.That(result.Error, Does.Contain("Create a new world"));
                    Assert.That(WorldSaveService.TryReadSaveInfo(path)?.Compatible, Is.False);
                    Assert.That(WorldSaveService.TryDeleteSave(path), Is.False);
                    Assert.Throws<IOException>(() => service.Save(path, "replacement", world));
                }
                Assert.That(Directory.GetFiles(path, "*", SearchOption.AllDirectories), Is.EquivalentTo(files));
                foreach (string f in files) Assert.That(File.ReadAllBytes(f), Is.EqualTo(before[f]), f);
            }
            finally { DeleteIfExists(path); }
        }

        [TestCase("reedwood_carver", "reedwood_knife")]
        [TestCase("flint_delver", "flint_pickaxe")]
        [TestCase("starforged_feller", "starforged_axe")]
        public void LegacySavedToolIdsRestoreWithCanonicalNames(string legacyId, string canonicalId)
        {
            var saved = new SavedPlayerInventory
            {
                SlotCount = 9,
                HotbarSlotCount = 9,
                Slots = new[] { new SavedInventorySlot { SlotIndex = 0, CanonicalId = legacyId, Count = 1, Durability = 7 } }
            };

            var restored = WorldSaveService.CreateInventoryFromData(saved);
            Assert.That(restored.GetSlot(0).ItemId.Value, Is.EqualTo(canonicalId));
            Assert.That(restored.GetSlot(0).Durability, Is.EqualTo(7));
        }

        [Test]
        public void SaveThenLoadReproducesMetadataAndChangedBlockDeltas()
        {
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2202, groundHeight: 2);
            var preset = new FlatBuilderPreset(registry, settings);
            VoxelWorld world = AsSurvivalTerrain(preset.Generate());
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.LumenQuartzCluster);
            world.SetBlock(new BlockPosition(3, 2, 2), BlockRegistry.Glowwick);

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "editmode-test", world);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.SchemaVersion, Is.EqualTo(WorldSaveService.CurrentSchemaVersion));
                Assert.That(result.Data.WorldName, Is.EqualTo("editmode-test"));
                Assert.That(result.Data.Seed, Is.EqualTo(2202));
                Assert.That(result.Data.ChangedBlocks, Has.Length.EqualTo(2));

                VoxelWorld loadedWorld = AsSurvivalTerrain(preset.Generate());
                result.ApplyTo(loadedWorld);

                Assert.That(loadedWorld.GetBlock(new BlockPosition(2, 2, 2)), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
                Assert.That(loadedWorld.GetBlock(new BlockPosition(3, 2, 2)), Is.EqualTo(BlockRegistry.Glowwick));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void BlockStateSurvivesTheSaveLoadRoundTrip()
        {
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2402, groundHeight: 2);
            var preset = new FlatBuilderPreset(registry, settings);
            VoxelWorld world = AsSurvivalTerrain(preset.Generate());

            var persistent = new BlockPosition(4, 5, 6);
            var ordinary = new BlockPosition(5, 5, 6);
            world.SetBlock(persistent, BlockRegistry.Leafmoss);
            world.SetBlockState(persistent, BlockState.Persistent);
            world.SetBlock(ordinary, BlockRegistry.Leafmoss);

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "blockstate-roundtrip", world);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);

                VoxelWorld loaded = AsSurvivalTerrain(preset.Generate());
                result.ApplyTo(loaded);

                Assert.That(loaded.GetBlockState(persistent), Is.EqualTo(BlockState.Persistent),
                    "Persistent state was lost across save/load; the leaf will start decaying after a reload.");

                // The negative half matters as much: if the reader defaulted everything to
                // Persistent, or the writer stamped whole sections, the assertion above would pass
                // for the wrong reason.
                Assert.That(loaded.GetBlockState(ordinary), Is.EqualTo(BlockState.Default),
                    "A block that was never marked came back with state.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void BlockStateSurvivesWhenTheWorldDroppedItsDelta()
        {
            // The case that made the old "state only exists where a delta exists" invariant false.
            // VoxelWorld.RecordChangedBlock DELETES a delta when an edit reverts a position to its
            // original block. Break a worldgen leaf and place one back and the world holds state at
            // a position it no longer considers changed — so the save must emit a delta for it
            // anyway, or the bit is lost and the hand-placed leaf rots on the next load.
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2702, groundHeight: 2);
            var preset = new FlatBuilderPreset(registry, settings);
            VoxelWorld world = AsSurvivalTerrain(preset.Generate());

            var position = new BlockPosition(4, 6, 4);

            // Stand in for a worldgen block: written untracked, exactly as generation writes.
            world.SetBlock(position, BlockRegistry.Leafmoss, trackChange: false);

            // Break it, then place it back. The second edit reverts to the original block, so the
            // world drops the delta entirely.
            world.SetBlock(position, BlockRegistry.Air);
            var authority = BlockMutationAuthority.CreateHost(world, registry);
            Assert.That(authority.TryCommit(new BlockMutationRequest(7, position, BlockRegistry.Leafmoss)).Accepted, Is.True);

            Assert.That(world.GetBlockState(position), Is.EqualTo(BlockState.Persistent));
            Assert.That(world.GetChangedBlocks().Any(c => c.Position.Equals(position)), Is.False,
                "Precondition failed: the world still tracks a delta here, so this test is not " +
                "exercising the orphaned-state case it exists for.");

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "state-without-delta", world);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);

                VoxelWorld loaded = AsSurvivalTerrain(preset.Generate());
                loaded.SetBlock(position, BlockRegistry.Leafmoss, trackChange: false); // regenerated terrain
                result.ApplyTo(loaded);

                Assert.That(loaded.GetBlockState(position), Is.EqualTo(BlockState.Persistent),
                    "State was lost because the world held no delta at this position. The leaf will " +
                    "start decaying after a reload even though a player placed it by hand.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SectionsWithNoBlockStateWriteNoPerBlockZeros()
        {
            // The original form of this test asserted the region JSON did not contain the literal
            // "BlockStates":[ — which assumed Unity's JsonUtility omits a null array. It does not:
            // a null int[] serialises as []. The test caught that, which is the only reason the
            // claim "an ordinary save is byte-identical to v4" did not ship as documentation.
            //
            // What actually matters is unchanged and is what this now asserts: a section with no
            // block state must not carry one zero PER DELTA. The empty array is a fixed ~17 bytes
            // per section; a zero run scales with delta count (a full section would be ~8 KB of
            // zeros). Parsed rather than string-matched, so it fails on the shape rather than on
            // incidental formatting.
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2502, groundHeight: 2);
            var preset = new FlatBuilderPreset(registry, settings);
            VoxelWorld world = AsSurvivalTerrain(preset.Generate());

            // Several deltas in one section, none of them carrying state.
            for (int i = 0; i < 8; i++)
                world.SetBlock(new BlockPosition(2 + i, 2, 2), BlockRegistry.Glowwick);

            try
            {
                new WorldSaveService().Save(path, "blockstate-no-zero-run", world);

                string regionsDir = Path.Combine(path, "dimensions", "main", "regions");
                string[] regionFiles = Directory.GetFiles(regionsDir, "*.vxlr");
                Assert.That(regionFiles, Is.Not.Empty, "No region file was written.");

                int sectionsSeen = 0;
                foreach (string file in regionFiles)
                {
                    var region = JsonUtility.FromJson<VxlwRegionFile>(File.ReadAllText(file));
                    Assert.That(region?.Chunks, Is.Not.Null, $"{Path.GetFileName(file)} did not parse.");

                    foreach (VxlwChunkData chunk in region.Chunks)
                    {
                        foreach (VxlwSectionData section in chunk.Sections)
                        {
                            sectionsSeen++;
                            Assert.That(section.BlockStates, Is.Null.Or.Empty,
                                $"Section {section.SectionY} wrote {section.BlockStates?.Length} state entries " +
                                $"for {section.ChangePositions.Length} deltas that carry no state. " +
                                "A zero per delta scales with world edits to record nothing.");
                        }
                    }
                }

                // Without this the test would pass vacuously on a save that wrote no sections at
                // all — which is exactly how the first version of it could have gone green.
                Assert.That(sectionsSeen, Is.GreaterThan(0), "No sections were written, so nothing was actually asserted.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SectionsWithBlockStateWriteOneEntryPerDelta()
        {
            // The negative of the test above, and the one that proves the writer is not simply
            // never emitting states: when a section DOES carry state, the array must be present and
            // index-aligned with ChangePositions, because the reader pairs them by index.
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2602, groundHeight: 2);
            var preset = new FlatBuilderPreset(registry, settings);
            VoxelWorld world = AsSurvivalTerrain(preset.Generate());

            for (int i = 0; i < 4; i++)
                world.SetBlock(new BlockPosition(2 + i, 2, 2), BlockRegistry.Leafmoss);

            var marked = new BlockPosition(3, 2, 2);
            world.SetBlockState(marked, BlockState.Persistent);

            try
            {
                new WorldSaveService().Save(path, "blockstate-aligned", world);

                string regionsDir = Path.Combine(path, "dimensions", "main", "regions");
                bool foundPersistent = false;

                foreach (string file in Directory.GetFiles(regionsDir, "*.vxlr"))
                {
                    var region = JsonUtility.FromJson<VxlwRegionFile>(File.ReadAllText(file));
                    foreach (VxlwChunkData chunk in region.Chunks)
                    {
                        foreach (VxlwSectionData section in chunk.Sections)
                        {
                            if (section.BlockStates == null || section.BlockStates.Length == 0)
                                continue;

                            Assert.That(section.BlockStates.Length, Is.EqualTo(section.ChangePositions.Length),
                                "BlockStates is not index-aligned with ChangePositions; the reader pairs them by index, " +
                                "so a length mismatch silently attaches state to the wrong blocks.");

                            foreach (int state in section.BlockStates)
                            {
                                if (state == BlockState.Persistent)
                                    foundPersistent = true;
                            }
                        }
                    }
                }

                Assert.That(foundPersistent, Is.True,
                    "No section carried the Persistent bit, so the save path never wrote block state at all. " +
                    "The round-trip test would still pass if BOTH the writer and reader were broken symmetrically.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveSnapshotFreezesChangedBlocksBeforeBackgroundWrite()
        {
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2302, groundHeight: 2);
            var preset = new FlatBuilderPreset(registry, settings);
            VoxelWorld world = AsSurvivalTerrain(preset.Generate());
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.LumenQuartzCluster);

            try
            {
                var service = new WorldSaveService();
                WorldSaveService.WorldSaveSnapshot snapshot = service.CaptureSnapshot(path, "snapshot-test", world);

                world.SetBlock(new BlockPosition(3, 2, 2), BlockRegistry.Glowwick);
                service.Save(snapshot);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.ChangedBlocks, Has.Length.EqualTo(1));
                Assert.That(result.Data.ChangedBlocks[0].X, Is.EqualTo(2));
                Assert.That(result.Data.ChangedBlocks[0].Y, Is.EqualTo(2));
                Assert.That(result.Data.ChangedBlocks[0].Z, Is.EqualTo(2));
                Assert.That(result.Data.ChangedBlocks[0].CanonicalId, Is.EqualTo("lumen_quartz_cluster"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveSnapshotMatchesLateJoinForStateOnlyAndUnloadedCells()
        {
            var world = new VoxelWorld(new WorldBounds(32, 32, 32), 16, 6401);
            var leaf = new BlockPosition(3, 7, 5);
            var stairs = new BlockPosition(-5, 6, 5);
            world.SetBlock(leaf, BlockRegistry.Leafmoss, false, BlockState.Persistent);
            world.RecordUnloadedChange(stairs, BlockRegistry.WoodenStairs);
            world.SetBlockState(stairs, 6);

            var join = world.SnapshotChanges().ToArray();
            Assert.That(join.Length, Is.EqualTo(2));
            Assert.That(join[0].Position, Is.EqualTo(stairs));
            Assert.That(join[0].PreviousBlock, Is.EqualTo(VoxelWorld.UnknownBlock));
            Assert.That(join[1].Position, Is.EqualTo(leaf));
            Assert.That(join[1].PreviousBlock, Is.EqualTo(BlockRegistry.Leafmoss));
            var deltas = new WorldSaveService().CaptureSnapshot("inspection", "state", world).ChangedBlocks;
            Assert.That(deltas.Length, Is.EqualTo(join.Length));
            for (int i = 0; i < join.Length; i++)
            {
                var delta = deltas[i];
                Assert.That(new BlockPosition(delta.X, delta.Y, delta.Z), Is.EqualTo(join[i].Position));
                Assert.That(delta.CanonicalId, Is.EqualTo(BlockRegistry.Default.Get(join[i].NewBlock).CanonicalId));
                Assert.That(delta.State, Is.EqualTo(world.GetBlockState(join[i].Position)));
            }
        }

        [Test]
        public void SaveSnapshotCapturesQuestSizedDeltasWithoutPerCellObjects()
        {
            // Match the final 6401 desk autosave count and dimensions. The mix is
            // synthetic, including generated state-only cells and edited blocks
            // whose state changed again without replacing their block IDs.
            const int count = 11632;
            var world = new VoxelWorld(new WorldBounds(384, 128, 384), 16, 6401, TerrainRevision.GradedSettlements);
            for (int i = 0; i < count; ++i)
            {
                var position = new BlockPosition(i % 128, 60 + i % 3, i / 128);
                bool generated = i < 4285;
                bool leaf = generated || i % 4 == 0;
                world.SetBlock(position, leaf ? BlockRegistry.Leafmoss : BlockRegistry.Glowwick, !generated);
                if (leaf) world.SetBlockState(position, BlockState.Persistent);
            }

            // Old capture representation and the same source used for late joins.
            SavedBlockDelta[] ReferenceDeltas()
            {
                var deltas = new System.Collections.Generic.List<SavedBlockDelta>(world.GetChangedBlocks().Count);
                foreach (var change in world.SnapshotChanges())
                {
                    var p = change.Position;
                    deltas.Add(new SavedBlockDelta
                    {
                        X = p.X, Y = p.Y, Z = p.Z,
                        State = world.GetBlockState(p),
                        CanonicalId = BlockRegistry.Default.Get(change.NewBlock).CanonicalId
                    });
                }
                return deltas.ToArray();
            }

            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var request = new WorldSaveRequest(path, "autosave", world);
                ReferenceDeltas();
                service.CaptureSnapshot(request);
                var timer = new System.Diagnostics.Stopwatch();
                // The Editor's Mono runtime returns zero for GetAllocatedBytesForCurrentThread,
                // even on the reference path that creates a class for every block.
                // Heap pages also get reused. Count the actual events and compare the
                // block buffers independently of other threads and collector timing.
                using var events = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 16384,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
                events.Stop();
                events.Reset();
                events.Start();
                timer.Start();
                var expected = ReferenceDeltas();
                timer.Stop();
                events.Stop();
                int referenceEvents = events.Count;
                double referenceMs = timer.Elapsed.TotalMilliseconds;

                events.Reset();
                events.Start();
                timer.Restart();
                var snapshot = service.CaptureSnapshot(request);
                timer.Stop();
                events.Stop();
                // The old class held four ints, one string reference and a two-word
                // header. The list grew at least once before its final array copy.
                // Bound the new contiguous array by the entire edit + state union.
                int word = System.IntPtr.Size, edits = world.GetChangedBlocks().Count;
                int referenceBytes = count * (4 * sizeof(int) + 3 * word) + (edits + 2 * count) * word;
                var record = typeof(WorldSaveService).GetNestedType("FrozenBlock", System.Reflection.BindingFlags.NonPublic);
                int stride = System.Runtime.InteropServices.Marshal.SizeOf(record);
                int capturedBytes = (edits + world.BlockStates.Count) * stride +
                    (BlockRegistry.Default.All.Max(def => def.Id.Value) + 1) * word;
                TestContext.WriteLine($"{count} cells, old block capture {referenceMs:F3} ms / >= {referenceBytes} B block payload / {referenceEvents} events, " +
                    $"new full capture {timer.Elapsed.TotalMilliseconds:F3} ms / <= {capturedBytes} B block payload / {events.Count} events");
                Assert.That(referenceEvents, Is.GreaterThanOrEqualTo(count));
                Assert.That(events.Count, Is.InRange(1, 256));
                Assert.That(capturedBytes, Is.Positive);
                Assert.That(capturedBytes, Is.LessThan(referenceBytes / 2));
                Assert.That(expected.Length, Is.EqualTo(count));

                // A subsequent edit, second snapshot and mutation of a public
                // inspection copy must all leave the write already queued intact.
                world.SetBlock(new BlockPosition(0, 60, 0), BlockRegistry.Air);
                world.ClearChangedBlocks();
                var second = service.CaptureSnapshot(request);
                Assert.That(second.ChangedBlocks.Length, Is.LessThan(count));
                var copy = snapshot.ChangedBlocks;
                Assert.That(copy.Length, Is.EqualTo(count));
                copy[0].CanonicalId = "air";
                service.Save(snapshot);
                var result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                var actual = result.Data.ChangedBlocks.ToDictionary(d => (d.X, d.Y, d.Z));
                Assert.That(actual.Count, Is.EqualTo(count));
                foreach (var d in expected)
                    if (!actual.TryGetValue((d.X, d.Y, d.Z), out var saved) ||
                        saved.State != d.State || saved.CanonicalId != d.CanonicalId)
                        Assert.Fail($"Autosave differs at {d.X}, {d.Y}, {d.Z}");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveRequestOverloadRoundTripsMetadataAndInventory()
        {
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 2402, groundHeight: 2);
            VoxelWorld world = new FlatBuilderPreset(registry, settings).Generate();
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            inventory.SetSlot(2, new ItemStack(ItemId.Glowwick, 3));
            inventory.SetSlot(1, new ItemStack(ItemId.BerryCluster, 4));
            inventory.RestoreHands(1, 2);

            try
            {
                var service = new WorldSaveService(itemRegistry);
                service.Save(new WorldSaveRequest(path, "request-test", world)
                {
                    Inventory = inventory,
                    SelectedHotbarSlotIndex = 2,
                    GameMode = "creative",
                    Difficulty = "hard",
                    WorldPreset = WorldPresetIds.FlatBuilder,
                    TextureSet = "ai_simplified",
                });

                WorldLoadResult result = service.Load(path);

                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.WorldName, Is.EqualTo("request-test"));
                Assert.That(result.Data.GameMode, Is.EqualTo("creative"));
                Assert.That(result.Data.Difficulty, Is.EqualTo("hard"));
                Assert.That(result.Data.WorldPreset, Is.EqualTo(WorldPresetIds.FlatBuilder));
                Assert.That(result.Data.TextureSet, Is.EqualTo("ai_simplified"));
                Assert.That(result.CreateInventory(itemRegistry).GetSlot(2), Is.EqualTo(new ItemStack(ItemId.Glowwick, 3)));
                Assert.That(result.Data.PlayerInventory.SelectedHotbarSlotIndex, Is.EqualTo(2));
                var restored = result.CreateInventory(itemRegistry);
                Assert.That(restored.HasHandSelection, Is.True);
                Assert.That(restored.LeftSlot, Is.EqualTo(1));
                Assert.That(restored.RightSlot, Is.EqualTo(2));
                Assert.That(restored.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.BerryCluster, 4)));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OfflineSaveRestoresBothHandsAndNeverConsumesFromAnEmptyFocus(bool left)
        {
            string path = CreateTempSavePath();
            var root = new GameObject("Offline hand save");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(16, 32, 16, 16, 2402, 2);
                var world = new FlatBuilderPreset(BlockRegistry.Default, settings).Generate();
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                manager.SetGameMode(WorldGameMode.Creative);
                var sync = root.AddComponent<MultiplayerSurvivalSync>();
                sync.Configure(null, null, manager);
                sync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BerryCluster, 3));
                var pick = ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe).WithDurability(7);
                sync.LocalInventory.SetSlot(2, pick);
                sync.SetHandFocus(left);
                sync.EquipHand(left, 0);
                sync.EquipHand(!left, 2);
                sync.AcceptWorldMode();
                sync.EquipHand(left, 5);
                var service = new WorldSaveService();
                service.Save(path, "Offline hands", world, sync.BuildPersistedInventory(),
                    sync.SelectedHotbarSlotIndex, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder);
                sync.ResetForNewWorld();
                manager.SetGameMode(WorldGameMode.Survival);
                var restored = service.Load(path);
                Assert.That(restored.Success, Is.True, restored.Error);
                sync.RestoreLocalInventory(restored.CreateInventory(), restored.Data.PlayerInventory.SelectedHotbarSlotIndex);
                Assert.That(sync.HandSlot(left), Is.Zero);
                Assert.That(sync.HandSlot(!left), Is.EqualTo(2));
                Assert.That(sync.LocalInventory.GetSlot(2), Is.EqualTo(pick));
                Assert.That(sync.TrySubmitUseConsumable(out bool sent).Accepted, Is.True);
                Assert.That(sent, Is.False);
                Assert.That(sync.LocalInventory.CountOf(ItemId.BerryCluster), Is.EqualTo(2));
                sync.SetHandFocus(!left);
                sync.EquipHand(left, 2);
                Assert.That(sync.FocusedSlot, Is.EqualTo(-1));
                Assert.That(sync.TrySubmitUseConsumable(out _).FailureReason,
                    Is.EqualTo(SurvivalCommandFailureReason.NotConsumable));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BerryCluster), Is.EqualTo(2));
                Assert.That(sync.LocalInventory.GetSlot(2), Is.EqualTo(pick));
            }
            finally
            {
                Object.DestroyImmediate(root);
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveThenLoadPreservesAPackTokenForAPackThatIsNotInstalled()
        {
            // The regression this guards: TextureSet used to be read back through
            // BlockTextureSetIds.Normalize, which coerces anything unrecognised to "enhanced". A
            // `pack:` token therefore came out of a load as the default, and the next autosave
            // wrote that default back -- permanently destroying the player's choice for a pack
            // they had merely moved, renamed, or not yet reinstalled.
            //
            // No pack named here exists anywhere. Preservation must not depend on installation.
            const string PackToken = "pack:mossy_stones";

            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "pack-token-test", world, textureSet: PackToken);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(
                    result.Data.TextureSet,
                    Is.EqualTo(PackToken),
                    "The pack token did not survive the round trip; the player's selection is lost.");

                // And it must survive a re-save, which is the step that made the loss permanent.
                string second = CreateTempSavePath();
                try
                {
                    service.Save(second, "pack-token-test", world, textureSet: result.Data.TextureSet);
                    WorldLoadResult again = service.Load(second);
                    Assert.That(again.Success, Is.True, again.Error);
                    Assert.That(again.Data.TextureSet, Is.EqualTo(PackToken), "The token decayed on re-save.");
                }
                finally
                {
                    DeleteIfExists(second);
                }
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveThenLoadCoercesAMalformedTextureTokenToTheDefault()
        {
            // The counterpart to the test above: a malformed token is not a selection anyone could
            // have made, so it is coerced rather than preserved. This is what keeps a hand-edited
            // manifest from handing a path fragment to the pack resolver.
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "bad-token-test", world, textureSet: "pack:../../etc");

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.TextureSet, Is.EqualTo(BlockTextureSetIds.Default));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveThenLoadPreservesDifficultyWorldPresetAndTextureSet()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateDefaultWorld();

            try
            {
                var service = new WorldSaveService();
                service.Save(
                    path,
                    "settings-test",
                    world,
                    difficulty: "hard", gameMode: "creative",
                    worldPreset: WorldPresetIds.FlatBuilder,
                    textureSet: "ai");

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.Difficulty, Is.EqualTo("hard"));
                Assert.That(result.Data.WorldPreset, Is.EqualTo(WorldPresetIds.FlatBuilder));
                Assert.That(result.Data.TextureSet, Is.EqualTo("ai"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void WorldSaveGenerationMapsPresetIdsAndBuildsThroughSharedFactory()
        {
            Assert.That(
                WorldSaveGeneration.GenerationPresetForId(WorldPresetIds.SurvivalTerrain),
                Is.EqualTo(CreativeWorldGenerationPreset.SurvivalLite));
            Assert.That(
                WorldSaveGeneration.GenerationPresetForId(WorldPresetIds.FlatBuilder),
                Is.EqualTo(CreativeWorldGenerationPreset.FlatCreative));
            Assert.That(
                WorldSaveGeneration.GenerationPresetForId("unknown"),
                Is.EqualTo(CreativeWorldGenerationPreset.SurvivalLite));

            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(
                width: 32,
                height: 32,
                depth: 32,
                chunkSize: 16,
                seed: 3403,
                groundHeight: 4);

            GeneratedCreativeWorld flat = WorldSaveGeneration.GenerateWorld(
                CreativeWorldGenerationPreset.FlatCreative,
                registry,
                settings);
            Assert.That(flat.GenerationPreset, Is.EqualTo(CreativeWorldGenerationPreset.FlatCreative));
            Assert.That(flat.World.GetBlock(new BlockPosition(1, 3, 1)), Is.Not.EqualTo(BlockRegistry.Air));
        }

        [Test]
        public void SaveThenLoadPreservesGenerationSpawnPosition()
        {
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var spawn = new BlockPosition(6, 5, 7);
            var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 3303, groundHeight: 4, spawnPosition: spawn);
            VoxelWorld world = new FlatBuilderPreset(registry, settings).Generate();

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "spawn-test", world, gameMode: "creative", worldPreset: WorldPresetIds.FlatBuilder, extras: new WorldSaveExtras
                {
                    HasSpawnPosition = true,
                    SpawnPosition = spawn
                });

                string manifestJson = File.ReadAllText(Path.Combine(path, "manifest.json"));
                VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(manifestJson);
                Assert.That(manifest.HasSpawnPosition, Is.True);
                Assert.That(new BlockPosition(manifest.SpawnX, manifest.SpawnY, manifest.SpawnZ), Is.EqualTo(spawn));

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.HasSpawnPosition, Is.True);
                Assert.That(new BlockPosition(result.Data.SpawnX, result.Data.SpawnY, result.Data.SpawnZ), Is.EqualTo(spawn));

                GeneratedCreativeWorld regenerated = WorldSaveGeneration.Regenerate(result.Data);
                Assert.That(regenerated.Settings.SpawnPosition, Is.EqualTo(spawn));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveProducesCanonicalDirectoryLayout()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Graystone);

            try
            {
                new WorldSaveService().Save(path, "layout-test", world);

                Assert.That(Directory.Exists(path), Is.True, "Expected .vxlworld directory.");
                Assert.That(File.Exists(Path.Combine(path, "manifest.json")), Is.True);
                Assert.That(Directory.Exists(Path.Combine(path, "dimensions", "main")), Is.True);
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "dimension.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "environment.json")), Is.True);
                Assert.That(Directory.Exists(Path.Combine(path, "dimensions", "main", "regions")), Is.True);
                Assert.That(File.Exists(Path.Combine(path, "players", "local_player.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(path, "registries", "registry-manifest.json")), Is.True);

                // Verify at least one region file exists (changed block was placed)
                string[] regionFiles = Directory.GetFiles(Path.Combine(path, "dimensions", "main", "regions"), "r.*.*.vxlr");
                Assert.That(regionFiles, Is.Not.Empty, "Expected at least one region file for changed blocks.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void RegistryHashIsStoredInManifestAndMatchesCurrentRegistry()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "hash-test", world);

                string manifestJson = File.ReadAllText(Path.Combine(path, "manifest.json"));
                VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(manifestJson);

                BlockRegistry blockRegistry = BlockRegistry.CreateDefault();
                ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
                string expectedBlockHash = WorldSaveService.ComputeBlockRegistryHash(blockRegistry);
                string expectedItemHash = WorldSaveService.ComputeItemRegistryHash(itemRegistry);

                Assert.That(manifest.BlockRegistryHash, Is.EqualTo(expectedBlockHash));
                Assert.That(manifest.ItemRegistryHash, Is.EqualTo(expectedItemHash));
                Assert.That(manifest.BlockRegistryHash, Is.Not.Empty);
                Assert.That(manifest.ItemRegistryHash, Is.Not.Empty);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void MismatchedRegistryHashLoadsWithWarningAndSkipsUnknownIds()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            BlockPosition changedPosition = new(2, 2, 2);
            var sink = new CapturingLogSink();

            try
            {
                world.SetBlock(changedPosition, BlockRegistry.LumenQuartzCluster);

                var service = new WorldSaveService();
                service.Save(path, "hash-mismatch-test", world);

                string manifestPath = Path.Combine(path, "manifest.json");
                VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(File.ReadAllText(manifestPath));
                manifest.BlockRegistryHash = "foreign-block-registry-hash";
                File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest, prettyPrint: true));
                ReplaceFirstRegionPaletteEntry(path, "no_such_block");

                BlockiverseLog.SetSinkForTesting(sink);
                WorldLoadResult result = service.Load(path);

                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.ChangedBlocks, Has.Length.EqualTo(1));
                Assert.That(result.Data.ChangedBlocks[0].CanonicalId, Is.EqualTo("no_such_block"));

                VoxelWorld loadedWorld = CreateSurvivalWorld();
                BlockId baselineBlock = loadedWorld.GetBlock(changedPosition);
                result.ApplyTo(loadedWorld);
                Assert.That(loadedWorld.GetBlock(changedPosition), Is.EqualTo(baselineBlock));

                BlockiverseLogEntry warning = sink.Entries.Single(log =>
                    log.Category == BlockiverseLogCategory.Persistence &&
                    log.Level == LogType.Warning &&
                    log.Message.Contains("registry hash mismatch"));
                Assert.That(warning.Message, Does.Contain(new DirectoryInfo(path).Name));
                Assert.That(warning.Message, Does.Not.Contain(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)));
            }
            finally
            {
                BlockiverseLog.ResetSinkForTesting();
                DeleteIfExists(path);
            }
        }

        [Test]
        public void RegistryHashesUseOrdinalOrderingAcrossCultures()
        {
            CultureInfo previousCulture = CultureInfo.CurrentCulture;

            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
                string enBlockHash = WorldSaveService.ComputeBlockRegistryHash(BlockRegistry.CreateDefault());
                string enItemHash = WorldSaveService.ComputeItemRegistryHash(ItemRegistry.CreateDefault());

                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                string trBlockHash = WorldSaveService.ComputeBlockRegistryHash(BlockRegistry.CreateDefault());
                string trItemHash = WorldSaveService.ComputeItemRegistryHash(ItemRegistry.CreateDefault());

                Assert.That(trBlockHash, Is.EqualTo(enBlockHash));
                Assert.That(trItemHash, Is.EqualTo(enItemHash));
            }
            finally
            {
                CultureInfo.CurrentCulture = previousCulture;
            }
        }

        [Test]
        public void RegistryHashImplementationUsesOrdinalStringComparer()
        {
            string source = File.ReadAllText("Assets/Blockiverse/Scripts/Persistence/WorldSaveService.cs");

            Assert.That(source, Does.Contain("OrderBy(id => id, StringComparer.Ordinal)"));
            Assert.That(source, Does.Not.Contain("OrderBy(id => id));"));
        }

        [Test]
        public void ShouldAutoSaveReturnsTrueAfterIntervalAndFalseBeforeIt()
        {
            Assert.That(WorldSaveService.ShouldAutoSave(0f), Is.False);
            Assert.That(WorldSaveService.ShouldAutoSave(WorldSaveService.AutoSaveIntervalSeconds - 1f), Is.False);
            Assert.That(WorldSaveService.ShouldAutoSave(WorldSaveService.AutoSaveIntervalSeconds), Is.True);
            Assert.That(WorldSaveService.ShouldAutoSave(WorldSaveService.AutoSaveIntervalSeconds + 60f), Is.True);
        }

        [Test]
        public void SaveLogsSanitizedWorldSummary()
        {
            string path = CreateTempSavePath();
            var sink = new CapturingLogSink();
            VoxelWorld world = CreateSurvivalWorld();
            var inventory = new Inventory(ItemRegistry.CreateDefault());
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 4));
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.LumenQuartzCluster);

            try
            {
                BlockiverseLog.SetSinkForTesting(sink);
                BlockiverseLog.DevelopmentInfoEnabled = true;

                new WorldSaveService().Save(path, "summary-test", world, inventory);

                BlockiverseLogEntry entry = sink.Entries.Single(log =>
                    log.Category == BlockiverseLogCategory.Persistence &&
                    log.Level == LogType.Log &&
                    log.Message.Contains("Saved world"));
                Assert.That(entry.Message, Does.Contain("world=summary-test"));
                Assert.That(entry.Message, Does.Contain($"schema={WorldSaveService.CurrentSchemaVersion}"));
                Assert.That(entry.Message, Does.Contain($"dimensions={world.Bounds.Width}x{world.Bounds.Height}x{world.Bounds.Depth}"));
                Assert.That(entry.Message, Does.Contain("changedBlocks=1"));
                Assert.That(entry.Message, Does.Contain("inventorySlots=44"));
                Assert.That(entry.Message, Does.Contain("occupiedInventorySlots=1"));
                Assert.That(entry.Message, Does.Contain(new DirectoryInfo(path).Name));
                Assert.That(entry.Message, Does.Not.Contain(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)));
            }
            finally
            {
                BlockiverseLog.ResetSinkForTesting();
                DeleteIfExists(path);
            }
        }

        [Test]
        public void ApplyingLoadedDeltasDoesNotRecordPersistenceDeltasButEmitsRenderEvents()
        {
            var data = new WorldSaveData
            {
                SchemaVersion = WorldSaveService.CurrentSchemaVersion,
                WorldName = "loaded",
                Width = 4,
                Height = 4,
                Depth = 4,
                ChunkSize = 16,
                Seed = 1,
                ChangedBlocks = new[]
                {
                    new SavedBlockDelta { X = 1, Y = 1, Z = 1, CanonicalId = "graystone" }
                },
                PlayerInventory = new SavedPlayerInventory
                {
                    SlotCount = Inventory.DefaultSlotCount,
                    HotbarSlotCount = Inventory.DefaultHotbarSlotCount,
                    SelectedHotbarSlotIndex = 0,
                    Slots = new SavedInventorySlot[0]
                }
            };
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 1);
            int eventCount = 0;
            world.BlockChanged += _ => eventCount++;

            WorldLoadResult.Loaded(data).ApplyTo(world);

            Assert.That(world.GetBlock(new BlockPosition(1, 1, 1)), Is.EqualTo(BlockRegistry.Graystone));
            Assert.That(world.GetChangedBlocks(), Is.Empty);
            Assert.That(eventCount, Is.EqualTo(1));
        }

        [Test]
        public void UnresolvedCanonicalIdDeltaIsSkippedOnApply()
        {
            // No legacy aliases or integer fallbacks exist (the app is unreleased); a delta whose
            // canonical id no longer resolves is skipped rather than remapped.
            var data = new WorldSaveData
            {
                SchemaVersion = WorldSaveService.CurrentSchemaVersion,
                WorldName = "unknown-block",
                Width = 4,
                Height = 4,
                Depth = 4,
                ChunkSize = 16,
                Seed = 1,
                ChangedBlocks = new[]
                {
                    new SavedBlockDelta { X = 2, Y = 1, Z = 2, CanonicalId = "no_such_block" },
                    new SavedBlockDelta { X = 1, Y = 1, Z = 1, CanonicalId = "graystone" }
                },
                PlayerInventory = new SavedPlayerInventory
                {
                    SlotCount = Inventory.DefaultSlotCount,
                    HotbarSlotCount = Inventory.DefaultHotbarSlotCount,
                    SelectedHotbarSlotIndex = 0,
                    Slots = new SavedInventorySlot[0]
                }
            };
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), chunkSize: 16, seed: 1);

            WorldLoadResult.Loaded(data).ApplyTo(world);

            Assert.That(world.GetBlock(new BlockPosition(2, 1, 2)), Is.EqualTo(BlockRegistry.Air));
            Assert.That(world.GetBlock(new BlockPosition(1, 1, 1)), Is.EqualTo(BlockRegistry.Graystone));
        }

        [Test]
        public void SaveThenLoadReproducesPlayerInventory()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 12));
            inventory.SetSlot(5, new ItemStack(ItemId.ReedwoodPickaxe, 1));
            inventory.SetSlot(8, new ItemStack(ItemId.FieldBandage, 2));

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "inventory-test", world, inventory, selectedHotbarSlotIndex: 5);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.SchemaVersion, Is.EqualTo(WorldSaveService.CurrentSchemaVersion));
                Assert.That(result.Data.PlayerInventory, Is.Not.Null);
                Assert.That(result.Data.PlayerInventory.SlotCount, Is.EqualTo(Inventory.DefaultSlotCount));
                Assert.That(result.Data.PlayerInventory.HotbarSlotCount, Is.EqualTo(Inventory.DefaultHotbarSlotCount));
                Assert.That(result.Data.PlayerInventory.SelectedHotbarSlotIndex, Is.EqualTo(5));

                Inventory loadedInventory = result.CreateInventory(itemRegistry);

                Assert.That(loadedInventory.SlotCount, Is.EqualTo(Inventory.DefaultSlotCount));
                Assert.That(loadedInventory.HotbarSlotCount, Is.EqualTo(Inventory.DefaultHotbarSlotCount));
                Assert.That(loadedInventory.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 12)));
                Assert.That(loadedInventory.GetSlot(5), Is.EqualTo(new ItemStack(ItemId.ReedwoodPickaxe, 1)));
                Assert.That(loadedInventory.GetSlot(8), Is.EqualTo(new ItemStack(ItemId.FieldBandage, 2)));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveThenLoadReproducesMultiplayerPlayerInventories()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var hostInventory = new Inventory(itemRegistry);
            var remoteInventory = new Inventory(itemRegistry);
            hostInventory.SetSlot(5, new ItemStack(ItemId.ReedwoodPickaxe, 1));
            remoteInventory.SetSlot(1, new ItemStack(ItemId.FieldBandage, 2));

            try
            {
                var service = new WorldSaveService();
                service.Save(
                    path,
                    "multiplayer-inventory-test",
                    world,
                    hostInventory,
                    selectedHotbarSlotIndex: 5,
                    additionalPlayerInventories: new[]
                    {
                        new WorldSavePlayerInventory("client_guid", remoteInventory)
                    });

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(File.Exists(Path.Combine(path, "players", "mp_client_guid.json")), Is.True);
                Assert.That(result.Data.PlayerInventory.SelectedHotbarSlotIndex, Is.EqualTo(5));
                Assert.That(result.CreateInventory(itemRegistry).GetSlot(5), Is.EqualTo(new ItemStack(ItemId.ReedwoodPickaxe, 1)));
                Assert.That(result.Data.MultiplayerPlayerInventories, Has.Length.EqualTo(1));
                Assert.That(result.Data.MultiplayerPlayerInventories[0].PlayerId, Is.EqualTo("client_guid"));

                Inventory loadedRemote = WorldSaveService.CreateInventoryFromData(
                    result.Data.MultiplayerPlayerInventories[0].Inventory,
                    itemRegistry);
                Assert.That(loadedRemote.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.FieldBandage, 2)));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void ReconnectKeyKeepsExistingInventoryWithoutPersistingBearerToken()
        {
            const string guid = "11111111222233334444555555555555";
            const string token = "99999999888877776666555555555555";
            const string legacy = guid + "_" + token;
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                VoxelWorld world = CreateSurvivalWorld();
                var inventory = new Inventory(ItemRegistry.Default);
                inventory.SetSlot(1, new ItemStack(ItemId.FieldBandage, 2));
                void Save(string id) => service.Save(path, "identity-test", world, new Inventory(ItemRegistry.Default),
                    additionalPlayerInventories: new[] { new WorldSavePlayerInventory(id, inventory) });
                Save("fixture");
                string players = Path.Combine(path, "players");
                string fixture = Path.Combine(players, "mp_fixture.json");
                string original = File.ReadAllText(fixture).Replace("fixture", legacy);
                File.Delete(fixture);
                string previous = Path.Combine(players, "mp_" + legacy + ".json");
                File.WriteAllText(previous, original);
                Assert.That(WorldSavePlayerInventory.TryCreateReconnectKey(guid, token, out string key), Is.True);
                Assert.That(WorldSavePlayerInventory.TryCreateReconnectKey(guid, new string('0', 32), out _), Is.False);
                Assert.That(WorldSavePlayerInventory.TryCreateReconnectKey(guid, guid, out string other), Is.True);
                Assert.That(key, Is.Not.EqualTo(other));

                SavedMultiplayerPlayerInventory loaded = service.Load(path).Data.MultiplayerPlayerInventories.Single();
                Assert.That(loaded.PlayerId, Is.EqualTo(key));
                Assert.That(WorldSaveService.CreateInventoryFromData(loaded.Inventory).GetSlot(1).Count, Is.EqualTo(2));
                inventory.SetSlot(1, new ItemStack(ItemId.FieldBandage, 3));
                Save(legacy);
                string file = Directory.GetFiles(players, "mp_*.json").Single();
                Assert.That(Path.GetFileName(file), Is.EqualTo("mp_" + key + ".json").And.Not.Contains(token));
                Assert.That(File.ReadAllText(file), Does.Not.Contain(token));

                // Interrupted after writing the new record, before pruning the old one.
                File.WriteAllText(previous, original);
                loaded = service.Load(path).Data.MultiplayerPlayerInventories.Single();
                Assert.That(WorldSaveService.CreateInventoryFromData(loaded.Inventory).GetSlot(1).Count, Is.EqualTo(3));
                Save(loaded.PlayerId);
                Assert.That(File.Exists(previous), Is.False);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void FailedOrAmbiguousReplacementPreservesOtherPlayerFiles()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var inventory = new Inventory(ItemRegistry.Default);
                var world = CreateSurvivalWorld();
                void Save(params string[] ids) => service.Save(path, "multi", world, inventory,
                    additionalPlayerInventories: ids.Select(id => new WorldSavePlayerInventory(id, inventory)).ToArray());
                Save("original");
                string players = Path.Combine(path, "players");
                string existing = Path.Combine(players, "mp_original.json");
                string original = File.ReadAllText(existing);
                Assert.Throws<System.ArgumentException>(() => Save("same/name", "same_name"));
                Assert.That(File.ReadAllText(existing), Is.EqualTo(original));
                Directory.CreateDirectory(Path.Combine(players, "mp_busy.json"));
                Assert.That(() => Save("busy"), Throws.InstanceOf<IOException>().Or.InstanceOf<System.UnauthorizedAccessException>());
                Assert.That(File.ReadAllText(existing), Is.EqualTo(original));
                Assert.That(Directory.GetFiles(players, "*.tmp"), Is.Empty);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void RefusesUnboundedMetadataOrInvalidPlayerSlotsBeforeRestoringWorld()
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var inventory = new Inventory(ItemRegistry.Default);
                inventory.SetSlot(0, new ItemStack(ItemId.ReedwoodPickaxe, 1));
                service.Save(path, "bounds", CreateSurvivalWorld(), inventory);
                string file = Path.Combine(path, "players", "local_player.json");
                VxlwPlayerSave player = JsonUtility.FromJson<VxlwPlayerSave>(File.ReadAllText(file));
                player.Slots[0].Durability = -1;
                File.WriteAllText(file, JsonUtility.ToJson(player));
                Assert.That(service.Load(path).Error, Does.Contain("durability"));
                File.WriteAllText(file, "");
                Assert.That(service.Load(path).Success, Is.False);
                using (FileStream stream = File.OpenWrite(file))
                    stream.SetLength(1024 * 1024 + 1);
                Assert.That(service.Load(path).Success, Is.False);
                string manifestPath = Path.Combine(path, "manifest.json");
                VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(File.ReadAllText(manifestPath));
                manifest.Width = int.MaxValue;
                File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest));
                Assert.That(service.Load(path).Error, Does.Contain("dimensions"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(512, 128, 512, true)]
        [TestCase(128, 256, 128, true)]
        [TestCase(512, 256, 512, false)]
        [TestCase(int.MaxValue, 128, int.MaxValue, false)]
        [TestCase(0, 128, 512, false)]
        public void RuntimeBudgetCoversAllQuestPresets(int width, int height, int depth, bool allowed)
        {
            Assert.That(WorldBounds.FitsRuntimeBudget(width, height, depth), Is.EqualTo(allowed));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AStackOutsideTheRuntimeCapacityCannotReplaceAUsableSave(bool shared)
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var world = CreateSurvivalWorld();
                int capacity = shared ? Inventory.SharedCrateSlotCount : Inventory.DefaultSlotCount;
                var bag = new Inventory(slotCount: capacity + 1);
                var extras = new WorldSaveExtras { SharedCrateInventory = shared ? bag : null };
                var player = shared ? new Inventory() : bag;
                bag.SetSlot(0, new ItemStack(ItemId.WorkPlank, 1));
                service.Save(path, "valid", world, player, extras: extras);
                bag.SetSlot(capacity, new ItemStack(ItemId.FieldBandage, 1));
                Assert.Throws<System.InvalidOperationException>(() =>
                    service.Save(path, "overflow", world, player, extras: extras));
                var result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.WorldName, Is.EqualTo("valid"));
                var saved = shared ? result.Data.SharedCrateInventory : result.Data.PlayerInventory;
                Assert.That(saved.Slots, Has.Length.EqualTo(1));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveThenLoadReproducesSharedCrateInventory()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var sharedCrate = new Inventory(itemRegistry, slotCount: 12, hotbarSlotCount: 0);
            sharedCrate.SetSlot(3, new ItemStack(ItemId.BranchwoodLog, 4));

            try
            {
                var service = new WorldSaveService();
                service.Save(
                    path,
                    "shared-crate-test",
                    world,
                    new Inventory(itemRegistry),
                    extras: new WorldSaveExtras { SharedCrateInventory = sharedCrate });

                WorldLoadResult result = service.Load(path);

                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(File.Exists(Path.Combine(path, "players", "shared_crate.json")), Is.True);
                Assert.That(result.Data.SharedCrateInventory, Is.Not.Null);

                Inventory loadedCrate = WorldSaveService.CreateInventoryFromData(
                    result.Data.SharedCrateInventory,
                    itemRegistry);
                Assert.That(loadedCrate.SlotCount, Is.EqualTo(12));
                Assert.That(loadedCrate.HotbarSlotCount, Is.EqualTo(0));
                Assert.That(loadedCrate.GetSlot(3), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 4)));

                sharedCrate.ClearSlot(3);
                service.Save(
                    path,
                    "shared-crate-test",
                    world,
                    new Inventory(itemRegistry),
                    extras: new WorldSaveExtras { SharedCrateInventory = sharedCrate });

                WorldLoadResult emptied = service.Load(path);
                Assert.That(emptied.Success, Is.True, emptied.Error);
                Assert.That(File.Exists(Path.Combine(path, "players", "shared_crate.json")), Is.False);
                Assert.That(emptied.Data.SharedCrateInventory, Is.Null);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SurvivalInventorySnapshotRoundTripsThroughSave()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var inventory = new Inventory(itemRegistry);
            var snapshot = new Inventory(itemRegistry);
            snapshot.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 12));
            snapshot.SetSlot(3, new ItemStack(ItemId.FieldBandage, 2));

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "snapshot-roundtrip", world, inventory, survivalSnapshot: snapshot);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.PlayerInventory.SurvivalInventorySnapshot, Is.Not.Null);
                Assert.That(result.Data.PlayerInventory.SurvivalInventorySnapshot, Has.Length.EqualTo(2));

                SavedInventorySlot logs = result.Data.PlayerInventory.SurvivalInventorySnapshot.First(s => s.SlotIndex == 0);
                Assert.That(logs.CanonicalId, Is.EqualTo(ItemId.BranchwoodLog.Value));
                Assert.That(logs.Count, Is.EqualTo(12));

                SavedInventorySlot bandages = result.Data.PlayerInventory.SurvivalInventorySnapshot.First(s => s.SlotIndex == 3);
                Assert.That(bandages.CanonicalId, Is.EqualTo(ItemId.FieldBandage.Value));
                Assert.That(bandages.Count, Is.EqualTo(2));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void WorldOnlySaveWritesEmptyDefaultPlayerInventory()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "world-only", world);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.PlayerInventory, Is.Not.Null);
                Assert.That(result.Data.PlayerInventory.SlotCount, Is.EqualTo(Inventory.DefaultSlotCount));
                Assert.That(result.Data.PlayerInventory.HotbarSlotCount, Is.EqualTo(Inventory.DefaultHotbarSlotCount));
                Assert.That(result.Data.PlayerInventory.SelectedHotbarSlotIndex, Is.Zero);
                Assert.That(result.Data.PlayerInventory.Slots, Is.Empty);
                Assert.That(result.CreateInventory(ItemRegistry.CreateDefault()).GetSlot(0).IsEmpty, Is.True);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveOverwritesExistingDirectoryAndPreservesCreatedAt()
        {
            string path = CreateTempSavePath();
            BlockRegistry registry = BlockRegistry.CreateDefault();
            VoxelWorld firstWorld = CreateSurvivalWorld();
            VoxelWorld secondWorld = CreateSurvivalWorld();
            secondWorld.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.LumenQuartzCluster);

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "first", firstWorld);

                string createdAt = JsonUtility.FromJson<VxlwManifest>(
                    File.ReadAllText(Path.Combine(path, "manifest.json"))).CreatedAtUtc;

                service.Save(path, "second", secondWorld);

                Assert.That(Directory.Exists(path), Is.True);
                Assert.That(service.Load(path).Data.WorldName, Is.EqualTo("second"));

                string createdAtAfter = JsonUtility.FromJson<VxlwManifest>(
                    File.ReadAllText(Path.Combine(path, "manifest.json"))).CreatedAtUtc;
                Assert.That(createdAtAfter, Is.EqualTo(createdAt), "CreatedAtUtc should be preserved across re-saves.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void NoTmpFilesRemainInsideDirectoryAfterSave()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "no-tmp-test", world);

                string[] tmpFiles = Directory.GetFiles(path, "*.tmp", SearchOption.AllDirectories);
                Assert.That(tmpFiles, Is.Empty, "Expected no .tmp files inside the save directory after save.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void FlatJsonFilePathReturnsControlledFailure()
        {
            // The legacy flat-JSON format is unsupported: the app is unreleased, so loading a flat
            // file fails fast instead of migrating. What is rejected here is the SHAPE (a file
            // where a save directory is expected), not the schema number — so the version below is
            // deliberately the current one, proving the flat path is refused even when its schema
            // would otherwise be acceptable.
            string flatPath = Path.Combine(Path.GetTempPath(), $"blockiverse-legacy-{System.Guid.NewGuid():N}.json");

            try
            {
                var flatData = new WorldSaveData
                {
                    SchemaVersion = WorldSaveService.CurrentSchemaVersion,
                    WorldName = "flat-json",
                    Width = 4,
                    Height = 4,
                    Depth = 4,
                    ChunkSize = 16,
                    Seed = 99,
                    ChangedBlocks = new SavedBlockDelta[0]
                };
                File.WriteAllText(flatPath, JsonUtility.ToJson(flatData, prettyPrint: true));

                WorldLoadResult result = new WorldSaveService().Load(flatPath);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("unsupported"));
            }
            finally
            {
                if (File.Exists(flatPath)) File.Delete(flatPath);
            }
        }

        [Test]
        public void UnsupportedManifestSchemaVersionReturnsControlledFailure()
        {
            // No migrations exist (the app is unreleased): any schema other than the current one
            // is rejected with a clear failure instead of being migrated.
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "old-schema", world);

                string manifestPath = Path.Combine(path, "manifest.json");
                VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(File.ReadAllText(manifestPath));
                // Deliberately +1, not -1: the schema is frozen at 1 for alpha, so -1 would be 0 —
                // which is also JsonUtility's default for a missing int, making a pass here
                // ambiguous between "rejected the wrong version" and "rejected a blank manifest".
                manifest.SchemaVersion = WorldSaveService.CurrentSchemaVersion + 1;
                File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest, prettyPrint: true));

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("unsupported"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void InvalidInventorySlotReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "bad-inventory", world);

                // A tool stack above its max stack size must fail inventory validation on load.
                var playerSave = new VxlwPlayerSave
                {
                    SlotCount = 1,
                    HotbarSlotCount = 1,
                    SelectedHotbarSlotIndex = 0,
                    Slots = new[]
                    {
                        new SavedInventorySlot { SlotIndex = 0, CanonicalId = ItemId.ReedwoodPickaxe.Value, Count = 2 }
                    }
                };
                File.WriteAllText(
                    Path.Combine(path, "players", "local_player.json"),
                    JsonUtility.ToJson(playerSave, prettyPrint: true));

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("inventory"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void OversizedInventorySlotCountReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "oversized-inventory", world);

                var playerSave = new VxlwPlayerSave
                {
                    SlotCount = 1_000_000,
                    HotbarSlotCount = 1,
                    SelectedHotbarSlotIndex = 0,
                    Slots = new SavedInventorySlot[0]
                };
                File.WriteAllText(
                    Path.Combine(path, "players", "local_player.json"),
                    JsonUtility.ToJson(playerSave, prettyPrint: true));

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("slot count"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        // The "missing survival snapshot slot" (null element) branch is not reachable through
        // Load: JsonUtility never deserializes null array elements, so only the remaining
        // snapshot rejection reasons are covered here.
        [Test]
        public void SurvivalSnapshotSlotIndexOutOfBoundsReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "snapshot-oob", world);
                WritePlayerSaveWithSurvivalSnapshot(path, new[]
                {
                    new SavedInventorySlot { SlotIndex = Inventory.DefaultSlotCount, CanonicalId = ItemId.BranchwoodLog.Value, Count = 1 }
                });

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("survival snapshot slot index is outside inventory bounds"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SurvivalSnapshotDuplicateSlotIndexReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "snapshot-duplicate", world);
                WritePlayerSaveWithSurvivalSnapshot(path, new[]
                {
                    new SavedInventorySlot { SlotIndex = 0, CanonicalId = ItemId.BranchwoodLog.Value, Count = 1 },
                    new SavedInventorySlot { SlotIndex = 0, CanonicalId = ItemId.FieldBandage.Value, Count = 1 }
                });

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("survival snapshot has duplicate slot indexes"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SurvivalSnapshotNonPositiveCountReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "snapshot-zero-count", world);
                WritePlayerSaveWithSurvivalSnapshot(path, new[]
                {
                    new SavedInventorySlot { SlotIndex = 0, CanonicalId = ItemId.BranchwoodLog.Value, Count = 0 }
                });

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("survival snapshot stack count is invalid"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SurvivalSnapshotMissingItemIdReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "snapshot-missing-id", world);
                WritePlayerSaveWithSurvivalSnapshot(path, new[]
                {
                    new SavedInventorySlot { SlotIndex = 0, CanonicalId = string.Empty, Count = 1 }
                });

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("survival snapshot slot is missing canonical item id"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SurvivalSnapshotUnregisteredItemReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "snapshot-unregistered", world);
                WritePlayerSaveWithSurvivalSnapshot(path, new[]
                {
                    new SavedInventorySlot { SlotIndex = 0, CanonicalId = "no_such_item", Count = 1 }
                });

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("survival snapshot item id is not registered"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SurvivalSnapshotOverstackedToolReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "snapshot-overstack", world);
                // A tool stack above its max stack size must fail snapshot validation on load.
                WritePlayerSaveWithSurvivalSnapshot(path, new[]
                {
                    new SavedInventorySlot { SlotIndex = 0, CanonicalId = ItemId.ReedwoodPickaxe.Value, Count = 2 }
                });

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("survival snapshot stack count exceeds item max stack size"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void CorruptedManifestReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "corrupt-manifest", world);
                File.WriteAllText(Path.Combine(path, "manifest.json"), "{ definitely not valid json");

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("corrupt"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void CorruptedSaveLogsSanitizedFailure()
        {
            string path = CreateTempSavePath();
            var sink = new CapturingLogSink();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "corrupt-log", world);
                File.WriteAllText(Path.Combine(path, "manifest.json"), "{ definitely not valid json");

                BlockiverseLog.SetSinkForTesting(sink);
                BlockiverseLog.DevelopmentInfoEnabled = true;

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                BlockiverseLogEntry entry = sink.Entries.Single(log =>
                    log.Category == BlockiverseLogCategory.Persistence &&
                    log.Level == LogType.Warning &&
                    log.Message.Contains("Failed to load world save"));
                Assert.That(entry.Message, Does.Contain(new DirectoryInfo(path).Name));
                Assert.That(entry.Message, Does.Not.Contain(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)));
                Assert.That(entry.Message, Does.Contain("corrupt or incomplete"));
            }
            finally
            {
                BlockiverseLog.ResetSinkForTesting();
                DeleteIfExists(path);
            }
        }

        [Test]
        public void PartiallyWrittenManifestReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                new WorldSaveService().Save(path, "partial-manifest", world);

                string manifestJson = File.ReadAllText(Path.Combine(path, "manifest.json"));
                File.WriteAllText(
                    Path.Combine(path, "manifest.json"),
                    manifestJson.Substring(0, manifestJson.Length - 2));

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("incomplete"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void MissingManifestReturnsControlledFailure()
        {
            string path = CreateTempSavePath();

            try
            {
                Directory.CreateDirectory(path);
                // No manifest.json written — directory exists but is incomplete

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("manifest"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void ContainerContentsRoundTripThroughSave()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            var containers = new[]
            {
                new SavedContainer
                {
                    X = 2, Y = 3, Z = 4,
                    Slots = new[]
                    {
                        new SavedContainerSlot { CanonicalId = "reed_fiber", Count = 6 },
                        new SavedContainerSlot { CanonicalId = "reedwood_axe", Count = 1, Durability = 7 },
                    }
                },
                new SavedContainer { X = 5, Y = 6, Z = 7, Slots = System.Array.Empty<SavedContainerSlot>() },
            };

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "container-test", world, containers: containers);

                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "containers.json")), Is.True,
                    "Containers file should be written when containers are supplied.");

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.Containers, Is.Not.Null);
                Assert.That(result.Data.Containers.Length, Is.EqualTo(2));

                SavedContainer full = result.Data.Containers.First(c => c.X == 2 && c.Y == 3 && c.Z == 4);
                Assert.That(full.Slots.Length, Is.EqualTo(2));
                Assert.That(full.Slots.First(s => s.CanonicalId == "reed_fiber").Count, Is.EqualTo(6));
                Assert.That(full.Slots.First(s => s.CanonicalId == "reedwood_axe").Durability, Is.EqualTo(7));

                SavedContainer emptied = result.Data.Containers.First(c => c.X == 5);
                Assert.That(emptied.Slots, Is.Empty, "An emptied container persists as a zero-slot entry.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void ContentsSurviveAllStorageRoutesAndDeletedContainersStayDeleted()
        {
            string path = CreateTempSavePath();
            var service = new WorldSaveService();
            var world = CreateSurvivalWorld();
            var bag = new Inventory(ItemRegistry.Default);
            var tagged = new ItemStack(ItemId.WorkPlank, 3, ItemId.ClayLump);
            var ordinary = new ItemStack(ItemId.WorkPlank, 1);
            bag.SetSlot(1, tagged);
            bag.SetSlot(2, ordinary);
            var pos = new BlockPosition(1, 2, 3);
            var store = new ContainerInventoryStore();
            store.GetOrCreate(pos).SetSlot(0, tagged);
            var extras = new WorldSaveExtras
            {
                SharedCrateInventory = bag,
                Stations = new[]
                {
                    new VxlwStation { X = 1, Y = 2, Z = 4, StationType = "ClayKiln",
                        Inputs = new[] { WorldSaveStateMapper.ToSavedSlot(tagged) },
                        Output = WorldSaveStateMapper.ToSavedSlot(tagged) }
                }
            };

            try
            {
                service.Save(path, "store", world, bag, survivalSnapshot: bag,
                    containers: WorldSaveContainerMapper.BuildSavedContainers(store), extras: extras);
                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.CreateInventory().GetSlot(1), Is.EqualTo(tagged));
                Assert.That(result.CreateInventory().GetSlot(2), Is.EqualTo(ordinary));
                Assert.That(result.Data.PlayerInventory.SurvivalInventorySnapshot[0].ContentId,
                    Is.EqualTo(ItemId.ClayLump.Value));
                Assert.That(WorldSaveService.CreateInventoryFromData(result.Data.SharedCrateInventory).GetSlot(1),
                    Is.EqualTo(tagged));
                var station = WorldSaveStateMapper.FromSavedStations(result.Data.Stations).Single();
                Assert.That(station.Inputs[0], Is.EqualTo(tagged));
                Assert.That(station.Output, Is.EqualTo(tagged));
                var items = WorldSaveContainerMapper.BuildRestoredContainers(result.Data.Containers);
                Assert.That(items.Single().Items.Single(), Is.EqualTo(tagged));

                store.Remove(pos);
                service.Save(path, "store", world, bag,
                    containers: WorldSaveContainerMapper.BuildSavedContainers(store));
                result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.Containers, Is.Null.Or.Empty);
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "containers.json")), Is.False);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(44)]
        public void DeathCacheReloadPreservesPageCapacityStacksAndHoles(int used)
        {
            string path = CreateTempSavePath();
            var service = new WorldSaveService();
            var pos = new BlockPosition(1, 2, 3);
            var store = new ContainerInventoryStore();
            var cache = new Inventory(ItemRegistry.Default, Inventory.DefaultSlotCount, 0);
            store.Set(pos, cache);
            for (int n = 0; n < used; n++)
                cache.SetSlot(cache.SlotCount - 1 - n, new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(1 + n % 8));
            var root = new GameObject("Death cache restore");
            try
            {
                service.Save(path, "cache", CreateSurvivalWorld(), new Inventory(ItemRegistry.Default),
                    containers: WorldSaveContainerMapper.BuildSavedContainers(store));
                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                var manager = root.AddComponent<CreativeWorldManager>();
                manager.RestoreContainerStore(WorldSaveContainerMapper.BuildRestoredContainers(result.Data.Containers,
                    (_, _) => Assert.Fail("Valid empty slots must survive decoding.")));
                Inventory loaded = manager.ContainerStore.GetOrNull(pos);
                Assert.That(loaded.SlotCount, Is.EqualTo(Inventory.DefaultSlotCount));
                Assert.That(loaded.HotbarSlotCount, Is.Zero);
                for (int n = 0; n < cache.SlotCount; n++)
                    Assert.That(loaded.GetSlot(n), Is.EqualTo(cache.GetSlot(n)), $"slot {n}");

                // Earlier alpha saves omitted unoccupied slots, even for a death cache.
                var legacy = Enumerable.Repeat(new SavedContainerSlot
                {
                    CanonicalId = ItemId.FlintAxe.Value, Count = 1, Durability = 4
                }, 31).ToArray();
                manager.RestoreContainerStore(WorldSaveContainerMapper.BuildRestoredContainers(new[]
                {
                    new SavedContainer { X = pos.X, Y = pos.Y, Z = pos.Z, Slots = legacy }
                }));
                Assert.That(manager.ContainerStore.GetOrNull(pos).CountOf(ItemId.FlintAxe), Is.EqualTo(31));
            }
            finally
            {
                Object.DestroyImmediate(root);
                DeleteIfExists(path);
            }
        }

        [Test]
        public void ContainerMapperPersistsEmptyContainersAndSlots()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            var store = new ContainerInventoryStore(itemRegistry, slotCount: 3);
            var emptyPosition = new BlockPosition(1, 2, 3);
            var filledPosition = new BlockPosition(4, 5, 6);
            store.GetOrCreate(emptyPosition);
            store.GetOrCreate(filledPosition).SetSlot(0, new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(11));

            SavedContainer[] saved = WorldSaveContainerMapper.BuildSavedContainers(store).ToArray();

            Assert.That(saved, Has.Length.EqualTo(2));
            Assert.That(saved.First(c => c.X == emptyPosition.X && c.Y == emptyPosition.Y && c.Z == emptyPosition.Z).Slots, Is.Empty);
            SavedContainer filled = saved.First(c => c.X == filledPosition.X && c.Y == filledPosition.Y && c.Z == filledPosition.Z);
            Assert.That(filled.Slots, Has.Length.EqualTo(1));
            Assert.That(filled.Slots[0].CanonicalId, Is.EqualTo(ItemId.ReedwoodAxe.Value));
            Assert.That(filled.Slots[0].Count, Is.EqualTo(1));
            Assert.That(filled.Slots[0].Durability, Is.EqualTo(11));
        }

        [Test]
        public void ContainerMapperSkipsInvalidRestoreSlots()
        {
            var saved = new[]
            {
                new SavedContainer
                {
                    X = 2,
                    Y = 3,
                    Z = 4,
                    Slots = new[]
                    {
                        new SavedContainerSlot { CanonicalId = "reedwood_axe", Count = 1, Durability = 9 },
                        new SavedContainerSlot { CanonicalId = string.Empty, Count = 1 },
                        new SavedContainerSlot { CanonicalId = "stout_pole", Count = 0 },
                    }
                }
            };
            int invalidSlots = 0;

            var restored = WorldSaveContainerMapper.BuildRestoredContainers(saved, (_, _) => invalidSlots++);

            Assert.That(restored, Has.Count.EqualTo(1));
            var entry = restored[0];
            Assert.That(entry.Position, Is.EqualTo(new BlockPosition(2, 3, 4)));
            var items = entry.Items.ToArray();
            Assert.That(items, Has.Length.EqualTo(1));
            Assert.That(items[0].ItemId, Is.EqualTo(ItemId.ReedwoodAxe));
            Assert.That(items[0].Count, Is.EqualTo(1));
            Assert.That(items[0].Durability, Is.EqualTo(9));
            Assert.That(invalidSlots, Is.EqualTo(2));
        }

        [Test]
        public void StationStateMapperPreservesSlotDurability()
        {
            var position = new BlockPosition(2, 3, 4);
            var states = new[]
            {
                new MultiplayerSurvivalSync.StationPersistentState(
                    position,
                    CraftingStation.ClayKiln,
                    new[] { new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(7) },
                    new ItemStack(ItemId.ReedwoodMallet, 1).WithDurability(8),
                    new ItemStack(ItemId.FlintPickaxe, 1).WithDurability(9),
                    ItemId.FiredBrick,
                    progressTicks: 12)
            };

            VxlwStation[] saved = WorldSaveStateMapper.ToSavedStations(states);
            var restored = WorldSaveStateMapper.FromSavedStations(saved);

            Assert.That(saved[0].Inputs[0].Durability, Is.EqualTo(7));
            Assert.That(saved[0].Fuel.Durability, Is.EqualTo(8));
            Assert.That(saved[0].Output.Durability, Is.EqualTo(9));
            Assert.That(restored, Has.Count.EqualTo(1));
            Assert.That(restored[0].Inputs[0], Is.EqualTo(new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(7)));
            Assert.That(restored[0].Fuel, Is.EqualTo(new ItemStack(ItemId.ReedwoodMallet, 1).WithDurability(8)));
            Assert.That(restored[0].Output, Is.EqualTo(new ItemStack(ItemId.FlintPickaxe, 1).WithDurability(9)));
        }

        [Test]
        public void SaveWithoutContainersOmitsContainerFile()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            try
            {
                new WorldSaveService().Save(path, "no-containers", world);

                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "containers.json")), Is.False,
                    "No containers file should be written when none are supplied (backward compatible).");

                WorldLoadResult result = new WorldSaveService().Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.Containers, Is.Null);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(1000)]
        [TestCase(1 << 28)]
        public void OutOfBoundsRegionDeltaReturnsControlledFailure(int badChunk)
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone);
                new WorldSaveService().Save(path, "oob-delta", world);

                // Doctor the region file so its chunk index lands the delta far outside the
                // manifest bounds; the load must fail controlled instead of letting the delta
                // throw later in WorldLoadResult.ApplyTo.
                string regionsDir = Path.Combine(path, "dimensions", "main", "regions");
                string regionPath = Directory.GetFiles(regionsDir, "r.*.vxlr")[0];
                VxlwRegionFile region = JsonUtility.FromJson<VxlwRegionFile>(File.ReadAllText(regionPath));
                region.Chunks[0].ChunkX = badChunk;
                File.WriteAllText(regionPath, JsonUtility.ToJson(region, prettyPrint: true));

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("outside world bounds"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void UnreadableRegionFileReturnsControlledFailure()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            try
            {
                world.SetBlock(new BlockPosition(1, 1, 1), BlockRegistry.Graystone);
                new WorldSaveService().Save(path, "bad-region", world);

                string regionsDir = Path.Combine(path, "dimensions", "main", "regions");
                string regionPath = Directory.GetFiles(regionsDir, "r.*.vxlr")[0];
                File.WriteAllText(regionPath, "{ definitely not a region file");

                WorldLoadResult result = new WorldSaveService().Load(path);

                Assert.That(result.Success, Is.False);
                Assert.That(result.Error, Does.Contain("corrupt"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void WorldSnapshotPreservesDroppedItemsWithoutExtendingTheirLifetimes()
        {
            string path = CreateTempSavePath();
            var world = CreateSurvivalWorld();
            var service = new WorldSaveService();
            var tagged = new ItemStack(ItemId.WorkPlank, 2, ItemId.ClayLump);
            var item = new VxlwGroundItem
            {
                X = 1.25f, Y = 2.5f, Z = 3.75f,
                Stack = WorldSaveStateMapper.ToSavedSlot(tagged),
                RemainingTicks = 275, ProtectionTicks = 3, LocalOwner = true
            };
            var extras = new WorldSaveExtras { GroundItems = new[] { item } };
            try
            {
                var snapshot = service.CaptureSnapshot(path, "drops", world, extras: extras);
                item.Stack.Count = 1;
                item.RemainingTicks = 0;
                service.Save(snapshot);
                WorldLoadResult loaded = service.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                var restored = loaded.Data.GroundItems.Single();
                Assert.That(WorldSaveStateMapper.FromSavedSlot(restored.Stack), Is.EqualTo(tagged));
                Assert.That(restored.RemainingTicks, Is.EqualTo(275));
                Assert.That(restored.ProtectionTicks, Is.EqualTo(3));
                Assert.That(restored.LocalOwner, Is.True);
                Assert.That(restored.X, Is.EqualTo(1.25f));
                Assert.Throws<IOException>(() => service.CaptureSnapshot(path, "expired", world, extras: extras));
                item.RemainingTicks = 50;
                item.X = float.NaN;
                Assert.Throws<IOException>(() => service.CaptureSnapshot(path, "invalid position", world, extras: extras));
                extras.GroundItems = new VxlwGroundItem[GroundItemStore.MaxSavedItems + 1];
                Assert.Throws<IOException>(() => service.CaptureSnapshot(path, "too many", world, extras: extras));

                string simulation = Path.Combine(path, "dimensions", "main", "simulation.json");
                var json = JsonUtility.FromJson<VxlwSimulationFile>(File.ReadAllText(simulation));
                json.GroundItems[0].Stack.Count = int.MaxValue;
                File.WriteAllText(simulation, JsonUtility.ToJson(json));
                Assert.That(service.Load(path).Success, Is.False);

                service.Save(path, "cleared", world);
                Assert.That(File.Exists(simulation), Is.False);
                Assert.That(service.Load(path).Data.GroundItems, Is.Null);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveThenLoadReproducesSimulationStationAndPlayerExtras()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            var extras = new WorldSaveExtras
            {
                WeatherTicksInState = 432,
                WeatherRngState = 48879u,
                Calendar = new CalendarState
                {
                    Kind = WorldCalendar.Legacy, HasControls = true, Phase = .93f, Scale = 0, Fraction = .625d
                },
                PlayerState = new SavedPlayerState
                {
                    PositionX = 12.5f, PositionY = 33f, PositionZ = 64.25f, YawDegrees = 90f,
                    Health = 73, Hunger = 41, Thirst = 28, Stamina = 66,
                    Progress = new SurvivalVitalsProgress
                    {
                        Recorded = true, AirTicks = 36, AirCapacity = 900, HungerQuarters = 119, ThirstQuarters = 2121
                    }
                },
                Saplings = new[] { new VxlwSaplingProgress { X = 1, Y = 2, Z = 3, AccumulatedTicks = 600 } },
                WildRegrowth = new[] { new VxlwWildRegrowthMarker { CanonicalId = "thornbrush", X = 4, Y = 5, Z = 6, RegrowAfterTick = 48000, AttemptsLeft = 3 } },
                Stations = new[]
                {
                    new VxlwStation
                    {
                        X = 10, Y = 11, Z = 12,
                        StationType = "ClayKiln",
                        Inputs = new[] { new SavedContainerSlot { CanonicalId = "clay_lump", Count = 4 } },
                        Fuel = new SavedContainerSlot { CanonicalId = "embercoal", Count = 2 },
                        Output = new SavedContainerSlot { CanonicalId = "fired_brick", Count = 1 },
                        ActiveRecipeOutputId = "fired_brick",
                        ProgressTicks = 60
                    }
                }
            };

            try
            {
                new WorldSaveService().Save(path, "extras-test", world, extras: extras);

                WorldLoadResult result = new WorldSaveService().Load(path);
                Assert.That(result.Success, Is.True, result.Error);

                WorldSaveData data = result.Data;
                Assert.That(data.WeatherTicksInState, Is.EqualTo(432));
                Assert.That(data.WeatherRngState, Is.EqualTo(48879u));

                Assert.That(data.PlayerState, Is.Not.Null, "Player state must round-trip.");
                Assert.That(data.PlayerState.PositionX, Is.EqualTo(12.5f));
                Assert.That(data.PlayerState.PositionY, Is.EqualTo(33f));
                Assert.That(data.PlayerState.PositionZ, Is.EqualTo(64.25f));
                Assert.That(data.PlayerState.YawDegrees, Is.EqualTo(90f));
                Assert.That(data.PlayerState.Health, Is.EqualTo(73));
                Assert.That(data.PlayerState.Hunger, Is.EqualTo(41));
                Assert.That(data.PlayerState.Thirst, Is.EqualTo(28));
                Assert.That(data.PlayerState.Stamina, Is.EqualTo(66));
                Assert.That(data.PlayerState.Progress, Is.EqualTo(extras.PlayerState.Progress));
                Assert.That(data.Calendar, Is.EqualTo(extras.Calendar));

                Assert.That(data.Saplings, Has.Length.EqualTo(1));
                Assert.That(data.Saplings[0].X, Is.EqualTo(1));
                Assert.That(data.Saplings[0].AccumulatedTicks, Is.EqualTo(600));

                Assert.That(data.WildRegrowth, Has.Length.EqualTo(1));
                Assert.That(data.WildRegrowth[0].CanonicalId, Is.EqualTo("thornbrush"));
                Assert.That(data.WildRegrowth[0].RegrowAfterTick, Is.EqualTo(48000L));
                Assert.That(data.WildRegrowth[0].AttemptsLeft, Is.EqualTo(3));

                Assert.That(data.Stations, Has.Length.EqualTo(1));
                Assert.That(data.Stations[0].StationType, Is.EqualTo("ClayKiln"));
                Assert.That(data.Stations[0].Inputs, Has.Length.EqualTo(1));
                Assert.That(data.Stations[0].Inputs[0].CanonicalId, Is.EqualTo("clay_lump"));
                Assert.That(data.Stations[0].Inputs[0].Count, Is.EqualTo(4));
                Assert.That(data.Stations[0].Fuel.CanonicalId, Is.EqualTo("embercoal"));
                Assert.That(data.Stations[0].Output.CanonicalId, Is.EqualTo("fired_brick"));
                Assert.That(data.Stations[0].ActiveRecipeOutputId, Is.EqualTo("fired_brick"));
                Assert.That(data.Stations[0].ProgressTicks, Is.EqualTo(60));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void ResavingWithoutSimulationOrStationsRemovesTheStaleFiles()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();

            var extras = new WorldSaveExtras
            {
                Saplings = new[] { new VxlwSaplingProgress { X = 1, Y = 2, Z = 3, AccumulatedTicks = 600 } },
                Stations = new[]
                {
                    new VxlwStation { X = 1, Y = 2, Z = 3, StationType = "ClayKiln", Inputs = new SavedContainerSlot[0] }
                }
            };

            try
            {
                var service = new WorldSaveService();
                service.Save(path, "stale-test", world, extras: extras);
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "simulation.json")), Is.True);
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "stations.json")), Is.True);

                // The queues drained and the stations were removed: a re-save without them must
                // not leave the old files to resurrect dead state on the next load.
                service.Save(path, "stale-test", world, extras: new WorldSaveExtras());
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "simulation.json")), Is.False);
                Assert.That(File.Exists(Path.Combine(path, "dimensions", "main", "stations.json")), Is.False);

                WorldLoadResult result = service.Load(path);
                Assert.That(result.Success, Is.True, result.Error);
                Assert.That(result.Data.Saplings, Is.Null);
                Assert.That(result.Data.Stations, Is.Null);
                Assert.That(result.Data.PlayerState, Is.Null);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [Test]
        public void SaveDiscardsOrphanedRegionsTmpDirectoryFromCrashedPriorSave()
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Graystone);

            try
            {
                // A save that crashed mid-write leaves a populated regions.tmp behind; its
                // region files must not be swapped into the live regions directory.
                string regionsDirTmp = Path.Combine(path, "dimensions", "main", "regions.tmp");
                Directory.CreateDirectory(regionsDirTmp);
                File.WriteAllText(Path.Combine(regionsDirTmp, "r.99.99.vxlr"), "{}");

                new WorldSaveService().Save(path, "orphan-tmp-test", world);

                string regionsDir = Path.Combine(path, "dimensions", "main", "regions");
                Assert.That(File.Exists(Path.Combine(regionsDir, "r.99.99.vxlr")), Is.False,
                    "Stale region file from an orphaned regions.tmp must not survive the swap.");
                Assert.That(Directory.GetFiles(regionsDir, "r.*.*.vxlr"), Is.Not.Empty,
                    "Expected the current save's own region file.");
                Assert.That(Directory.Exists(regionsDirTmp), Is.False,
                    "regions.tmp must not linger after a successful save.");
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(unchecked((int)0x80070005))]
        [TestCase(unchecked((int)0x80070020))]
        [TestCase(unchecked((int)0x80070021))]
        public void NewWorldRetriesBriefRegionRenameFailureBeforePublishingManifest(int code)
        {
            string path = CreateTempSavePath();
            VoxelWorld world = CreateSurvivalWorld();
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Glowwick);
            int attempts = 0;
            var service = new WorldSaveService(null, (source, target) =>
            {
                Assert.That(WorldSaveService.TryReadSaveInfo(path), Is.Null);
                if (++attempts < 3)
                    throw new IOException("Briefly busy", code);
                Directory.Move(source, target);
            });
            try
            {
                service.Save(path, "Firelight", world);
                Assert.That(attempts, Is.EqualTo(3));
                Assert.That(WorldSaveService.TryReadSaveInfo(path), Is.Not.Null);
                WorldLoadResult loaded = service.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                Assert.That(loaded.Data.ChangedBlocks.Single().CanonicalId, Is.EqualTo("glowwick"));
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(unchecked((int)0x80070005), 6)]
        [TestCase(unchecked((int)0x80070070), 1)] // Disk full
        public void NewWorldReportsPersistentFailureAndStaysOutOfThePicker(int code, int limit)
        {
            string path = CreateTempSavePath();
            int attempts = 0;
            var service = new WorldSaveService(null, (source, target) =>
            {
                attempts++;
                throw new IOException("Failed move", code);
            });
            try
            {
                var error = Assert.Throws<IOException>(() => service.Save(path, "Incomplete", CreateSurvivalWorld()));
                Assert.That(error.HResult, Is.EqualTo(code));
                Assert.That(attempts, Is.EqualTo(limit));
                Assert.That(WorldSaveService.TryReadSaveInfo(path), Is.Null);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeniedRegionSwapPreservesLastCommittedRegionsAndManifest(bool interruptedPreviousSwap)
        {
            string path = CreateTempSavePath();
            string regions = Path.Combine(path, "dimensions", "main", "regions");
            var world = CreateSurvivalWorld();
            var position = new BlockPosition(2, 2, 2);
            var service = new WorldSaveService(null, (source, target) =>
            {
                if (Path.GetFileName(source) == "regions.tmp")
                    throw new IOException("Busy until after the deadline", unchecked((int)0x80070005));
                Directory.Move(source, target);
            });
            try
            {
                world.SetBlock(position, BlockRegistry.Glowwick);
                new WorldSaveService().Save(path, "Original", world);
                if (interruptedPreviousSwap)
                    Directory.Move(regions, regions + ".bak");

                world.SetBlock(position, BlockRegistry.LumenLamp);
                Assert.Throws<IOException>(() => service.Save(path, "Uncommitted", world, worldTimeTicks: 42));
                Assert.That(Directory.Exists(regions), Is.True);
                var reader = new WorldSaveService();
                WorldLoadResult loaded = reader.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                Assert.That(loaded.Data.WorldName, Is.EqualTo("Original"));
                Assert.That(loaded.Data.WorldTimeTicks, Is.Zero, "Failed terrain swap must also roll back the clock.");
                Assert.That(loaded.Data.ChangedBlocks.Single().CanonicalId, Is.EqualTo("glowwick"));

                reader.Save(path, "Recovered", world);
                Assert.That(reader.Load(path).Data.ChangedBlocks.Single().CanonicalId, Is.EqualTo("lumen_lamp"));
                Assert.That(Directory.Exists(regions + ".bak"), Is.False);
                Assert.That(Directory.Exists(regions + ".tmp"), Is.False);
            }
            finally
            {
                DeleteIfExists(path);
            }
        }

        [TestCase("players", unchecked((int)0x80070005))]
        [TestCase("manifest.json", unchecked((int)0x80070020))]
        [TestCase("committed", unchecked((int)0x80070021))]
        public void TransactionRetriesOnlyTheBusyPublicationRename(string part, int code)
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                var world = CreateSurvivalWorld();
                service.Save(path, "Before", world);
                string target = part == "committed" ? Path.Combine(path, ".vxl-transaction", part) : Path.Combine(path, part);
                int attempts = 0, prepared = 0;
                service.TransactionBoundary = step => { if (step == "prepared") ++prepared; };
                service.TransactionRename = (source, destination) =>
                {
                    if (destination == target && ++attempts < 3) throw new IOException("Busy", code);
                    if (Directory.Exists(source)) Directory.Move(source, destination);
                    else File.Move(source, destination);
                };
                service.Save(path, "After", world);
                Assert.That(attempts, Is.EqualTo(3));
                Assert.That(prepared, Is.EqualTo(1), "Do not restart the transaction.");
                Assert.That(Directory.Exists(Path.Combine(path, ".vxl-transaction")), Is.False);
                Assert.That(service.Load(path).Data.WorldName, Is.EqualTo("After"));
            }
            finally { DeleteIfExists(path); }
        }

        [TestCase(unchecked((int)0x80070020), 6)]
        [TestCase(unchecked((int)0x80070070), 1)] // Disk full
        public void TransactionFailureIdentifiesTheStepAndRecoversTheWholePreviousSave(int code, int limit)
        {
            string path = CreateTempSavePath();
            try
            {
                var world = CreateSurvivalWorld();
                var position = new BlockPosition(2, 2, 2);
                var service = new WorldSaveService();
                world.SetBlock(position, BlockRegistry.Glowwick);
                service.Save(path, "Before", world);
                world.SetBlock(position, BlockRegistry.LumenLamp);
                int attempts = 0;
                service.TransactionRename = (source, target) =>
                {
                    if (target == Path.Combine(path, "players"))
                    {
                        ++attempts;
                        throw new IOException("Sensitive location: " + source, code);
                    }
                    if (Directory.Exists(source)) Directory.Move(source, target);
                    else File.Move(source, target);
                };
                var error = Assert.Throws<IOException>(() => service.Save(path, "After", world));
                Assert.That(attempts, Is.EqualTo(limit));
                Assert.That(error.HResult, Is.EqualTo(code));
                Assert.That(WorldSaveService.FailureStage(error), Is.EqualTo("publish-players"));
                var loaded = new WorldSaveService().Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                Assert.That(loaded.Data.WorldName, Is.EqualTo("Before"));
                Assert.That(loaded.Data.ChangedBlocks.Single().CanonicalId, Is.EqualTo("glowwick"));
                Assert.That(Directory.Exists(Path.Combine(path, ".vxl-transaction")), Is.False);
            }
            finally { DeleteIfExists(path); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TransactionNeverRetriesAChangedRenameTargetOrMissingSource(bool occupiedTarget)
        {
            string path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService();
                int attempts = 0;
                service.TransactionRename = (source, target) =>
                {
                    ++attempts;
                    if (occupiedTarget) Directory.CreateDirectory(target);
                    else File.Delete(source);
                    throw new IOException("Busy", unchecked((int)0x80070020));
                };
                var error = Assert.Throws<IOException>(() => service.Save(path, "New", CreateSurvivalWorld()));
                Assert.That(attempts, Is.EqualTo(1));
                Assert.That(WorldSaveService.FailureStage(error), Is.EqualTo("prepare"));
            }
            finally { DeleteIfExists(path); }
        }

        [TestCase("create root")]
        [TestCase("create staging")]
        public void HostCanReuseAnEmptySlotBeforeTheInitialMarker(string point)
        {
            string path = CreateTempSavePath();
            try
            {
                var world = CreateSurvivalWorld();
                var interrupted = new WorldSaveService
                {
                    TransactionBoundary = action => { if (action == point) throw new IOException(action); }
                };
                Assert.Throws<IOException>(() => interrupted.Save(path, "Unfinished", world));
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.False);
                Assert.That(Directory.GetFileSystemEntries(path), Is.Empty);
                var service = new WorldSaveService();
                service.Save(path, "Restarted", world);
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.True);
                Assert.That(service.Load(path).Data.WorldName, Is.EqualTo("Restarted"));
            }
            finally { DeleteIfExists(path); }
        }

        [TestCase("manifest.json")]
        [TestCase("other.data")]
        public void HostNeverReusesASlotWithUnrecognizedData(string fileName)
        {
            string path = CreateTempSavePath();
            try
            {
                Directory.CreateDirectory(Path.Combine(path, ".vxl-transaction", "next"));
                string file = Path.Combine(path, fileName);
                File.WriteAllText(file, "unrecognized");
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.True);
                Assert.That(File.ReadAllText(file), Is.EqualTo("unrecognized"));
            }
            finally { DeleteIfExists(path); }
        }

        [TestCase("initial")]
        [TestCase("prepared")]
        [TestCase("publish players")]
        [TestCase("publish manifest.json")]
        public void AbandonedFirstGenerationDoesNotBlockHostStartup(string point)
        {
            var path = CreateTempSavePath();
            try
            {
                var service = new WorldSaveService
                {
                    TransactionBoundary = action => { if (action == point) throw new IOException(action); }
                };
                Assert.Throws<IOException>(() => service.Save(path, "New", CreateSurvivalWorld()));
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.False);
                Assert.That(WorldSaveService.HasSlotDataAfterRecovery(path), Is.False);
                Assert.That(Directory.Exists(path), Is.False);
            }
            finally { DeleteIfExists(path); }
        }

        sealed class Daylight : Blockiverse.Npc.INpcEnvironment
        {
            public int LightAt(BlockPosition position) => 15;
        }

        [Test]
        public void InterruptedGenerationNeverCombinesTerrainPopulationAndPossessions()
        {
            string path = CreateTempSavePath();
            try
            {
                var settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain();
                var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
                var world = terrain.GenerateNewWorld();
                var sim = new Blockiverse.Npc.NpcSimulation(world, BlockRegistry.Default,
                    terrain.Sites, settings.SpawnPosition, new Daylight());
                sim.Advance(220, .25f, new[] { new Blockiverse.Npc.NpcPlayer("local", settings.SpawnPosition, new Inventory()) });
                var population = sim.Save();
                var service = new WorldSaveService();
                WorldSaveService.WorldSaveSnapshot Capture(int count)
                {
                    var bag = new Inventory();
                    var stack = new ItemStack(ItemId.ClayLump, count);
                    bag.SetSlot(0, stack);
                    var store = new ContainerInventoryStore();
                    store.GetOrCreate(new BlockPosition(1, 2, 3)).SetSlot(0, stack);
                    world.SetBlock(new BlockPosition(3, 2, 4), count == 1 ? BlockRegistry.Glowwick : BlockRegistry.LumenLamp);
                    population.players[0].Feelings(Blockiverse.Npc.NpcKind.Della).trust = count;
                    return service.CaptureSnapshot(path, count.ToString(), world, bag, worldTimeTicks: 220 + count,
                        additionalPlayerInventories: new[] { new WorldSavePlayerInventory("guest", bag) },
                        containers: WorldSaveContainerMapper.BuildSavedContainers(store),
                        extras: new WorldSaveExtras
                        {
                            Population = population, SharedCrateInventory = bag,
                            Stations = new[] { new VxlwStation { X = 1, Y = 2, Z = 4, StationType = "ClayKiln",
                                Inputs = new[] { WorldSaveStateMapper.ToSavedSlot(stack) } } }
                        });
                }
                var old = Capture(1);
                var next = Capture(2);
                string[] Contents() => Directory.GetFiles(path, "*", SearchOption.AllDirectories)
                    .Where(file => file != Path.Combine(path, "manifest.json"))
                    .Select(file => file.Substring(path.Length) + File.ReadAllText(file)).OrderBy(x => x).ToArray();
                service.Save(old);
                var before = Contents();
                int boundaries = 0;
                service.TransactionBoundary = _ => boundaries++;
                service.Save(next);
                var after = Contents();
                Assert.That(boundaries, Is.GreaterThan(15));
                for (int stop = 1; stop <= boundaries; stop++)
                {
                    service.TransactionBoundary = null;
                    service.Save(old);
                    int step = 0;
                    string interrupted = null;
                    service.TransactionBoundary = name =>
                    {
                        if (++step != stop) return;
                        interrupted = name;
                        throw new IOException(name, unchecked((int)0x80070070));
                    };
                    Assert.Throws<IOException>(() => service.Save(next));
                    var info = WorldSaveService.TryReadSaveInfo(path);
                    bool committed = interrupted is "committed" or "cleanup";
                    Assert.That(info?.Manifest.WorldName, Is.EqualTo(committed ? "2" : "1"), interrupted);
                    var loaded = new WorldSaveService().Load(path);
                    Assert.That(loaded.Success, Is.True, loaded.Error);
                    Assert.That(Contents(), Is.EqualTo(committed ? after : before), interrupted);
                }
            }
            finally { DeleteIfExists(path); }
        }

        static string CreateTempSavePath()
        {
            return Path.Combine(Path.GetTempPath(), $"blockiverse-save-{System.Guid.NewGuid():N}.vxlworld");
        }

        static VoxelWorld CreateDefaultWorld()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            return new FlatBuilderPreset(registry, WorldGenerationSettings.CreateDefaultCreative()).Generate();
        }

        // Small flat ground carrying the current Survival revision, for saves that use the default preset.
        static VoxelWorld CreateSurvivalWorld() => AsSurvivalTerrain(CreateDefaultWorld());

        static VoxelWorld AsSurvivalTerrain(VoxelWorld flat)
        {
            var world = new VoxelWorld(flat.Bounds, flat.ChunkSize, flat.Seed, TerrainRevision.GradedSettlements);
            for (int y = 0; y < flat.Bounds.Height; y++)
            for (int z = 0; z < flat.Bounds.Depth; z++)
            for (int x = 0; x < flat.Bounds.Width; x++)
            {
                var p = new BlockPosition(x, y, z);
                if (flat.GetBlock(p) != BlockRegistry.Air) world.SetBlock(p, flat.GetBlock(p), trackChange: false);
            }
            return world;
        }

        static void ReplaceFirstRegionPaletteEntry(string path, string canonicalId)
        {
            string regionsDir = Path.Combine(path, "dimensions", "main", "regions");
            string regionPath = Directory.GetFiles(regionsDir, "r.*.*.vxlr").Single();
            VxlwRegionFile region = JsonUtility.FromJson<VxlwRegionFile>(File.ReadAllText(regionPath));

            Assert.That(region.Chunks, Is.Not.Empty);
            Assert.That(region.Chunks[0].Sections, Is.Not.Empty);
            Assert.That(region.Chunks[0].Sections[0].BlockPalette, Is.Not.Empty);

            region.Chunks[0].Sections[0].BlockPalette[0] = canonicalId;
            File.WriteAllText(regionPath, JsonUtility.ToJson(region, prettyPrint: true));
        }

        // Overwrites the saved player file with a valid base inventory plus the supplied
        // survival snapshot slots, so each test isolates one snapshot rejection reason.
        static void WritePlayerSaveWithSurvivalSnapshot(string path, SavedInventorySlot[] snapshotSlots)
        {
            var playerSave = new VxlwPlayerSave
            {
                SlotCount = Inventory.DefaultSlotCount,
                HotbarSlotCount = Inventory.DefaultHotbarSlotCount,
                SelectedHotbarSlotIndex = 0,
                Slots = new SavedInventorySlot[0],
                SurvivalInventorySnapshot = snapshotSlots
            };
            File.WriteAllText(
                Path.Combine(path, "players", "local_player.json"),
                JsonUtility.ToJson(playerSave, prettyPrint: true));
        }

        static void DeleteIfExists(string path)
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
        }

        sealed class CapturingLogSink : IBlockiverseLogSink
        {
            public readonly System.Collections.Generic.List<BlockiverseLogEntry> Entries = new();

            public void Log(BlockiverseLogEntry entry)
            {
                Entries.Add(entry);
            }
        }
    }
}
