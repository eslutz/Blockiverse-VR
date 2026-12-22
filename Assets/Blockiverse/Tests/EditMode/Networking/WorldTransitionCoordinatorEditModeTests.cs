using System;
using System.Collections;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Blockiverse.Networking;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class WorldTransitionCoordinatorEditModeTests
    {
        [UnityTest]
        public IEnumerator PreparationWaitsForWriterAndOnlyAdoptsOnUnityThread()
        {
            var transition = new WorldTransitionCoordinator();
            var writer = new TaskCompletionSource<bool>();
            int main = Thread.CurrentThread.ManagedThreadId;
            int worker = 0, adopted = 0;
            var run = transition.Run(writer.Task, _ =>
            {
                worker = Thread.CurrentThread.ManagedThreadId;
                return 23;
            }, value =>
            {
                Assert.That(value, Is.EqualTo(23));
                adopted = Thread.CurrentThread.ManagedThreadId;
            }, error => Assert.Fail(error.ToString()));
            Assert.That(run.MoveNext(), Is.True, "Render loading feedback before preparation.");
            Assert.That(run.MoveNext(), Is.True, "An incomplete writer cannot block the editor.");
            Assert.That(worker, Is.Zero);
            writer.SetResult(true);
            while (run.MoveNext()) yield return null;
            Assert.That(worker, Is.Not.EqualTo(main));
            Assert.That(adopted, Is.EqualTo(main));
            Assert.That(transition.Busy, Is.False);
        }

        [UnityTest]
        public IEnumerator ACompletedOlderListingCannotReplaceANewerPickerRefresh()
        {
            var scan = new WorldTransitionCoordinator();
            var writer = new TaskCompletionSource<bool>();
            int shown = 0;
            var old = scan.Run(writer.Task, _ => 1, value => shown = value, error => Assert.Fail(error.ToString()));
            Assert.That(old.MoveNext(), Is.True);
            Assert.That(old.MoveNext(), Is.True);
            var latest = scan.Run(null, _ => 2, value => shown = value, error => Assert.Fail(error.ToString()));
            while (latest.MoveNext()) yield return null;
            writer.SetResult(true);
            Assert.That(old.MoveNext(), Is.False);
            Assert.That(shown, Is.EqualTo(2));
            Assert.That(scan.Busy, Is.False);
        }

        [UnityTest]
        public IEnumerator CancellationAndWriterFailureNeverPublishAWorld()
        {
            var transition = new WorldTransitionCoordinator();
            var writer = new TaskCompletionSource<bool>();
            int adopted = 0;
            Exception failure = null;
            var run = transition.Run(writer.Task, _ => 21, value => adopted = value, error => failure = error);
            Assert.That(run.MoveNext(), Is.True);
            Assert.That(run.MoveNext(), Is.True);
            transition.Cancel();
            writer.SetResult(true);
            Assert.That(run.MoveNext(), Is.False);
            Assert.That(transition.Busy, Is.False);
            Assert.That(adopted, Is.Zero);
            Assert.That(failure, Is.Null);

            var fault = new IOException("Disk full");
            run = transition.Run(Task.FromException(fault), _ => 31, value => adopted = value, error => failure = error);
            while (run.MoveNext()) yield return null;
            Assert.That(adopted, Is.Zero);
            Assert.That(failure, Is.SameAs(fault));
            Assert.That(transition.Busy, Is.False);
        }
    }
}
