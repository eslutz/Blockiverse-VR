using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        // Separate clocks on inactive world roots keep frame-time out of the assertion.
        // All three session components still send real messages and simulate every sleep tick.
        static CreativeWorldManager RestWorld(string name, bool withPopulation = false)
        {
            var obj = new GameObject(name);
            obj.SetActive(false);
            var clock = obj.AddComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, WorldTimeClock.DefaultStartNormalizedTime, 1);
            var manager = obj.AddComponent<CreativeWorldManager>();
            int size = withPopulation ? 32 : 16;
            // FlatBuilder fills y < groundHeight. All fixtures place feet at y=3.
            var settings = new WorldGenerationSettings(size, 8, size, 4, 6401, 3);
            var world = new FlatBuilderPreset(BlockRegistry.Default, settings).Generate();
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                world, CreativeWorldGenerationPreset.FlatCreative,
                sites: withPopulation ? new WorldSites(size, new int[size * size]) : null));
            manager.SetGameMode(WorldGameMode.Survival);
            return manager;
        }

        [UnityTest]
        public IEnumerator PlayerSeatUseRequiresClearanceAndReleasesOnRemoval()
        {
            yield return LoadMultiplayerTestScene();
            var home = RestWorld("Seat trial");
            var player = new GameObject("Seated player");
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
                var sync = ConfigureOfflineSurvivalSync(player, home);
                player.transform.position = new Vector3(5.5f, 4.65f, 5.5f);
                sync.ConfigureLocalTrackedHead(player.transform);
                var bench = new BlockPosition(5, 3, 6);
                var above = new BlockPosition(5, 4, 6);
                var stool = new BlockPosition(7, 3, 5);
                var wall = new BlockPosition(6, 4, 5);
                var remote = new BlockPosition(13, 3, 5);
                home.World.SetBlock(bench, BlockRegistry.Bench);
                home.World.SetBlock(stool, BlockRegistry.Stool);
                home.World.SetBlock(remote, BlockRegistry.Stool);
                home.World.SetBlock(above, BlockRegistry.Graystone);
                home.World.SetBlock(wall, BlockRegistry.Graystone);
                Assert.That(sync.TrySubmitUse(bench, default, out _).Accepted, Is.False, "Blocked headroom.");
                Assert.That(sync.TrySubmitUse(stool, default, out _).Accepted, Is.False, "Through a wall.");
                Assert.That(sync.DescribeUse(remote, default).Rest, Is.EqualTo(RestOutcome.TooFar));
                Assert.That(sync.TrySubmitUse(remote, default, out _).Accepted, Is.False, "Outside reach.");
                Assert.That(sync.LocalResting, Is.False);
                home.World.SetBlock(above, BlockRegistry.Air);
                home.World.SetBlock(wall, BlockRegistry.Air);
                Assert.That(sync.TrySubmitUse(bench, default, out _).Accepted, Is.True);
                Assert.That(sync.LocalSeat, Is.EqualTo(bench));
                Assert.That(sync.TrySubmitUse(bench, default, out _).Accepted, Is.False,
                    "A second Use cannot stand the player up or move them to another seat.");
                Assert.That(sync.LocalSeat, Is.EqualTo(bench));
                var exit = default(BlockPosition);
                bool canMove = false;
                RestNotice feedback = default;
                sync.RestFeedback += text => feedback = text;
                sync.ConfigureLocalSeat(() => 2, feet => { exit = feet; return canMove; });
                sync.LeaveFurniture();
                Assert.That(sync.LocalSeat, Is.EqualTo(bench), "Failed XR movement must keep the seat claimed.");
                Assert.That(feedback.Outcome, Is.EqualTo(RestOutcome.StandBlocked));
                canMove = true;
                for (int i = 1; i <= 4; i++) home.World.SetBlock(RestPlace.At(bench, i), BlockRegistry.Graystone);
                sync.LeaveFurniture();
                Assert.That(sync.LocalSeat, Is.EqualTo(bench), "Four blocked exits must not place the player on the bench.");
                var safe = RestPlace.At(bench, 3);
                home.World.SetBlock(safe, BlockRegistry.Air);
                sync.LeaveFurniture();
                Assert.That(sync.LocalSeat, Is.Null);
                Assert.That(exit, Is.EqualTo(safe));
                for (int i = 1; i <= 4; i++) home.World.SetBlock(RestPlace.At(bench, i), BlockRegistry.Air);
                Assert.That(sync.TrySubmitUse(stool, default, out _).Accepted, Is.True);
                Assert.That(sync.LocalSeat, Is.EqualTo(stool));
                home.World.SetBlock(stool, BlockRegistry.Air);
                yield return WaitFor(() => !sync.LocalResting && !sync.LocalSeat.HasValue, "Removed stool still occupied.");
                Assert.That(home.WorldTimeClock.TotalElapsedTicks, Is.Zero, "Sitting must not advance time.");
            }
            finally
            {
                Object.Destroy(player);
                Object.Destroy(home.gameObject);
                BlockiverseRuntimeState.Reset();
            }
        }

        [UnityTest]
        public IEnumerator HostileWakesSleeperMidBatchWithFullWarningAndStopsRepeatSleep()
        {
            yield return LoadMultiplayerTestScene();
            var home = RestWorld("Threatened sleep", withPopulation: true);
            var player = new GameObject("Sleeping player");
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
                var sync = ConfigureOfflineSurvivalSync(player, home);
                player.transform.position = new Vector3(5.5f, 4.65f, 5.5f);
                sync.ConfigureLocalTrackedHead(player.transform);
                var bed = new BlockPosition(5, 3, 6);
                var hunter = new BlockPosition(6, 3, 5);
                RestNotice feedback = default;
                sync.RestFeedback += notice => feedback = notice;
                home.World.SetBlock(bed, BlockRegistry.Bedroll);
                for (int x = 2; x < 10; x++)
                for (int z = 2; z < 10; z++)
                    home.World.SetBlock(new BlockPosition(x, 6, z), BlockRegistry.Graystone);
                const long night = SimulationTime.DaylightTicks + SimulationTime.NightTicks / 2;
                const long wake = night + 40;
                home.RestoreWorldTimeTicks(night);
                sync.RestorePopulation(new NpcSave
                {
                    populated = true, nextSpawn = 100000, nextId = 2,
                    players = new[] { new NpcProfile { key = "local", safeUntil = wake } },
                    actors = new[] { new NpcActor { id = 1, kind = NpcKind.Veilpaw, Feet = hunter, Home = hunter,
                        hp = NpcCatalog.Get(NpcKind.Veilpaw).Health } }
                });
                int hits = 0;
                sync.EncounterDamage += _ => hits++;
                Assert.That(sync.TrySubmitUse(bed, default, out _).Accepted, Is.True);
                yield return WaitFor(() => !sync.LocalResting, "Threat did not wake the sleeper.");
                Assert.That(home.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(wake));
                Assert.That(sync.TrySubmitUse(bed, default, out _).Accepted, Is.False);
                Assert.That(feedback.Outcome, Is.EqualTo(RestOutcome.Unsafe));
                Assert.That(feedback.Target, Is.EqualTo(bed));
                for (int dt = NpcSimulation.Period; dt < NpcCatalog.AttackWarning; dt += NpcSimulation.Period)
                {
                    home.WorldTimeClock.RestoreElapsedTicks(wake + dt);
                    yield return null;
                    Assert.That(hits, Is.Zero);
                }
                home.WorldTimeClock.RestoreElapsedTicks(wake + NpcCatalog.AttackWarning);
                yield return WaitFor(() => hits == 1, "The attack did not resolve after the warning.");
            }
            finally
            {
                Object.Destroy(player);
                Object.Destroy(home.gameObject);
                BlockiverseRuntimeState.Reset();
            }
        }

        [UnityTest]
        public IEnumerator SoloSleepStopsWhenInterruptedAndReachesTheFirstDawnTick()
        {
            yield return LoadMultiplayerTestScene();
            var home = RestWorld("Solo sleep");
            var player = new GameObject("Sleeping player");
            try
            {
                BlockiverseRuntimeState.SetRouterState(false, true);
                var sync = ConfigureOfflineSurvivalSync(player, home);
                player.transform.position = new Vector3(5.5f, 4.65f, 5.5f);
                sync.ConfigureLocalTrackedHead(player.transform);
                var roll = new BlockPosition(5, 3, 6);
                var pillow = new BlockPosition(6, 3, 4);
                var foot = new BlockPosition(6, 3, 5);
                var water = new BlockPosition(6, 4, 4);
                RestNotice feedback = default;
                int entries = 0, wakes = 0, exits = 0;
                sync.RestFeedback += notice =>
                {
                    feedback = notice;
                    if (notice.Outcome == RestOutcome.Sleeping) entries++;
                    if (notice.Outcome == RestOutcome.Awake) wakes++;
                };
                sync.ConfigureLocalSeat(() => 2, feet =>
                {
                    exits++;
                    Assert.That(feet, Is.Not.EqualTo(roll).And.Not.EqualTo(pillow).And.Not.EqualTo(foot));
                    return true;
                });
                var clock = home.WorldTimeClock;
                home.World.SetBlock(roll, BlockRegistry.Bedroll);
                var authority = BlockMutationAuthority.CreateHost(home.World, home.Registry);
                Assert.That(authority.TryCommit(new BlockMutationRequest(0, pillow, BlockRegistry.WoodenBed)).Accepted, Is.True);
                Assert.That(sync.TrySubmitUse(roll, default, out _).Accepted, Is.False, "No skipping daylight.");
                Assert.That(feedback.Outcome, Is.EqualTo(RestOutcome.Daytime));
                Assert.That(feedback.Target, Is.EqualTo(roll));
                const long night = SimulationTime.TicksPerDay - 1200;
                home.RestoreWorldTimeTicks(night);
                Assert.That(sync.DescribeUse(foot, default).Rest, Is.EqualTo(RestOutcome.Available));
                home.World.SetBlock(water, BlockRegistry.Freshwater);
                Assert.That(sync.TrySubmitUse(foot, default, out _).Accepted, Is.False, "Check both halves of a flooded bed.");
                Assert.That(feedback.Outcome, Is.EqualTo(RestOutcome.Obstructed));
                Assert.That(feedback.Target, Is.EqualTo(foot), "Rejection belongs to the requested half.");
                home.World.SetBlock(water, BlockRegistry.Air);
                Assert.That(sync.TrySubmitUse(roll, default, out _).Accepted, Is.True);
                Assert.That(sync.LocalResting && !sync.LocalSeat.HasValue, Is.True);
                Assert.That(sync.LocalBed, Is.EqualTo(roll));
                yield return WaitFor(() => clock.TotalElapsedTicks > night, "Solo sleep did not start.");
                Assert.That(feedback.Outcome, Is.EqualTo(RestOutcome.Sleeping));
                Assert.That((feedback.Sleepers, feedback.Active), Is.EqualTo((1, 1)));
                sync.LeaveFurniture();
                var interrupted = clock.TotalElapsedTicks;
                yield return null;
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(interrupted));
                Assert.That(WorldTimeClock.IsDay(clock.NormalizedTime), Is.False);
                // A hazard introduced inside a single batch must stop the very next tick.
                long flood = interrupted + 5;
                clock.Ticked += _ =>
                {
                    if (clock.TotalElapsedTicks == flood) home.World.SetBlock(water, BlockRegistry.Freshwater);
                };
                Assert.That(sync.TrySubmitUse(foot, default, out _).Accepted, Is.True);
                yield return WaitFor(() => !sync.LocalResting, "Flooded sleeper didn't wake.");
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(flood));
                home.World.SetBlock(water, BlockRegistry.Air);
                Assert.That(sync.TrySubmitUse(foot, default, out _).Accepted, Is.True);
                long dawn = -1;
                clock.Ticked += _ =>
                {
                    if (dawn < 0 && WorldTimeClock.IsDay(clock.NormalizedTime)) dawn = clock.TotalElapsedTicks;
                };
                yield return WaitFor(() => !sync.LocalResting && dawn > interrupted, "Player did not wake at dawn.");
                Assert.That(dawn, Is.EqualTo(SimulationTime.TicksPerDay));
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(dawn));
                Assert.That(sync.LocalBed, Is.Null);
                Assert.That(feedback.Outcome, Is.EqualTo(RestOutcome.Awake));
                Assert.That(entries, Is.EqualTo(3));
                Assert.That(wakes, Is.EqualTo(entries));
                Assert.That(exits, Is.EqualTo(entries));
            }
            finally
            {
                Object.Destroy(player);
                Object.Destroy(home.gameObject);
                BlockiverseRuntimeState.Reset();
            }
        }

        [UnityTest]
        public IEnumerator SleepWaitsForLateGuestAndWakingPlayerAndReplaysEveryTick()
        {
            yield return LoadMultiplayerTestScene();
            BlockiverseRuntimeState.SetRouterState(false, true);
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var first = CreateClientSession(host);
            var late = CreateClientSession(host);
            var home = RestWorld("Inn host");
            var a = RestWorld("Inn first guest");
            var b = RestWorld("Inn late guest");
            var near = new BlockPosition(5, 3, 6);
            var mid = new BlockPosition(7, 3, 6);
            var far = new BlockPosition(9, 3, 6);
            home.World.SetBlock(near, BlockRegistry.Bedroll);
            home.World.SetBlock(far, BlockRegistry.Bedroll);
            var stool = new BlockPosition(6, 3, 5);
            home.World.SetBlock(stool, BlockRegistry.Stool);
            var authority = BlockMutationAuthority.CreateHost(home.World, home.Registry);
            Assert.That(authority.TryCommit(new BlockMutationRequest(0, mid, BlockRegistry.WoodenBed)).Accepted, Is.True);
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, home), home);
            var terrain = ConfigureChunkSync(first, a);
            var client = ConfigureSurvivalSync(first, terrain, a);
            var visitor = ConfigureSurvivalSync(late, ConfigureChunkSync(late, b), b);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            first.Configure(config);
            late.Configure(config);
            var hostHead = CreateTrackingSource("Inn host head", new Vector3(5.5f, 4.65f, 5.5f), Quaternion.identity);
            var firstRig = CreateTrackingSource("Inn guest", new Vector3(7, 3, 5), Quaternion.identity);
            var lateRig = CreateTrackingSource("Inn late guest", new Vector3(9, 3, 5), Quaternion.identity);
            try
            {
                const long night = SimulationTime.TicksPerDay - 1200;
                RestNotice counts = default, guestCounts = default;
                server.RestFeedback += text => counts = text;
                client.RestFeedback += text => guestCounts = text;
                Assert.That(host.StartHost(), Is.True);
                home.RestoreWorldTimeTicks(night);
                server.ConfigureLocalTrackedHead(hostHead.transform);
                Assert.That(first.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => first.HasInitialClientState && a.WorldTimeClock.TotalElapsedTicks == night,
                    "Missing first guest world, inventory or clock.");
                var eye = BindSwingHands(client, firstRig.transform, out _, out _);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(first.LocalClientId, out var head) &&
                    IsClose(head, eye.position), "First guest pose never arrived.");
                Assert.That(server.TrySubmitUse(stool, default, out _).Accepted, Is.True);
                client.TrySubmitUse(stool, default, out _);
                yield return WaitFor(() => guestCounts.Outcome == RestOutcome.Occupied && guestCounts.Target == stool, "Missing rejection for an occupied stool.");
                Assert.That(client.LocalResting, Is.False);
                Assert.That(server.LocalSeat, Is.EqualTo(stool));
                server.LeaveFurniture();
                client.TrySubmitUse(stool, default, out _);
                yield return WaitFor(() => client.LocalSeat == stool, "The stool must be available after the host stands.");
                Assert.That(server.TrySubmitUse(stool, default, out _).Accepted, Is.False);
                client.LeaveFurniture();
                Assert.That(client.LocalSeat, Is.EqualTo(stool), "The guest must wait for an authoritative destination.");
                yield return WaitFor(() => !client.LocalResting, "The guest never completed the seat exit.");

                // A guest replacing its world cannot answer an exit already on its way.
                client.TrySubmitUse(stool, default, out _);
                yield return WaitFor(() => client.LocalSeat == stool, "The guest could not sit again.");
                client.LeaveFurniture();
                terrain.RequestWorldResync();
                Assert.That(terrain.HasHostGenerationSnapshotForSession, Is.False);
                yield return WaitFor(() => terrain.HasHostGenerationSnapshotForSession && !client.LocalResting,
                    "The exit offer was lost during the world resync.");
                bool seated = false;
                yield return WaitFor(() => seated = seated || server.TrySubmitUse(stool, default, out _).Accepted,
                    "The host never released the seat.");
                server.LeaveFurniture();
                client.TrySubmitUse(mid, default, out bool sent);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => guestCounts.Outcome == RestOutcome.Waiting && guestCounts.Sleepers == 1 && guestCounts.Active == 2, "The host must count as an awake player.");
                Assert.That(late.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => late.HasInitialClientState && guestCounts.Outcome == RestOutcome.Waiting && guestCounts.Sleepers == 1 && guestCounts.Active == 3 &&
                    b.WorldTimeClock.TotalElapsedTicks == night, "The late join did not join the sleep count.");
                var newcomer = BindSwingHands(visitor, lateRig.transform, out _, out _);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(late.LocalClientId, out var head) &&
                    IsClose(head, newcomer.position), "Late guest pose never arrived.");
                Assert.That(b.World.GetBlock(new BlockPosition(7, 3, 7)), Is.EqualTo(BlockRegistry.WoodenBedFoot));
                Assert.That(server.TrySubmitUse(near, default, out _).Accepted, Is.True);
                yield return WaitFor(() => counts.Outcome == RestOutcome.Waiting && counts.Sleepers == 2 && counts.Active == 3, "Missing shared sleep count.");
                client.LeaveFurniture();
                yield return WaitFor(() => counts.Outcome == RestOutcome.Waiting && counts.Sleepers == 1 && counts.Active == 3, "Waking must release the bed.");
                visitor.TrySubmitUse(far, default, out _);
                yield return WaitFor(() => counts.Outcome == RestOutcome.Waiting && counts.Sleepers == 2 && counts.Active == 3, "The late guest could not sleep.");
                Assert.That(home.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(night));

                int hostTicks = 0, guestTicks = 0, lateTicks = 0;
                home.WorldTimeClock.Ticked += elapsed => hostTicks += elapsed;
                a.WorldTimeClock.Ticked += elapsed => guestTicks += elapsed;
                b.WorldTimeClock.Ticked += elapsed => lateTicks += elapsed;
                client.TrySubmitUse(mid, default, out _);
                yield return WaitFor(() => WorldTimeClock.IsDay(home.WorldTimeClock.NormalizedTime) &&
                    !server.LocalResting && !client.LocalResting && !visitor.LocalResting &&
                    a.WorldTimeClock.TotalElapsedTicks == home.WorldTimeClock.TotalElapsedTicks &&
                    b.WorldTimeClock.TotalElapsedTicks == home.WorldTimeClock.TotalElapsedTicks,
                    "Sleep failed to end together at dawn.", 12);
                Assert.That(home.WorldTimeClock.TotalElapsedTicks, Is.EqualTo(SimulationTime.TicksPerDay));
                Assert.That(hostTicks, Is.EqualTo(home.WorldTimeClock.TotalElapsedTicks - night));
                Assert.That(hostTicks, Is.GreaterThan(96), "Exercise more than one acknowledgement.");
                Assert.That(guestTicks, Is.EqualTo(hostTicks));
                Assert.That(lateTicks, Is.EqualTo(hostTicks));
                Assert.That(a.GetWeatherSyncState(), Is.EqualTo(home.GetWeatherSyncState()));
                Assert.That(b.GetWeatherSyncState(), Is.EqualTo(home.GetWeatherSyncState()));
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
                Object.Destroy(hostHead);
                Object.Destroy(firstRig);
                Object.Destroy(lateRig);
            }
        }
    }
}
