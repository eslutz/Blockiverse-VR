using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.Tests.PlayMode
{
    // A world-space document reports worldBound in panel units, where the shipped
    // panel settings put 100 layout pixels in one unit. A half-pixel tolerance on
    // worldBound would therefore allow a 50 pixel error. Measure every layout
    // limit in the pixels of an ancestor instead, including scroll offsets and
    // transforms between the two elements.
    static class PanelLayout
    {
        public static Rect In(VisualElement root, VisualElement element) =>
            element.ChangeCoordinatesTo(root, new Rect(Vector2.zero, element.layout.size));
    }

    // InputTestFixture snapshots the active Input System before a test and
    // restores its callbacks afterwards. Unsubscribe Boot's pose drivers
    // while their original input runtime still owns them. Waiting for the
    // next scene load can restore callbacks pointing at destroyed hands.
    public abstract class BootScenePlayModeFixture
    {
        [UnityTearDown]
        public IEnumerator ReleaseBootPoseDrivers() =>
            BlockiversePlayModeSceneTestUtility.CleanupTrackedPoseDrivers();
    }

    // Loading another scene after Setup would detach the old tracked pose
    // drivers from the replacement runtime. Unsubscribe them from the runtime
    // that registered them on both sides of InputTestFixture's snapshot.
    public abstract class BlockiverseInputPlayModeFixture : InputTestFixture
    {
        readonly System.Collections.Generic.List<string> samples = new();

        // Reuse the game's frame/time envelope without changing the live
        // diagnostics sink. Keep I/O out of movement and rendering samples.
        protected void RecordInput(string channel, string action, System.FormattableString payload)
        {
#if UNITY_EDITOR
            samples.Add(new BlockiverseTraceRecord(BlockiverseTrace.SessionId, Time.realtimeSinceStartupAsDouble,
                Time.frameCount, channel, action, System.FormattableString.Invariant(payload)).ToJsonLine());
#endif
        }

        [SetUp]
        public override void Setup()
        {
            samples.Clear();
            BlockiversePlayModeSceneTestUtility.DisableTrackedPoseDrivers();
            base.Setup();
            BlockiverseRuntimeState.Reset();
        }

        [TearDown]
        public override void TearDown()
        {
            BlockiverseRuntimeState.Reset();
            BlockiversePlayModeSceneTestUtility.DisableTrackedPoseDrivers();
            base.TearDown();
#if UNITY_EDITOR
            if (samples.Count == 0) return;
            var folder = System.IO.Directory.CreateDirectory("TestResults/Unity/Input");
            string file = TestContext.CurrentContext.Test.MethodName + ".jsonl";
            System.IO.File.WriteAllLines(System.IO.Path.Combine(folder.FullName, file), samples);
#endif
        }
    }

    static class BlockiversePlayModeSceneTestUtility
    {
        static int physicsSceneId;

        // Match the mixer's clock. A wall-clock delay can cross the deadline
        // between updates, especially when capture advances by a fixed frame.
        public static IEnumerator AdvanceAudioMix(double seconds)
        {
            double elapsed = 0;
            while (elapsed < seconds)
            {
                yield return null;
                elapsed += Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;
            }
        }

        // Rays and the teleport surfaces on rendered chunks both trigger XRI's persistent
        // fallback. Use scene-owned test services so the next Boot loads a single manager.
        static void EnsureInteractionManager()
        {
            if (Object.FindAnyObjectByType<XRInteractionManager>() == null)
                new GameObject("Scene test manager", typeof(XRInteractionManager));
        }

        public static VoxelWorldRenderer AddTestRenderer(GameObject target)
        {
            EnsureInteractionManager();
            return target.AddComponent<VoxelWorldRenderer>();
        }

        public static XRRayInteractor AddTestRay(GameObject target)
        {
            EnsureInteractionManager();
            if (Object.FindAnyObjectByType<EventSystem>() == null)
                new GameObject("Ray test input", typeof(EventSystem), typeof(XRUIInputModule));
            return target.AddComponent<XRRayInteractor>();
        }

        static IEnumerator PrepareSceneChange()
        {
            BlockiverseRuntimeState.Reset();
            // NGO moves the whole root (including the inventory and world references)
            // to DontDestroyOnLoad. A single-scene load alone leaves the previous test's
            // authority alive. Dispose idle fixtures before the next scene resolves peers.
            foreach (var session in Object.FindObjectsByType<BlockiverseNetworkSession>(FindObjectsInactive.Include))
            {
                if (session.NetworkManager == null || !session.NetworkManager.IsListening)
                    Object.Destroy(session.gameObject);
            }
            yield return CleanupTrackedPoseDrivers();
        }

        public static IEnumerator LoadSceneSingle(string sceneName, bool waitForMovementChoice = false)
        {
            yield return PrepareSceneChange();
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);

            Assert.That(operation, Is.Not.Null);

            while (!operation.isDone)
                yield return null;
            // Ordinary gameplay tests have a movement choice. First-launch tests
            // request the unanswered dialog explicitly and drive both branches.
            if (sceneName == "Boot" && !waitForMovementChoice)
            {
                yield return null;
                var menu = Object.FindAnyObjectByType<Blockiverse.UI.BlockiverseMenuController>();
                if (menu != null && menu.ChoosingMovement) menu.DispatchAction(Blockiverse.UI.MenuActions.ChooseWalk);
            }
        }

        // Boot opens on the title world, where drops, vitals and weather are idle. Go
        // through the real menu when a test depends on a running, saved world.
        public static IEnumerator EnterNewWorld(Blockiverse.UI.BlockiverseMenuController menu,
            Blockiverse.VR.BlockiverseInputRig rig, string name, int seed)
        {
            menu.ShowTitleScreen();
            menu.DispatchAction(Blockiverse.UI.MenuActions.TitleNewWorld);
            yield return null;
            var root = Object.FindAnyObjectByType<Blockiverse.UI.NewWorldScreenController>(FindObjectsInactive.Include).Root;
            root.Q<TextField>("bv-name-field").value = name;
            root.Q<TextField>("bv-seed-field").value = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            menu.DispatchAction(Blockiverse.UI.MenuActions.NewWorldCreate);
            double deadline = Time.realtimeSinceStartupAsDouble + 60;
            var transition = rig.GetComponent<BlockiverseComfortTransition>();
            while ((!BlockiverseRuntimeState.AllowWorldInput || rig.LocomotionSuppressed ||
                    transition != null && transition.IsTransitioning) &&
                   Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(BlockiverseRuntimeState.AllowWorldInput && BlockiverseRuntimeState.WorldRunning, Is.True,
                $"The new world did not reach gameplay from {menu.Router.ActiveScreen.ScreenId}.");
        }

        // Previous Boot or networking tests can leave a complete world, camera and
        // collision geometry active. Keep the runner alive when filtering this fixture alone.
        public static IEnumerator LoadEmptyPhysicsScene()
        {
            yield return PrepareSceneChange();
            Scene sandbox = SceneManager.CreateScene($"Water Physics Sandbox {physicsSceneId++}");
            Assert.That(SceneManager.SetActiveScene(sandbox), Is.True);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene == sandbox || scene.name.StartsWith("InitTestScene", System.StringComparison.Ordinal))
                    continue;
                AsyncOperation unload = SceneManager.UnloadSceneAsync(scene);
                if (unload != null)
                    yield return unload;
            }
        }

        public static IEnumerator CleanupTrackedPoseDrivers()
        {
            BlockiverseRuntimeState.Reset();
            DisableTrackedPoseDrivers();
            yield return null;
            DisableTrackedPoseDrivers();
        }

        internal static void DisableTrackedPoseDrivers()
        {
            foreach (TrackedPoseDriver driver in Object.FindObjectsByType<TrackedPoseDriver>(
                         FindObjectsInactive.Include))
            {
                if (driver != null && driver.enabled)
                    driver.enabled = false;
            }
        }
    }
}
