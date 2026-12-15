#if UNITY_EDITOR_WIN
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.MetaAvatars;
using NUnit.Framework;
using Oculus.Avatar2;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Optional desktop GPU control. Copy only to an isolated PlayMode test assembly.
    // Never requests a platform token, profile or user model.
    public sealed class BlockiverseAvatarGraphicsTests : InputTestFixture
    {
        BlockiverseMetaAvatarEntity local;
        BlockiverseMetaAvatarEntity remote;
        BlockiverseMirrorAvatarView mirror;
        GameObject sdkRoot;
        byte[] buffer = Array.Empty<byte>();
        int framesApplied;
        GameObject rig;
        XRHMD head;
        XRController left;
        XRController right;
        Transform grip;
        Color32[] resting;

        void AddTracking(BlockiverseXriAvatarInputManager input)
        {
            // Drive XRI in the isolated test using the normal head and grip delegate.
            // Use a dedicated set of transforms so editor pose updates cannot overwrite them.
            rig = new GameObject("Local reference poses");
            rig.transform.SetParent(input.TrackingOrigin, false);
            Transform Pose(string name, Vector3 position)
            {
                var t = new GameObject(name).transform;
                t.SetParent(rig.transform, false);
                t.localPosition = position;
                return t;
            }

            head = InputSystem.AddDevice<XRHMD>();
            left = InputSystem.AddDevice<XRController>();
            right = InputSystem.AddDevice<XRController>();
            InputSystem.SetDeviceUsage(left, CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(right, CommonUsages.RightHand);
            foreach (var device in new TrackedDevice[] {head, left, right})
            {
                InputState.Change(device.trackingState, 3);
                Press(device.isTracked);
                device.MakeCurrent();
            }
            InputSystem.Update();
            foreach (var device in new TrackedDevice[] { head, left, right })
                Assert.That(device.enabled && device.isTracked.isPressed && device.trackingState.ReadValue() == 3,
                    Is.True, $"Tracking state for {device.layout}");
            Assert.That(InputSystem.GetDevice<XRHMD>(), Is.SameAs(head));
            Assert.That(XRController.leftHand, Is.SameAs(left));
            Assert.That(XRController.rightHand, Is.SameAs(right));
            grip = Pose("Right", new Vector3(.31f, 1.2f, .34f));
            input.ConfigureSources(rig.transform, Pose("Eye", new Vector3(0, 1.67f, 0)),
                Pose("Left", new Vector3(-.3f, 1.15f, .32f)), grip);
            Assert.That(input.HasUsableTracking, Is.True);
        }

        [UnityTest]
        public IEnumerator BootRendersDefaultModelAndLoopback()
        {
            Assert.That(BlockiversePlayerStorage.Root, Is.Not.EqualTo(Application.persistentDataPath));
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var sdk = Object.FindObjectsByType<OvrAvatarManager>(FindObjectsInactive.Include)
                .Single(x => x.name == MetaHorizonAvatarProvider.SdkManagerObjectName);
            var input = Object.FindAnyObjectByType<BlockiverseXriAvatarInputManager>(FindObjectsInactive.Include);
            Assert.That(input, Is.Not.Null);
            Assert.That(input.TrackingOrigin, Is.Not.Null);
            Assert.That(sdk.ShaderManager, Is.Not.Null);
            sdkRoot = sdk.gameObject;
            Assert.That(sdkRoot.activeSelf, Is.False);
            sdkRoot.SetActive(true);
            yield return WaitFor(() => OvrAvatarManager.initialized, "native manager");
            Assert.That(OvrAvatarManager.Instance, Is.SameAs(sdk));
            Assert.That(AvatarLODManager.hasInstance, Is.True);
            Assert.That(sdk.name, Is.EqualTo(MetaHorizonAvatarProvider.SdkManagerObjectName));
            AddTracking(input);
            Debug.Log($"[AvatarControl] Ready with {SystemInfo.graphicsDeviceType}, " +
                      $"input enabled={input.isActiveAndEnabled}, tracking={input.HasUsableTracking}.");
            local = Spawn("Default local", input.TrackingOrigin, input);
            Assert.That(AvatarLODManager.Instance.firstPersonAvatarLod, Is.SameAs(local.AvatarLOD));
            yield return WaitFor(() => local.IsRenderableReady, "local default model");
            CheckView(local, CAPI.ovrAvatar2EntityViewFlags.FirstPerson);
            local.SetPresentationVisible(true);
            yield return null;
            CheckRenderers(local, true);
            local.SetPresentationVisible(false);
            yield return null;
            CheckRenderers(local, false);
            Assert.That(local.IsRenderableReady, Is.True, "Hidden copy stopped updating");
            local.SetPresentationVisible(true);
            yield return null;
            CheckRenderers(local, true);
            CheckView(local, CAPI.ovrAvatar2EntityViewFlags.FirstPerson);

            int extra = CameraCount();
            mirror = BlockiverseMirrorAvatarView.Create(BlockiverseProject.MirrorAvatarLayerIndex);
            mirror.SetMirrorActive(true);
            var cam = mirror.GetComponentInChildren<Camera>(true);
            Assert.That(CameraCount(), Is.EqualTo(extra + 1));
            mirror.SetMirrorActive(true);
            Assert.That(CameraCount(), Is.EqualTo(extra + 1));
            cam.enabled = true;
            // Isolate the actual first-person meshes in the studio camera. Capture their
            // pixels from the tracked eye, then return both layers and camera to normal.
            var layers = local.GetComponentsInChildren<OvrAvatarRenderable>(true)
                .ToDictionary(p => p.gameObject, p => p.gameObject.layer);
            foreach (var go in layers.Keys)
                go.layer = BlockiverseProject.MirrorAvatarLayerIndex;
            var cameraPosition = cam.transform.position;
            var cameraRotation = cam.transform.rotation;
            cam.transform.SetPositionAndRotation(input.HeadSource.position,
                input.HeadSource.rotation * Quaternion.Euler(43, 0, 0));
            cam.fieldOfView = 96;
            for (int i = 0; i < 25; i++)
                yield return null;
            int hands = Pixels("FirstPerson");
            // This generic entity has no account presenter. Feed the live XRI
            // readiness signal to the SDK visibility switch in the test.
            InputState.Change(left.trackingState, 2);
            Assert.That(input.HasUsableTracking, Is.True, "One tracked grip should still work.");
            Release(right.isTracked);
            InputSystem.Update(); // A UnityTest queues the button event for its next input update.
            Assert.That(left.trackingState.ReadValue(), Is.EqualTo(2));
            Assert.That(right.isTracked.isPressed, Is.False);
            Assert.That(input.HasUsableTracking, Is.False);
            local.SetPresentationVisible(input.HasUsableTracking);
            yield return null;
            yield return null;
            int fallback = Pixels("FirstPersonHidden");
            Assert.That(local.IsRenderableReady, Is.True);
            InputState.Change(left.trackingState, 3);
            Press(right.isTracked);
            InputSystem.Update();
            Assert.That(right.isTracked.isPressed, Is.True);
            Assert.That(input.HasUsableTracking, Is.True);
            local.SetPresentationVisible(input.HasUsableTracking);
            for (int i = 0; i < 25; i++)
                yield return null;
            CheckView(local, CAPI.ovrAvatar2EntityViewFlags.FirstPerson);
            Assert.That(AvatarLODManager.Instance.firstPersonAvatarLod, Is.SameAs(local.AvatarLOD));
            int returned = Pixels("FirstPersonResumed");
            Debug.Log($"[AvatarControl] First-person pixels {hands}/{fallback}/{returned}.");
            Assert.That(hands, Is.InRange(1000, 180000));
            Assert.That(fallback, Is.Zero);
            Assert.That(returned, Is.InRange(1000, 180000));
            foreach (var layer in layers)
                layer.Key.layer = layer.Value;
            cam.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
            cam.fieldOfView = BlockiverseMirrorAvatarView.CameraFieldOfViewDegrees;
            remote = Spawn("Default mirror", mirror.StudioRoot, null);
            remote.transform.localPosition = new Vector3(0f, -.9f, -2.3f);
            Assert.That(remote.InputManager, Is.Null);
            yield return WaitFor(() => remote.IsRenderableReady && framesApplied > 3, "loopback default model");
            CheckView(remote, CAPI.ovrAvatar2EntityViewFlags.ThirdPerson);
            remote.SetPresentationVisible(true);
            for (int i = 0; i < 40; i++)
            {
                StreamFrame();
                yield return null;
            }
            CheckRenderers(remote, true);
            int shown = Pixels("Shown");
            grip.localPosition = new Vector3(.48f, 1.85f, .18f);
            for (int i = 0; i < 50; i++)
            {
                StreamFrame();
                yield return null;
            }
            Assert.That(input.HasUsableTracking, Is.True);
            int raised = Pixels("Raised");
            Assert.That(raised, Is.GreaterThan(1000));
            remote.SetPresentationVisible(false);
            yield return null;
            yield return null;
            int hidden = Pixels("Hidden");
            remote.SetPresentationVisible(true);
            yield return null;
            yield return null;
            int resumed = Pixels("Resumed");
            Debug.Log($"[AvatarControl] {framesApplied} frames applied. Visible pixels {shown}/{hidden}/{resumed}.");
            Assert.That(shown, Is.GreaterThan(1000));
            Assert.That(hidden, Is.Zero);
            Assert.That(resumed, Is.GreaterThan(1000));
            Assert.That(remote.IsRenderableReady, Is.True);
            CheckView(remote, CAPI.ovrAvatar2EntityViewFlags.ThirdPerson);
            mirror.SetMirrorActive(false);
            Assert.That(CameraCount(), Is.EqualTo(extra));
            mirror.SetMirrorActive(true);
            Assert.That(CameraCount(), Is.EqualTo(extra + 1));
            mirror.enabled = false;
            Assert.That(CameraCount(), Is.EqualTo(extra));
            Object.Destroy(local.gameObject);
            yield return null;
            Assert.That(AvatarLODManager.Instance.firstPersonAvatarLod, Is.Null);
        }

        static BlockiverseMetaAvatarEntity Spawn(string label, Transform parent, BlockiverseXriAvatarInputManager input)
        {
            var go = new GameObject(label);
            go.SetActive(false);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var entity = go.AddComponent<BlockiverseMetaAvatarEntity>();
            if (input == null)
                typeof(BlockiverseMetaAvatarEntity).GetProperty("IsMirrorCopy",
                    BindingFlags.Instance | BindingFlags.NonPublic).SetValue(entity, true);
            entity.ConfigurePresentation(input != null ? MetaAvatarPresentationMode.LocalFirstPerson :
                MetaAvatarPresentationMode.RemoteThirdPerson, true);
            entity.SetPresentationVisible(false);
            go.SetActive(true);
            Assert.That(entity.CreateConfiguredEntity(input), Is.True, label);
            return entity;
        }

        static void CheckView(BlockiverseMetaAvatarEntity entity, CAPI.ovrAvatar2EntityViewFlags view)
        {
            Assert.That(entity.PresentationView, Is.EqualTo(view));
            Assert.That(entity.IsRenderableReady, Is.True);
            Assert.That(entity.HasUserAvatarModel, Is.False);
            Assert.That(entity.RequestedUserId, Is.Zero);
        }

        static void CheckRenderers(BlockiverseMetaAvatarEntity entity, bool visible)
        {
            var parts = entity.GetComponentsInChildren<OvrAvatarRenderable>(true);
            Assert.That(parts.Any(p => p.Visible), Is.True);
            Assert.That(parts.Any(p => p.Visible && !p.rendererComponent.forceRenderingOff), Is.EqualTo(visible));
        }

        static int CameraCount() => ((IList)typeof(AvatarLODManager)
            .GetField("extraCameras", BindingFlags.NonPublic | BindingFlags.Instance)
            .GetValue(AvatarLODManager.Instance)).Count;

        void StreamFrame()
        {
            if (!remote.VerifyCanApplyStreaming())
                return;
            uint count = local.RecordStreamData_AutoBuffer(OvrAvatarEntity.StreamLOD.Medium, ref buffer);
            if (count == 0)
                return;
            var data = new byte[count];
            Buffer.BlockCopy(buffer, 0, data, 0, data.Length);
            if (remote.ApplyStreamData(data))
                framesApplied++;
        }

        IEnumerator WaitFor(Func<bool> ready, string step)
        {
            double end = Time.realtimeSinceStartupAsDouble + 25;
            while (!ready() && Time.realtimeSinceStartupAsDouble < end)
            {
                if (remote != null)
                    StreamFrame();
                yield return null;
            }
            Debug.Log($"[AvatarControl] {step} loaded={ready()}, local={Describe(local)}, " +
                      $"mirror={Describe(remote)}, pose frames={framesApplied}");
            Assert.That(ready(), Is.True, step);
        }

        static string Describe(BlockiverseMetaAvatarEntity entity)
        {
            if (entity == null)
                return "none";
            var parts = entity.GetComponentsInChildren<OvrAvatarRenderable>(true);
            return $"{entity.CurrentState} {parts.Length} parts ({parts.Count(p => p.Visible)} visible)";
        }

        int Pixels(string name)
        {
            var source = mirror.Texture;
            var prior = RenderTexture.active;
            var tex = new Texture2D(source.width, source.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = source;
                tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
                tex.Apply();
                var pixels = tex.GetPixels32();
                var path = Path.GetFullPath("TestResults/Unity/AvatarControl");
                Directory.CreateDirectory(path);
                File.WriteAllBytes(Path.Combine(path, name + ".png"), tex.EncodeToPNG());
                Assert.That(pixels.Count(p => p.r > 240 && p.b > 240 && p.g < 20), Is.Zero, "Shader error pixels");
                // Read the unobstructed top corner. The left sleeve can touch pixel
                // zero (bottom left) in the first-person view.
                var background = pixels[^1];
                if (name == "FirstPerson" || name == "FirstPersonResumed")
                {
                    int leftPixels = 0, rightPixels = 0;
                    for (int i = 0; i < pixels.Length; i++)
                    {
                        if (pixels[i].Equals(background))
                            continue;
                        if (i % tex.width < tex.width / 2)
                            leftPixels++;
                        else
                            rightPixels++;
                    }
                    Assert.That(leftPixels, Is.GreaterThan(800));
                    Assert.That(rightPixels, Is.GreaterThan(800));
                }
                if (name == "Shown")
                    resting = pixels;
                if (name == "Raised")
                {
                    int moved = 0;
                    for (int i = 0; i < pixels.Length; i++)
                        if (pixels[i].Equals(background) != resting[i].Equals(resting[^1]))
                            moved++;
                    Debug.Log($"[AvatarControl] Pose change moved {moved} silhouette pixels.");
                    Assert.That(moved, Is.GreaterThan(400));
                }
                return pixels.Count(p => !p.Equals(background));
            }
            finally
            {
                RenderTexture.active = prior;
                Object.Destroy(tex);
            }
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (mirror != null)
                Object.Destroy(mirror.gameObject);
            if (local != null)
                Object.Destroy(local.gameObject);
            yield return null;
            if (rig != null)
                Object.Destroy(rig);
            if (sdkRoot != null)
                Object.Destroy(sdkRoot);
            yield return null;
        }
    }
}
#endif
