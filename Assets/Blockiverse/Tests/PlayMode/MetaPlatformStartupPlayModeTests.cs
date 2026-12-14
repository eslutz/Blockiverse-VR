using System;
using System.Collections;
using Blockiverse.Core;
using Blockiverse.MetaPlatform;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class MetaPlatformStartupPlayModeTests
    {
        [UnityTest]
        public IEnumerator LateInitializationRequestsOnlyForTheCurrentBootAndIgnoresCallbacksAfterExit()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            BlockiverseUserAgeCategoryCache.ClearForTests();
            BlockiverseUserAgeCategoryService.ResetForTests();
            bool ready = false;
            var old = new GameObject("Old Boot");
            var current = new GameObject("Current Boot");
            var first = new DelayedClient();
            var second = new DelayedClient();
            try
            {
                Activate(old, first);
                yield return null;
                Activate(current, second);
                yield return null;
                Assert.That(first.Requests + second.Requests, Is.Zero);

                ready = true;
                yield return null;
                yield return null;
                Assert.That(first.Requests, Is.Zero);
                Assert.That(second.Requests, Is.EqualTo(1));
                UnityEngine.Object.Destroy(current);
                yield return null;
                second.Complete(new BlockiverseUserAgeCategoryState(BlockiverseUserAgeCategory.Adult,
                    BlockiverseUserAgeCategorySource.LiveApi, 1, "ok"));
                yield return null;
                Assert.That(first.Requests, Is.Zero);
                Assert.That(BlockiverseUserAgeCategoryService.Current.HasKnownCategory, Is.False);
                Assert.That(BlockiverseMetaPlatformRuntime.CanUseProfile, Is.False);
            }
            finally
            {
                if (current != null)
                    UnityEngine.Object.Destroy(current);
                UnityEngine.Object.Destroy(old);
                BlockiverseUserAgeCategoryCache.ClearForTests();
                BlockiverseUserAgeCategoryService.ResetForTests();
            }

            void Activate(GameObject boot, DelayedClient client)
            {
                boot.SetActive(false);
                var service = boot.AddComponent<BlockiverseUserAgeCategoryService>();
                service.ConfigureForTests(client, () => ready);
                boot.SetActive(true);
            }
        }

        sealed class DelayedClient : IUserAgeCategoryClient
        {
            public int Requests { get; private set; }
            public Action<BlockiverseUserAgeCategoryState> Complete { get; private set; }

            public void Get(Action<BlockiverseUserAgeCategoryState> completed)
            {
                Requests++;
                Complete = completed;
            }
        }
    }
}
