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
                bag.SetSlot(0, new ItemStack(ItemId.ResinKnot, 1));
                var answers = new List<NpcResult>();
                client.NpcFeedback += answers.Add;
                Assert.That(client.TryInteractNpc(2, NpcRequest.Trade), Is.True);
                yield return WaitFor(() => answers.Count == 1, "Missing response for scenery actor.");
                Assert.That(answers[0].Accepted, Is.False);
                Assert.That(bag.CountOf(ItemId.ResinKnot), Is.EqualTo(1));
                Assert.That(client.TryInteractNpc(1, NpcRequest.Talk), Is.True);
                yield return WaitFor(() => answers.Count == 2, "Missing conversation response.");
                Assert.That(answers[1].Accepted, Is.True, answers[1].Line);
                yield return WaitFor(() =>
                {
                    Step();
                    return client.Journal.Feelings(NpcKind.Nell).met;
                }, "Guest introduction did not replicate.");
                Assert.That(server.Journal == null || !server.Journal.Feelings(NpcKind.Nell).met, Is.True);
                Assert.That(client.TryInteractNpc(1, NpcRequest.Trade), Is.True);
                yield return WaitFor(() => answers.Count == 3 &&
                    client.LocalInventory.CountOf(ItemId.Glowwick) == 3, "Missing trade receipt or inventory.");
                Assert.That(answers[2].Accepted, Is.True);
                Assert.That(bag.CountOf(ItemId.Glowwick), Is.EqualTo(3));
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
                Assert.That(answers[3].Accepted, Is.True, answers[3].Line);
                Assert.That(server.ExportPopulation().players.Any(p => p.stayingAtInn), Is.False);
                Assert.That(client.Journal.Done(NpcQuest.Windows), Is.True);

                // Walk beyond spawn protection holding a wick from the trade.
                // Reloading the same encounter without it must play out differently.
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
                Assert.That(bag.Remove(ItemId.Glowwick, 3), Is.True);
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
            }
            finally
            {
                Object.Destroy(source);
            }
        }
    }
}
