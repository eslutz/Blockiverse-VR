using System;
using System.IO;
using Blockiverse.Server;
using Blockiverse.Networking;
using UnityEngine;
using Object = UnityEngine.Object;
using NUnit.Framework;

namespace Blockiverse.Tests.Server.EditMode
{
    public sealed class BlockiverseServerAccessControlEditModeTests
    {
        string root;
        BlockiverseServerOptions options;

        [SetUp]
        public void SetUp()
        {
            root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
            options = new BlockiverseServerOptions
            {
                BanlistPath = Path.Combine(root, "ban.txt"),
                AllowlistPath = Path.Combine(root, "allow.txt")
            };
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string path in Directory.GetFiles(root))
                File.Delete(path);
            Directory.Delete(root);
        }

        [Test]
        public void ManualEditsSurviveAdminChangesAndNoStaleRulesSurviveFileRemoval()
        {
            var access = new BlockiverseServerAccessControl(options);
            Assert.That(access.IsAllowed("first"), Is.False);
            File.WriteAllLines(options.AllowlistPath, new[] { "FIRST", "second" });
            Assert.That(access.IsAllowed("first"), Is.True);
            File.WriteAllLines(options.BanlistPath, new[] { "# manual", "second" });
            Assert.That(access.Ban("first"), Is.EqualTo("banned first"));
            Assert.That(access.IsAllowed("FIRST"), Is.False);
            Assert.That(access.IsAllowed("second"), Is.False);
            Assert.That(access.Unban("First"), Is.EqualTo("unbanned First"));
            var restored = new BlockiverseServerAccessControl(options);
            Assert.That(restored.IsAllowed("first"), Is.True);
            Assert.That(restored.IsAllowed("second"), Is.False);
            Assert.That(File.ReadAllLines(options.BanlistPath), Is.EqualTo(new[] { "# manual", "second" }));

            DateTime written = File.GetLastWriteTimeUtc(options.AllowlistPath);
            File.Delete(options.AllowlistPath);
            Assert.That(access.IsAllowed("first"), Is.False);
            File.WriteAllText(options.AllowlistPath, "first");
            File.SetLastWriteTimeUtc(options.AllowlistPath, written);
            Assert.That(access.IsAllowed("first"), Is.True);
        }

        [Test]
        public void FailedBanDoesNotChangeTheInMemoryDecision()
        {
            options.BanlistPath = Path.Combine(root, "missing", "bans");
            var access = new BlockiverseServerAccessControl(options);
            Assert.That(access.Ban("meta:42"), Does.StartWith("could not write"));
            Assert.That(access.IsBanned("meta:42"), Is.False);
            Assert.That(access.Ban("one\ntwo"), Does.StartWith("usage"));
        }

        [Test]
        public void SaveCommandCannotBorrowAnotherSessionsPersistence()
        {
            var owner = new GameObject("Console owner");
            var other = new GameObject("Separate server");
            try
            {
                var bootstrap = owner.AddComponent<BlockiverseDedicatedServerBootstrap>();
                other.AddComponent<MultiplayerWorldPersistence>();
                var console = new BlockiverseServerAdminConsole(bootstrap, options);
                var execute = typeof(BlockiverseServerAdminConsole).GetMethod("Execute",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                Assert.That(execute.Invoke(console, new object[] { "save" }),
                    Is.EqualTo("no persistence component bound to this server"));
            }
            finally
            {
                Object.DestroyImmediate(other);
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void StoppingAnUnboundConsoleNeverUnlinksAFileAtTheConfiguredPath()
        {
            options.AdminSocketPath = Path.Combine(root, "existing.txt");
            File.WriteAllText(options.AdminSocketPath, "keep");
            new BlockiverseServerAdminConsole(null, options).Stop();
            Assert.That(File.ReadAllText(options.AdminSocketPath), Is.EqualTo("keep"));
        }
    }
}
