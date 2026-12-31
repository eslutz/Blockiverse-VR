using System.Collections;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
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
        static readonly BlockPosition SwingLog = new(12, 12, 13);
        static readonly Vector3 SwingPoint = new(12.5f, 12.35f, 13f);

        sealed class SwingTracking : MonoBehaviour, IControllerTrackingState
        {
            public bool IsTracked { get; set; } = true;
        }

        static Transform BindSwingHands(MultiplayerSurvivalSync sync, Transform root,
            out SwingTracking left, out SwingTracking right)
        {
            Transform Child(string name, Transform parent, Vector3 local)
            {
                var child = new GameObject(name).transform;
                child.SetParent(parent, false);
                child.localPosition = local;
                return child;
            }
            var offset = Child("Camera Offset", root, Vector3.zero);
            var eye = Child("Main Camera", offset, new Vector3(.5f, 1.65f, .5f));
            left = Child("Left Controller", offset, new Vector3(.42f, 1.3f, .89f)).gameObject.AddComponent<SwingTracking>();
            right = Child("Right Controller", offset, new Vector3(.58f, 1.3f, .89f)).gameObject.AddComponent<SwingTracking>();
            sync.ConfigureLocalTrackedHead(eye);
            sync.SetLocalToolHand(left: false, tracked: true, otherTracked: true);
            sync.SetSelectedHotbarSlot(0);
            return eye;
        }

        [UnityTest]
        public IEnumerator MiningSwingGuestAlternatesHandsAndHarvestsOnlyOnFinalApprovedHit()
        {
            yield return LoadMultiplayerTestScene();
            var host = Object.FindAnyObjectByType<BlockiverseNetworkSession>();
            var guest = CreateClientSession(host);
            var settings = new WorldGenerationSettings(width: 32, height: 16, depth: 32,
                chunkSize: 16, seed: 7801, groundHeight: 4);
            var serverWorld = CreateSurvivalWorldManager("Swing host", settings);
            var guestWorld = CreateSurvivalWorldManager("Swing guest", settings);
            serverWorld.World.SetBlock(SwingLog, BlockRegistry.BranchwoodLog);
            var server = ConfigureSurvivalSync(host, ConfigureChunkSync(host, serverWorld), serverWorld);
            var client = ConfigureSurvivalSync(guest, ConfigureChunkSync(guest, guestWorld), guestWorld);
            var config = CreateTestNetworkConfig(NextPort());
            host.Configure(config);
            guest.Configure(config);
            double now = 40;
            SetHostCommandTimeProvider(server, () => now);
            Assert.That(host.StartHost(), Is.True);
            Assert.That(guest.StartClient(BlockiverseNetworkConfig.DefaultAddress), Is.True);
            yield return WaitFor(() => guest.HasInitialClientState, "Missing initial world or inventory.");

            ulong id = guest.LocalClientId;
            var owner = GetPlayerObject(guest.NetworkManager, id).GetComponent<BlockiverseNetworkAvatarRig>();
            var copy = GetPlayerObject(host.NetworkManager, id).GetComponent<BlockiverseNetworkAvatarRig>();
            var origin = CreateTrackingSource("Swing tracking", new Vector3(12, 11, 12), Quaternion.identity);
            try
            {
                // A busy editor can take longer than the 250 ms contact budget between
                // frames. Time.captureDeltaTime only steps scaled time. Drive the two
                // rigs from one simulated 30 Hz clock, independent of command cadence.
                int frame = Time.frameCount;
                double epoch = Time.unscaledTimeAsDouble;
                System.Func<double> poseTime = () => epoch + (Time.frameCount - frame) / 30d;
                var clock = typeof(BlockiverseNetworkAvatarRig).GetField("poseTimeProvider",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.That(clock, Is.Not.Null);
                clock.SetValue(owner, poseTime);
                clock.SetValue(copy, poseTime);
                var eye = BindSwingHands(client, origin.transform, out var left, out var right);
                // Test bare-hand work without replacing the starter spade or torch.
                const int bareSlot = 2;
                Assert.That(client.LocalInventory.GetSlot(bareSlot).IsEmpty, Is.True);
                client.SetSelectedHotbarSlot(bareSlot);
                yield return WaitFor(() => host.TryResolvePlayerHeadWorldPosition(id, out var head) &&
                    IsClose(head, eye.position), "Missing tracked guest head.");
                var progress = new List<(BlockPosition, uint, int, int)>();
                var results = new List<(SurvivalCommandResult result, BlockPosition position)>();
                client.SwingProgress += (p, g, earned, total) => progress.Add((p, g, earned, total));
                client.CommandFeedback += (r, p) => results.Add((r, p));
                var inventory = server.GetInventory(id);
                yield return WaitFor(() => inventory.HasHandSelection && inventory.RightSlot == bareSlot &&
                    inventory.LeftSlot == -1, "Host did not receive the guest's separate hand bindings.");
                Assert.That(inventory.GetSlot(bareSlot).IsEmpty, Is.True);
                int before = server.Diagnostics.ReceivedHarvestRequestCount;
                IEnumerator Hit(bool useLeft, int earned, double step = .201, uint group = 5)
                {
                    now += step;
                    int count = progress.Count;
                    client.TrySubmitSwing(SwingLog, BlockRegistry.BranchwoodLog, useLeft, SwingPoint,
                        SwingPoint + Vector3.back * .12f, Vector3.back, group);
                    yield return WaitFor(() => progress.Count > count, "Missing swing reply at " + now);
                    Assert.That(progress[count], Is.EqualTo((SwingLog, group, earned, earned == 0 ? 0 : 256)),
                        $"Unexpected work at {now}. Pose age at reply {poseTime() - copy.LastRemotePoseTime:F3}s, " +
                        $"guest {client.EquippedItem}, host {inventory.GetSlot(bareSlot)}, left {useLeft}.");
                }

                yield return Hit(false, 64);
                // Reproduce a retransmission after the first acknowledgement.
                var counter = typeof(MultiplayerSurvivalSync).GetField("nextCommandRequestId",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.That(counter, Is.Not.Null);
                counter.SetValue(client, client.Diagnostics.LastSentCommandRequestId);
                yield return Hit(false, 0, 0);
                yield return Hit(true, 64, .17); // cadence shared, stroke progress belongs to the hand
                yield return Hit(false, 0, .17);  // repeated borrowing cannot accelerate cadence
                yield return Hit(false, 64, .26);
                yield return Hit(true, 64, 1.251);
                yield return Hit(false, 64, group: 6);

                left.IsTracked = false;
                float last = copy.LastRemotePoseTime;
                yield return WaitFor(() => copy.LastRemotePoseTime > last + .09f, "Missing one-hand update.");
                yield return Hit(true, 0);
                yield return Hit(false, 64);
                left.IsTracked = true;
                owner.enabled = false;
                yield return WaitFor(() => poseTime() - copy.LastRemotePoseTime > .25,
                    "Missing gap in swing tracking.");
                Assert.That(copy.HasFreshRemotePose, Is.True, "Avatar must still be visible.");
                yield return Hit(false, 0); // visible avatar, pose too old to mine
                epoch += 3.1;
                yield return WaitFor(() => copy.IsPoseStale, "Old pose never expired.");
                yield return Hit(false, 0);
                owner.enabled = true;
                yield return WaitFor(() => copy.HasFreshRemotePose, "Pose did not resume.");

                // The player's expected equipment must still match the server's stack.
                inventory.SetSlot(bareSlot, ItemRegistry.Default.CreateItemStack(ItemId.FlintPickaxe));
                yield return Hit(false, 0);
                inventory.SetSlot(bareSlot, default);
                // Both slots are empty. A stale request still cannot borrow the other hand.
                inventory.RestoreHands(bareSlot, -1);
                yield return null; // Let the host avatar observe the changed bindings.
                yield return Hit(false, 0);
                yield return Hit(true, 0);
                inventory.RestoreHands(-1, bareSlot);
                yield return null;
                yield return Hit(false, 64);
                yield return Hit(true, 64);
                yield return Hit(true, 128);
                yield return Hit(true, 192);
                Assert.That(results, Is.Empty);
                Assert.That(server.Diagnostics.ReceivedHarvestRequestCount, Is.EqualTo(before));
                Assert.That(serverWorld.World.GetBlock(SwingLog), Is.EqualTo(BlockRegistry.BranchwoodLog));
                Assert.That(inventory.CountOf(ItemId.BranchwoodLog), Is.Zero);
                yield return Hit(true, 0);
                yield return WaitFor(() => results.Count == 1 && client.LocalInventory.CountOf(ItemId.BranchwoodLog) == 1 &&
                    guestWorld.World.GetBlock(SwingLog) == BlockRegistry.Air, "Guest did not receive final harvest.");
                Assert.That(server.Diagnostics.ReceivedHarvestRequestCount, Is.EqualTo(before + 1));
                Assert.That(results[0].result.CommandKind, Is.EqualTo(SurvivalCommandKind.HarvestResource));
                Assert.That(results[0].position, Is.EqualTo(SwingLog));
                Assert.That(results[0].result.Accepted, Is.True);
                Assert.That(inventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1));
                Assert.That(serverWorld.World.GetBlock(SwingLog), Is.EqualTo(BlockRegistry.Air));
                yield return Hit(true, 0);
                Assert.That(server.Diagnostics.ReceivedHarvestRequestCount, Is.EqualTo(before + 1));
            }
            finally
            {
                Object.Destroy(origin);
            }
        }

        [UnityTest]
        public IEnumerator MiningSwingValidatesFacesReachTrackingAndWorldChangesBeforeSpendingWork()
        {
            yield return LoadMultiplayerTestScene();
            var settings = new WorldGenerationSettings(width: 32, height: 16, depth: 32,
                chunkSize: 16, seed: 7801, groundHeight: 4);
            var world = CreateSurvivalWorldManager("Solo swing", settings);
            world.World.SetBlock(SwingLog, BlockRegistry.BranchwoodLog);
            var origin = CreateTrackingSource("Solo tracking", new Vector3(12, 11, 12), Quaternion.identity);
            try
            {
                var sync = ConfigureOfflineSurvivalSync(origin, world);
                var eye = BindSwingHands(sync, origin.transform, out var left, out var right);
                double now = 10;
                SetHostCommandTimeProvider(sync, () => now);
                int replies = 0, completions = 0, earned = -1, required = -1;
                sync.SwingProgress += (_, _, work, cost) => { earned = work; required = cost; replies++; };
                sync.CommandFeedback += (result, _) => { if (result.Accepted) completions++; };
                void Check(int ticks, Vector3? hit = null, Vector3? normal = null, Vector3? previous = null,
                    bool useLeft = false, BlockId? expected = null, float movement = .12f)
                {
                    int start = replies;
                    now += .201;
                    var point = hit ?? SwingPoint;
                    var outward = normal ?? Vector3.back;
                    sync.TrySubmitSwing(SwingLog, expected ?? BlockRegistry.BranchwoodLog, useLeft, point,
                        previous ?? (point + outward * movement), outward, 1);
                    Assert.That(replies, Is.EqualTo(start + 1));
                    Assert.That(earned, Is.EqualTo(ticks), "Swing number " + replies);
                    if (ticks == 0) Assert.That(required, Is.Zero);
                }
                Check(0, hit: new Vector3(float.NaN, 12, 13));
                Check(0, normal: Vector3.zero);
                Check(0, normal: Vector3.forward);
                Check(0, previous: Vector3.positiveInfinity);
                Check(0, hit: SwingPoint + Vector3.forward * .11f);
                Check(0, normal: new Vector3(.6f, 0, -.8f));
                Check(0, movement: .91f);
                Check(0, movement: -.12f);
                Check(0, movement: .01f);
                Check(0, expected: BlockRegistry.SmoothBranchwood);
                right.IsTracked = false;
                Check(0);
                right.IsTracked = true;
                Vector3 hand = right.transform.position;
                right.transform.position += Vector3.right;
                Check(0);
                right.transform.position = hand;
                Vector3 head = eye.position;
                eye.position += Vector3.back * 6;
                Check(0);
                eye.position = head + Vector3.forward;
                Check(0);
                eye.position = head;
                var wall = new BlockPosition(12, 12, 12);
                world.World.SetBlock(wall, BlockRegistry.SmoothBranchwood);
                Check(0);
                world.World.SetBlock(wall, BlockRegistry.Air);
                Check(32, movement: .06f);
                Check(64, useLeft: true);
                sync.SetSelectedHotbarSlot(1);
                Check(64);
                sync.LocalInventory.SetSlot(1, new ItemStack(ItemId.BranchwoodLog, 1));
                Check(0); // Occupied by an item that is not a mining tool.
                for (int i = 0; i < sync.LocalInventory.HotbarSlotCount; ++i)
                    sync.LocalInventory.SetSlot(i, new ItemStack(ItemId.BranchwoodLog, 1));
                Assert.That(sync.CanSwingAt(SwingLog, false), Is.False);
                Assert.That(sync.HandSlot(true), Is.EqualTo(-1));
                Assert.That(sync.CanSwingAt(SwingLog, true), Is.True, "No free belt slot is needed for a bare fist.");
                Check(64, useLeft: true);
                Check(128, useLeft: true);
                Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(sync.LocalInventory.HotbarSlotCount));
                sync.ResetForNewWorld();
                Check(64);
                sync.ResetForNewWorld();
                Check(64);
                Assert.That(completions, Is.Zero);
                Assert.That(world.World.GetBlock(SwingLog), Is.EqualTo(BlockRegistry.BranchwoodLog));
                var axe = ItemRegistry.Default.CreateItemStack(ItemId.ReedwoodAxe);
                sync.LocalInventory.SetSlot(0, axe);
                Check(64, useLeft: true); // A bare hand cannot use the other hand's axe.
                Assert.That(required, Is.EqualTo(256));
                Check(16, movement: .025f);
                Assert.That(sync.LocalInventory.GetSlot(0), Is.EqualTo(axe));
                Assert.That(required, Is.GreaterThan(16).And.LessThanOrEqualTo(80));
                Check(0);
                Assert.That(completions, Is.EqualTo(1));
                Assert.That(sync.LocalInventory.GetSlot(0).Durability, Is.EqualTo(axe.Durability - 1));
                Assert.That(world.World.GetBlock(SwingLog), Is.EqualTo(BlockRegistry.Air));
                Assert.That(sync.LocalInventory.CountOf(ItemId.BranchwoodLog), Is.EqualTo(1));
            }
            finally
            {
                Object.Destroy(origin);
            }
        }
    }
}
