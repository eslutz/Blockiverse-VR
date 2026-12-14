using System;
using Blockiverse.Networking;
using NUnit.Framework;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class QuestInvitesTests : IQuestInvitePlatform
    {
        public bool Eligible { get; private set; }
        Action<bool> published;
        int panels, clears;
        QuestInvites invites;
        IQuestInvitePlatform prior;
        string lobby;

        public void Poll(QuestInvites target) { }
        public void Publish(string id, Action<bool> complete) { lobby = id; published = complete; }
        public void Panel(Action<bool> complete) { panels++; complete(true); }
        public void Clear() => clears++;

        [SetUp]
        public void Begin()
        {
            prior = QuestInvites.Platform;
            QuestInvites.Platform = this;
            panels = clears = 0;
            Eligible = true;
            invites = new QuestInvites();
            invites.Tick(true, 0);
            invites.Invite(1);
        }

        [TearDown]
        public void End() => QuestInvites.Platform = prior;

        [Test]
        public void PublishBeforePanelAndRevokeWhenFull()
        {
            Assert.AreEqual(0, panels);
            published(true);
            Assert.AreEqual(1, panels);
            Assert.AreEqual(lobby, invites.Lobby);
            invites.Tick(false, 2);
            Assert.IsNull(invites.Lobby);
            Assert.AreEqual(1, clears);
            string old = lobby;
            invites.Tick(true, 3);
            invites.Invite(4);
            Assert.AreNotEqual(old, lobby);
        }

        [Test]
        public void LateSuccessAfterPauseCannotLaunch()
        {
            invites.Suspend(true);
            published(true);
            Assert.AreEqual(0, panels);
            Assert.IsNull(invites.Lobby);
        }

        [Test]
        public void FailedSetAndTimeoutNeverOpenPanel()
        {
            published(false);
            Assert.IsTrue(invites.Failed);
            invites.Invite(2);
            invites.Tick(true, 33);
            published(true);
            Assert.AreEqual(0, panels);
            Assert.IsFalse(invites.Busy);
        }

        [Test]
        public void OnlyFreshUnambiguousSignedMatchCanJoin()
        {
            var bytes = BlockiverseLanDiscoveryBeacon.Encode(7777, 1, 2, "Host", "code", lobby);
            Assert.IsFalse(BlockiverseLanDiscoveryBeacon.TryDecode(bytes, "192.168.0.1", "wrong", out _));
            Assert.IsTrue(BlockiverseLanDiscoveryBeacon.TryDecode(bytes, "192.168.0.1", "code", out var host));
            invites.Receive("other", lobby, 0);
            invites.Receive(QuestInvites.Destination, "https://invalid", 0);
            Assert.IsNull(invites.Pending);
            invites.Receive(QuestInvites.Destination, lobby, 1);
            invites.Receive(QuestInvites.Destination, lobby, 50);
            Assert.AreEqual(0, invites.Match(new[] { host }, 60));
            Assert.AreEqual(-1, invites.Match(new[] { host, host }, 60));
            Assert.AreEqual(-1, invites.Match(new[] { host }, 91));
            invites.Receive(QuestInvites.Destination, lobby, 95);
            Assert.AreEqual(0, invites.Match(new[] { host }, 96));
            invites.Dismiss();
            invites.Receive(QuestInvites.Destination, lobby, 97);
            Assert.IsNull(invites.Pending);
            invites.Receive(QuestInvites.Destination, lobby, 102);
            Assert.AreEqual(lobby, invites.Pending);
            Eligible = false;
            invites.Tick(true, 103);
            Assert.IsNull(invites.Pending);
            Assert.IsFalse(invites.CanHost);
        }
    }
}
