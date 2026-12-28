using System.IO;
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

        // Synthetic, parallel eyes with a 64 mm baseline. A UI control is drawn
        // on its UIDocument plane, slightly behind its thin input collider.
        // Check both projections against that plane independently of XRI.
        static readonly float[] eyeOffsets = { -.032f, .032f };

        [System.Serializable]
        struct EyeSample
        {
            public string test, sample, hand, eye, before, after;
            public Vector3 eyePosition, documentPoint, inputPoint, renderedPoint;
            public Vector2 documentPx, inputPx, renderedPx;
            public float offsetMetres, inputRenderMm, inputRenderPx, documentRenderPx;
            public int pairId, changedPixels, brightCentrePixels, darkRimPixels;
        }

        static int captureId;
        static bool ExportCrops => Application.isEditor &&
            (System.Environment.GetEnvironmentVariable("BLOCKIVERSE_POINTER_PREVIEWS") == "1" ||
             System.Environment.GetEnvironmentVariable("UNITY_TEST_DIAGNOSTIC_LOGS") == "1");

        // The visibility crops below follow the contact. Separately measure
        // the untouched camera frusta, with the actual ray intersecting the
        // UI plane. Projecting the front collider point back along its normal
        // can hide a displaced cursor when the hand aims across the panel.
        internal static void AssertWristDepth(Camera observer, XRRayInteractor ray, Transform document,
            GameObject dot, string sample)
        {
            var pivot = ray.rayOriginTransform != null ? ray.rayOriginTransform : ray.transform;
            var aim = new Ray(pivot.position, pivot.forward);
            var plane = new Plane(document.forward, document.position);
            Assert.That(plane.Raycast(aim, out float distance), Is.True, sample);
            var target = aim.GetPoint(distance);
            var rendered = dot.GetComponent<Renderer>().bounds.center;
            Assert.That(Mathf.Abs(plane.GetDistanceToPoint(rendered)), Is.LessThan(.001f), sample);

            // Use the OpenXR eye matrices when the runner is actually
            // presenting stereo. A batch run can have no running display.
            if (observer.stereoEnabled)
            {
                Matrix4x4 Eye(Camera.StereoscopicEye side) =>
                    observer.GetStereoProjectionMatrix(side) * observer.GetStereoViewMatrix(side);
                Compare("runtime", Eye(Camera.StereoscopicEye.Left), Eye(Camera.StereoscopicEye.Right));
            }

            // Cover the eye spacing range, a short lean and head roll, with
            // opposite off-centre frusta. Keep the panel and ray in world space.
            foreach (int sign in new[] { -1, 1 })
            {
                var head = observer.transform;
                var turn = head.rotation * Quaternion.Euler(0, 5 * sign, 4 * sign);
                var middle = head.position + head.rotation * new Vector3(.025f * sign, -.01f, .012f);
                float halfSpacing = sign < 0 ? .029f : .035f;
                Matrix4x4 Eye(int bias)
                {
                    var eye = middle + turn * Vector3.right * (halfSpacing * bias);
                    var pose = Matrix4x4.TRS(eye, turn, new Vector3(1, 1, -1));
                    float shift = bias * .002f;
                    var projection = Matrix4x4.Frustum(-.021f + shift, .021f + shift, -.021f, .022f, .02f, 100f);
                    return projection * pose.inverse;
                }
                Compare(sign < 0 ? "probe58" : "probe70", Eye(-1), Eye(1));
            }

            void Compare(string source, Matrix4x4 left, Matrix4x4 right)
            {
                // Compare displacements at a common 2048-pixel reference
                // resolution, independently of the current dynamic viewport.
                Vector2 Error(Matrix4x4 matrix)
                {
                    var clip = matrix * new Vector4(target.x, target.y, target.z, 1);
                    Assert.That(clip.w, Is.Positive, $"{sample} behind {source} eye");
                    return (Vector2)(matrix.MultiplyPoint(rendered) - matrix.MultiplyPoint(target)) * 1024f;
                }
                var a = Error(left);
                var b = Error(right);
                float disparityError = (a - b).magnitude;
                string result = System.FormattableString.Invariant(
                    $"[WristDepth] {source} {sample} {ray.name} range={Vector3.Distance(observer.transform.position, target):F3}m left={a.magnitude:F3}px right={b.magnitude:F3}px disparityError={disparityError:F3}px");
                Debug.Log(result);
                Assert.That(a.magnitude, Is.LessThanOrEqualTo(1f), result);
                Assert.That(b.magnitude, Is.LessThanOrEqualTo(1f), result);
                Assert.That(disparityError, Is.LessThanOrEqualTo(1f), result);
            }
        }

        internal static void AssertVisible(Transform observer, GameObject dot, Vector3 point,
            string sample = null, Transform document = null, bool dualEquip = false)
        {
            Assert.That(dot, Is.Not.Null);
            Assert.That(dot.activeInHierarchy, Is.True);
            Assert.That(Vector3.Distance(dot.transform.position, point), Is.LessThan(.001f));
            Assert.That(dot.GetComponent<Collider>(), Is.Null);
            Assert.That(dot.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(4),
                "A resolved point is one passive disc. Status indicators belong on the wrist.");
            var peer = GameObject.Find(dot.name == "Left pointer hit" ? "Right pointer hit" : "Left pointer hit");
            if (dualEquip)
            {
                Assert.That(peer, Is.Not.Null, "Both tracked hands need a cursor in the Equip picker.");
                Assert.That(peer.GetComponent<Collider>(), Is.Null);
                Assert.That(peer.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.EqualTo(4));
            }
            else Assert.That(peer, Is.Null, "Only the active controller can render a pointer dot.");
            Vector3 surfacePoint = document != null
                ? new Plane(document.forward, document.position).ClosestPointOnPlane(point)
                : point;
            Quaternion gaze = Quaternion.LookRotation(point - observer.position, observer.up);
            var projection = Matrix4x4.Perspective(90f, 1f, .02f, 100f);
            var observations = new EyeSample[eyeOffsets.Length];
            for (int i = 0; i < eyeOffsets.Length; i++)
            {
                float offset = eyeOffsets[i];
                var eyePosition = observer.position + observer.right * offset;
                var pose = Matrix4x4.TRS(eyePosition, gaze, new Vector3(1, 1, -1));
                var view = projection * pose.inverse;
                Vector2 Pixel(Vector3 p) => ((Vector2)view.MultiplyPoint(p) + Vector2.one) * 1024f;
                observations[i] = new EyeSample
                {
                    test = TestContext.CurrentContext.Test.MethodName,
                    sample = sample,
                    hand = dot.name.Split(' ')[0],
                    eye = offset < 0 ? "LeftEye" : "RightEye",
                    offsetMetres = offset,
                    eyePosition = eyePosition,
                    documentPoint = surfacePoint,
                    inputPoint = point,
                    renderedPoint = dot.transform.position,
                    documentPx = Pixel(surfacePoint),
                    inputPx = Pixel(point),
                    renderedPx = Pixel(dot.transform.position),
                    inputRenderMm = Vector3.Distance(point, dot.transform.position) * 1000f,
                    inputRenderPx = Vector2.Distance(Pixel(point), Pixel(dot.transform.position)),
                    documentRenderPx = Vector2.Distance(Pixel(surfacePoint), Pixel(dot.transform.position))
                };
                Assert.That(observations[i].documentRenderPx, Is.LessThanOrEqualTo(1f),
                    $"{sample} reticle and surface diverge in the 2048 px eye projection at offset {offset}.");
            }
            var surface = dot.GetComponent<Renderer>();
            Assert.That(surface.enabled, Is.True);
            Assert.That(surface.sharedMaterial.renderQueue, Is.GreaterThanOrEqualTo((int)RenderQueue.Overlay));
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            const int side = 96, mid = side / 2;
            var eye = new GameObject("Reticle visibility test");
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(side, side, 24);
            var pixels = new Texture2D(side, side, TextureFormat.RGB24, false);
            var camera = eye.AddComponent<Camera>();
            try
            {
                string folder = ExportCrops
                    ? Directory.CreateDirectory(Path.Combine("TestResults", "Unity", "Pointers", BlockiverseTrace.SessionId)).FullName
                    : null;
                int pair = ++captureId;
                double captureTime = Time.realtimeSinceStartupAsDouble;
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                Vector3 toHit = point - observer.position;
                camera.nearClipPlane = .01f;
                camera.farClipPlane = toHit.magnitude + 1;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.18f, .25f, .25f);
                camera.cullingMask = observer.TryGetComponent<Camera>(out var view) ? view.cullingMask : ~0;
                camera.targetTexture = target;
                foreach (var observation in observations)
                {
                    var result = observation;
                    Vector3 position = result.eyePosition;
                    string sideName = result.eye;
                    if (sample != null && PlayModePreview.Enabled)
                    {
                        var slug = System.Text.RegularExpressions.Regex.Replace(sample, @"[^A-Za-z0-9_-]", "-");
                        camera.transform.SetPositionAndRotation(position, observer.rotation);
                        PlayModePreview.FromEye(result.hand + "-" + slug + "-" + sideName,
                            camera.transform, surfacePoint);
                    }
                    // Crop an off-axis perspective view around the contact.
                    // Both eyes keep their parallel axes and their own origin.
                    camera.transform.SetPositionAndRotation(position, gaze);
                    Vector3 at = camera.transform.InverseTransformPoint(point);
                    float near = camera.nearClipPlane, scale = near / at.z;
                    float half = dot.transform.lossyScale.y * 1.5f;
                    camera.projectionMatrix = Matrix4x4.Frustum((at.x - half) * scale,
                        (at.x + half) * scale, (at.y - half) * scale, (at.y + half) * scale,
                        near, camera.farClipPlane);
                    string crop = $"{pair:D4}-{result.hand}-{sideName}";
                    result.before = crop + "-before.png";
                    result.after = crop + "-after.png";
                    var without = Sample(false, result.before);
                    var withDot = Sample(true, result.after);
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
                    if (folder != null)
                    {
                        result.pairId = pair;
                        result.changedPixels = changes;
                        result.brightCentrePixels = bright;
                        result.darkRimPixels = dark;
                        var record = new BlockiverseTraceRecord(BlockiverseTrace.SessionId, captureTime,
                            Time.frameCount, "pointer", "synthetic_eye", JsonUtility.ToJson(result));
                        File.AppendAllText(Path.Combine(folder, "samples.jsonl"), record.ToJsonLine() + "\n");
                    }
                    Assert.That(changes > 100 && bright > 70 && dark > 120, Is.True,
                        $"{sideName} {dot.name} obscured at {point}. Changed {changes}, centre {bright}, rim {dark}.");
                }

                Color[] Sample(bool enabled, string file)
                {
                    surface.enabled = enabled;
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, side, side), 0, 0);
                    if (folder != null)
                        File.WriteAllBytes(Path.Combine(folder, file), pixels.EncodeToPNG());
                    return pixels.GetPixels();
                }
            }
            finally
            {
                surface.enabled = true;
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(eye);
            }
        }
    }
}
