using System;
using System.Collections.Generic;
using Blockiverse.MetaPlatform;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode.MetaPlatform
{
    public sealed class BlockiversePlatformStartupEditModeTests
    {
        readonly List<Action<bool>> core = new();
        readonly List<Action<bool>> checks = new();
        readonly List<string> warnings = new();
        bool ready;
        BlockiversePlatformStartup startup;

        [SetUp]
        public void CreateSession()
        {
            ready = false;
            core.Clear();
            checks.Clear();
            warnings.Clear();
            startup = new BlockiversePlatformStartup(() => ready, core.Add, checks.Add, warnings.Add);
        }

        [Test]
        public void SlowInitializationNeverStartsADuplicateRunnerOrIssuesARequestTooEarly()
        {
            startup.Tick(0);
            startup.Tick(1);
            Assert.That(startup.HasAccessError, Is.False);
            startup.Tick(15);
            Assert.That(startup.HasAccessError, Is.True);
            startup.Tick(90);
            Assert.That(core, Has.Count.EqualTo(1));
            Assert.That(warnings, Has.Count.EqualTo(1));
            Assert.That(checks, Is.Empty);
            Assert.That(startup.IsReady, Is.False);
            Assert.That(startup.IsEntitled, Is.False);
            ready = true;
            startup.Tick(91);
            Assert.That(startup.IsReady, Is.True);
            Assert.That(checks, Has.Count.EqualTo(1));
            core[0](false);
            Assert.That(warnings, Has.Count.EqualTo(1), "An obsolete callback must be inert.");
            checks[0](true);
            checks[0](false);
            startup.Tick(122);
            Assert.That(startup.HasAccessError, Is.False);
            Assert.That(startup.IsEntitled, Is.True);
            Assert.That(checks, Has.Count.EqualTo(1));
        }

        [Test]
        public void CompletedInitializationFailureCanRetryButDoesNotAuthorizeTheProfile()
        {
            startup.Tick(0);
            core[0](false);
            Assert.That(startup.HasAccessError, Is.True);
            startup.Tick(1);
            Assert.That(core, Has.Count.EqualTo(1));
            startup.Tick(15);
            Assert.That(core, Has.Count.EqualTo(2));
            ready = true;
            core[1](true);
            startup.Tick(15.01);
            Assert.That(startup.IsReady, Is.True);
            Assert.That(checks, Has.Count.EqualTo(1));
            checks[0](false);
            checks[0](true);
            Assert.That(startup.IsEntitled, Is.False);
            Assert.That(startup.HasAccessError, Is.True, "A stale success must not remove the notice.");
            startup.Tick(31);
            checks[1](true);
            Assert.That(startup.HasAccessError, Is.False);
            Assert.That(startup.IsEntitled, Is.True);
            Assert.That(core, Has.Count.EqualTo(2));
        }

        [Test]
        public void StaleOrMissingEntitlementResponsesNeverEnableServices()
        {
            ready = true;
            startup.Tick(0);
            startup.Tick(15);
            checks[0](true);
            Assert.That(startup.IsEntitled, Is.False);
            startup.Tick(30);
            startup.Tick(45);
            Assert.That(startup.HasAccessError, Is.True);
            startup.Tick(90);
            Assert.That(checks, Has.Count.EqualTo(3));
            Assert.That(core, Is.Empty);
            Assert.That(warnings, Has.Count.EqualTo(3));
            foreach (var reply in checks)
                reply(true);
            Assert.That(startup.IsEntitled, Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ErrorsAreBoundedAndPrivate(bool configured)
        {
            int requests = 0;
            void Fail(Action<bool> completed)
            {
                requests++;
                throw new InvalidOperationException("sensitive platform response");
            }
            startup = new BlockiversePlatformStartup(() => configured, Fail, Fail, warnings.Add);
            for (int tick = 0; tick <= 120; tick++)
                startup.Tick(tick);
            Assert.That(requests, Is.EqualTo(3));
            Assert.That(warnings, Has.Count.EqualTo(3));
            foreach (var warning in warnings)
            {
                Assert.That(warning, Does.Contain(nameof(InvalidOperationException)));
                Assert.That(warning, Does.Not.Contain("sensitive"));
            }
            Assert.That(startup.IsEntitled, Is.False);
        }
    }
}
