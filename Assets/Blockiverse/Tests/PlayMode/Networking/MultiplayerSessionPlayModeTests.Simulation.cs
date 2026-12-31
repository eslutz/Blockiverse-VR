using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator LanAndDirectStartupRecoverAnInterruptedFirstSaveBeforeSelectingTheWorld()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var home = CreateCreativeWorldManager("Interrupted first save");
            ConfigureSurvivalSync(host, ConfigureChunkSync(host, home), home);
            foreach (bool background in new[] { true, false })
            {
                string path = CreateTempSavePath();
                var persistence = ConfigurePersistence(host, home, path);
                host.Configure(CreateTestNetworkConfig(NextPort()));
                var service = new WorldSaveService
                {
                    TransactionBoundary = step =>
                    {
                        if (step == "publish manifest.json")
                            throw new System.IO.IOException("Interrupt before commit");
                    }
                };
                Assert.Throws<System.IO.IOException>(() => service.Save(path, "unfinished",
                    new VoxelWorld(new WorldBounds(256, 128, 256), 16, 555)));
                bool started = false;
                if (background)
                    yield return persistence.StartLanHost(new WorldTransitionCoordinator(), success => started = success);
                else
                    started = host.StartHost();
                Assert.That(started, Is.True, persistence.LastFailureReason);
                Assert.That(persistence.LastHostLoadAttempted, Is.False);
                Assert.That(home.World.Seed, Is.EqualTo(6401));
                host.StopSession();
                yield return WaitFor(() => !host.NetworkManager.IsListening, "Host did not shut down.");
                Assert.That(new WorldSaveService().Load(path).Success, Is.True, persistence.LastFailureReason);
            }
        }
#endif

        [UnityTest]
        public IEnumerator LateJoinAndResyncRestoreSimulationAtTheBlockSequence()
        {
            yield return LoadMultiplayerTestScene();
            BlockiverseRuntimeState.SetRouterState(false, true);
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var home = RestWorld("Growth host");
            var replica = RestWorld("Growth guest");
            var chunks = ConfigureChunkSync(guest, replica);
            var hostChunks = ConfigureChunkSync(host, home);
            ConfigureSurvivalSync(host, hostChunks, home);
            ConfigureSurvivalSync(guest, chunks, replica);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            try
            {
                Assert.That(host.StartHost(), Is.True);
                var tree = new BlockPosition(4, 3, 4);
                var flare = new BlockPosition(8, 3, 8);
                var bush = new BlockPosition(9, 3, 8);
                home.World.SetBlock(bush, BlockRegistry.Berrybush_S3, true, 9);
                home.World.SetBlock(tree, BlockRegistry.Sapling);
                home.World.SetBlock(flare, BlockRegistry.SparkFlare);
                home.World.SetBlockState(flare, BlockState.BurnFlare(0, 13, false));
                Assert.That(home.Registry.TryGet(BlockRegistry.Reedgrass, out var grass), Is.True);
                var markers = new WorldSaveData
                {
                    Saplings = new[] { new VxlwSaplingProgress { X = 4, Y = 3, Z = 4, AccumulatedTicks = 1199 } },
                    WildRegrowth = new VxlwWildRegrowthMarker[150],
                    WeatherRngState = 37
                };
                // Cross the 125-marker wire boundary with unique empty cells.
                for (int i = 0; i < markers.WildRegrowth.Length; i++)
                {
                    markers.WildRegrowth[i] = new VxlwWildRegrowthMarker
                    {
                        CanonicalId = grass.CanonicalId, X = i % 16, Y = 4, Z = i / 16,
                        RegrowAfterTick = 200000L + i, AttemptsLeft = 2
                    };
                }
                home.RestoreSimulationState(markers);
                home.RestoreWorldTimeTicks(641);
                home.WorldTimeClock.SetNormalizedTime(.73f);
                home.WorldTimeClock.SetTimeScale(0f);
                Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => guest.HasInitialClientState, "Missing late-join world or inventory.");
                Assert.That(replica.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(641));
                Assert.That(replica.WorldTimeClock.TimeScale, Is.Zero);
                Assert.That(replica.WorldTimeClock.NormalizedTime, Is.EqualTo(.73f).Within(.0001f));
                Assert.That(replica.World.GetBlockState(flare), Is.EqualTo(home.World.GetBlockState(flare)));
                Assert.That(replica.World.GetBlock(bush), Is.EqualTo(BlockRegistry.Berrybush_S3));
                Assert.That(replica.World.GetBlockState(bush), Is.EqualTo(9));
                var loaded = new WorldSaveExtras();
                replica.FillSaveExtras(loaded);
                Assert.That(loaded.Saplings, Has.Length.EqualTo(1));
                Assert.That(loaded.Saplings[0].AccumulatedTicks, Is.EqualTo(1199));
                Assert.That(loaded.WildRegrowth, Has.Length.EqualTo(150));
                foreach (var marker in loaded.WildRegrowth)
                {
                    Assert.That(marker.RegrowAfterTick, Is.EqualTo(200000L + marker.X + 16 * marker.Z));
                    Assert.That(marker.CanonicalId, Is.EqualTo(grass.CanonicalId));
                    Assert.That(marker.AttemptsLeft, Is.EqualTo(2));
                }

                home.WorldTimeClock.SetNormalizedTime(.3f);
                home.WorldTimeClock.SetTimeScale(2f);
                home.WorldTimeClock.AdvanceRuntime(1f);
                hostChunks.TickEnvironmentResync(MultiplayerChunkAuthoritySync.EnvironmentResyncIntervalSeconds);
                yield return WaitFor(() => replica.WorldTimeClock.TotalElapsedTicks == home.WorldTimeClock.TotalElapsedTicks,
                    "The guest never received the periodic correction during growth.");
                Assert.That(replica.WorldTimeClock.TimeScale, Is.EqualTo(2f));
                Assert.That(replica.WorldTimeClock.NormalizedTime, Is.EqualTo(home.WorldTimeClock.NormalizedTime).Within(.0001f));
                Assert.That(home.World.GetBlock(tree), Is.EqualTo(BlockRegistry.Sapling_S1));
                Assert.That(replica.World.GetBlock(tree), Is.EqualTo(home.World.GetBlock(tree)));

                // Replace the queue, including an empty queue. Resync must not merge stale markers.
                markers.Saplings[0].AccumulatedTicks = 11;
                markers.WildRegrowth = System.Array.Empty<VxlwWildRegrowthMarker>();
                home.RestoreSimulationState(markers);
                // The guest predicted the next few ticks before it learned of a freeze.
                // Waiting for a frozen clock to catch up would leave those ticks permanently applied.
                replica.WorldTimeClock.AdvanceRuntime(.1f);
                Assert.That(replica.WorldTimeClock.TotalElapsedTicks, Is.GreaterThan(home.WorldTimeClock.TotalElapsedTicks));
                home.WorldTimeClock.SetTimeScale(0f);
                hostChunks.TickEnvironmentResync(0f);
                yield return WaitFor(() => chunks.Diagnostics.AppliedGenerationSnapshotCount >= 2 &&
                    chunks.HasHostGenerationSnapshotForSession, "Replacement world did not finish.");
                replica.FillSaveExtras(loaded);
                Assert.That(loaded.Saplings[0].AccumulatedTicks, Is.EqualTo(11));
                Assert.That(loaded.WildRegrowth, Is.Empty);
                Assert.That(replica.World.GetBlock(bush), Is.EqualTo(home.World.GetBlock(bush)));
                Assert.That(replica.World.GetBlockState(bush), Is.EqualTo(home.World.GetBlockState(bush)));
                Assert.That(replica.WorldTimeClock.TimeScale, Is.Zero);
                Assert.That(replica.WorldTimeClock.NormalizedTime, Is.EqualTo(home.WorldTimeClock.NormalizedTime).Within(.0001f));
                Assert.That(replica.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(home.WorldTimeClock.TotalElapsedTicks));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.Destroy(home.gameObject);
                Object.Destroy(replica.gameObject);
            }
        }
    }
}
