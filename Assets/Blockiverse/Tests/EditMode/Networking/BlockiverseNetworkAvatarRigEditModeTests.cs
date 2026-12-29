using System.Linq;
using System.Reflection;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class BlockiverseNetworkAvatarRigEditModeTests
    {
        GameObject avatarObject;

        [TearDown]
        public void TearDown()
        {
            if (avatarObject != null)
                Object.DestroyImmediate(avatarObject);
        }

        [Test]
        public void MissingMetaAvatarUsesFallbackProxyAnchorsWithoutRenderingFirstPersonGeometry()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            avatarRig.SetMetaAvatarAvailable(false);

            Assert.That(avatarRig.IsUsingFallbackProxy, Is.True);
            Assert.That(avatarRig.FallbackRoot, Is.Not.Null);
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.True);
            Assert.That(avatarRig.HeadAnchor, Is.Not.Null);
            Assert.That(avatarRig.LeftHandAnchor, Is.Not.Null);
            Assert.That(avatarRig.RightHandAnchor, Is.Not.Null);
            Renderer[] renderers = avatarRig.FallbackRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(renderers, Has.Length.EqualTo(2), "A local rig only needs its two hands.");
            Assert.That(renderers, Has.All.Matches<Renderer>(renderer => !renderer.enabled));
        }

        [Test]
        public void FirstPersonFallbackProxyRendersHandsOnly()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            avatarRig.ConfigureFirstPersonFallbackVisuals(true);
            avatarRig.SetMetaAvatarAvailable(false);

            Assert.That(avatarRig.IsUsingFallbackProxy, Is.True);
            Renderer[] renderers = avatarRig.FallbackRoot.GetComponentsInChildren<Renderer>(includeInactive: true);

            Assert.That(renderers, Has.Some.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Left Hand" && renderer.enabled));
            Assert.That(renderers, Has.Some.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Right Hand" && renderer.enabled));
            Assert.That(renderers, Has.None.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Head" && renderer.enabled));
            Assert.That(renderers, Has.None.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Body" && renderer.enabled));
        }

        [Test]
        public void SwitchingAvatarModesPreservesTrackedPoseWithoutRebuildingHands()
        {
            BlockiverseNetworkAvatarRig rig = CreateAvatarRig();
            Pose hand = new(new Vector3(.56f, 1.53f, .12f), Quaternion.Euler(0, 0, 33));
            rig.SetLocalRigPose(new Pose(Vector3.up * 1.7f, Quaternion.identity), Pose.identity, hand);
            Transform anchor = rig.RightHandAnchor;
            rig.SetMetaAvatarAvailable(true);
            rig.SetMetaAvatarAvailable(false);
            Assert.That(rig.RightHandAnchor, Is.SameAs(anchor));
            Assert.That(anchor.localPosition, Is.EqualTo(hand.position));
            Assert.That(rig.TrackedBody.RightHand.LocalPosition, Is.EqualTo(hand.position));
        }

        [Test]
        public void OnlyTheShadowBodyCastsAndItCastsShadowsOnly()
        {
            // Third and FINAL revision of the shadow contract, each for a reason that expired:
            //   1. No shadow at all — a player was two floating hands, and a body shadow beside
            //      disembodied hands read as a bug.
            //   2. Everything casts (Eric, 2026-08-24, first ruling) — full-body Meta avatars
            //      made a shadowless player the odd one out.
            //   3. THIS: a dedicated articulated block body casts, and nothing else does (Eric,
            //      2026-08-24, second ruling). The Meta avatar cannot cast (no ShadowCaster pass
            //      in its shaders), so a visible-proxy shadow appeared and vanished with avatar
            //      state; splitting "what you see" from "what casts" gives every mode the same
            //      full-body silhouette, always.
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            avatarRig.ConfigureFirstPersonFallbackVisuals(true);
            avatarRig.SetMetaAvatarAvailable(false);

            Renderer[] visualRenderers = avatarRig.FallbackRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(visualRenderers, Is.Not.Empty, "Fixture guard: the proxy should have renderers.");
            Assert.That(
                visualRenderers,
                Has.All.Matches<Renderer>(renderer => renderer.shadowCastingMode == ShadowCastingMode.Off),
                "Visible proxy parts must never cast — a second caster over the shadow body would "
                + "double the silhouette and re-tie the shadow to which body is on screen.");

            Assert.That(avatarRig.ShadowBodyRoot, Is.Not.Null, "The shadow body must exist alongside the proxy.");
            Renderer[] shadowRenderers = avatarRig.ShadowBodyRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(shadowRenderers, Has.Length.EqualTo(10),
                "Head, torso, four arm segments, two hands, two legs.");
            Assert.That(
                shadowRenderers,
                Has.All.Matches<Renderer>(renderer =>
                    renderer.enabled && renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly),
                "Every shadow part must be enabled and shadow-only: enabled so the engine reaches "
                + "it, shadow-only so the player never sees the block body inside their avatar.");
        }

        [Test]
        public void EveryPlayerGetsTheSameWarmHandColour()
        {
            // This replaces an owner/remote colour test. The split existed to tell your hands from
            // someone else's, which it never actually did -- your own hands are always the pair
            // attached to your view -- and the owner half was a blue that did not read as a hand.
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            avatarRig.ConfigureFirstPersonFallbackVisuals(true);
            avatarRig.SetMetaAvatarAvailable(false);

            Assert.That(
                typeof(BlockiverseNetworkAvatarRig).GetField(
                    "remoteFallbackColor", BindingFlags.Instance | BindingFlags.NonPublic),
                Is.Null,
                "The second colour should be removed, not left as a dead serialized field.");

            Renderer handRenderer = avatarRig.FallbackRoot
                .GetComponentsInChildren<Renderer>(includeInactive: true)
                .First(renderer => renderer.transform.name == "Fallback Left Hand");

            Color rendered = handRenderer.sharedMaterial.color;
            Assert.That(rendered.r, Is.GreaterThan(rendered.b), "Hands should read warm.");
            var material = handRenderer.sharedMaterial;
            Assert.That(material.shader.name, Is.EqualTo("Blockiverse/Tracked Lit"));
            Assert.That(material.IsKeywordEnabled("_EMISSION"), Is.True);
            Assert.That(material.FindPass("ForwardLit"), Is.GreaterThanOrEqualTo(0));
            Assert.That(material.FindPass("ShadowCaster"), Is.GreaterThanOrEqualTo(0));
            Assert.That(material.FindPass("DepthOnly"), Is.GreaterThanOrEqualTo(0));
            foreach (var part in avatarRig.ShadowBodyRoot.GetComponentsInChildren<Renderer>(true))
                Assert.That(part.sharedMaterial, Is.SameAs(material));
        }

        [Test]
        public void FirstPersonFallbackHandsCanBeSuppressedWhileSystemKeyboardIsVisible()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            MethodInfo suppressMethod = typeof(BlockiverseNetworkAvatarRig).GetMethod(
                "SetFirstPersonFallbackVisualsSuppressed",
                BindingFlags.Instance | BindingFlags.Public);

            Assert.That(suppressMethod, Is.Not.Null,
                "The local fallback hand proxy needs an explicit suppression switch for system keyboard entry.");

            avatarRig.ConfigureFirstPersonFallbackVisuals(true);
            avatarRig.SetMetaAvatarAvailable(false);

            suppressMethod.Invoke(avatarRig, new object[] { true });

            Renderer[] renderers = avatarRig.FallbackRoot.GetComponentsInChildren<Renderer>(includeInactive: true);
            Assert.That(renderers, Has.None.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Left Hand" && renderer.enabled));
            Assert.That(renderers, Has.None.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Right Hand" && renderer.enabled));
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.True,
                "Keyboard suppression should hide local hand renderers without disabling the fallback proxy object.");

            suppressMethod.Invoke(avatarRig, new object[] { false });

            Assert.That(renderers, Has.Some.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Left Hand" && renderer.enabled));
            Assert.That(renderers, Has.Some.Matches<Renderer>(renderer =>
                renderer.transform.name == "Fallback Right Hand" && renderer.enabled));
        }

        [Test]
        public void AvailableMetaAvatarHidesTheProxyWhileTheShadowBodyKeepsCasting()
        {
            // The defect this guards: Eric watched his block hands' shadow vanish the moment his
            // Meta avatar finished loading, because hiding the proxy removed the only caster and
            // the avatar's shaders have no ShadowCaster pass to replace it. The shadow body is a
            // separate rig, so the proxy can be FULLY deactivated again (its pre-shadow-work
            // contract) without the player losing their shadow.
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            avatarRig.SetMetaAvatarAvailable(true);

            Assert.That(avatarRig.IsUsingFallbackProxy, Is.False);
            Assert.That(avatarRig.FallbackRenderersVisible, Is.False);
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.False,
                "With a dedicated shadow rig there is no reason to keep the proxy alive.");

            Assert.That(avatarRig.ShadowBodyRoot, Is.Not.Null);
            Assert.That(avatarRig.ShadowBodyRoot.gameObject.activeSelf, Is.True,
                "The shadow body must survive the avatar taking over — its whole purpose is to "
                + "cast when the avatar cannot.");
        }

        [Test]
        public void StaleStreamSwapsAvailableMetaAvatarBackToFallbackProxy()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            avatarRig.SetMetaAvatarAvailable(true);
            Assert.That(avatarRig.IsUsingFallbackProxy, Is.False);
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.False);

            avatarRig.SetStreamStale(true);

            Assert.That(avatarRig.IsUsingFallbackProxy, Is.True,
                "A stale Meta avatar stream must swap back to the fallback proxy so the remote player stays visible.");
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.True);

            avatarRig.SetStreamStale(false);

            Assert.That(avatarRig.IsUsingFallbackProxy, Is.False);
            Assert.That(avatarRig.FallbackRoot.gameObject.activeSelf, Is.False);
            Assert.That(avatarRig.ShadowBodyRoot.gameObject.activeSelf, Is.True,
                "The shadow body rides through every proxy/avatar swap untouched.");
        }

        [Test]
        public void AvatarPoseRpcsUseUnreliableDelivery()
        {
            MethodInfo submit = typeof(BlockiverseNetworkAvatarRig).GetMethod(
                "SubmitAvatarPoseRpc",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo receive = typeof(BlockiverseNetworkAvatarRig).GetMethod(
                "ReceiveAvatarPoseRpc",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.That(submit, Is.Not.Null);
            Assert.That(receive, Is.Not.Null);

            // Pose is disposable presentation data at 30 Hz: a dropped frame is cheaper than a
            // retransmit, and a retransmitted stale pose is actively worse than none.
            Assert.That(submit.GetCustomAttribute<RpcAttribute>()?.Delivery, Is.EqualTo(RpcDelivery.Unreliable));
            Assert.That(receive.GetCustomAttribute<RpcAttribute>()?.Delivery, Is.EqualTo(RpcDelivery.Unreliable));
            Assert.That(receive.GetCustomAttribute<RpcAttribute>()?.InvokePermission, Is.EqualTo(RpcInvokePermission.Server));

            // The universal-RPC migration must not have quietly widened who can publish a pose:
            // the old [ServerRpc] required ownership by default, the new attribute does not.
            Assert.That(
                submit.GetCustomAttribute<RpcAttribute>()?.InvokePermission,
                Is.EqualTo(RpcInvokePermission.Owner));

            // The SendTo target is consumed by Netcode's ILPP and is not readable through
            // reflection, so the pinned proxy is that the legacy attributes are gone.
            Assert.That(submit.GetCustomAttribute<ServerRpcAttribute>(), Is.Null);
            Assert.That(receive.GetCustomAttribute<ClientRpcAttribute>(), Is.Null);
        }

        [Test]
        public void LocalRigPoseUpdatesFallbackAnchors()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            var headPose = new Pose(new Vector3(0.0f, 1.7f, 0.1f), Quaternion.Euler(0.0f, 30.0f, 0.0f));
            var leftHandPose = new Pose(new Vector3(-0.45f, 1.1f, 0.35f), Quaternion.Euler(5.0f, 0.0f, -10.0f));
            var rightHandPose = new Pose(new Vector3(0.45f, 1.1f, 0.35f), Quaternion.Euler(5.0f, 0.0f, 10.0f));

            avatarRig.SetLocalRigPose(headPose, leftHandPose, rightHandPose);

            Assert.That(avatarRig.HeadAnchor.localPosition, Is.EqualTo(headPose.position));
            Assert.That(avatarRig.LeftHandAnchor.localPosition, Is.EqualTo(leftHandPose.position));
            Assert.That(avatarRig.RightHandAnchor.localPosition, Is.EqualTo(rightHandPose.position));
            Assert.That(avatarRig.HeadAnchor.localRotation.eulerAngles.y, Is.EqualTo(30.0f).Within(0.01f));
        }

        [Test]
        public void LightningSafetyResolvesSyncedHeadAnchorInsteadOfPlayerRoot()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            NetworkObject playerObject = avatarRig.gameObject.AddComponent<NetworkObject>();
            var headPose = new Pose(new Vector3(12.5f, 1.7f, -6.5f), Quaternion.identity);

            avatarRig.SetLocalRigPose(
                headPose,
                new Pose(new Vector3(-0.4f, 1.2f, 0.3f), Quaternion.identity),
                new Pose(new Vector3(0.4f, 1.2f, 0.3f), Quaternion.identity));

            Assert.That(
                BlockiverseNetworkAvatarRig.TryResolvePlayerHeadWorldPosition(playerObject, out Vector3 resolvedHead),
                Is.True);
            AssertVector3Approximately(resolvedHead, headPose.position);
            Assert.That(resolvedHead, Is.Not.EqualTo(avatarRig.transform.position));
        }

        [Test]
        public void UnspawnedSinglePlayerRigTracksLocalHeadAndHands()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            GameObject head = CreateTrackingSource("Single Player Head", new Vector3(0.0f, 1.72f, 0.08f));
            GameObject leftHand = CreateTrackingSource("Single Player Left Hand", new Vector3(-0.42f, 1.16f, 0.32f));
            GameObject rightHand = CreateTrackingSource("Single Player Right Hand", new Vector3(0.42f, 1.16f, 0.32f));

            try
            {
                avatarRig.ConfigureTrackingSources(head.transform, leftHand.transform, rightHand.transform);
                avatarRig.RefreshLocalTrackingPose();

                Assert.That(avatarRig.HeadAnchor.localPosition, Is.EqualTo(head.transform.position));
                Assert.That(avatarRig.LeftHandAnchor.localPosition, Is.EqualTo(leftHand.transform.position));
                Assert.That(avatarRig.RightHandAnchor.localPosition, Is.EqualTo(rightHand.transform.position));
            }
            finally
            {
                Object.DestroyImmediate(head);
                Object.DestroyImmediate(leftHand);
                Object.DestroyImmediate(rightHand);
            }
        }

        [Test]
        public void NestedTrackingUsesTheRigUnderTheSceneContainer()
        {
            var avatar = CreateAvatarRig();
            var container = new GameObject("Scene container");
            try
            {
                container.transform.position = new Vector3(30f, 3f, 40f);
                var localRig = CreateTrackingChild(container.transform, "Nested player", new Vector3(4f, 0f, 1f));
                var offset = CreateTrackingChild(localRig, "Camera Offset", Vector3.zero);
                var head = CreateTrackingChild(offset, "Main Camera", new Vector3(.06f, 1.65f, .1f));
                avatar.ConfigureTrackingSources(head, null, null);
                avatar.RefreshLocalTrackingPose();
                AssertVector3Approximately(avatar.transform.position, localRig.position);
                AssertVector3Approximately(avatar.HeadAnchor.localPosition, head.localPosition);
                var localAvatar = localRig.gameObject.AddComponent<BlockiverseNetworkAvatarRig>();
                localAvatar.ConfigureTrackingSources(head, null, null);
                var before = localRig.position;
                localAvatar.RefreshLocalTrackingPose();
                AssertVector3Approximately(localRig.position, before);
                AssertVector3Approximately(localAvatar.HeadAnchor.localPosition, head.localPosition);
            }
            finally
            {
                Object.DestroyImmediate(container);
            }
        }

        [Test]
        public void ParentedTrackingSourcesMoveAvatarRootBeforeLocalAnchorPose()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            GameObject rigRoot = new("XR Tracking Root");
            rigRoot.transform.SetPositionAndRotation(
                new Vector3(2.0f, 0.0f, -3.0f),
                Quaternion.Euler(0.0f, 35.0f, 0.0f));
            Transform cameraOffset = new GameObject("Camera Offset").transform;
            cameraOffset.SetParent(rigRoot.transform, worldPositionStays: false);
            Transform head = CreateTrackingChild(cameraOffset, "Main Camera", new Vector3(0.0f, 1.7f, 0.1f));
            Transform leftHand = CreateTrackingChild(cameraOffset, "Left Controller", new Vector3(-0.45f, 1.16f, 0.28f));
            Transform rightHand = CreateTrackingChild(cameraOffset, "Right Controller", new Vector3(0.45f, 1.16f, 0.28f));

            try
            {
                avatarRig.ConfigureTrackingSources(head, leftHand, rightHand);
                avatarRig.RefreshLocalTrackingPose();

                AssertVector3Approximately(avatarRig.transform.position, rigRoot.transform.position);
                AssertQuaternionYApproximately(avatarRig.transform.rotation, rigRoot.transform.rotation);
                AssertVector3Approximately(avatarRig.HeadAnchor.localPosition, head.localPosition);
                AssertVector3Approximately(avatarRig.LeftHandAnchor.localPosition, leftHand.localPosition);
                AssertVector3Approximately(avatarRig.RightHandAnchor.localPosition, rightHand.localPosition);
            }
            finally
            {
                Object.DestroyImmediate(rigRoot);
            }
        }

        [Test]
        public void HeadOnlyTrackingFallbackFindsSiblingControllersUnderCameraOffset()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            GameObject rigRoot = new("XR Tracking Root");
            rigRoot.transform.SetPositionAndRotation(
                new Vector3(-1.0f, 0.0f, 2.0f),
                Quaternion.Euler(0.0f, -20.0f, 0.0f));
            Transform cameraOffset = new GameObject("Camera Offset").transform;
            cameraOffset.SetParent(rigRoot.transform, worldPositionStays: false);
            Transform head = CreateTrackingChild(cameraOffset, "Main Camera", new Vector3(0.0f, 1.65f, 0.04f));
            Transform leftHand = CreateTrackingChild(cameraOffset, "Left Controller", new Vector3(-0.36f, 1.14f, 0.25f));
            Transform rightHand = CreateTrackingChild(cameraOffset, "Right Controller", new Vector3(0.36f, 1.14f, 0.25f));

            try
            {
                avatarRig.ConfigureTrackingSources(null, head, null, null);
                avatarRig.RefreshLocalTrackingPose();

                AssertVector3Approximately(avatarRig.transform.position, rigRoot.transform.position);
                AssertQuaternionYApproximately(avatarRig.transform.rotation, rigRoot.transform.rotation);
                AssertVector3Approximately(avatarRig.HeadAnchor.localPosition, head.localPosition);
                AssertVector3Approximately(avatarRig.LeftHandAnchor.localPosition, leftHand.localPosition);
                AssertVector3Approximately(avatarRig.RightHandAnchor.localPosition, rightHand.localPosition);
            }
            finally
            {
                Object.DestroyImmediate(rigRoot);
            }
        }

        [Test]
        public void MissingControllerCannotBorrowAnUnrelatedHandAndCanRejoinLocally()
        {
            BlockiverseNetworkAvatarRig avatar = CreateAvatarRig();
            var local = new GameObject("Local Tracking");
            var unrelated = new GameObject("Other Tracking");
            try
            {
                Transform offset = CreateTrackingChild(local.transform, "Camera Offset", Vector3.zero);
                Transform head = CreateTrackingChild(offset, "Main Camera", Vector3.up);
                Transform right = CreateTrackingChild(offset, "Right Controller", new Vector3(.25f, 1.1f, .2f));
                CreateTrackingChild(unrelated.transform, "Left Controller", new Vector3(14f, 8f, 9f));
                avatar.ConfigureTrackingSources(local.transform, head, null, right);
                avatar.RefreshLocalTrackingPose();
                AssertVector3Approximately(avatar.LeftHandAnchor.localPosition,
                    BlockiverseNetworkAvatarRig.AvatarPose.Default.LeftHandLocalPosition);

                Transform left = CreateTrackingChild(offset, "Left Controller", new Vector3(-.25f, 1.2f, .3f));
                avatar.RefreshLocalTrackingPose();
                AssertVector3Approximately(avatar.LeftHandAnchor.localPosition, left.localPosition);
                Object.DestroyImmediate(left.gameObject);
                avatar.RefreshLocalTrackingPose();
                AssertVector3Approximately(avatar.LeftHandAnchor.localPosition,
                    BlockiverseNetworkAvatarRig.AvatarPose.Default.LeftHandLocalPosition);
            }
            finally
            {
                Object.DestroyImmediate(local);
                Object.DestroyImmediate(unrelated);
            }
        }

        [Test]
        public void CompressedPoseRoundTripsWithinVisualTolerance()
        {
            var expected = new BlockiverseNetworkAvatarRig.AvatarPose
            {
                Sequence = 42u,
                RootPosition = new Vector3(191.25f, 96.5f, -37.125f),
                RootRotation = Quaternion.Euler(0.0f, 137.0f, 0.0f),
                HeadLocalPosition = new Vector3(0.02f, 1.63f, 0.05f),
                HeadLocalRotation = Quaternion.Euler(18.0f, -42.0f, 6.0f),
                LeftHandLocalPosition = new Vector3(-0.38f, 1.18f, 0.28f),
                LeftHandLocalRotation = Quaternion.Euler(-70.0f, 12.0f, 95.0f),
                RightHandLocalPosition = new Vector3(0.38f, 1.18f, 0.28f),
                RightHandLocalRotation = Quaternion.Euler(33.0f, 210.0f, -15.0f),
            };

            BlockiverseNetworkAvatarRig.AvatarPose actual = RoundTrip(expected);

            Assert.That(actual.Sequence, Is.EqualTo(expected.Sequence));

            // The root carries world coordinates and is sent at full precision.
            Assert.That(actual.RootPosition, Is.EqualTo(expected.RootPosition));

            // Offsets are 16-bit fixed point over +/-4 m; sub-millimetre is far below what a
            // player can perceive on a remote avatar.
            Assert.That(
                Vector3.Distance(actual.HeadLocalPosition, expected.HeadLocalPosition),
                Is.LessThan(0.001f));
            Assert.That(
                Vector3.Distance(actual.LeftHandLocalPosition, expected.LeftHandLocalPosition),
                Is.LessThan(0.001f));
            Assert.That(
                Vector3.Distance(actual.RightHandLocalPosition, expected.RightHandLocalPosition),
                Is.LessThan(0.001f));

            Assert.That(Quaternion.Angle(actual.RootRotation, expected.RootRotation), Is.LessThan(0.5f));
            Assert.That(Quaternion.Angle(actual.HeadLocalRotation, expected.HeadLocalRotation), Is.LessThan(0.5f));
            Assert.That(Quaternion.Angle(actual.LeftHandLocalRotation, expected.LeftHandLocalRotation), Is.LessThan(0.5f));
            Assert.That(Quaternion.Angle(actual.RightHandLocalRotation, expected.RightHandLocalRotation), Is.LessThan(0.5f));
        }

        [Test]
        public void CompressedPoseIsSubstantiallySmallerThanTheUncompressedLayout()
        {
            var pose = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            var writer = new FastBufferWriter(256, Allocator.Temp);

            try
            {
                writer.WriteNetworkSerializable(pose);

                // 8 uncompressed Vector3/Quaternion fields would be 112 bytes before the sequence.
                Assert.That(writer.Length, Is.LessThan(64));
            }
            finally
            {
                writer.Dispose();
            }
        }

        [Test]
        public void RotationCompressionHandlesEveryDominantComponentAndDegenerateInput()
        {
            // One rotation per dominant quaternion component, so the 2-bit largest-index encoding
            // is exercised in all four branches.
            var rotations = new[]
            {
                Quaternion.identity,
                Quaternion.Euler(90.0f, 0.0f, 0.0f),
                Quaternion.Euler(0.0f, 90.0f, 0.0f),
                Quaternion.Euler(0.0f, 0.0f, 90.0f),
                Quaternion.Euler(179.0f, 0.0f, 0.0f),
                Quaternion.Euler(-120.0f, 47.0f, 88.0f),
            };

            foreach (Quaternion rotation in rotations)
            {
                Quaternion decompressed = BlockiverseNetworkAvatarRig.AvatarPose.DecompressRotation(
                    BlockiverseNetworkAvatarRig.AvatarPose.CompressRotation(rotation));

                Assert.That(
                    Quaternion.Angle(decompressed, rotation),
                    Is.LessThan(0.5f),
                    $"Rotation {rotation.eulerAngles} did not survive compression.");
            }

            // A zero quaternion cannot be normalized; it must fall back to identity rather than
            // producing NaNs that would propagate into a remote avatar's transform.
            Quaternion degenerate = BlockiverseNetworkAvatarRig.AvatarPose.DecompressRotation(
                BlockiverseNetworkAvatarRig.AvatarPose.CompressRotation(new Quaternion(0.0f, 0.0f, 0.0f, 0.0f)));

            Assert.That(float.IsNaN(degenerate.x), Is.False);
            Assert.That(Quaternion.Angle(degenerate, Quaternion.identity), Is.LessThan(0.5f));
        }

        [Test]
        public void InvalidTransformsDoNotPoisonRemotePoseOrSequence()
        {
            var rig = CreateAvatarRig();
            var bad = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            bad.Sequence = 10;
            bad.RootPosition = new Vector3(float.NaN, 0f, 0f);
            rig.ApplyRemotePose(bad);
            Assert.That(rig.HasFreshRemotePose, Is.False);
            bad.RootPosition = Vector3.zero;
            bad.RootRotation = default;
            rig.ApplyRemotePose(bad);
            Assert.That(rig.HasFreshRemotePose, Is.False);
            var valid = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            valid.Sequence = 9;
            rig.ApplyRemotePose(valid);
            Assert.That(rig.HasFreshRemotePose, Is.True);
        }

        [Test]
        public void RemoteReachNeedsAFirstPose()
        {
            var rig = CreateAvatarRig();
            rig.IsSpawnedForTest = true;
            var player = rig.gameObject.AddComponent<NetworkObject>();
            rig.RefreshAvatarMode();
            Assert.That(BlockiverseNetworkAvatarRig.TryResolvePlayerHeadWorldPosition(player, out _), Is.False);
        }

        [Test]
        public void RemoteReachFollowsTheLatestReportedHeadDuringTeleport()
        {
            var rig = CreateAvatarRig();
            rig.IsSpawnedForTest = true;
            var player = rig.gameObject.AddComponent<NetworkObject>();
            rig.RefreshAvatarMode();
            var pose = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            pose.Sequence = 31;
            rig.ApplyRemotePose(pose);
            var destination = pose;
            destination.Sequence++;
            destination.RootPosition = new Vector3(20f, 2f, 15f);
            destination.RootRotation = Quaternion.Euler(0, 90, 0);
            destination.HeadLocalPosition = new Vector3(.55f, 1.62f, .13f);
            rig.ApplyRemotePose(destination);
            rig.ApplyRemotePose(pose);
            Assert.That(BlockiverseNetworkAvatarRig.TryResolvePlayerHeadWorldPosition(player, out var position), Is.True);
            AssertVector3Approximately(position,
                destination.RootPosition + destination.RootRotation * destination.HeadLocalPosition);
            AssertVector3Approximately(rig.HeadAnchor.position, pose.HeadLocalPosition);
        }

        [Test]
        public void StaleRemotePosesAreDroppedAndNewerOnesApplied()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            BlockiverseNetworkAvatarRig.AvatarPose first = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            first.Sequence = 10u;
            first.RootPosition = new Vector3(5.0f, 0.0f, 0.0f);
            avatarRig.ApplyRemotePose(first);

            // Arrived late after overtaking: applying it would snap the remote body backwards.
            BlockiverseNetworkAvatarRig.AvatarPose stale = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            stale.Sequence = 9u;
            stale.RootPosition = new Vector3(-99.0f, 0.0f, 0.0f);
            avatarRig.ApplyRemotePose(stale);

            Assert.That(CurrentTargetPose(avatarRig).RootPosition.x, Is.EqualTo(5.0f).Within(0.001f));

            BlockiverseNetworkAvatarRig.AvatarPose newer = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            newer.Sequence = 11u;
            newer.RootPosition = new Vector3(7.0f, 0.0f, 0.0f);
            avatarRig.ApplyRemotePose(newer);

            Assert.That(CurrentTargetPose(avatarRig).RootPosition.x, Is.EqualTo(7.0f).Within(0.001f));
        }

        [Test]
        public void PoseSequenceComparisonSurvivesTheUnsignedWrap()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            BlockiverseNetworkAvatarRig.AvatarPose beforeWrap = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            beforeWrap.Sequence = uint.MaxValue;
            beforeWrap.RootPosition = new Vector3(1.0f, 0.0f, 0.0f);
            avatarRig.ApplyRemotePose(beforeWrap);

            // A plain '>' would treat this as ancient and stall the avatar for the rest of the
            // session; serial-number arithmetic sees it as the next pose.
            BlockiverseNetworkAvatarRig.AvatarPose afterWrap = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            afterWrap.Sequence = 1u;
            afterWrap.RootPosition = new Vector3(2.0f, 0.0f, 0.0f);
            avatarRig.ApplyRemotePose(afterWrap);

            Assert.That(CurrentTargetPose(avatarRig).RootPosition.x, Is.EqualTo(2.0f).Within(0.001f));
        }

        [Test]
        public void UnsequencedPosesAreAlwaysApplied()
        {
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            BlockiverseNetworkAvatarRig.AvatarPose sequenced = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            sequenced.Sequence = 100u;
            avatarRig.ApplyRemotePose(sequenced);

            // Sequence 0 means "applied directly" (local rig drives, tests), not "oldest pose".
            BlockiverseNetworkAvatarRig.AvatarPose unsequenced = BlockiverseNetworkAvatarRig.AvatarPose.Default;
            unsequenced.RootPosition = new Vector3(3.0f, 0.0f, 0.0f);
            avatarRig.ApplyRemotePose(unsequenced);

            Assert.That(CurrentTargetPose(avatarRig).RootPosition.x, Is.EqualTo(3.0f).Within(0.001f));
        }

        static BlockiverseNetworkAvatarRig.AvatarPose RoundTrip(BlockiverseNetworkAvatarRig.AvatarPose pose)
        {
            var writer = new FastBufferWriter(256, Allocator.Temp);

            try
            {
                writer.WriteNetworkSerializable(pose);
                var reader = new FastBufferReader(writer, Allocator.Temp);

                try
                {
                    reader.ReadNetworkSerializable(out BlockiverseNetworkAvatarRig.AvatarPose result);
                    return result;
                }
                finally
                {
                    reader.Dispose();
                }
            }
            finally
            {
                writer.Dispose();
            }
        }

        static BlockiverseNetworkAvatarRig.AvatarPose CurrentTargetPose(BlockiverseNetworkAvatarRig avatarRig)
        {
            FieldInfo field = typeof(BlockiverseNetworkAvatarRig).GetField(
                "targetRemotePose",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(field, Is.Not.Null, "The remote pose target should remain present.");
            return (BlockiverseNetworkAvatarRig.AvatarPose)field.GetValue(avatarRig);
        }

        BlockiverseNetworkAvatarRig CreateAvatarRig()
        {
            avatarObject = new GameObject("Network Avatar Test");
            return avatarObject.AddComponent<BlockiverseNetworkAvatarRig>();
        }

        static GameObject CreateTrackingSource(string name, Vector3 position)
        {
            GameObject source = new(name);
            source.transform.position = position;
            return source;
        }

        static Transform CreateTrackingChild(Transform parent, string name, Vector3 localPosition)
        {
            Transform child = new GameObject(name).transform;
            child.SetParent(parent, worldPositionStays: false);
            child.localPosition = localPosition;
            return child;
        }

        static void AssertVector3Approximately(Vector3 actual, Vector3 expected)
        {
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(0.001f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(0.001f));
            Assert.That(actual.z, Is.EqualTo(expected.z).Within(0.001f));
        }

        static void AssertQuaternionYApproximately(Quaternion actual, Quaternion expected)
        {
            Assert.That(actual.eulerAngles.y, Is.EqualTo(expected.eulerAngles.y).Within(0.001f));
        }

        [Test]
        public void TheShadowBodyFollowsTheHeadAcrossThePlaySpace()
        {
            // Regression for the pinned-capsule defect: the old single shadow caster sat at a
            // fixed rig-local offset, so physically walking across the guardian left your shadow
            // standing at the play-space origin — detached from the player, worse than no shadow.
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();

            var head = new Pose(new Vector3(2.0f, 1.62f, -1.5f), Quaternion.identity);
            var left = new Pose(new Vector3(1.7f, 1.1f, -1.3f), Quaternion.identity);
            var right = new Pose(new Vector3(2.3f, 1.1f, -1.3f), Quaternion.identity);
            avatarRig.SetLocalRigPose(head, left, right);

            Transform torso = avatarRig.ShadowBodyRoot.Find("Shadow Torso");
            Transform leftLeg = avatarRig.ShadowBodyRoot.Find("Shadow Left Leg");
            Assert.That(torso, Is.Not.Null);
            Assert.That(leftLeg, Is.Not.Null);

            Assert.That(torso.localPosition.x, Is.EqualTo(2.0f).Within(0.001f));
            Assert.That(torso.localPosition.z, Is.EqualTo(-1.5f).Within(0.001f));

            float legBottom = leftLeg.localPosition.y - leftLeg.localScale.y * 0.5f;
            Assert.That(legBottom, Is.EqualTo(0.0f).Within(0.01f),
                "Feet stay on the floor wherever the head roams.");
        }

        [Test]
        public void TheShadowBodyTracksAMovedHeadOnTheNextPose()
        {
            // Not just placed once: the layout must be rebuilt per pose, or walking would smear
            // the shadow behind the player.
            BlockiverseNetworkAvatarRig avatarRig = CreateAvatarRig();
            var hands = new Pose(new Vector3(0.0f, 1.1f, 0.2f), Quaternion.identity);

            avatarRig.SetLocalRigPose(new Pose(new Vector3(0.0f, 1.62f, 0.0f), Quaternion.identity), hands, hands);
            avatarRig.SetLocalRigPose(new Pose(new Vector3(-3.0f, 1.62f, 4.0f), Quaternion.identity), hands, hands);

            Transform torso = avatarRig.ShadowBodyRoot.Find("Shadow Torso");
            Assert.That(torso.localPosition.x, Is.EqualTo(-3.0f).Within(0.001f));
            Assert.That(torso.localPosition.z, Is.EqualTo(4.0f).Within(0.001f));
        }
    }
}
