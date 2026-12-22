using Blockiverse.Core;
using Blockiverse.Networking;
using System.IO;
using Blockiverse.Persistence;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    // The bookmark menu on the LAN screen (PR #343 review: RememberedServers /
    // JoinRememberedServer existed as dead APIs with no UI). The rows mirror
    // BlockiverseServerBookmarkStore's most-recent-first order, so row index == store index
    // and a tap routes through the previously-unwired JoinRememberedServer.
    //
    public sealed class LanBookmarkMenuEditModeTests
    {
        const string DocumentPath = "Assets/Blockiverse/UI/Documents/LanMultiplayerScreen.uxml";

        GameObject screenObject;
        LanMultiplayerScreenController controller;
        VisualElement root;
        string bookmarkFilePath;
        byte[] preservedBookmarkFile;

        [SetUp]
        public void SetUp()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            bookmarkFilePath = Path.Combine(
                BlockiversePlayerStorage.Root, BlockiverseServerBookmarkStore.FileName);
            preservedBookmarkFile = File.Exists(bookmarkFilePath)
                ? File.ReadAllBytes(bookmarkFilePath)
                : null;
            File.Delete(bookmarkFilePath);

            screenObject = new GameObject("LAN Bookmark Screen");
            controller = screenObject.AddComponent<LanMultiplayerScreenController>();

            VisualTreeAsset tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(DocumentPath);
            Assert.That(tree, Is.Not.Null, "LanMultiplayerScreen.uxml did not load — document path drifted.");
            root = tree.Instantiate();
            controller.AttachForTest(root);
        }

        [TearDown]
        public void TearDown()
        {
            if (preservedBookmarkFile != null)
                File.WriteAllBytes(bookmarkFilePath, preservedBookmarkFile);
            else
                File.Delete(bookmarkFilePath);

            if (screenObject != null)
                Object.DestroyImmediate(screenObject);

        }

        Button BookmarkSlot(int oneBasedIndex) => root.Q<Button>($"bv-lan-bookmark-slot-{oneBasedIndex}");

        // Positive control: an empty store must hide the whole section — and this proves the
        // suite is not asserting against rows some other mechanism left visible.
        [Test]
        public void EmptyStoreHidesEveryRowAndTheHeading()
        {
            controller.RefreshBookmarkList();

            Assert.That(root.Q<Label>("bv-lan-bookmark-heading").style.display.value,
                Is.EqualTo(DisplayStyle.None));

            for (int slot = 1; slot <= LanMultiplayerScreenController.BookmarkSlotCount; slot++)
                Assert.That(BookmarkSlot(slot).style.display.value, Is.EqualTo(DisplayStyle.None),
                    $"slot {slot} should be hidden with an empty store");
        }

        [Test]
        public void RememberedServersRenderMostRecentFirstWithTheHeading()
        {
            BlockiverseServerBookmarkStore.Remember("10.0.0.1:7777");
            BlockiverseServerBookmarkStore.Remember("10.0.0.2:7777");

            controller.RefreshBookmarkList();

            Assert.That(root.Q<Label>("bv-lan-bookmark-heading").style.display.value,
                Is.EqualTo(DisplayStyle.Flex));
            // Remember moves the newest to the front, so slot 1 is the LAST server joined.
            Assert.That(BookmarkSlot(1).style.display.value, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(BookmarkSlot(1).text, Does.Contain("10.0.0.2"));
            Assert.That(BookmarkSlot(2).text, Does.Contain("10.0.0.1"));
            Assert.That(BookmarkSlot(3).style.display.value, Is.EqualTo(DisplayStyle.None));
        }

        [Test]
        public void NicknamedServersShowTheNicknameWithTheAddress()
        {
            BlockiverseServerBookmarkStore.Remember("play.example.com:7777", nickname: "Eric's Server");

            controller.RefreshBookmarkList();

            Assert.That(BookmarkSlot(1).text, Does.Contain("Eric's Server"));
            Assert.That(BookmarkSlot(1).text, Does.Contain("play.example.com"));
        }

        [Test]
        public void TheListCapsAtTheSlotCountWithoutHidingTheRest()
        {
            for (int server = 1; server <= LanMultiplayerScreenController.BookmarkSlotCount + 2; server++)
                BlockiverseServerBookmarkStore.Remember($"10.0.1.{server}:7777");

            controller.RefreshBookmarkList();

            for (int slot = 1; slot <= LanMultiplayerScreenController.BookmarkSlotCount; slot++)
                Assert.That(BookmarkSlot(slot).style.display.value, Is.EqualTo(DisplayStyle.Flex),
                    $"slot {slot} should show one of the recent servers");

            // Most recent first: the newest survives the cap, the oldest two fall off-screen
            // (but stay in the store — rejoining by address resurfaces them).
            Assert.That(BookmarkSlot(1).text, Does.Contain("10.0.1.6"));
            Assert.That(BlockiverseServerBookmarkStore.Load().Count,
                Is.EqualTo(LanMultiplayerScreenController.BookmarkSlotCount + 2));
        }

        [Test]
        public void JoinRememberedServerSeedsTheFieldsFromTheBookmark()
        {
            // The screen is not bound to a live session in EditMode. A selected
            // address must populate the fields safely even while the network is down.
            BlockiverseServerBookmarkStore.Remember("10.0.0.9:7778", secret: "example", useTls: true);
            controller.RefreshBookmarkList();

            controller.JoinRememberedServer(0);

            Assert.That(root.Q<TextField>("bv-lan-address").value, Is.EqualTo("10.0.0.9:7778"));
            Assert.That(root.Q<TextField>("bv-lan-secret").value, Is.EqualTo("example"));
            Assert.That(root.Q<Toggle>("bv-lan-encryption").value, Is.True);
            BlockiverseServerBookmarkStore.Remember("10.0.0.9:7778", useTls: false);
            Assert.That(BlockiverseServerBookmarkStore.Find("10.0.0.9:7778").secret, Is.Empty);
        }

        [TestCase("Studio.local", "studio.local:7777")]
        [TestCase("[::1]:7777", "0:0:0:0:0:0:0:1")]
        public void EquivalentServerAddressesShareBookmarkAndEncryption(string initial, string equivalent)
        {
            BlockiverseServerBookmarkStore.Remember(initial, secret: "example", useTls: true);
            Assert.That(BlockiverseServerBookmarkStore.Find(equivalent).useTls, Is.True);
            BlockiverseServerBookmarkStore.Remember(equivalent);
            Assert.That(BlockiverseServerBookmarkStore.Load(), Has.Count.EqualTo(1));
            Assert.That(BlockiverseServerBookmarkStore.Find(initial).secret, Is.EqualTo("example"));
            BlockiverseServerBookmarkStore.Forget(initial);
            Assert.That(BlockiverseServerBookmarkStore.Find(equivalent), Is.Null);
        }

        [Test]
        public void ReconnectCredentialIsBoundToDestinationPortAndTransport()
        {
            const string endpoints = "Blockiverse.LegacyEndpoints.v1";
            string oldEndpoints = BlockiversePlayerStorage.GetString(endpoints);
            const string prior = "Blockiverse.PlayerSecret";
            const string rootKey = "Blockiverse.ReconnectKey.v2";
            const string player = "Blockiverse.PlayerGuid";
            string original = BlockiversePlayerStorage.GetString(prior);
            string oldRoot = BlockiversePlayerStorage.GetString(rootKey);
            string oldPlayer = BlockiversePlayerStorage.GetString(player);
            try
            {
                string legacy = System.Guid.NewGuid().ToString("N");
                BlockiversePlayerStorage.SetString(player, System.Guid.NewGuid().ToString("N"));
                BlockiversePlayerStorage.SetString(prior, legacy);
                BlockiversePlayerStorage.DeleteKey(rootKey);
                BlockiversePlayerStorage.DeleteKey(endpoints);
                BlockiverseServerBookmarkStore.Remember("old.example.test", useTls: true);
                var old = BlockiverseReconnectIdentity.ForServer("OLD.example.test", 7777, true);
                Assert.That(old.secret == legacy, Is.True);
                Assert.That(BlockiverseReconnectIdentity.ForServer("old.example.test", 7777, false).secret != legacy, Is.True);
                var next = BlockiverseReconnectIdentity.ForServer("new.example.test", 7777, true);
                Assert.That(next.playerId, Is.EqualTo(old.playerId));
                Assert.That(next.secret == legacy, Is.False);
                Assert.That(WorldSavePlayerInventory.TryCreateReconnectKey(next.playerId, next.secret, out _), Is.True);
                BlockiverseServerBookmarkStore.Remember("new.example.test", useTls: true);
                Assert.That(BlockiverseReconnectIdentity.ForServer("NEW.example.test", 7777, true).secret == next.secret, Is.True);
                Assert.That(BlockiverseReconnectIdentity.ForServer("new.example.test.", 7777, true).secret != next.secret, Is.True);
                Assert.That(BlockiverseReconnectIdentity.ForServer("new.example.test", 7777, false).secret != next.secret, Is.True);
                Assert.That(BlockiverseReconnectIdentity.ForServer("new.example.test", 7778, true).secret != next.secret, Is.True);
                Assert.That(BlockiverseReconnectIdentity.ForServer("other.example.test", 7777, true).secret != next.secret, Is.True);
                Assert.That(BlockiverseReconnectIdentity.ForServer("::1", 7777, false).secret ==
                    BlockiverseReconnectIdentity.ForServer("0:0:0:0:0:0:0:1", 7777, false).secret, Is.True);
                BlockiversePlayerStorage.SetString(rootKey, "invalid");
                Assert.Throws<System.FormatException>(() => BlockiverseReconnectIdentity.ForServer("new.example.test", 7777, true));
            }
            finally
            {
                Restore(endpoints, oldEndpoints);
                Restore(prior, original);
                Restore(rootKey, oldRoot);
                Restore(player, oldPlayer);
            }

            static void Restore(string key, string previous)
            {
                if (string.IsNullOrEmpty(previous))
                    BlockiversePlayerStorage.DeleteKey(key);
                else
                    BlockiversePlayerStorage.SetString(key, previous);
            }
        }

        [Test]
        public void ABookmarkReplacedOnDiskCannotRedirectAVisibleRow()
        {
            BlockiverseServerBookmarkStore.Remember("10.0.0.1:7777");
            controller.RefreshBookmarkList();
            var field = root.Q<TextField>("bv-lan-address");
            string before = field.value;
            BlockiverseServerBookmarkStore.Remember("10.0.0.2:7777");
            controller.JoinRememberedServer(0);
            Assert.That(field.value, Is.EqualTo(before));
            controller.RefreshBookmarkList();
            controller.JoinRememberedServer(0);
            Assert.That(field.value, Is.EqualTo("10.0.0.2:7777"));
        }

        [Test]
        public void JoinRememberedServerRejectsAnInvalidIndexWithoutThrowing()
        {
            controller.RefreshBookmarkList();

            Assert.DoesNotThrow(() => controller.JoinRememberedServer(0));
            Assert.DoesNotThrow(() => controller.JoinRememberedServer(-1));
        }

        // The row wiring uses the discovery slots' exact-subscription bookkeeping; the balance
        // invariant is what proves a re-attach cannot leave a row firing twice per tap.
        [Test]
        public void ReattachKeepsTheCallbackBalanceAtOne()
        {
            BlockiverseServerBookmarkStore.Remember("10.0.0.1:7777");

            controller.AttachForTest(root);
            controller.AttachForTest(root);

            Assert.That(controller.CallbackRegistrationBalance, Is.EqualTo(1));
        }

        [Test]
        public void InvalidBookmarksAreSkippedAndPreviouslySavedDuplicatesKeepTheMostRecentEntry()
        {
            File.WriteAllText(bookmarkFilePath,
                @"{""servers"":[null,{""address"":""host/a""},{""address"":""HOST"",""nickname"":""new""},{""address"":""host""}]}");
            BlockiverseServerBookmarkStore.Remember("room@host");
            var bookmarks = BlockiverseServerBookmarkStore.Load();
            Assert.That(bookmarks.Count, Is.EqualTo(1));
            Assert.That(bookmarks[0].nickname, Is.EqualTo("new"));
        }

        [Test]
        public void DisablingRoomPasswordsClearsAllRowsPreservesTrustAndBlocksNewSecrets()
        {
            bool previous = BlockiverseServerBookmarkStore.RememberPasswords;
            try
            {
                Assert.That(BlockiverseServerBookmarkStore.TrySetRememberPasswords(true), Is.True);
                for (int i = 0; i < BlockiverseServerBookmarkStore.MaxBookmarks; i++)
                    BlockiverseServerBookmarkStore.Remember($"room{i}.local", $"Room {i}", "fixture",
                        useTls: true, tlsServerName: "host.local", tlsPinnedCaPem: "stored-pin");
                Assert.That(File.ReadAllText(bookmarkFilePath), Does.Contain("fixture"));
                Assert.That(BlockiverseServerBookmarkStore.TrySetRememberPasswords(false), Is.True);
                Assert.That(File.ReadAllText(bookmarkFilePath), Does.Not.Contain("fixture"));
                Assert.That(BlockiverseServerBookmarkStore.Load().Count, Is.EqualTo(BlockiverseServerBookmarkStore.MaxBookmarks));
                var oldest = BlockiverseServerBookmarkStore.Find("room0.local");
                Assert.That(oldest.secret, Is.Empty);
                Assert.That(oldest.nickname, Is.EqualTo("Room 0"));
                Assert.That(oldest.useTls, Is.True);
                Assert.That(oldest.tlsServerName, Is.EqualTo("host.local"));
                Assert.That(oldest.tlsPinnedCaPem, Is.EqualTo("stored-pin"));
                BlockiverseServerBookmarkStore.Remember("room0.local", secret: "another-key");
                Assert.That(File.ReadAllText(bookmarkFilePath), Does.Not.Contain("another-key"));
                Assert.That(BlockiverseServerBookmarkStore.TrySetRememberPasswords(true), Is.True);
                Assert.That(BlockiverseServerBookmarkStore.Find("room0.local").secret, Is.Empty);
            }
            finally
            {
                BlockiverseServerBookmarkStore.TrySetRememberPasswords(previous);
            }
        }

        [Test]
        public void OversizedBookmarkFileIsNotOverwrittenAfterAFailedRead()
        {
            const int size = 1024 * 1024 + 1;
            File.WriteAllBytes(bookmarkFilePath, new byte[size]);
            Assert.That(BlockiverseServerBookmarkStore.Load(), Is.Empty);
            bool original = BlockiverseServerBookmarkStore.RememberPasswords;
            Assert.That(BlockiverseServerBookmarkStore.TrySetRememberPasswords(false), Is.False);
            Assert.That(BlockiverseServerBookmarkStore.RememberPasswords, Is.EqualTo(original));
            BlockiverseServerBookmarkStore.Remember("world.local");
            Assert.That(new FileInfo(bookmarkFilePath).Length, Is.EqualTo(size));
        }
    }
}
