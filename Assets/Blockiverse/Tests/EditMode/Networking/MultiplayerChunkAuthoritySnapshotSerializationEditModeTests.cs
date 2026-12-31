using System.Reflection;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class MultiplayerChunkAuthoritySnapshotSerializationEditModeTests
    {
        [TestCase(-1, 0)]
        [TestCase(2, 0)]
        [TestCase(1, -4)]
        [TestCase(1, 1)]
        public void RejectsUnknownModeOrWrongHeaderSize(int mode, int sizeDifference)
        {
            var header = new MultiplayerChunkAuthoritySync.WorldSnapshotHeader(
                CreativeWorldGenerationPreset.SurvivalLite, 32, 16, 32, 16, 4404, 5,
                new BlockPosition(16, 6, 16), 1u, 0, gameMode: (WorldGameMode)mode);
            using var writer = new FastBufferWriter(MultiplayerChunkAuthoritySync.WorldSnapshotHeaderBytes + 1, Allocator.Temp);
            var output = writer;
            MultiplayerChunkAuthoritySync.WriteWorldSnapshotHeader(ref output, header);
            Assert.That(writer.Length, Is.EqualTo(MultiplayerChunkAuthoritySync.WorldSnapshotHeaderBytes));
            if (sizeDifference > 0)
                writer.WriteValueSafe((byte)0);
            var bytes = writer.ToArray();
            System.Array.Resize(ref bytes, MultiplayerChunkAuthoritySync.WorldSnapshotHeaderBytes + sizeDifference);
            using var reader = new FastBufferReader(bytes, Allocator.Temp);
            var input = reader;
            Assert.That(MultiplayerChunkAuthoritySync.TryReadWorldSnapshotHeader(ref input, out _), Is.False);
        }

        [TestCase(WorldGameMode.Survival)]
        [TestCase(WorldGameMode.Creative)]
        public void WorldSnapshotHeaderRoundTripsSpawnPositionAndMode(WorldGameMode mode)
        {
            var expected = new MultiplayerChunkAuthoritySync.WorldSnapshotHeader(
                CreativeWorldGenerationPreset.SurvivalLite,
                width: 128,
                height: 256,
                depth: 128,
                chunkSize: 16,
                seed: 4404,
                groundHeight: 64,
                spawnPosition: new BlockPosition(44, 65, 80),
                hostDeltaSequence: 9u,
                changedBlockCount: 3,
                snapshotId: 17u,
                batchCount: 3,
                gameMode: mode,
                markerCount: 126,
                options: new WorldCreationOptions(StartingBiome.Highlands, StartingTime.Sunset, false, false),
                environment: new MultiplayerChunkAuthoritySync.EnvironmentSnapshotState(
                    WeatherState.HeavySnow, 124, 56u, 50_000L));

            var writer = new FastBufferWriter(MultiplayerChunkAuthoritySync.WorldSnapshotHeaderBytes, Allocator.Temp);
            try
            {
                MultiplayerChunkAuthoritySync.WriteWorldSnapshotHeader(ref writer, expected);
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    bool read = MultiplayerChunkAuthoritySync.TryReadWorldSnapshotHeader(ref reader, out MultiplayerChunkAuthoritySync.WorldSnapshotHeader actual);

                    Assert.That(read, Is.True);
                    Assert.That(actual.GameMode, Is.EqualTo(mode));
                    Assert.That(actual.Options.Packed, Is.EqualTo(expected.Options.Packed));
                    Assert.That(actual.GenerationPreset, Is.EqualTo(expected.GenerationPreset));
                    Assert.That(actual.Width, Is.EqualTo(expected.Width));
                    Assert.That(actual.Height, Is.EqualTo(expected.Height));
                    Assert.That(actual.Depth, Is.EqualTo(expected.Depth));
                    Assert.That(actual.ChunkSize, Is.EqualTo(expected.ChunkSize));
                    Assert.That(actual.Seed, Is.EqualTo(expected.Seed));
                    Assert.That(actual.GroundHeight, Is.EqualTo(expected.GroundHeight));
                    Assert.That(actual.SpawnPosition, Is.EqualTo(expected.SpawnPosition));
                    Assert.That(actual.HostDeltaSequence, Is.EqualTo(expected.HostDeltaSequence));
                    Assert.That(actual.ChangedBlockCount, Is.EqualTo(expected.ChangedBlockCount));
                    Assert.That(actual.SnapshotId, Is.EqualTo(expected.SnapshotId));
                    Assert.That(actual.BatchCount, Is.EqualTo(expected.BatchCount));
                    Assert.That(actual.MarkerCount, Is.EqualTo(expected.MarkerCount));
                    Assert.That(actual.Environment, Is.EqualTo(expected.Environment));
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        [TestCase(-1, 0)]
        [TestCase(126, 1)]
        [TestCase(1, 0)]
        [TestCase(0, 2)]
        [TestCase(int.MaxValue, 0)]
        public void SnapshotHeaderRejectsImpossibleMarkerSets(int markers, int batches)
        {
            var header = new MultiplayerChunkAuthoritySync.WorldSnapshotHeader(
                CreativeWorldGenerationPreset.SurvivalLite, 32, 16, 32, 16, 4404, 5,
                new BlockPosition(16, 6, 16), 1u, 0, batchCount: batches, markerCount: markers);
            using var writer = new FastBufferWriter(MultiplayerChunkAuthoritySync.WorldSnapshotHeaderBytes, Allocator.Temp);
            var output = writer;
            MultiplayerChunkAuthoritySync.WriteWorldSnapshotHeader(ref output, header);
            using var reader = new FastBufferReader(writer, Allocator.Temp);
            var input = reader;
            Assert.That(MultiplayerChunkAuthoritySync.TryReadWorldSnapshotHeader(ref input, out _), Is.False);
        }

        [Test]
        public void SnapshotHeaderRejectsABatchCountThatCannotDescribeItsBlocks()
        {
            // A header claiming more batches than blocks is either corrupt or hostile; either way
            // the client must not start waiting for batches that will never arrive.
            var header = new MultiplayerChunkAuthoritySync.WorldSnapshotHeader(
                CreativeWorldGenerationPreset.FlatCreative,
                width: 32,
                height: 32,
                depth: 32,
                chunkSize: 16,
                seed: 11,
                groundHeight: 8,
                spawnPosition: new BlockPosition(16, 9, 16),
                hostDeltaSequence: 1u,
                changedBlockCount: 2,
                snapshotId: 3u,
                batchCount: 9);

            var writer = new FastBufferWriter(MultiplayerChunkAuthoritySync.WorldSnapshotHeaderBytes, Allocator.Temp);
            try
            {
                MultiplayerChunkAuthoritySync.WriteWorldSnapshotHeader(ref writer, header);
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    Assert.That(
                        MultiplayerChunkAuthoritySync.TryReadWorldSnapshotHeader(ref reader, out _),
                        Is.False);
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        [Test]
        public void SnapshotBatchSizeStaysUnderTheTransportPayloadCeiling()
        {
            // The whole point of batching: a single message must fit inside Unity Transport's
            // fragmentation capacity, which is sized from MaxPayloadSize. A regression here is
            // exactly the defect batching was introduced to fix.
            int batchBytes = MultiplayerChunkAuthoritySync.SnapshotBatchHeaderBytes +
                             MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks *
                             MultiplayerChunkAuthoritySync.SnapshotBlockBytes;

            Assert.That(batchBytes, Is.LessThan(6 * 1024), "A batch must fit under the stock 6 KB payload cap.");
            Assert.That(MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks, Is.GreaterThan(0));
        }

        [Test]
        public void EnvironmentSnapshotRoundTripsWeatherAndWorldTime()
        {
            var expected = new MultiplayerChunkAuthoritySync.EnvironmentSnapshotState(
                WeatherState.Thunderstorm,
                weatherTicks: 1234,
                weatherRngState: 0x00C0FFEEu,
                worldTimeTicks: 987654L, normalizedPhase: .83f, timeScale: 0f,
                calendar: WorldCalendar.Legacy, fraction: .625d, difficulty: WorldDifficulty.Hard);

            var writer = new FastBufferWriter(MultiplayerChunkAuthoritySync.EnvironmentSnapshotBytes, Allocator.Temp);
            try
            {
                MultiplayerChunkAuthoritySync.WriteEnvironmentSnapshot(ref writer, expected);
                var reader = new FastBufferReader(writer, Allocator.Temp);
                try
                {
                    bool read = MultiplayerChunkAuthoritySync.TryReadEnvironmentSnapshot(
                        ref reader,
                        out MultiplayerChunkAuthoritySync.EnvironmentSnapshotState actual);

                    Assert.That(read, Is.True);
                    Assert.That(actual.WeatherState, Is.EqualTo(expected.WeatherState));
                    Assert.That(actual.WeatherTicks, Is.EqualTo(expected.WeatherTicks));
                    Assert.That(actual.WeatherRngState, Is.EqualTo(expected.WeatherRngState));
                    Assert.That(actual.WorldTimeTicks, Is.EqualTo(expected.WorldTimeTicks));
                    Assert.That(actual.NormalizedPhase, Is.EqualTo(.83f));
                    Assert.That(actual.TimeScale, Is.Zero);
                    Assert.That(actual.Calendar.Kind, Is.EqualTo(expected.Calendar.Kind));
                    Assert.That(actual.Calendar.Fraction, Is.EqualTo(expected.Calendar.Fraction));
                    Assert.That(actual.Difficulty, Is.EqualTo(expected.Difficulty));
                    Assert.That(MultiplayerChunkAuthoritySync.EnvironmentResyncIntervalSeconds, Is.InRange(1.0f, 10.0f));
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        [TestCase(true, false, false)]
        [TestCase(false, false, false)]
        [TestCase(false, true, false)]
        [TestCase(false, false, true)]
        public void EnvironmentSnapshotHandlerRestoresWeatherRngAndWorldTimeForClientLockstep(
            bool worldReady, bool disconnectedBeforeReady, bool reboundBeforeReady)
        {
            var clockObject = new GameObject("Environment Snapshot World Time Clock");
            var worldObject = new GameObject("Environment Snapshot Creative World");
            var syncObject = new GameObject("Environment Snapshot Authority Sync");
            worldObject.SetActive(false);
            syncObject.SetActive(false);
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                WorldTimeClock clock = clockObject.AddComponent<WorldTimeClock>();
                clock.Configure(dayLengthSeconds: 1200.0f, startNormalizedTime: 0.25f, timeScale: 1.0f);

                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 16,
                    height: 32,
                    depth: 16,
                    chunkSize: 16,
                    seed: 5505,
                    groundHeight: 4);

                CreativeWorldManager manager = worldObject.AddComponent<CreativeWorldManager>();
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                BlockiverseWorldPresentation.Attach(manager, blockMaterial, -1);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(
                    registry,
                    settings,
                    new FlatBuilderPreset(registry, settings).Generate(),
                    CreativeWorldGenerationPreset.SurvivalLite));

                MultiplayerChunkAuthoritySync sync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                sync.Configure(null, manager);
                SetBoundary(sync, ChunkAuthorityBoundary.ForClient(localClientId: 2, hostClientId: 0));

                if (worldReady)
                    FinishGeneration(sync);

                var snapshot = new MultiplayerChunkAuthoritySync.EnvironmentSnapshotState(
                    WeatherState.HeavySnow,
                    weatherTicks: 3210,
                    weatherRngState: 0x00BADF00u,
                    worldTimeTicks: 98765L);

                var writer = new FastBufferWriter(MultiplayerChunkAuthoritySync.EnvironmentSnapshotBytes, Allocator.Temp);
                try
                {
                    MultiplayerChunkAuthoritySync.WriteEnvironmentSnapshot(ref writer, snapshot);
                    var reader = new FastBufferReader(writer, Allocator.Temp);
                    try
                    {
                        MethodInfo handler = typeof(MultiplayerChunkAuthoritySync).GetMethod(
                            "HandleEnvironmentSnapshotMessage",
                            BindingFlags.NonPublic | BindingFlags.Instance);
                        Assert.That(handler, Is.Not.Null, "The environment snapshot message handler should remain present.");
                        handler.Invoke(sync, new object[] { 0ul, reader });
                    }
                    finally
                    {
                        reader.Dispose();
                    }
                }
                finally
                {
                    writer.Dispose();
                }

                if (!worldReady)
                {
                    Assert.That(sync.Diagnostics.AppliedEnvironmentSnapshotCount, Is.Zero,
                        "Do not apply a new session's sky to the previous world while terrain is generating.");
                    Assert.That(manager.WorldTimeClock.TotalElapsedTicks, Is.Zero);
                    if (disconnectedBeforeReady)
                    {
                        MethodInfo stopped = typeof(MultiplayerChunkAuthoritySync).GetMethod(
                            "HandleClientStopped", BindingFlags.NonPublic | BindingFlags.Instance);
                        Assert.That(stopped, Is.Not.Null);
                        stopped.Invoke(sync, new object[] { false });
                    }

                    if (reboundBeforeReady)
                    {
                        sync.Configure(null, null);
                        sync.Configure(null, manager);
                        SetBoundary(sync, ChunkAuthorityBoundary.ForClient(localClientId: 2, hostClientId: 0));
                    }

                    manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(
                        registry, settings, new FlatBuilderPreset(registry, settings).Generate(),
                        CreativeWorldGenerationPreset.SurvivalLite));
                    FinishGeneration(sync);
                    if (disconnectedBeforeReady || reboundBeforeReady)
                    {
                        Assert.That(sync.Diagnostics.AppliedEnvironmentSnapshotCount, Is.Zero);
                        Assert.That(manager.WorldTimeClock.TotalElapsedTicks, Is.Zero);
                        Assert.That(manager.GetWeatherSyncState().Ticks, Is.Zero);
                        return;
                    }
                }

                WeatherSyncState restored = manager.GetWeatherSyncState();
                Assert.That(sync.Diagnostics.AppliedEnvironmentSnapshotCount, Is.EqualTo(1));
                Assert.That(restored.State, Is.EqualTo(snapshot.WeatherState));
                Assert.That(restored.Ticks, Is.EqualTo(snapshot.WeatherTicks));
                Assert.That(restored.RngState, Is.EqualTo(snapshot.WeatherRngState));
                Assert.That(manager.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(snapshot.WorldTimeTicks));

                var hostWeather = new WeatherService(unchecked((uint)settings.Seed), WeatherState.Clear);
                hostWeather.RestoreState(snapshot.WeatherState, snapshot.WeatherTicks, snapshot.WeatherRngState);

                AdvanceWorldTicks(manager, 2500);
                hostWeather.Tick(2500);

                WeatherSyncState advanced = manager.GetWeatherSyncState();
                Assert.That(advanced.State, Is.EqualTo(hostWeather.CurrentState));
                Assert.That(advanced.Ticks, Is.EqualTo(hostWeather.TicksInCurrentState));
                Assert.That(advanced.RngState, Is.EqualTo(hostWeather.RngState));
                Assert.That(manager.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(snapshot.WorldTimeTicks + 2500L));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);
                Object.DestroyImmediate(clockObject);

                if (blockMaterial != null)
                    Object.DestroyImmediate(blockMaterial);
                if (atlasTexture != null)
                    Object.DestroyImmediate(atlasTexture);

                GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sunObject != null)
                Object.DestroyImmediate(sunObject);
            }
        }

        [Test]
        public void ChunkDeltaSequenceGuardWaitsForFutureDeltaAndIgnoresStaleReplay()
        {
            var worldObject = new GameObject("Chunk Delta Guard Creative World");
            var syncObject = new GameObject("Chunk Delta Guard Authority Sync");
            worldObject.SetActive(false);
            syncObject.SetActive(false);
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                BlockRegistry registry = BlockRegistry.CreateDefault();
                var settings = new WorldGenerationSettings(
                    width: 16,
                    height: 32,
                    depth: 16,
                    chunkSize: 16,
                    seed: 6606,
                    groundHeight: 4);
                VoxelWorld world = new FlatBuilderPreset(registry, settings).Generate();
                var position = new BlockPosition(2, 2, 2);
                BlockId original = world.GetBlock(position);

                CreativeWorldManager manager = worldObject.AddComponent<CreativeWorldManager>();
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                BlockiverseWorldPresentation.Attach(manager, blockMaterial, -1);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(
                    registry,
                    settings,
                    world,
                    CreativeWorldGenerationPreset.SurvivalLite));

                MultiplayerChunkAuthoritySync sync = syncObject.AddComponent<MultiplayerChunkAuthoritySync>();
                sync.Configure(null, manager);

                MethodInfo tryApply = typeof(MultiplayerChunkAuthoritySync).GetMethod(
                    "TryApplyChunkDelta",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(tryApply, Is.Not.Null, "The chunk delta sequence guard should remain present.");

                ChunkCoordinate chunk = ChunkCoordinate.FromBlockPosition(position, world.ChunkSize);
                var futureDelta = new ChunkDelta(
                    2u,
                    chunk,
                    new BlockChange(position, original, BlockRegistry.LumenQuartzCluster));
                object futureResult = tryApply.Invoke(sync, new object[] { futureDelta });

                Assert.That(futureResult.ToString(), Is.EqualTo("WaitingForEarlierDelta"));
                Assert.That(world.GetBlock(position), Is.EqualTo(original));
                Assert.That(sync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(0u));
                Assert.That(sync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(0));

                var firstDelta = new ChunkDelta(
                    1u,
                    chunk,
                    new BlockChange(position, original, BlockRegistry.Graystone));
                object firstResult = tryApply.Invoke(sync, new object[] { firstDelta });

                Assert.That(firstResult.ToString(), Is.EqualTo("Applied"));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.Graystone));
                Assert.That(sync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(1u));
                Assert.That(sync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(1));

                object staleResult = tryApply.Invoke(sync, new object[] { firstDelta });

                Assert.That(staleResult.ToString(), Is.EqualTo("IgnoredStale"));
                Assert.That(sync.Diagnostics.IgnoredOutOfOrderChunkDeltaCount, Is.EqualTo(1));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.Graystone));

                object secondResult = tryApply.Invoke(sync, new object[] { futureDelta });

                Assert.That(secondResult.ToString(), Is.EqualTo("Applied"));
                Assert.That(world.GetBlock(position), Is.EqualTo(BlockRegistry.LumenQuartzCluster));
                Assert.That(sync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(2u));
                Assert.That(sync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(2));
            }
            finally
            {
                Object.DestroyImmediate(syncObject);
                Object.DestroyImmediate(worldObject);

                if (blockMaterial != null)
                    Object.DestroyImmediate(blockMaterial);
                if (atlasTexture != null)
                    Object.DestroyImmediate(atlasTexture);

                GameObject sunObject = GameObject.Find(BlockiverseLightingRuntime.SunObjectName);
                if (sunObject != null)
                    Object.DestroyImmediate(sunObject);
            }
        }

        [Test]
        public void PendingSnapshotReplaysLongContiguousRunOnceAndHoldsFutureEditsUntilGapCloses()
        {
            var root = new GameObject("Snapshot live edits");
            root.SetActive(false);
            try
            {
                var manager = root.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(width: 6, height: 4, depth: 6,
                    chunkSize: 2, seed: 47, groundHeight: 1);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                var sync = root.AddComponent<MultiplayerChunkAuthoritySync>();
                sync.Configure(null, manager);

                // Hold generation open deterministically, without scheduling a worker or a network session.
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var type = typeof(MultiplayerChunkAuthoritySync);
                var pending = type.GetField("pendingSnapshot", flags);
                var snapshot = System.Activator.CreateInstance(pending.FieldType, nonPublic: true);
                const uint baseline = 11;
                pending.FieldType.GetField("HostDeltaSequence").SetValue(snapshot, baseline);
                pending.SetValue(sync, snapshot);
                var buffer = type.GetMethod("BufferChunkDeltaMessage", flags);
                var messageType = buffer.GetParameters()[0].ParameterType;
                var cell = new BlockPosition(2, 1, 2);
                var chunk = ChunkCoordinate.FromBlockPosition(cell, world.ChunkSize);
                object[] Message(uint index)
                {
                    BlockId before = index == 1 ? BlockRegistry.Air :
                        index % 2 == 0 ? BlockRegistry.Graystone : BlockRegistry.WorkPlank;
                    BlockId after = index % 2 == 0 ? BlockRegistry.WorkPlank : BlockRegistry.Graystone;
                    var delta = new ChunkDelta(baseline + index, chunk, new BlockChange(cell, before, after));
                    return new[] { System.Activator.CreateInstance(messageType, 0UL, 0u, delta) };
                }

                const uint count = MultiplayerChunkAuthoritySync.MaxBufferedChunkDeltas + 1;
                for (uint i = 1; i <= count; i++)
                    buffer.Invoke(sync, Message(i));
                buffer.Invoke(sync, Message(count + 3));
                buffer.Invoke(sync, Message(count + 2));
                buffer.Invoke(sync, Message(count + 2));
                Assert.That(sync.Diagnostics.AppliedChunkDeltaCount, Is.Zero);
                Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.Air));

                // Finalization installs the snapshot's baseline before replaying live edits.
                pending.SetValue(sync, null);
                type.GetProperty("LastAppliedChunkDeltaSequence", flags).SetValue(sync, baseline);
                FinishGeneration(sync);
                Assert.That(sync.HasHostGenerationSnapshotForSession, Is.True);
                Assert.That(sync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(baseline + count));
                Assert.That(sync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(count));
                Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.Graystone));

                type.GetMethod("ApplyChunkDeltaMessageOrBuffer", flags).Invoke(sync, Message(count + 1));
                type.GetMethod("ApplyBufferedChunkDeltas", flags).Invoke(sync, null);
                Assert.That(sync.Diagnostics.LastAppliedChunkDeltaSequence, Is.EqualTo(baseline + count + 3));
                Assert.That(sync.Diagnostics.AppliedChunkDeltaCount, Is.EqualTo(count + 3));
                Assert.That(sync.Diagnostics.AppliedRemoteDeltaCount, Is.EqualTo(count + 3));
                Assert.That(sync.Diagnostics.IgnoredOutOfOrderChunkDeltaCount, Is.Zero);
                Assert.That(world.GetBlock(cell), Is.EqualTo(BlockRegistry.WorkPlank));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        static Material CreateBlockAtlasMaterial(out Texture2D atlasTexture)
        {
            atlasTexture = new Texture2D(
                BlockVisualAtlas.AtlasWidthPixels,
                BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32,
                mipChain: false)
            {
                name = BlockVisualAtlas.AuthoredAtlasName
            };

            Material material = new(Shader.Find("Sprites/Default"));
            material.mainTexture = atlasTexture;
            return material;
        }

        static void FinishGeneration(MultiplayerChunkAuthoritySync sync)
        {
            MethodInfo finish = typeof(MultiplayerChunkAuthoritySync).GetMethod(
                "CompleteGenerationSnapshot", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(finish, Is.Not.Null);
            finish.Invoke(sync, null);
        }

        static void SetBoundary(MultiplayerChunkAuthoritySync sync, ChunkAuthorityBoundary boundary)
        {
            FieldInfo field = typeof(MultiplayerChunkAuthoritySync).GetField(
                "<CurrentBoundary>k__BackingField",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(field, Is.Not.Null, "CurrentBoundary should stay backed by an auto-property.");
            field.SetValue(sync, boundary);
        }

        static void AdvanceWorldTicks(CreativeWorldManager manager, int ticks)
        {
            manager.WorldTimeClock.RestoreElapsedTicks(manager.WorldTimeClock.TotalElapsedTicks + ticks);

            MethodInfo onWorldTick = typeof(CreativeWorldManager).GetMethod(
                "OnWorldTick",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(onWorldTick, Is.Not.Null, "CreativeWorldManager should keep its world-tick handler.");
            onWorldTick.Invoke(manager, new object[] { ticks });
        }
    }
}
