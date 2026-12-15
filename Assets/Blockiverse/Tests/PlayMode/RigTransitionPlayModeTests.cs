using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class RigTransitionPlayModeTests
    {
        GameObject rig;
        GameObject other;
        GameObject floor;
        CanvasGroup overlay;
        float previousTimeScale;

        [SetUp]
        public void SetUp()
        {
            previousTimeScale = Time.timeScale;
            rig = new GameObject("Player");
            rig.AddComponent<BlockiversePlayerRigAnchor>();
            other = new GameObject("Observer");
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = previousTimeScale;
            if (floor != null)
                Object.DestroyImmediate(floor);
            if (rig != null)
                Object.DestroyImmediate(rig);
            if (other != null)
                Object.DestroyImmediate(other);
            if (overlay != null)
                Object.DestroyImmediate(overlay.gameObject);
        }

        [Test]
        public void AnUnrelatedCameraBelowTheFloorDoesNotTeleportThePlayer()
        {
            floor = new GameObject("Floor");
            var safety = floor.AddComponent<BlockiverseVoidSafetyFloor>();
            safety.Configure(new WorldBounds(16, 16, 16), recoverySpawnPosition: new BlockPosition(4, 5, 6));
            other.tag = "MainCamera";
            other.AddComponent<Camera>();
            other.transform.position = Vector3.down * 20;
            Assert.That(safety.TryRecoverRigIfBelowFloor(), Is.False);
            Assert.That(rig.transform.position, Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void ATemporaryPlayerBelowTheFloorCannotRelocateTheRestoredPlayer()
        {
            floor = new GameObject("Floor");
            var safety = floor.AddComponent<BlockiverseVoidSafetyFloor>();
            safety.Configure(new WorldBounds(16, 16, 16), recoverySpawnPosition: new BlockPosition(4, 5, 6));
            other.AddComponent<BlockiversePlayerRigAnchor>();
            Assert.That(safety.TryRecoverRigIfBelowFloor(), Is.False);
            other.SetActive(false);
            other.transform.position = Vector3.down * 20;
            Assert.That(BlockiversePlayerRigAnchor.TryGetRigTransform(out var active), Is.True);
            Assert.That(active, Is.EqualTo(rig.transform));
            Assert.That(safety.TryRecoverRigIfBelowFloor(), Is.False);
            rig.transform.position = Vector3.down * 20;
            Assert.That(safety.TryRecoverRigIfBelowFloor(), Is.True);
            Assert.That(rig.transform.position, Is.EqualTo(new Vector3(4.5f, 5, 6.5f)));
        }

        [Test]
        public void TransitionsNeverBorrowAnotherPlayersFade()
        {
            var transition = other.AddComponent<BlockiverseComfortTransition>();
            bool started = BlockiverseComfortTransition.TryMoveRigWithComfort(rig.transform, Vector3.up, 70f);
            overlay = transition.FadeGroup;
            Assert.That(started, Is.False);
            Assert.That(transition.IsTransitioning, Is.False);
        }

        [UnityTest]
        public IEnumerator DisablingMidFadeCancelsTheMoveAndRemovesTheBlackOverlay()
        {
            var transition = rig.AddComponent<BlockiverseComfortTransition>();
            transition.Configure(null, 0.35f, 0);
            transition.MoveRig(rig.transform, Vector3.one, 50);
            overlay = transition.FadeGroup;
            Assert.That(transition.IsTransitioning && overlay.gameObject.activeSelf, Is.True);
            transition.enabled = false;
            Assert.That(transition.IsTransitioning, Is.False);
            Assert.That(overlay.gameObject.activeSelf, Is.False);
            Assert.That(overlay.alpha, Is.Zero);
            yield return null;
            Assert.That(rig.transform.position, Is.EqualTo(Vector3.zero));
            transition.enabled = true;
            Object.Destroy(transition);
            yield return null;
            yield return null;
            Assert.That(overlay == null, Is.True, "The runtime-created canvas outlived its owner.");
        }

        [UnityTest]
        public IEnumerator LatestDestinationWinsDuringPauseAndTheAssignedOverlaySurvives()
        {
            var transition = rig.AddComponent<BlockiverseComfortTransition>();
            overlay = other.AddComponent<CanvasGroup>();
            overlay.alpha = 0;
            Time.timeScale = 0;
            transition.Configure(overlay, 0.05f, 0.02f);
            transition.MoveRig(rig.transform, Vector3.forward, 40);
            transition.MoveRig(rig.transform, Vector3.right, 70);
            float until = Time.realtimeSinceStartup + 3f;
            while (transition.IsTransitioning && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(transition.IsTransitioning, Is.False);
            Assert.That(rig.transform.position, Is.EqualTo(Vector3.right));
            Assert.That(rig.transform.eulerAngles.y, Is.EqualTo(70).Within(0.01f));
            Assert.That(overlay.alpha, Is.Zero);
            Assert.That(overlay.gameObject.activeSelf, Is.False);
            Object.Destroy(transition);
            yield return null;
            yield return null;
            Assert.That(overlay != null, Is.True, "A caller-owned canvas must not be destroyed.");
        }

        [UnityTest]
        public IEnumerator FadeTargetsItsOwnCameraBeyondTheNearClipPlane()
        {
            other.tag = "MainCamera";
            other.AddComponent<Camera>();
            var head = new GameObject("Head");
            head.transform.SetParent(rig.transform, false);
            var playerCamera = head.AddComponent<Camera>();
            playerCamera.nearClipPlane = 0.18f;
            var transition = rig.AddComponent<BlockiverseComfortTransition>();
            transition.MoveRig(rig.transform, Vector3.one, 50);
            overlay = transition.FadeGroup;
            var canvas = overlay.GetComponent<Canvas>();
            Assert.That(canvas.worldCamera, Is.EqualTo(playerCamera));
            Assert.That(canvas.planeDistance, Is.GreaterThan(playerCamera.nearClipPlane));
            Assert.That(overlay.blocksRaycasts, Is.False);
            Object.Destroy(overlay.gameObject);
            yield return null;
            yield return null;
            float until = Time.realtimeSinceStartup + 1f;
            while (transition.IsTransitioning && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(transition.IsTransitioning, Is.False);
            Assert.That(rig.transform.position, Is.EqualTo(Vector3.one));
        }
    }
}
