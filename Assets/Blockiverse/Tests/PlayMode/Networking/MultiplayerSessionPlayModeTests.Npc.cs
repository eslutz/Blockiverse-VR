using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.Networking.PlayMode
{
    public sealed partial class MultiplayerSessionPlayModeTests
    {
        [UnityTest]
        public IEnumerator ConnectedGuestKeepsTheirJournalAndPetThroughLostTrackingAndReconnectAtCapacity()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var center = new BlockPosition(12, 4, 12);
            var settings = new WorldGenerationSettings(32, 16, 32, 16, 7401, 4, center);
            var world = CreateSurvivalWorldManager("Profile host", settings);
            var replica = CreateSurvivalWorldManager("Profile guest", settings);
            world.InitializeGeneratedWorld(world.Registry, settings, world.World, CreativeWorldGenerationPreset.FlatCreative,
                sites: new WorldSites(32, new int[1024]));
            world.SetGameMode(WorldGameMode.Survival);
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, world), world);
            var client = ConfigureSurvivalSync(guest, ConfigureChunkSync(guest, replica), replica);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.HasInitialClientState, "Missing guest inventory.");
            var id = guest.LocalClientId;
            var owner = GetPlayerObject(guest.NetworkManager, id).GetComponent<BlockiverseNetworkAvatarRig>();
            var copy = GetPlayerObject(host.NetworkManager, id).GetComponent<BlockiverseNetworkAvatarRig>();
            var source = CreateTrackingSource("Profile visitor", new Vector3(12, 4, 12), Quaternion.identity);
            try
            {
                var eye = BindSwingHands(client, source.transform, out _, out _);
                void Step() => world.WorldTimeClock.RestoreElapsedTicks(world.WorldTimeClock.TotalElapsedTicks + 4);
                server.RestorePopulation(new NpcSave { populated = true, nextSpawn = 100000 });
                yield return WaitFor(() =>
                {
                    Step();
                    return copy.HasFreshRemotePose && client.Journal != null;
                }, "The tracked visitor did not receive a journal.");
                var visitor = server.ExportPopulation().players.Single(p => p.key != "local");
                visitor.lastSeenTick = 0;
                visitor.Feelings(NpcKind.Nell).met = true;
                owner.enabled = false;
                yield return WaitFor(() => copy.IsPoseStale, "The guest's tracking did not expire.");

                // The host now needs a first journal. The still-connected guest is the
                // oldest record, but the next oldest belongs to an offline player.
                var profiles = Enumerable.Range(0, NpcSimulation.MaxProfiles)
                    .Select(i => new NpcProfile { key = "offline-" + i, lastSeenTick = i }).ToArray();
                profiles[0] = visitor;
                var home = new BlockPosition(14, 4, 13);
                var pet = new NpcActor { id = 1, kind = NpcKind.Tuftback, Feet = home, Home = home,
                    hp = NpcCatalog.Get(NpcKind.Tuftback).Health, owner = visitor.key, feeds = 2 };
                server.RestorePopulation(new NpcSave { populated = true, nextSpawn = 100000, nextId = 2,
                    players = profiles, actors = new[] { pet } });
                server.ConfigureLocalTrackedHead(eye);
                yield return WaitFor(() => { Step(); return server.Journal != null; }, "Host has no journal.");
                var full = server.ExportPopulation();
                Assert.That(full.players.Length, Is.EqualTo(NpcSimulation.MaxProfiles));
                Assert.That(full.players.Any(p => p.key == "offline-1"), Is.False);
                Assert.That(full.actors.Single().owner, Is.EqualTo(visitor.key));
                Assert.That(full.players.Single(p => p.key == visitor.key).Feelings(NpcKind.Nell).met);

                owner.enabled = true;
                guest.StopSession();
                yield return WaitFor(() => !guest.NetworkManager.IsListening && host.NetworkManager.ConnectedClientsIds.Count == 1,
                    "The guest did not disconnect.");
                Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
                yield return WaitFor(() => guest.HasInitialClientState, "The guest did not reconnect.");
                yield return WaitFor(() => { Step(); return client.Journal?.Feelings(NpcKind.Nell).met == true; },
                    "The returning player did not recover their journal.");
                Assert.That(server.ExportPopulation().actors.Single().owner, Is.EqualTo(visitor.key));
            }
            finally { Object.Destroy(source); }
        }

        [UnityTest]
        public IEnumerator NpcGuestReceivesPrivateDiscoveryAndHostValidatedTrade()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var center = new BlockPosition(12, 4, 12);
            var settings = new WorldGenerationSettings(32, 16, 32, 16, 7401, 4, center);
            var world = CreateSurvivalWorldManager("Camp host", settings);
            var replica = CreateSurvivalWorldManager("Camp guest", settings);
            world.InitializeGeneratedWorld(world.Registry, settings, world.World, CreativeWorldGenerationPreset.FlatCreative,
                sites: new WorldSites(32, new int[1024]));
            world.SetGameMode(WorldGameMode.Survival);
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, world), world);
            var client = ConfigureSurvivalSync(guest, ConfigureChunkSync(guest, replica), replica);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.HasInitialClientState, "Missing world or bag.");
            ulong id = guest.LocalClientId;
            var source = CreateTrackingSource("Camp visitor", new Vector3(12, 4, 12), Quaternion.identity);
            try
            {
                var eye = BindSwingHands(client, source.transform, out _, out _);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(id, out var head) &&
                    IsClose(head, eye.position), "Host did not receive the guest pose.");
                var worker = new BlockPosition(13, 4, 12);
                server.RestorePopulation(new NpcSave
                {
                    populated = true, nextId = 3, nextSpawn = 100000,
                    actors = new[]
                    {
                        new NpcActor { id = 1, kind = NpcKind.Nell, Feet = center, Home = center },
                        new NpcActor { id = 2, kind = NpcKind.Caretaker, Feet = worker, Home = worker }
                    }
                });
                void Step() => world.WorldTimeClock.RestoreElapsedTicks(world.WorldTimeClock.TotalElapsedTicks + 4);
                double deadline = Time.realtimeSinceStartupAsDouble + 6;
                while ((client.VisibleNpcs.Count != 2 || client.Journal == null) && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    Step();
                    yield return null;
                }
                Assert.That(client.Journal, Is.Not.Null,
                    $"Missing journal. Host tick {server.ActorSample}, players {server.ExportPopulation()?.players.Length}, " +
                    $"mode {world.GameMode}, guest tick {client.ActorSample}, mode {replica.GameMode}.");
                Assert.That(client.VisibleNpcs.Count, Is.EqualTo(2), "Guest did not receive nearby people.");
                Assert.That(client.VisibleNpcs.Single(a => a.Id == 1).Kind, Is.EqualTo(NpcKind.Nell));
                var bag = server.GetInventory(id);
                int torchesBeforeTrade = bag.CountOf(ItemId.Glowwick);
                Assert.That(torchesBeforeTrade, Is.EqualTo(1));
                Assert.That(bag.GetSlot(2).IsEmpty, Is.True);
                bag.SetSlot(2, new ItemStack(ItemId.ResinKnot, 1));
                var answers = new List<NpcResult>();
                client.NpcFeedback += answers.Add;
                Assert.That(client.TryInteractNpc(2, NpcRequest.Trade), Is.True);
                yield return WaitFor(() => answers.Count == 1, "Missing response for scenery actor.");
                Assert.That(answers[0].Accepted, Is.False);
                Assert.That(bag.CountOf(ItemId.ResinKnot), Is.EqualTo(1));
                Assert.That(client.TryInteractNpc(1, NpcRequest.Talk), Is.True);
                yield return WaitFor(() => answers.Count == 2, "Missing conversation response.");
                Assert.That(answers[1].Accepted, Is.True, answers[1].Text);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.Journal.Feelings(NpcKind.Nell).met;
                }, "Guest introduction did not replicate.");
                Assert.That(server.Journal == null || !server.Journal.Feelings(NpcKind.Nell).met, Is.True);
                Assert.That(client.TryInteractNpc(1, NpcRequest.Trade), Is.True);
                yield return WaitFor(() => answers.Count == 3 &&
                    client.LocalInventory.CountOf(ItemId.Glowwick) == torchesBeforeTrade + 3, "Missing trade receipt or inventory.");
                Assert.That(answers[2].Accepted, Is.True);
                Assert.That(bag.CountOf(ItemId.Glowwick), Is.EqualTo(torchesBeforeTrade + 3));
                Assert.That(bag.CountOf(ItemId.ResinKnot), Is.Zero);
                Assert.That(server.ExportPopulation().players.Count(p => p.Feelings(NpcKind.Nell).met), Is.EqualTo(1));
                Assert.That(client.ExportPopulation(), Is.Null);

                // Resume with only the visiting player's room key. A private snapshot
                // must relay the booking and a checkout must update the host's copy.
                var atInn = server.ExportPopulation();
                var visitor = atInn.players.Single(p => p.Feelings(NpcKind.Nell).met);
                visitor.accepted = visitor.objectives = visitor.completed = 1 << (int)NpcQuest.Windows;
                visitor.stayingAtInn = true;
                atInn.actors = new[]
                {
                    new NpcActor { id = 1, kind = NpcKind.Owen, Feet = center, Home = center,
                        nextDecision = 100000, hp = NpcCatalog.Get(NpcKind.Owen).Health }
                };
                server.RestorePopulation(atInn);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.Journal.stayingAtInn && client.VisibleNpcs.Any(a => a.Kind == NpcKind.Owen);
                }, "The visiting player's reservation did not arrive.");
                Assert.That(server.Journal?.stayingAtInn, Is.Not.True);
                Assert.That(client.TryInteractNpc(1, NpcRequest.CheckOut), Is.True);
                yield return WaitFor(() =>
                {
                    Step();
                    return answers.Count == 4 && !client.Journal.stayingAtInn;
                }, "Checking out must return the room key on both sides.");
                Assert.That(answers[3].Accepted, Is.True, answers[3].Text);
                Assert.That(server.ExportPopulation().players.Any(p => p.stayingAtInn), Is.False);
                Assert.That(client.Journal.Done(NpcQuest.Windows), Is.True);

                // Traded torches stack with the starter torch. Explicitly equip that stack
                // before walking beyond spawn protection, then repeat with the spade.
                int wickSlot = client.LocalInventory.FindFirstSlot(ItemId.Glowwick);
                Assert.That(wickSlot, Is.InRange(0, client.LocalInventory.HotbarSlotCount - 1));
                client.EquipHand(false, wickSlot);
                yield return WaitFor(() => bag.RightSlot == wickSlot && bag.GetSlot(wickSlot).ItemId == ItemId.Glowwick,
                    "Host did not see the guest equip the traded glowwicks.");
                source.transform.position = new Vector3(24, 4, 24);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(id, out var remote) &&
                    IsClose(remote, eye.position), "Host did not see the walk out of camp.");
                world.WorldTimeClock.SetNormalizedTime(.78f);
                var ambush = new BlockPosition(25, 4, 24);
                Assert.That(world.LightAt(ambush), Is.LessThanOrEqualTo(NpcCatalog.Dark));
                var dusk = server.ExportPopulation();
                foreach (var p in dusk.players) p.safeUntil = 0;
                dusk.nextId = 4;
                dusk.actors = new[]
                {
                    new NpcActor { id = 3, kind = NpcKind.Veilpaw, Feet = ambush, Home = ambush,
                        hp = NpcCatalog.Get(NpcKind.Veilpaw).Health }
                };
                int damage = 0, hostDamage = 0;
                client.EncounterDamage += amount => damage += amount;
                server.EncounterDamage += amount => hostDamage += amount;
                server.RestorePopulation(dusk);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.VisibleNpcs.Any(a => a.Id == 3 && a.Light >= NpcCatalog.Repel &&
                        (a.Action == NpcAction.Recoil || a.Action == NpcAction.Retreat));
                }, "A remote player's held glowwick did not drive off the Veilpaw.");
                Assert.That(damage, Is.Zero);
                int spadeSlot = client.LocalInventory.FindFirstSlot(ItemId.ReedwoodSpade);
                Assert.That(spadeSlot, Is.InRange(0, client.LocalInventory.HotbarSlotCount - 1));
                client.EquipHand(false, spadeSlot);
                yield return WaitFor(() => bag.RightSlot == spadeSlot && bag.LeftSlot == -1,
                    "Host did not see the guest put away the glowwicks.");
                Assert.That(bag.CountOf(ItemId.Glowwick), Is.EqualTo(torchesBeforeTrade + 3));
                server.RestorePopulation(dusk);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.VisibleNpcs.Any(a => a.Id == 3 && a.Light <= NpcCatalog.Dark && a.Action == NpcAction.Telegraph);
                }, "The guest missed the warning in darkness.");
                Assert.That(damage, Is.Zero);
                yield return WaitFor(() =>
                {
                    Step();
                    return damage > 0;
                }, "The unlit guest received no encounter damage.");
                Assert.That(damage, Is.EqualTo(NpcCatalog.Get(NpcKind.Veilpaw).Damage));
                Assert.That(hostDamage, Is.Zero);

                // Reuse the connected pair and tracked hands. The host restores an
                // eligible guest, sends only that guest the offer and awards it once.
                var finish = server.ExportPopulation();
                var recipient = finish.players.Single(p => p.key == visitor.key);
                recipient.accepted = recipient.completed = recipient.objectives = NpcProfile.StoryMask;
                finish.actors = new[]
                {
                    new NpcActor { id = 1, kind = NpcKind.Nell, Feet = ambush, Home = ambush,
                        hp = NpcCatalog.Get(NpcKind.Nell).Health }
                };
                world.WorldTimeClock.SetNormalizedTime(.30f);
                server.RestorePopulation(finish);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.Journal?.AwardPending == true && client.VisibleNpcs.Any(a => a.Id == 1);
                }, "The guest did not see Nell's story reward.");
                Assert.That(server.Journal?.AwardPending, Is.Not.True);
                Assert.That(client.TryInteractNpc(1, NpcRequest.Everlight), Is.True);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.Journal?.everlightClaimed == true && !client.Journal.AwardPending &&
                        client.LocalInventory.CountOf(ItemId.EverlightLantern) == 1;
                }, "The guest did not receive the lantern and updated journal.");
                Assert.That(client.TryInteractNpc(1, NpcRequest.Everlight), Is.True);
                yield return WaitFor(() => answers.Count >= 6, "Missing response for a duplicate claim.");
                Assert.That(answers.Last().Accepted, Is.False);
                Assert.That(server.GetInventory(id).CountOf(ItemId.EverlightLantern), Is.EqualTo(1));
                Assert.That(server.LocalInventory.CountOf(ItemId.EverlightLantern), Is.Zero);

                // Once collected it is an ordinary item. The guest mounts it and the host takes it.
                var mount = new BlockPosition(24, 4, 22);
                Assert.That(world.World.GetBlock(mount), Is.EqualTo(BlockRegistry.Air), "Setup: the mount must be clear.");
                int lampSlot = client.LocalInventory.FindFirstSlot(ItemId.EverlightLantern);
                client.TrySubmitPlace(mount, out bool sent, lampSlot);
                Assert.That(sent, Is.True);
                yield return WaitFor(() => { Step(); return replica.World.GetBlock(mount) == BlockRegistry.EverlightLantern; },
                    "The guest could not mount the lantern: " + client.LastCommandResult.FailureReason);
                Assert.That(server.GetInventory(id).CountOf(ItemId.EverlightLantern), Is.Zero);
                var taken = server.TrySubmitHarvest(mount, out _);
                Assert.That(taken.Accepted, Is.True, taken.FailureReason.ToString());
                Assert.That(server.LocalInventory.CountOf(ItemId.EverlightLantern), Is.EqualTo(1));
            }
            finally
            {
                Object.Destroy(source);
            }
        }
    }
}
