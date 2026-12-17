#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using InputTrackingState = UnityEngine.XR.InputTrackingState;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Optional integration fixture. Each editor owns its Boot scene, transport, rig, test save and menu.
    public sealed class BlockiversePairedBootTests
    {
        string directory;
        bool hosting;
        BlockiverseNetworkSession session;
        BlockiverseMenuController menu;
        LanMultiplayerScreenController lan;
        CreativeWorldManager manager;
        MultiplayerChunkAuthoritySync chunks;
        MultiplayerSurvivalSync inventory;
        MultiplayerWorldPersistence persistence;
        string address;
        const string Loopback = "127.0.0.1";
        static readonly ItemId Soil = ItemId.SnowcapTurf;
        BlockPosition original, tile;

        [UnityTest]
        public IEnumerator SharedPlayAcrossTwoBootInstances()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            string role = Environment.GetEnvironmentVariable("BLOCKIVERSE_PEER_ROLE");
            Assert.That(role == "host" || role == "guest", Is.True);
            hosting = role == "host";
            string name = Environment.GetEnvironmentVariable("BLOCKIVERSE_PEER_DIRECTORY");
            Assert.That(name, Does.StartWith("BlockiversePeers-"));
            Assert.That(name, Is.EqualTo(Path.GetFileName(name)));
            directory = Path.Combine(Path.GetTempPath(), name);
            Assert.That(File.Exists(FilePath("start")), Is.True);
            Assert.That(ushort.TryParse(Environment.GetEnvironmentVariable("BLOCKIVERSE_PEER_PORT"),
                NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port >= 1024, Is.True);
            address = Loopback + ":" + port.ToString(CultureInfo.InvariantCulture);
            BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ControllerMappingPopupSeenPrefKey, 1);
            BlockiversePlayerStorage.SetInt(BlockiverseMenuController.ComfortScreenSeenPrefKey, 1);
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            lan = Object.FindAnyObjectByType<LanMultiplayerScreenController>(FindObjectsInactive.Include);
            lan.ConfigureDiscovery(null);
            foreach (var discovery in Object.FindObjectsByType<BlockiverseLanDiscovery>(FindObjectsInactive.Include))
                Object.Destroy(discovery);
            yield return null;
            session = lan.Session;
            session.Configure(new BlockiverseNetworkConfig(Loopback, Loopback, port));
            chunks = session.GetComponent<MultiplayerChunkAuthoritySync>();
            inventory = session.GetComponent<MultiplayerSurvivalSync>();
            persistence = session.GetComponent<MultiplayerWorldPersistence>();
            manager = Object.FindAnyObjectByType<CreativeWorldManager>(FindObjectsInactive.Include);
            Assert.That(manager, Is.Not.Null);
            Assert.That(persistence.SavePath, Does.StartWith(BlockiversePlayerStorage.Root));
            Assert.That(Directory.Exists(persistence.SavePath) || File.Exists(persistence.SavePath), Is.False);
            if (hosting)
            {
                yield return Host();
            }
            else
            {
                yield return Guest();
                Assert.That(Directory.Exists(persistence.SavePath) || File.Exists(persistence.SavePath), Is.False);
            }
            Assert.That(session.NetworkManager.IsListening, Is.False);
            Assert.That(menu.Router.AllowWorldInput, Is.False);
            Trace("Finished without live connections.");
        }

        IEnumerator Enter()
        {
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            menu.DispatchAction(MenuActions.TitleMultiplayer);
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), Is.True);
            if (hosting) lan.StartLanHost();
            else
            {
                lan.Root.Q<TextField>("bv-lan-address").value = address;
                lan.JoinLanSession();
            }
            yield return Until(() => menu.IsActiveScreen(MenuActions.GameplayHudScreen), "live world");
            Assert.That(session.Config.ListenAddress, Is.EqualTo(Loopback));
            Assert.That(session.NetworkManager.IsHost, Is.EqualTo(hosting));
            if (!hosting)
            {
                Assert.That(chunks.HasHostGenerationSnapshotForSession, Is.True);
                Assert.That(inventory.HasHostInventorySnapshotForSession, Is.True);
                Assert.That(session.HasInitialClientState, Is.True);
            }
            yield return Until(() => manager.World != null && menu.Router.AllowWorldInput, "playable");
            Assert.That(manager.GameMode, Is.EqualTo(WorldGameMode.Survival));
            Assert.That(inventory.CurrentMode, Is.EqualTo(PlayerModeState.Survival));
            yield return Until(() => inventory.Journal != null &&
                inventory.VisibleNpcs.Any(n => n.Kind == NpcKind.Nell), "wickkeeper and player journal");
            var wickkeeper = inventory.VisibleNpcs.Single(n => n.Kind == NpcKind.Nell);
            Assert.That(manager.Sites, Is.Not.Null);
            Assert.That(inventory.ExportPopulation() != null, Is.EqualTo(hosting));
            Assert.That(inventory.Journal.relationships, Has.Length.EqualTo(NpcCatalog.PeopleCount));
            Assert.That(inventory.AdultSoloAvailable, Is.False);
            Assert.That(inventory.CanSpeakLocally(wickkeeper.Id, NpcKind.Nell), Is.False);
            Assert.That(inventory.VisibleNpcs.Count, Is.LessThanOrEqualTo(NpcCatalog.MaxActors));
            Trace("Gameplay ready. Mode=" + manager.GameMode + " spawn=" + manager.SpawnPosition +
                " wickkeeper=" + wickkeeper.Id + " at " + wickkeeper.Feet);
        }

        IEnumerator Leave()
        {
            menu.OnMenuPressed();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
            menu.DispatchAction(MenuActions.PauseReturnToTitle);
            yield return null;
            Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.ConfirmModal));
            menu.DispatchAction(MenuActions.ConfirmAccept);
            yield return Until(() => !session.NetworkManager.IsListening && !session.NetworkManager.ShutdownInProgress &&
                menu.IsActiveScreen(MenuActions.TitleScreen), "return to title");
        }

        BlockiverseNetworkAvatarRig Peer() => Object.FindObjectsByType<BlockiverseNetworkAvatarRig>(
            FindObjectsInactive.Include).SingleOrDefault(x => x.IsSpawned && !x.IsOwner);

        IEnumerator Link()
        {
            yield return Until(() => Peer() is { HasFreshRemotePose: true, IsUsingFallbackProxy: true,
                FallbackRenderersVisible: true }, "visible remote fallback with a fresh pose");
            var peer = Peer();
            Assert.That(peer.MetaAvatarAvailable, Is.False);
            float before = peer.LastRemotePoseTime;
            yield return Until(() => peer.LastRemotePoseTime > before, "remote pose update");
            Assert.That(Vector3.Distance(peer.HeadAnchor.position, peer.LeftHandAnchor.position), Is.GreaterThan(.02f));
            var bodies = peer.FallbackRoot.GetComponentsInChildren<MeshRenderer>().Where(r => r.enabled).ToArray();
            Assert.That(bodies, Has.Length.EqualTo(1));
            var body = bodies.Single().GetComponent<TrackedBlockBody>();
            Assert.That(body, Is.Not.Null);
            Assert.That(body.GetComponent<MeshFilter>().sharedMesh.bounds.Contains(peer.HeadAnchor.localPosition), Is.True);
            Assert.That(peer.ShadowBodyRoot.gameObject.activeInHierarchy, Is.True);
            Trace("One tracked block fallback visible. Found a head, hand and a subsequent pose.");
        }

        IEnumerator Host()
        {
            yield return Enter();
            // Select reachable terrain on the generated surface. No inventory, pose or world injection.
            var spawn = manager.SpawnPosition;
            var cells = (from dx in Enumerable.Range(-2, 5)
                         from dz in Enumerable.Range(-2, 5)
                         let d = dx * dx + dz * dz
                         where d >= 1 && d <= 5
                         from y in Enumerable.Range(spawn.Y - 3, 5)
                         let p = new BlockPosition(spawn.X + dx, y, spawn.Z + dz)
                         let block = manager.World.GetBlock(p)
                         where block == BlockRegistry.SnowcapTurf
                               && manager.World.GetBlock(new BlockPosition(p.X, y + 1, p.Z)) == BlockRegistry.Air
                         orderby d, y descending
                         select p).Take(2).ToArray();
            Assert.That(cells, Has.Length.EqualTo(2));
            original = cells[0];
            tile = cells[1];
            var mined = inventory.TrySubmitHarvest(original, out bool sent);
            Assert.That(sent, Is.False);
            Assert.That(mined.Accepted, Is.True, mined.FailureReason.ToString());
            Assert.That(manager.World.GetBlock(original), Is.EqualTo(BlockRegistry.Air));
            Assert.That(inventory.LocalInventory.CountOf(Soil), Is.EqualTo(1));
            File.WriteAllLines(FilePath("positions"), cells.Select(p => $"{p.X},{p.Y},{p.Z}"));
            Mark("late-join");
            yield return Link();
            var peer = Peer();
            ulong guest = peer.OwnerClientId;
            yield return WaitForSignal("grip-ready");
            yield return Until(() => peer.HasFreshRemotePose && Vector3.Distance(peer.RightHandAnchor.position,
                TurfContact(peer.HeadAnchor.position) + GripOffset) < .06f, "the guest grip at the turf");
            Mark("saw-grip");
            yield return WaitForSignal("guest-partial");
            Assert.That(manager.World.GetBlock(tile), Is.EqualTo(BlockRegistry.SnowcapTurf));
            Assert.That(inventory.GetInventory(guest).CountOf(Soil), Is.Zero);
            Mark("saw-partial");
            yield return WaitForSignal("guest-mined");
            yield return Until(() => manager.World.GetBlock(tile) == BlockRegistry.Air &&
                inventory.GetInventory(guest).CountOf(Soil) == 1, "remote harvest");
            Assert.That(inventory.LocalInventory.CountOf(Soil), Is.EqualTo(1));
            Mark("saw-mining");
            yield return Until(() => inventory.VisibleGroundItems.Count == 1 &&
                inventory.GetInventory(guest).CountOf(Soil) == 0, "the guest's dropped item");
            Mark("saw-drop");
            yield return Until(() => inventory.VisibleGroundItems.Count == 0 &&
                inventory.GetInventory(guest).CountOf(Soil) == 1, "pickup on the host");
            Mark("saw-pickup");
            yield return Until(() => manager.World.GetBlock(original) == BlockRegistry.SnowcapTurf &&
                inventory.GetInventory(guest).CountOf(Soil) == 0, "guest placement");
            Mark("saw-placement");
            yield return WaitForSignal("left");
            yield return Until(() => Peer() == null && session.NetworkManager.ConnectedClientsIds.Count == 1,
                "remote rig removed");
            Assert.That(session.NetworkManager.IsHost, Is.True);
            Mark("rejoin");
            yield return Link();
            Assert.That(Peer().OwnerClientId, Is.Not.EqualTo(guest));
            yield return WaitForSignal("guest-returned");
            yield return Leave();
            Assert.That(persistence.LastShutdownSaveSucceeded, Is.True);
            Assert.That(Directory.Exists(persistence.SavePath), Is.True);
            yield return WaitForSignal("host-closed");
            yield return Enter();
            Assert.That(manager.World.GetBlock(tile), Is.EqualTo(BlockRegistry.Air));
            Assert.That(manager.World.GetBlock(original), Is.EqualTo(BlockRegistry.SnowcapTurf));
            Assert.That(inventory.LocalInventory.CountOf(Soil), Is.EqualTo(1));
            Mark("restored");
            yield return Leave();
        }

        IEnumerator Guest()
        {
            yield return WaitForSignal("late-join");
            var cells = File.ReadAllLines(FilePath("positions")).Select(row =>
            {
                var xyz = row.Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                return new BlockPosition(xyz[0], xyz[1], xyz[2]);
            }).ToArray();
            original = cells[0];
            tile = cells[1];
            yield return Enter();
            yield return Link();
            yield return Until(() => manager.World.GetBlock(original) == BlockRegistry.Air, "late-join edit");
            Assert.That(inventory.LocalInventory.CountOf(Soil), Is.Zero);
            yield return SwingAtTurf();
            yield return Until(() => inventory.LocalInventory.CountOf(Soil) == 1 &&
                manager.World.GetBlock(tile) == BlockRegistry.Air, "guest harvest");
            Mark("guest-mined");
            yield return WaitForSignal("saw-mining");
            int Slot() => Enumerable.Range(0, inventory.LocalInventory.HotbarSlotCount)
                .Single(i => inventory.LocalInventory.GetSlot(i).ItemId == Soil);
            inventory.SetSelectedHotbarSlot(Slot());
            var drop = inventory.TrySubmitDropOne(Slot(), out bool sent);
            yield return Answer(drop, sent);
            yield return WaitForSignal("saw-drop");
            yield return Until(() => inventory.VisibleGroundItems.Count == 1 &&
                inventory.LocalInventory.CountOf(Soil) == 0, "ground item");
            var pickup = inventory.TrySubmitPickup(inventory.VisibleGroundItems[0].Id, out sent);
            yield return Answer(pickup, sent);
            yield return WaitForSignal("saw-pickup");
            yield return Until(() => inventory.VisibleGroundItems.Count == 0 &&
                inventory.LocalInventory.CountOf(Soil) == 1, "recovered item");
            inventory.SetSelectedHotbarSlot(Slot());
            var place = inventory.TrySubmitPlace(original, out sent);
            yield return Answer(place, sent);
            yield return WaitForSignal("saw-placement");
            yield return Until(() => manager.World.GetBlock(original) == BlockRegistry.SnowcapTurf &&
                inventory.LocalInventory.CountOf(Soil) == 0, "confirmed placement");
            yield return Leave();
            Assert.That(chunks.HasHostGenerationSnapshotForSession, Is.False);
            Assert.That(inventory.HasHostInventorySnapshotForSession, Is.False);
            Mark("left");
            yield return WaitForSignal("rejoin");
            yield return Enter();
            yield return Link();
            yield return Until(() => manager.World.GetBlock(tile) == BlockRegistry.Air &&
                manager.World.GetBlock(original) == BlockRegistry.SnowcapTurf, "restored shared edits");
            Assert.That(inventory.LocalInventory.CountOf(Soil), Is.Zero);
            Assert.That(inventory.VisibleGroundItems, Is.Empty);
            Mark("guest-returned");
            yield return Until(() => !session.NetworkManager.IsListening &&
                menu.IsActiveScreen(MenuActions.LanMultiplayerScreen), "host shutdown notice");
            Assert.That(lan.Root.Q<Button>("bv-lan-reconnect").enabledSelf, Is.True);
            Assert.That(session.HasInitialClientState, Is.False);
            Assert.That(Peer(), Is.Null);
            Mark("host-closed");
            menu.CloseLanMultiplayerScreen();
            yield return null;
            Assert.That(menu.IsActiveScreen(MenuActions.TitleScreen), Is.True);
            yield return WaitForSignal("restored");
        }

        static readonly Vector3 GripOffset = Vector3.up * .29f;

        Vector3 TurfContact(Vector3 head) =>
            new(Mathf.Clamp(head.x, tile.X + .05f, tile.X + .95f), tile.Y + 1f,
                Mathf.Clamp(head.z, tile.Z + .05f, tile.Z + .95f));

        // Exercise the live tracking and network path in two editors. The synthetic
        // grip and contact are inputs. The host computes work and awards the item.
        IEnumerator SwingAtTurf()
        {
            const uint group = 413;
            var owner = Object.FindObjectsByType<BlockiverseNetworkAvatarRig>(FindObjectsInactive.Include)
                .Single(x => x.IsSpawned && x.IsOwner);
            var rig = Object.FindAnyObjectByType<BlockiverseInputRig>();
            var head = rig.HeadPoseDriver.transform;
            var hand = head.parent.Find("Right Controller").GetComponent<BlockiverseControllerAnchor>();
            var point = TurfContact(head.position);
            var device = InputSystem.AddDevice<XRController>();
            var replies = new List<(BlockPosition cell, uint group, int earned, int total)>();
            var outcomes = new List<(SurvivalCommandResult result, BlockPosition cell)>();
            void Progress(BlockPosition p, uint g, int value, int total) => replies.Add((p, g, value, total));
            void Feedback(SurvivalCommandResult result, BlockPosition p)
            {
                if (result.CommandKind == SurvivalCommandKind.HarvestResource) outcomes.Add((result, p));
            }
            void Strike(BlockId block) => inventory.TrySubmitSwing(tile, block, false, point,
                point + Vector3.up * .12f, Vector3.up, group);
            inventory.SwingProgress += Progress;
            inventory.CommandFeedback += Feedback;
            try
            {
                InputSystem.SetDeviceUsage(device, CommonUsages.RightHand);
                InputSystem.QueueDeltaStateEvent(device.trackingState,
                    (int)(InputTrackingState.Position | InputTrackingState.Rotation));
                InputSystem.QueueDeltaStateEvent(device.devicePosition,
                    hand.transform.parent.InverseTransformPoint(point + GripOffset));
                InputSystem.QueueDeltaStateEvent(device.deviceRotation, Quaternion.identity);
                yield return Until(() => hand.IsTracked && inventory.LocalToolHandTracked &&
                    Vector3.Distance(hand.transform.position, point + GripOffset) < .01f &&
                    Vector3.Distance(owner.RightHandAnchor.position, hand.transform.position) < .01f,
                    "a tracked right grip at the turf");
                Mark("grip-ready");
                yield return WaitForSignal("saw-grip");
                Strike(BlockRegistry.BranchwoodLog);
                yield return Until(() => replies.Count > 0, "changed target rejection");
                Assert.That(replies.Single(), Is.EqualTo((tile, group, 0, 0)));
                Assert.That(outcomes, Is.Empty);
                Trace("Stale target rejected with no harvest.");
                yield return new WaitForSecondsRealtime(.25f);
                Strike(BlockRegistry.SnowcapTurf);
                yield return Until(() => replies.Count > 1, "swing progress from host");
                Assert.That(replies[1], Is.EqualTo((tile, group, 64, 80)));
                Assert.That(outcomes, Is.Empty);
                Assert.That(inventory.LocalInventory.CountOf(Soil), Is.Zero);
                Assert.That(manager.World.GetBlock(tile), Is.EqualTo(BlockRegistry.SnowcapTurf));
                Mark("guest-partial");
                yield return WaitForSignal("saw-partial");
                yield return new WaitForSecondsRealtime(.25f);
                Strike(BlockRegistry.SnowcapTurf);
                yield return Until(() => replies.Count > 2, "final strike");
                Assert.That(replies, Has.Count.EqualTo(3));
                Assert.That(replies[2], Is.EqualTo((tile, group, 0, 0)));
                Assert.That(outcomes.Single().cell, Is.EqualTo(tile));
                Assert.That(outcomes[0].result.Accepted, Is.True);
                Trace("Two strikes. First 64 of 80 ticks. One harvest on completion.");
            }
            finally
            {
                inventory.SwingProgress -= Progress;
                inventory.CommandFeedback -= Feedback;
                InputSystem.RemoveDevice(device);
            }
        }

        IEnumerator Answer(SurvivalCommandResult ticket, bool sent)
        {
            Assert.That(sent && ticket.PendingHostValidation, Is.True);
            yield return Until(() => !inventory.LastCommandResult.PendingHostValidation &&
                inventory.LastCommandResult.RequestId == ticket.RequestId, ticket.CommandKind.ToString());
            var result = inventory.LastCommandResult;
            Assert.That(result.Accepted, Is.True, $"{ticket.CommandKind} failed: {result.FailureReason}");
            Trace(ticket.CommandKind + " accepted.");
        }

        void Trace(string text) => Debug.Log($"[Paired Boot] {(hosting ? "Host" : "Guest")} {text}");
        string FilePath(string key) => Path.Combine(directory, key);
        void Mark(string key)
        {
            using (File.Open(FilePath(key), FileMode.CreateNew, FileAccess.Write)) { }
            Trace(key);
        }
        IEnumerator WaitForSignal(string key) => Until(() => File.Exists(FilePath(key)), key);

        IEnumerator Until(Func<bool> check, string action)
        {
            float end = Time.realtimeSinceStartup + 120;
            while (!check())
            {
                if (File.Exists(FilePath("failed"))) Assert.Fail("Other editor stopped while waiting for " + action);
                if (Time.realtimeSinceStartup > end)
                {
                    var peer = Peer();
                    Assert.Fail($"Timeout waiting for {action}. State={session.CurrentState}, screen={menu.Router.ActiveScreen.ScreenId}, " +
                        $"remote={peer != null}, pose={peer?.HasFreshRemotePose}, fallback={peer?.IsUsingFallbackProxy}, " +
                        $"visible={peer?.FallbackRenderersVisible}.");
                }
                yield return null;
            }
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory) &&
                !File.Exists(FilePath("restored")))
                File.WriteAllText(FilePath("failed"), "");
            if (session != null && session.NetworkManager.IsListening)
            {
                session.StopSession();
                float end = Time.realtimeSinceStartup + 15;
                while (session.NetworkManager.IsListening && Time.realtimeSinceStartup < end)
                    yield return null;
            }
            yield return BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
        }
    }
}
#endif
