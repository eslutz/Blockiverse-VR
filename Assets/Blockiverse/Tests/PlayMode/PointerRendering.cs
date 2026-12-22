using Blockiverse.Core;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

namespace Blockiverse.Tests.PlayMode
{
    internal static class PointerRendering
    {
        // Batch-mode cameras render manually and can skip Application.onBeforeRender.
        // Exercise XRI's registered callback without supplying line geometry from the test.
        static readonly System.Reflection.MethodInfo beforeRender =
            typeof(XRInteractorLineVisual).GetMethod("OnBeforeRenderLineVisual",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        internal static void CheckGuide(XRRayInteractor ray)
        {
            var visual = ray.GetComponent<XRInteractorLineVisual>();
            var line = ray.GetComponent<LineRenderer>();
            Assert.That(visual, Is.Not.Null);
            Assert.That(line, Is.Not.Null);
            Assert.That(visual.isActiveAndEnabled, Is.True);
            Assert.That(beforeRender, Is.Not.Null, "Check XRI's pre-render callback after a package update.");
            beforeRender.Invoke(visual, null);
            Assert.That(line.enabled && line.useWorldSpace, Is.True);
            Assert.That(line.positionCount, Is.GreaterThanOrEqualTo(2));
            Assert.That(line.widthMultiplier, Is.GreaterThan(0f));
            var pivot = ray.rayOriginTransform != null ? ray.rayOriginTransform : ray.transform;
            var start = line.GetPosition(0);
            var axis = line.GetPosition(line.positionCount - 1) - start;
            Assert.That(Vector3.Distance(pivot.position, start), Is.LessThan(.001f));
            Assert.That(Vector3.Angle(pivot.forward, axis), Is.LessThan(1f));
            float reach = ray.TryGetCurrent3DRaycastHit(out var hit) ? hit.distance : ray.maxRaycastDistance;
            Assert.That(axis.magnitude, Is.EqualTo(Mathf.Min(reach, BlockiverseRayDefaults.PointerLength)).Within(.002f));
        }

        // A transform at the contact point does not prove the player sees a hit.
        // Render a small crop through the project's actual camera pipeline, twice
        // in the same frame. Require both a white centre and a dark silhouette.
        internal static void AssertVisible(Transform observer, GameObject dot, Vector3 point, string sample = null)
        {
            Assert.That(dot, Is.Not.Null);
            Assert.That(dot.activeInHierarchy, Is.True);
            Assert.That(Vector3.Distance(dot.transform.position, point), Is.LessThan(.001f));
            Assert.That(dot.GetComponent<Collider>(), Is.Null);
            var surface = dot.GetComponent<Renderer>();
            Assert.That(surface.enabled, Is.True);
            Assert.That(surface.sharedMaterial.renderQueue, Is.GreaterThanOrEqualTo((int)RenderQueue.Overlay));
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (sample != null && PlayModePreview.Enabled)
            {
                // Keep both controllers in the player view. Isolate them only for the pixel test below.
                var slug = System.Text.RegularExpressions.Regex.Replace(sample, @"[^A-Za-z0-9_-]", "-");
                PlayModePreview.FromEye(dot.name.Split(' ')[0] + "-" + slug, observer, point);
            }
            const int side = 96, mid = side / 2;
            var eye = new GameObject("Reticle visibility test");
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(side, side, 24);
            var pixels = new Texture2D(side, side, TextureFormat.RGB24, false);
            var camera = eye.AddComponent<Camera>();
            // With both controllers on the same target, hiding just one leaves the
            // other dot in the baseline. Isolate this renderer in both samples.
            var peer = GameObject.Find(dot.name == "Left pointer hit" ? "Right pointer hit" : "Left pointer hit")
                ?.GetComponent<Renderer>();
            bool peerEnabled = peer != null && peer.enabled;
            try
            {
                if (peerEnabled) peer.enabled = false;
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                Vector3 toHit = point - observer.position;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = toHit.magnitude + 1;
                camera.orthographic = true;
                camera.orthographicSize = dot.transform.lossyScale.y * 1.5f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.18f, .25f, .25f);
                camera.cullingMask = observer.TryGetComponent<Camera>(out var view) ? view.cullingMask : ~0;
                camera.transform.SetPositionAndRotation(observer.position, Quaternion.LookRotation(toHit, observer.up));
                camera.targetTexture = target;
                var without = Sample(false);
                var withDot = Sample(true);
                int changes = 0, bright = 0, dark = 0;
                for (int y = -16; y <= 16; y++)
                for (int x = -16; x <= 16; x++)
                {
                    int i = (y + mid) * side + x + mid;
                    Color color = withDot[i];
                    if (Mathf.Abs(color.grayscale - without[i].grayscale) > .2f) ++changes;
                    if (x * x + y * y <= 36 && color.grayscale > .8f) ++bright;
                    if (x * x + y * y > 121 && x * x + y * y < 196 && color.grayscale < .31f) ++dark;
                }
                Assert.That(changes > 100 && bright > 70 && dark > 120, Is.True,
                    $"{dot.name} hidden or obscured at {point}. Changed {changes}, bright centre {bright}, dark rim {dark}.");

                Color[] Sample(bool enabled)
                {
                    surface.enabled = enabled;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, side, side), 0, 0);
                    return pixels.GetPixels();
                }
            }
            finally
            {
                surface.enabled = true;
                if (peerEnabled) peer.enabled = true;
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(eye);
            }
        }
    }
}
