using Blockiverse.Npc;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    // One small, shared mesh for local grounding. No per-actor lights, physics
    // queries, extra shadow maps or transparent quads beyond the middle LOD.
    sealed class NpcContactShadows
    {
        readonly Vector3[] points = new Vector3[4 * NpcCatalog.MaxActors];
        readonly Vector2[] uv = new Vector2[4 * NpcCatalog.MaxActors];
        readonly int[] triangles = new int[6 * NpcCatalog.MaxActors];
        readonly MeshRenderer renderer;
        readonly Mesh mesh;
        readonly Material material;
        int count, previous;
        bool changed;

        public NpcContactShadows(Transform parent)
        {
            var shader = Resources.Load<Shader>("FootShade");
            if (shader == null) return;
            var root = new GameObject("Population footprints");
            root.transform.SetParent(parent, true);
            var filter = root.AddComponent<MeshFilter>();
            renderer = root.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            mesh = new Mesh { name = "Ground contact", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
            material = new Material(shader) { hideFlags = HideFlags.DontSave };
            renderer.sharedMaterial = material;
            for (int i = 0; i < NpcCatalog.MaxActors; i++)
            {
                int k = i * 4, b = i * 6;
                triangles[b] = triangles[b + 3] = k;
                triangles[b + 1] = k + 1;
                triangles[b + 2] = triangles[b + 4] = k + 2;
                triangles[b + 5] = k + 3;
            }
        }

        public void Add(CreativeWorldManager world, NpcView actor, Vector3 pos)
        {
            if (renderer == null || count >= NpcCatalog.MaxActors) return;
            int x = Mathf.FloorToInt(pos.x), y = Mathf.FloorToInt(pos.y), z = Mathf.FloorToInt(pos.z);
            if (pos.y - y > .20f || !Solid(world, x, y - 1, z)) return;
            float radius = actor.Kind.Hostile() ? .49f : actor.Kind.Animal() ? .44f : .365f;
            if (actor.Young) radius *= .62f;
            float left = pos.x - radius, right = pos.x + radius, back = pos.z - radius, front = pos.z + radius;
            if (left < x && !Solid(world, x - 1, y - 1, z)) left = x;
            if (right > x + 1 && !Solid(world, x + 1, y - 1, z)) right = x + 1;
            if (back < z && !Solid(world, x, y - 1, z - 1)) back = z;
            if (front > z + 1 && !Solid(world, x, y - 1, z + 1)) front = z + 1;
            float h = y + .008f;
            int k = count++ * 4;
            Vertex(k, left, back);
            Vertex(k + 1, left, front);
            Vertex(k + 2, right, front);
            Vertex(k + 3, right, back);

            void Vertex(int index, float px, float pz)
            {
                Vector3 p = new(px, h, pz);
                Vector2 u = new((px - pos.x) / radius, (pz - pos.z) / radius);
                changed |= points[index] != p || uv[index] != u;
                points[index] = p;
                uv[index] = u;
            }
        }

        static bool Solid(CreativeWorldManager world, int x, int y, int z)
        {
            BlockPosition at = new(x, y, z);
            return world.World.Bounds.Contains(at) && world.Registry.Get(world.World.GetBlock(at)).HasGroundCollider;
        }

        public void Draw()
        {
            if (renderer == null) return;
            if (count != previous) renderer.enabled = count > 0;
            if (count > 0 && (changed || count != previous))
            {
                mesh.SetVertices(points);
                mesh.SetUVs(0, uv);
                if (count != previous) mesh.SetTriangles(triangles, 0, count * 6, 0, false);
                var bounds = new Bounds(points[0], Vector3.zero);
                for (int i = 1; i < count * 4; i++) bounds.Encapsulate(points[i]);
                mesh.bounds = bounds;
            }
            previous = count;
            count = 0;
            changed = false;
        }

        public void Dispose()
        {
            if (renderer != null) Object.Destroy(renderer.gameObject);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
        }
    }
}
