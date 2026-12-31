using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Networking
{
    /// <summary>
    /// One mesh for a remote player or mirror with no usable Horizon model.
    /// Follows the same tracked poses as the shadow without casting a second one.
    /// </summary>
    public sealed class TrackedBlockBody : MonoBehaviour
    {
        internal static Shader WorldShader => Shader.Find("Blockiverse/Tracked Lit") ??
            Shader.Find("Universal Render Pipeline/Lit");

        const int BoxCount = 17;
        const int VerticesPerBox = 6 * 4;
        const int Shades = 4;
        enum Swatch { Amber, Jacket, Trousers, Leather, Eyes, Scarf }

        readonly Vector3[] vertices = new Vector3[BoxCount * VerticesPerBox];
        Vector2[] uv;
        Vector3[] normals;
        Mesh mesh;
        Texture2D palette;
        Material material;
        int offset;

        public static TrackedBlockBody CreateForMirror(Transform studio) =>
            Create(studio, "Mirror Block Body", lit: false);

        internal static TrackedBlockBody CreateForPeer(Transform root) =>
            Create(root, "Peer Block Body", lit: true);

        static TrackedBlockBody Create(Transform parent, string name, bool lit)
        {
            var body = new GameObject(name) { layer = parent.gameObject.layer };
            body.transform.SetParent(parent, false);
            var component = body.AddComponent<TrackedBlockBody>();
            component.Build(lit);
            return component;
        }

        void Build(bool lit)
        {
            // The mirror has its own camera and uses baked face shading. In the
            // world the same swatches take their shading from the scene lights.
            Shader shader = lit ? WorldShader : null;
            if (shader != null)
                normals = new Vector3[vertices.Length];
            else
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            Color32[] colors =
            {
                new(240, 158, 56, 255), new(50, 151, 124, 255), new(81, 101, 128, 255),
                new(123, 74, 46, 255), new(37, 31, 34, 255), new(242, 96, 49, 255),
            };
            palette = new Texture2D(colors.Length, Shades, TextureFormat.RGBA32, false)
            {
                name = "Block body palette",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            for (int i = 0; i < colors.Length; i++)
            {
                Color tint = colors[i];
                for (int row = 0; row < Shades; row++)
                {
                    Color color = tint * (0.55f + row * 0.15f);
                    color.a = 1;
                    palette.SetPixel(i, row, color);
                }
            }
            palette.Apply(false, true);
            material = new Material(shader)
            {
                name = gameObject.name,
                mainTexture = palette,
            };
            if (normals != null)
                material.SetFloat("_Smoothness", 0f);
            mesh = new Mesh { name = "Tracked block body" };
            mesh.MarkDynamic();
            uv = new Vector2[vertices.Length];
            int[] indices = new int[vertices.Length / 4 * 6];
            for (int i = 0, v = 0; i < indices.Length; i += 6, v += 4)
            {
                indices[i] = indices[i + 3] = v;
                indices[i + 1] = v + 1;
                indices[i + 2] = indices[i + 4] = v + 2;
                indices[i + 5] = v + 3;
            }
            mesh.vertices = vertices;
            mesh.triangles = indices;
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        public void Apply(in ShadowBodyLayout body, Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            Apply(body);
        }

        internal void Apply(in ShadowBodyLayout body)
        {
            offset = 0;
            Box(body.Head, Swatch.Amber);
            Box(body.Torso, Swatch.Jacket);
            Box(body.LeftArm, Swatch.Jacket);
            Box(body.RightArm, Swatch.Jacket);
            Box(body.LeftForearm, Swatch.Jacket);
            Box(body.RightForearm, Swatch.Jacket);
            Box(body.LeftHand, Swatch.Amber);
            Box(body.RightHand, Swatch.Amber);
            Box(body.LeftLeg, Swatch.Trousers);
            Box(body.RightLeg, Swatch.Trousers);
            // Details use the part's frame so they follow head tilt and crouching.
            Detail(body.Head, new(0, .106f, 0), new(.296f, .052f, .296f), Swatch.Leather);
            Detail(body.Head, new(-.064f, .01f, .14f), new(.034f, .054f, .012f), Swatch.Eyes);
            Detail(body.Head, new(.064f, .01f, .14f), new(.034f, .054f, .012f), Swatch.Eyes);
            Detail(body.Torso, Vector3.up * (body.Torso.LocalScale.y * .5f - .025f),
                new(.394f, .074f, .24f), Swatch.Scarf);
            Detail(body.Torso, Vector3.down * (body.Torso.LocalScale.y * .42f),
                new(.39f, .052f, .232f), Swatch.Leather);
            Boot(body.LeftLeg);
            Boot(body.RightLeg);
            Debug.Assert(offset == vertices.Length);
            mesh.vertices = vertices;
            if (normals != null)
                mesh.normals = normals;
            if (uv != null)
            {
                mesh.uv = uv;
                uv = null;
            }
            mesh.RecalculateBounds();
        }

        void Boot(in ShadowBodyPart leg)
        {
            float height = Mathf.Min(.12f, leg.LocalScale.y);
            Detail(leg, new(0, (height - leg.LocalScale.y) * .5f, .025f), new(.178f, height, .228f), Swatch.Leather);
        }

        void Detail(in ShadowBodyPart part, Vector3 local, Vector3 size, Swatch swatch) =>
            Box(new ShadowBodyPart(part.LocalPosition + part.LocalRotation * local, part.LocalRotation, size), swatch);

        void Box(in ShadowBodyPart part, Swatch swatch)
        {
            Vector3 p = part.LocalPosition;
            Vector3 size = part.LocalScale * .5f;
            Vector3 right = part.LocalRotation * Vector3.right;
            Vector3 up = part.LocalRotation * Vector3.up;
            Vector3 forward = part.LocalRotation * Vector3.forward;
            Vector3 x = right * size.x;
            Vector3 y = up * size.y;
            Vector3 z = forward * size.z;
            Face(p + z, x, y, forward, swatch, 2);
            Face(p - z, -x, y, -forward, swatch, 2);
            Face(p + x, -z, y, right, swatch, 1);
            Face(p - x, z, y, -right, swatch, 1);
            Face(p + y, x, -z, up, swatch, 3);
            Face(p - y, x, z, -up, swatch, 0);
        }

        void Face(Vector3 center, Vector3 x, Vector3 y, Vector3 normal, Swatch swatch, int shade)
        {
            if (normals != null)
            {
                shade = Shades - 1;
                for (int i = 0; i < 4; i++)
                    normals[offset + i] = normal;
            }
            if (uv != null)
            {
                Vector2 color = new(((int)swatch + .5f) / palette.width, (shade + .5f) / Shades);
                for (int i = 0; i < 4; i++)
                    uv[offset + i] = color;
            }
            vertices[offset++] = center - x - y;
            vertices[offset++] = center + x - y;
            vertices[offset++] = center + x + y;
            vertices[offset++] = center - x + y;
        }

        void OnDestroy()
        {
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
            if (palette != null) Destroy(palette);
        }
    }
}
