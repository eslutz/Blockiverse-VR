using System;
using System.IO;
using Blockiverse.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    // Opt-in desktop renders of synthetic Boot fixtures. Never capture a device view.
    internal static class PlayModePreview
    {
        public static bool Enabled =>
            Environment.GetEnvironmentVariable("BLOCKIVERSE_JOURNAL_PREVIEWS") == "1";

        public static void Panel(string name, Transform panel, Vector2 frame) =>
            Capture(name, panel.position - panel.forward, panel.rotation, frame, false);

        public static void FromEye(string name, Transform head, Vector3? hit = null) =>
            Capture(name, head.position, head.rotation, new Vector2(1.56f, 1.56f), true, hit);

        public static void Held(string name, Vector3 position, Quaternion rotation) =>
            Capture(name, position, rotation, Vector2.one, true);

        static void Capture(string name, Vector3 position, Quaternion rotation, Vector2 frame,
            bool perspective, Vector3? hit = null)
        {
#if UNITY_EDITOR
            if (!Enabled) return;
            var cameraObject = new GameObject("PlayMode layout review");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(Mathf.RoundToInt(frame.x * 1100), Mathf.RoundToInt(frame.y * 1100), 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.nearClipPlane = perspective ? .04f : .8f;
                camera.farClipPlane = perspective ? 64f : 1.4f;
                camera.orthographic = !perspective;
                camera.fieldOfView = 95f;
                camera.orthographicSize = frame.y * .5f;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.24f, 0.33f, 0.3f);
                camera.cullingMask = perspective && Camera.main != null
                    ? Camera.main.cullingMask : BlockiverseProject.WorldUiRenderMask;
                camera.transform.SetPositionAndRotation(position, rotation);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                pixels.Apply();
                string folder = Path.Combine("TestResults", "Unity", hit.HasValue ? "Pointers" : "Journal");
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
                if (hit.HasValue)
                {
                    var pixel = camera.WorldToScreenPoint(hit.Value);
                    Debug.Log(FormattableString.Invariant(
                        $"[PointerPreview] {name} x={pixel.x:F1} y={target.height - pixel.y:F1} depth={pixel.z:F3}"));
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(pixels);
                Object.Destroy(cameraObject);
            }
#endif
        }
    }
}
