using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Own only assets created for this hand. A scene unload or a tool preview
    // can destroy a rig directly without returning it to the presenter pool.
    [DisallowMultipleComponent]
    internal sealed class NpcWorkshopAssets : MonoBehaviour
    {
        internal Mesh mallet, tongs, pane, oilFlask;
        internal Tube pour, nozzle;

        // Both attachments live under the rig rather than a moving wrist. Keep
        // their buffers and topology for subsequent assignments of this rig.
        internal sealed class Tube
        {
            const int Sides = 6;
            static readonly Vector2[] circle =
            {
                new(1, 0), new(.5f, .8660254f), new(-.5f, .8660254f),
                new(-1, 0), new(-.5f, -.8660254f), new(.5f, -.8660254f)
            };

            readonly MeshRenderer renderer;
            readonly Mesh mesh;
            readonly Vector3[] vertices, normals;
            readonly Color32[] paint;
            int next;

            internal Tube(Transform root, string name, int rings)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.MarkDynamic();
                vertices = new Vector3[rings * Sides];
                normals = new Vector3[vertices.Length];
                paint = new Color32[vertices.Length];
                var indices = new int[(rings - 1) * Sides * 6];
                for (int i = 0; i < (rings - 1) * Sides; i++)
                {
                    int j = i % Sides == Sides - 1 ? i + 1 - Sides : i + 1;
                    int n = i * 6;
                    indices[n] = i;
                    indices[n + 1] = j;
                    indices[n + 2] = i + Sides;
                    indices[n + 3] = j;
                    indices[n + 4] = j + Sides;
                    indices[n + 5] = i + Sides;
                }
                mesh.SetVertices(vertices);
                mesh.SetTriangles(indices, 0);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = go.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }

            internal void Ring(Vector3 center, Vector3 direction, Vector3 side, float radius, Color32 color)
            {
                Vector3 normal = Vector3.Cross(direction, side);
                for (int i = 0; i < Sides; i++)
                {
                    Vector3 radial = circle[i].x * side + circle[i].y * normal;
                    vertices[next] = center + radius * radial;
                    normals[next] = radial;
                    paint[next++] = color;
                }
            }

            internal void Show(Material palette, MaterialPropertyBlock light)
            {
                Debug.Assert(next == vertices.Length);
                next = 0;
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(paint);
                // The first index upload uses empty rings at the worker’s feet.
                // Keep the moving nozzle and stream visible in close-up as well.
                mesh.RecalculateBounds();
                if (renderer.sharedMaterial != palette) renderer.sharedMaterial = palette;
                renderer.SetPropertyBlock(light);
                renderer.enabled = true;
            }

            internal void Hide()
            {
                if (renderer != null) renderer.enabled = false;
            }

            internal void Release()
            {
                if (renderer != null) Dispose(renderer.gameObject);
                Dispose(mesh);
            }
        }
        internal Material palette;
        readonly System.Collections.Generic.Dictionary<Blockiverse.Npc.NpcAction, Mesh> props = new();

        internal Mesh Prop(Blockiverse.Npc.NpcAction action, System.Func<Blockiverse.Npc.NpcAction, Mesh> build)
        {
            if (!props.TryGetValue(action, out var mesh) || mesh == null) props[action] = mesh = build(action);
            return mesh;
        }

        void OnDisable()
        {
            pour?.Hide();
            nozzle?.Hide();
        }

        void OnDestroy() => Release();

        internal void Release()
        {
            pour?.Release();
            nozzle?.Release();
            pour = nozzle = null;
            Dispose(oilFlask);
            oilFlask = null;
            Dispose(palette);
            Dispose(mallet);
            Dispose(tongs);
            Dispose(pane);
            mallet = tongs = pane = null;
            foreach (var mesh in props.Values) Dispose(mesh);
            props.Clear();
            palette = null;
        }

        static void Dispose(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }
    }
}
