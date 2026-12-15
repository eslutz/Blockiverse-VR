using System;
using Blockiverse.Core;
using Blockiverse.MetaPlatform;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode.MetaPlatform
{
    public sealed class BlockiverseUserAgeCategoryServiceEditModeTests
    {
        GameObject serviceObject;

        [SetUp]
        public void SetUp()
        {
            BlockiverseUserAgeCategoryCache.ClearForTests();
            BlockiverseUserAgeCategoryService.ResetForTests();
            serviceObject = new GameObject("Age Category Service Test");
            serviceObject.SetActive(false);
        }

        [TearDown]
        public void TearDown()
        {
            if (serviceObject != null)
                UnityEngine.Object.DestroyImmediate(serviceObject);

            BlockiverseUserAgeCategoryCache.ClearForTests();
            BlockiverseUserAgeCategoryService.ResetForTests();
        }

        [Test]
        public void RefreshRequestsOnlyOncePerSession()
        {
            var fakeClient = new FakeClient(new BlockiverseUserAgeCategoryState(
                BlockiverseUserAgeCategory.Adult,
                BlockiverseUserAgeCategorySource.LiveApi,
                1,
                "ok"));
            BlockiverseUserAgeCategoryService service = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            service.ConfigureForTests(fakeClient);
            serviceObject.SetActive(true);

            service.RefreshOncePerSession();
            service.RefreshOncePerSession();

            Assert.That(fakeClient.CallCount, Is.EqualTo(1));
            Assert.That(BlockiverseUserAgeCategoryService.Current.Category,
                Is.EqualTo(BlockiverseUserAgeCategory.Adult));
        }

        [Test]
        public void ErrorUsesCachedKnownCategory()
        {
            BlockiverseUserAgeCategoryCache.Save(new BlockiverseUserAgeCategoryState(
                BlockiverseUserAgeCategory.Teen,
                BlockiverseUserAgeCategorySource.LiveApi,
                1,
                "ok"));

            BlockiverseUserAgeCategoryService service = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            service.ConfigureForTests(new FakeClient(BlockiverseUserAgeCategoryState.Unknown(
                BlockiverseUserAgeCategorySource.Error,
                "failed")));
            serviceObject.SetActive(true);

            service.RefreshOncePerSession();

            Assert.That(BlockiverseUserAgeCategoryService.Current.Category,
                Is.EqualTo(BlockiverseUserAgeCategory.Teen));
            Assert.That(BlockiverseUserAgeCategoryService.Current.Source,
                Is.EqualTo(BlockiverseUserAgeCategorySource.Cached));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NewBootStartsWithNoProfileAccessAndIgnoresCallbacksFromThePreviousBoot(bool oldCompleted)
        {
            var adult = new BlockiverseUserAgeCategoryState(BlockiverseUserAgeCategory.Adult,
                BlockiverseUserAgeCategorySource.LiveApi, 1, "adult");
            var old = new DeferredClient();
            var service = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            service.ConfigureForTests(old);
            service.RefreshOncePerSession();
            if (oldCompleted)
            {
                old.Callback(adult);
                Assert.That(BlockiverseUserAgeCategoryService.Current, Is.EqualTo(adult));
            }

            var other = new GameObject("New Boot");
            other.SetActive(false);
            try
            {
                var next = new DeferredClient();
                var second = other.AddComponent<BlockiverseUserAgeCategoryService>();
                second.ConfigureForTests(next);
                second.RefreshOncePerSession();
                Assert.That(BlockiverseUserAgeCategoryService.Current.HasKnownCategory, Is.False);
                old.Callback(adult);
                Assert.That(BlockiverseUserAgeCategoryService.Current.HasKnownCategory, Is.False);
                next.Callback(adult);
                Assert.That(BlockiverseUserAgeCategoryService.Current, Is.EqualTo(adult));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(other);
            }
        }

        [Test]
        public void SocialNoticeNeedsBothALiveCategoryAndPlatformEntitlement()
        {
            BlockiverseUserAgeCategoryService.SetCurrentForTests(new BlockiverseUserAgeCategoryState(
                BlockiverseUserAgeCategory.Adult, BlockiverseUserAgeCategorySource.LiveApi, 1, "verified age only"));
            Assert.That(BlockiverseMetaPlatformRuntime.IsEntitled, Is.False);
            Assert.That(BlockiverseMetaSocialPolicy.CanUseMetaSocialFeature, Is.False);
        }

        [Test]
        public void MissingPlatformHookKeepsFallbackIdentity()
        {
            var previous = BlockiverseMetaSocialPolicy.CanUseMetaSocialFeatureCallback;
            try
            {
                BlockiverseMetaSocialPolicy.CanUseMetaSocialFeatureCallback = null;
                Assert.That(BlockiverseMetaSocialPolicy.CanUseMetaSocialFeature, Is.False);
            }
            finally
            {
                BlockiverseMetaSocialPolicy.CanUseMetaSocialFeatureCallback = previous;
            }
        }

        [Test]
        public void LateCallbackDoesNotUpdateANewSessionOrOverrideACompletedResult()
        {
            var delayed = new DeferredClient();
            var service = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            service.ConfigureForTests(delayed);
            service.RefreshOncePerSession();
            var adult = new BlockiverseUserAgeCategoryState(BlockiverseUserAgeCategory.Adult,
                BlockiverseUserAgeCategorySource.LiveApi, 2, "adult");
            var child = new BlockiverseUserAgeCategoryState(BlockiverseUserAgeCategory.Child,
                BlockiverseUserAgeCategorySource.LiveApi, 1, "child");
            delayed.Callback(child);
            delayed.Callback(adult);
            Assert.That(BlockiverseUserAgeCategoryService.Current, Is.EqualTo(child));

            UnityEngine.Object.DestroyImmediate(service);
            BlockiverseUserAgeCategoryService.ResetForTests();
            var second = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            second.ConfigureForTests(delayed);
            second.RefreshOncePerSession();
            UnityEngine.Object.DestroyImmediate(second);
            delayed.Callback(adult);
            Assert.That(BlockiverseUserAgeCategoryService.Current.HasKnownCategory, Is.False);
        }

        [Test]
        public void DelayedPlatformKeepsTheSessionLookupAvailableUntilReady()
        {
            bool ready = false;
            var fakeClient = new FakeClient(new BlockiverseUserAgeCategoryState(BlockiverseUserAgeCategory.Adult,
                BlockiverseUserAgeCategorySource.LiveApi, 1, "ok"));
            var service = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            service.ConfigureForTests(fakeClient, () => ready);
            serviceObject.SetActive(true);
            service.RefreshOncePerSession();
            service.RefreshOncePerSession();
            Assert.That(service.RequestedThisSession, Is.False);
            Assert.That(fakeClient.CallCount, Is.Zero);
            Assert.That(BlockiverseMetaPlatformRuntime.CanUseProfile, Is.False);

            ready = true;
            service.RefreshOncePerSession();
            Assert.That(service.RequestedThisSession, Is.True);
            Assert.That(fakeClient.CallCount, Is.EqualTo(1));
            Assert.That(BlockiverseUserAgeCategoryService.Current.Source, Is.EqualTo(BlockiverseUserAgeCategorySource.LiveApi));
            Assert.That(BlockiverseMetaPlatformRuntime.CanUseProfile, Is.False, "Live age alone is insufficient.");
        }

        [Test]
        public void AnOlderBootWaitingForPlatformCannotReclaimTheLaterBoot()
        {
            bool ready = false;
            var delayed = new DeferredClient();
            var old = serviceObject.AddComponent<BlockiverseUserAgeCategoryService>();
            old.ConfigureForTests(delayed, () => ready);
            serviceObject.SetActive(true);
            old.RefreshOncePerSession();

            var current = new GameObject("New Boot");
            current.SetActive(false);
            try
            {
                var newest = current.AddComponent<BlockiverseUserAgeCategoryService>();
                newest.ConfigureForTests(new FakeClient(new BlockiverseUserAgeCategoryState(BlockiverseUserAgeCategory.Child,
                    BlockiverseUserAgeCategorySource.LiveApi, 1, "ok")));
                current.SetActive(true);
                newest.RefreshOncePerSession();
                ready = true;
                old.RefreshOncePerSession();
                Assert.That(delayed.Callback, Is.Null);
                Assert.That(BlockiverseUserAgeCategoryService.Current.Category, Is.EqualTo(BlockiverseUserAgeCategory.Child));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(current);
            }
        }

        sealed class DeferredClient : IUserAgeCategoryClient
        {
            public Action<BlockiverseUserAgeCategoryState> Callback { get; private set; }
            public void Get(Action<BlockiverseUserAgeCategoryState> completed) => Callback = completed;
        }

        sealed class FakeClient : IUserAgeCategoryClient
        {
            readonly BlockiverseUserAgeCategoryState result;

            public FakeClient(BlockiverseUserAgeCategoryState result)
            {
                this.result = result;
            }

            public int CallCount { get; private set; }

            public void Get(Action<BlockiverseUserAgeCategoryState> completed)
            {
                CallCount++;
                completed(result);
            }
        }
    }
}
