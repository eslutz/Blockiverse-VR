using System.IO;
using Blockiverse.Npc;
using Blockiverse.UI;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    // "Try again" in the Memories page re-reads the vault before anyone reaches
    // for "Forget all". It must never write, reset or open a book it cannot read.
    public sealed class NpcMemoryBookReloadEditModeTests
    {
        sealed class Vault : INpcMemoryVault
        {
            public string saved = "";
            public bool locked;
            public int writes, resets;
            public string Read() => locked ? throw new IOException() : saved;
            public void Write(string json) { writes++; saved = json; }
            public void Reset() { resets++; saved = ""; }
        }

        [Test]
        public void ReloadReopensTheBookOnceTheVaultCanBeReadWithoutChangingIt()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            Assert.That(book.Remember(NpcKind.Nell, "interest", "lantern glass"), Is.True);
            string notes = vault.saved;
            int writes = vault.writes;

            vault.locked = true;
            var locked = new NpcMemoryBook(vault);
            Assert.That(locked.Available, Is.False);
            int revision = locked.Revision;
            Assert.That(locked.Reload(), Is.False);
            Assert.That(locked.Available, Is.False, "A failed read keeps the book closed.");
            Assert.That(locked.Share(NpcKind.Nell), Is.Empty);
            Assert.That(locked.Remember(NpcKind.Nell, "interest", "river stones"), Is.False);
            Assert.That(locked.Revision, Is.EqualTo(revision));

            vault.locked = false;
            Assert.That(locked.Reload(), Is.True);
            Assert.That(locked.Available, Is.True);
            Assert.That(locked.Revision, Is.GreaterThan(revision), "A reopened book invalidates captured turns.");
            Assert.That(locked.Review(NpcKind.Nell), Has.Length.EqualTo(1));
            Assert.That(locked.Review(NpcKind.Nell)[0].value, Is.EqualTo("lantern glass"));
            Assert.That(vault.saved, Is.EqualTo(notes));
            Assert.That(vault.writes, Is.EqualTo(writes));
            Assert.That(vault.resets, Is.Zero);
        }

        [Test]
        public void ReloadNeverAcceptsAnInvalidVault()
        {
            var vault = new Vault { saved = "{\"pages\":[{\"resident\":\"nobody\",\"notes\":[]}]}" };
            var book = new NpcMemoryBook(vault);
            Assert.That(book.Available, Is.False);
            Assert.That(book.Reload(), Is.False);
            Assert.That(book.Available, Is.False);
            Assert.That(vault.writes + vault.resets, Is.Zero);
        }

        [Test]
        public void ReloadOfAnOpenBookChangesNothing()
        {
            var vault = new Vault();
            var book = new NpcMemoryBook(vault);
            int revision = book.Revision;
            vault.locked = true;
            Assert.That(book.Reload(), Is.True);
            Assert.That(book.Available, Is.True);
            Assert.That(book.Revision, Is.EqualTo(revision));
        }
    }
}
