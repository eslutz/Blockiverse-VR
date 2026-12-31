using System;
using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using K = Blockiverse.Survival.GardenKind;

namespace Blockiverse.Gameplay
{
    // A single indexed mesh for the nearby beds. It has no collision, audio,
    // Update methods or per-plant objects. Occupied water remains swimmable.
    public sealed class GardenPresentation : IDisposable
    {
        readonly GameObject root;
        readonly Mesh mesh;
        readonly List<Vector3> vertices = new(9000);
        readonly List<Vector2> shade = new(9000);
        readonly List<int> bedEnds = new();
        int nextLight;
        readonly List<Color32> paint = new(9000);
        readonly List<int> indices = new(27000);
        // Only the aquatic portions of the shared mesh can bend. Keep their
        // original vertices for regrowth and for the next animal to pass.
        struct Fronds
        {
            public Vector3 anchor;
            public int first, end;
            public float height, bend, target;
        }

        readonly List<Fronds> fronds = new();
        readonly List<Vector3> current = new();
        float nextSway;
        uint? shown;
        static readonly Vector3 Up = Vector3.up;
        static readonly Vector3 X = Vector3.right;
        static readonly Vector3 Z = Vector3.forward;

        VoxelWorldRenderer terrain;
        bool grove;

        public GardenPresentation(Transform owner, Material material)
        {
            terrain = owner.GetComponentInParent<VoxelWorldRenderer>();
            root = new GameObject("Shore gardens") { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(owner, false);
            mesh = new Mesh { name = "Plants and markers", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
        }

        public void Refresh(uint revision, IReadOnlyList<GardenView> beds, WorldSites sites, CreativeWorldManager world = null)
        {
            if (terrain == null && world != null) terrain = world.GetComponent<VoxelWorldRenderer>();
            bool useGrove = terrain == null || terrain.GroveModels;
            if (grove != useGrove) { grove = useGrove; shown = null; }
            if (shown == revision && bedEnds.Count == beds.Count)
            {
                // Recheck a bounded slice after edits without rebuilding the garden.
                if (world == null || beds.Count == 0) return;
                bool changed = false;
                for (int k = 0; k < Mathf.Min(8, beds.Count); k++)
                {
                    int index = nextLight;
                    nextLight = (nextLight + 1) % beds.Count;
                    int first = index == 0 ? 0 : bedEnds[index - 1];
                    if (first == bedEnds[index]) continue;
                    var lighting = Sample(beds[index].Floor, world);
                    if (shade[first] == lighting) continue;
                    for (int j = first; j < bedEnds[index]; j++) shade[j] = lighting;
                    changed = true;
                }
                if (changed) mesh.SetUVs(1, shade);
                return;
            }
            shade.Clear();
            bedEnds.Clear();
            nextLight = 0;
            shown = revision;
            fronds.Clear();
            current.Clear();
            nextSway = 0;
            if (beds.Count == 0) { root.SetActive(false); return; }
            vertices.Clear();
            paint.Clear();
            indices.Clear();
            for (int i = 0; i < beds.Count; i++)
            {
                var v = beds[i];
                var p = new Vector3(v.Floor.X + .5f, v.Floor.Y + 1.008f, v.Floor.Z + .5f);
                var d = GardenCatalog.Get(v.Kind);
                if (d.Group == GardenGroup.Deposit) Deposit(p, v.Kind, d.Tint);
                else if (d.Decoration) Fixture(p, v, d.Tint, sites);
                else
                {
                    int start = vertices.Count;
                    Grow(p, v, d);
                    if (d.Aquatic && vertices.Count > start)
                    {
                        float top = 0;
                        for (int j = start; j < vertices.Count; j++) top = Mathf.Max(top, vertices[j].y - p.y);
                        if (top > .1f)
                            fronds.Add(new Fronds { anchor = p, first = start, end = vertices.Count, height = top });
                    }
                }
                if (v.Pegged) Peg(p + X * .32f - Z * .27f);
                if (v.Compost) Bud(p, .3f, .045f, 0x774531);
                bedEnds.Add(vertices.Count);
                var lighting = Sample(v.Floor, world);
                while (shade.Count < vertices.Count) shade.Add(lighting);
            }
            mesh.Clear();
            mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(vertices);
            mesh.SetColors(paint);
            mesh.SetUVs(1, shade);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            if (fronds.Count > 0)
            {
                current.AddRange(vertices);
                var bounds = mesh.bounds;
                bounds.Expand(new Vector3(1.6f, 0, 1.6f));
                mesh.bounds = bounds;
            }
            root.SetActive(true);
        }

        static Vector2 Sample(BlockPosition floor, CreativeWorldManager world)
        {
            if (world == null) return Vector2.zero;
            var local = world.PresentationLight(new BlockPosition(floor.X, floor.Y + 1, floor.Z));
            return new Vector2(1f - local.x, local.y);
        }

        // The same water cell can contain both a bed and a swimming actor.
        // Compress the leaves in its wake, leaving the root, substrate and
        // harvest position in place. The deepest of several wakes wins.
        public void Pass(Transform actor, NpcKind kind, float time)
        {
            if (fronds.Count == 0 || time < nextSway) return;
            var motion = kind.Motion();
            if (motion is NpcMotion.Walk or NpcMotion.Fly or NpcMotion.Glide) return;
            var feet = actor.position;
            var forward = actor.forward;
            (float side, float length) = kind switch
            {
                NpcKind.KelpbackRay => (1.73f, 1.21f),
                NpcKind.Saltclaw or NpcKind.Siltmaw => (1.13f, 1.7f),
                NpcKind.SiltbackTerrapin or NpcKind.SaltfanShrimp => (.56f, .7f),
                _ => (.32f, .51f)
            };
            for (int i = 0; i < fronds.Count; i++)
            {
                var bed = fronds[i];
                var offset = bed.anchor - feet;
                if (offset.y > 1 || offset.y < -bed.height - .25f || offset.sqrMagnitude > 16) continue;
                float x = (offset.x * forward.z - offset.z * forward.x) / (side + .18f);
                float z = Vector3.Dot(offset, forward) / (length + .18f);
                float weight = Mathf.Clamp01(2 - x * x - z * z);
                float clearance = Mathf.Max(.06f, -offset.y - .11f);
                float amount = weight * Mathf.Clamp01(1 - clearance / bed.height);
                if (amount <= bed.target) continue;
                bed.target = amount;
                fronds[i] = bed;
            }
        }

        public void Sway(float time)
        {
            if (fronds.Count == 0 || time < nextSway) return;
            nextSway = time + 1f / 30;
            bool changed = false;
            for (int i = 0; i < fronds.Count; i++)
            {
                var bed = fronds[i];
                float goal = bed.target;
                if (goal == 0 && bed.bend == 0) continue;
                bed.target = 0;
                float previous = bed.bend;
                // Move out of the way quickly, then spring upright more slowly.
                bed.bend = Mathf.MoveTowards(previous, goal, goal > previous ? .38f : .082f);
                fronds[i] = bed;
                if (Mathf.Abs(previous - bed.bend) < .0001f) continue;
                var shift = new Vector3(Mathf.Min(.6f, .69f / bed.height), -1, .11f) * bed.bend;
                for (int j = bed.first; j < bed.end; j++)
                    current[j] = vertices[j] + shift * (vertices[j].y - bed.anchor.y);
                changed = true;
            }
            if (changed) mesh.SetVertices(current, 0, current.Count, MeshUpdateFlags.DontRecalculateBounds);
        }

        public void Hide()
        {
            fronds.Clear();
            shown = null;
            if (root != null) root.SetActive(false);
        }

        public void Dispose()
        {
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (root != null) UnityEngine.Object.Destroy(root);
        }


#if UNITY_EDITOR
        // Export exactly the Grove geometry used by the bed renderer. No scene
        // object or preview-only geometry. The caller owns the returned mesh.
        GardenPresentation() { }
        public static Mesh GroveReviewMesh(K kind, int stage)
        {
            var d = GardenCatalog.Get(kind);
            if (d.Decoration) throw new ArgumentOutOfRangeException(nameof(kind));
            if ((uint)stage > GardenCatalog.Mature) throw new ArgumentOutOfRangeException(nameof(stage));
            var shape = new GardenPresentation { grove = true };
            var view = new GardenView(default, kind, (byte)stage, (byte)d.MinDepth, 0, 0);
            if (d.Plant) shape.Grow(Vector3.zero, view, d);
            else shape.Deposit(Vector3.zero, kind, d.Tint);
            var result = new Mesh { name = kind + " " + stage, hideFlags = HideFlags.DontSave };
            result.SetVertices(shape.vertices);
            result.SetColors(shape.paint);
            result.SetTriangles(shape.indices, 0);
            result.RecalculateNormals();
            return result;
        }
#endif

        // The Grove palette is painted in sRGB. Keep alpha opaque: LivingPalette
        // uses the fourth channel for emission, including in deep water and caves.
        // Rings run from +X towards +Z. Each profile shares its seam and normals.
        void Ring(Vector3 c, Vector3 x, Vector3 z, int sides, uint shade, uint light,
            bool join = false, float grooves = 0)
        {
            int first = vertices.Count;
            for (int i = 0; i < sides; i++)
            {
                var dir = Out(i * (360f / sides));
                float span = i % 2 == 0 ? 1f : 1f - grooves;
                Vertex(c + (x * dir.x + z * dir.z) * span, i % 2 == 0 ? light : shade);
                if (!join) continue;
                int a = first + i, b = first + (i + 1) % sides;
                Tri(a - sides, a, b - sides);
                Tri(b - sides, a, b);
            }
        }

        void Cap(int first, int count, Vector3 point, uint tint, bool underside = false)
        {
            int n = vertices.Count;
            Vertex(point, tint);
            for (int i = 0; i < count; i++)
            {
                int a = first + i, b = first + (i + 1) % count;
                if (underside) Tri(n, a, b);
                else Tri(n, b, a);
            }
        }

        void Shoot(Vector3 a, Vector3 b, float foot, float tip, uint low, uint high)
        {
            var d = (b - a).normalized;
            var x = Vector3.Cross(d, Mathf.Abs(d.y) > .9f ? Z : Up).normalized;
            var z = Vector3.Cross(x, d);
            Ring(a, x * foot, z * foot, 4, low, low);
            Ring(b, x * tip, z * tip, 4, high, high, true);
        }

        // A folded, closed leaf. Two pairs of shoulders distinguish a rounded
        // petal, an ovate leaf and a narrow lance without changing the vertex cost.
        void Leaf(Vector3 a, Vector3 tip, Vector3 width, Vector3 fold,
            uint baseColor, uint sideColor, uint vein, float endWidth = .51f)
        {
            var v = tip - a;
            if (Vector3.Dot(Vector3.Cross(width, v), fold) < 0) width = -width;
            var neck = a + v * .36f + fold * .25f;
            var lip = a + v * .78f + fold * .52f;
            int n = vertices.Count;
            Vertex(a, baseColor);
            Vertex(neck + width, sideColor);
            Vertex(lip + width * endWidth, sideColor);
            Vertex(tip, vein);
            Vertex(lip - width * endWidth, sideColor);
            Vertex(neck - width, sideColor);
            var mid = (a + tip) * .5f;
            Cap(n, 6, mid - fold * .12f, baseColor);
            Cap(n, 6, mid + fold, vein, true);
        }

        void Sprout(Vector3 p, Vector3 dir, float reach, float height, float width,
            uint stem, uint edge, uint vein, float endWidth = .51f)
        {
            var side = Vector3.Cross(dir, Up);
            var delta = dir * reach + Up * height;
            Leaf(p, p + delta, side * width, Vector3.Cross(side, delta).normalized * (width * .56f),
                stem, edge, vein, endWidth);
        }

        // Offset the equator to taper seed capsules, unopened flowers and fruit.
        void Kernel(Vector3 c, float radius, float h, uint dark, uint mid, uint bright, int sides = 6)
        {
            int first = vertices.Count;
            Ring(c - Up * (h * .28f), X * radius, Z * radius, sides, dark, mid);
            Ring(c + Up * (h * .52f), X * (radius * .78f), Z * (radius * .78f), sides, mid, bright, true);
            Cap(first, sides, c - Up * h, dark, true);
            Cap(first + sides, sides, c + Up * h, bright);
        }

        void Flower(Vector3 c, Vector3 face, float r, int petals, uint throat, uint petal, uint rim)
        {
            var u = Vector3.Cross(face, Z).normalized;
            var v = Vector3.Cross(u, face);
            for (int i = 0; i < petals; i++)
            {
                var d = Out(360f * i / petals);
                var outwards = (d.x * u + d.z * v) * r;
                var side = Vector3.Cross(outwards, face);
                Leaf(c, c + outwards + face * (r * .29f) + side * .12f,
                    side * (1.65f / petals), (face * .14f - outwards.normalized * .045f) * r,
                    throat, petal, rim, 1.13f);
            }
            Kernel(c + face * (.13f * r), r * .226f, r * .165f, 0xbc5f17, 0xffb61e, 0xffec82);
        }

        // A trio of arching, uneven flax stems. The lateral branch carries
        // either an opening bud or a dry capsule with a pinched brass crown.
        void Flax(Vector3 p, float s, float angle, int stage)
        {
            const uint baseGreen = 0x295943, olive = 0x679549, lime = 0xbcda77;
            for (int i = 0; i <= Mathf.Min(stage, 2); i++)
            {
                var d = Out(angle + 120 * i);
                var bend = p + (d * .074f + Up * .48f) * s;
                var head = p + (d * (.167f + .025f * i) + Up * (.914f - .124f * i)) * s;
                Shoot(p, bend, .021f * s, .014f * s, baseGreen, olive);
                Shoot(bend, head, .014f * s, .012f * s, olive, lime);
                for (int j = 0; j < 5; j++)
                {
                    var node = j < 3 ? Vector3.Lerp(p, bend, .18f + .29f * j) :
                        Vector3.Lerp(bend, head, .14f + .38f * (j - 3));
                    Sprout(node, Out(angle + i * 73 + 142 * j), (.175f - .015f * j) * s,
                        .173f * s, .028f * s, baseGreen, i % 2 == 0 ? olive : 0x519064, lime);
                }
                if (stage >= 2 && (i == 0 || stage == 3))
                {
                    var normal = (Up + d * (.47f + .31f * i)).normalized;
                    Flower(head, normal, (.16f - i * .014f) * s, 5, 0xe1eeff, 0x4264d5, 0x99bfff);
                    for (int j = 0; j < 5; ++j)
                    {
                        var end = head + (normal * .046f + Out(i * 31 + j * 72) * .033f) * s;
                        Shoot(head, end, .006f * s, .008f * s, 0xe18e21, 0xffec90);
                    }
                }
                else Kernel(head, .037f * s, .059f * s, baseGreen, olive, stage == 2 ? 0x84acffu : lime);
                if (stage < 2) continue;
                var pod = head + (Out(angle + i * 120 - 76) * .138f - Up * .107f) * s;
                Shoot(Vector3.Lerp(bend, head, .26f), pod, .011f * s, .009f * s, olive, lime);
                Kernel(pod, .044f * s, .068f * s, 0x75492c, stage == 3 ? 0xb27a37u : olive, 0xf0c573);
            }
        }

        void RootCrop(Vector3 p, float s, float angle, bool turnip, int stage)
        {
            uint dark = turnip ? 0xc4a3bfu : 0x9f3821u;
            uint warm = turnip ? 0xebdfd6u : 0xdc6634u;
            uint bright = turnip ? 0xfff9edu : 0xffb654u;
            float r = (turnip ? .21f : .137f) * s;
            var crown = p + Up * (.218f * s);
            if (stage > 0)
            {
                Ring(p, X * (.77f * r), Z * (.77f * r), 10, turnip ? 0xd2c7b0u : dark, turnip ? 0xfff2dcu : warm);
                Ring(p + Up * (.094f * s), X * r, Z * r, 10, warm, bright, true, .048f);
                Ring(p + Up * (.181f * s), X * (.83f * r), Z * (.83f * r), 10, dark, warm, true, .09f);
                Cap(vertices.Count - 10, 10, crown, dark);
            }
            else crown = p;
            for (int i = 0; i < stage + 4; i++)
            {
                var dir = Out(angle + 137 * i);
                var side = Vector3.Cross(dir, Up);
                float h = (.52f - (i % 4) * .087f) * s;
                float reach = (.109f + (i % 4) * .075f) * s;
                var node = crown + (Up * h + dir * reach) * .31f;
                Shoot(crown, node, .019f * s, .011f * s, dark, turnip ? 0x883879u : 0x809536u);
                Sprout(node, dir, reach * .69f, h * .69f, (turnip ? .096f : .046f) * s,
                    turnip ? 0x432052u : 0x215442u, turnip ? 0x823978u : 0x76a743u, turnip ? 0xd68cc2u : 0xb7dc68u, turnip ? 1 : .45f);
                if (turnip) continue;
                for (int j = 0; j < 4; j++)
                {
                    var origin = node + (Up * h + dir * reach) * (.05f + .098f * j);
                    Sprout(origin, (dir + side * (j % 2 == 0 ? -2 : 2)).normalized,
                        (.098f - .012f * j) * s, .115f * s, .026f * s, 0x397140, 0x65a439, 0xd8e86f);
                }
            }
        }

        void Squash(Vector3 p, float s, float a, int stage)
        {
            for (int i = 0; i < 4; i++)
            {
                var d = Out(a + i * 97);
                var basePoint = p + (Up * .089f + d * .253f) * s;
                Shoot(p, basePoint, .026f * s, .014f * s, 0x314d1e, 0x9ba533);
                for (int j = -1; j <= 1; j++)
                    Sprout(basePoint, Out(a + i * 97 + j * 48), .167f * s, (j == 0 ? .15f : .078f) * s,
                        .065f * s, 0x365b33, 0x5e8534, 0x99ba48, .93f);
            }
            if (stage == 0) return;
            bool sweet = stage == GardenCatalog.Mature;
            uint groove = sweet ? 0xb45415u : 0x49612bu;
            Ring(p, X * .14f * s, Z * .14f * s, 20, groove, 0xeabc36);
            Ring(p + Up * .115f * s, X * .292f * s, Z * .292f * s, 20, groove, sweet ? 0xff951bu : 0x82ae38u, true, .154f);
            Ring(p + Up * .283f * s, X * .3f * s, Z * .3f * s, 20, groove, sweet ? 0xffb324u : 0x9cb843u, true, .166f);
            Ring(p + Up * .415f * s, X * .166f * s, Z * .166f * s, 20, sweet ? 0xe78b13u : groove, sweet ? 0xffdc4fu : 0xc3d951u, true, .18f);
            var tuft = p + Up * .358f * s;
            Cap(vertices.Count - 20, 20, tuft, groove);
            var twist = tuft + (Up * .132f + X * .034f) * s;
            Shoot(tuft, twist, .048f * s, .032f * s, 0x4d6222, 0x98953b);
            Shoot(twist, twist + (.068f * X + .074f * Up) * s, .032f * s, .022f * s, 0x87852f, 0xb69d42);
            Sprout(twist, Out(147), .145f * s, .068f * s, .064f * s, 0x37501c, 0x648731, 0x9ac52b);
        }

        // Hard cleavages use separate vertices for each plane. Small differences
        // in height run continuously around the seam rather than repeating a tile.
        void Facet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint low, uint high)
        {
            int n = vertices.Count;
            Vertex(a, low); Vertex(b, high); Vertex(c, high); Vertex(d, low);
            Tri(n, n + 1, n + 2);
            Tri(n, n + 2, n + 3);
        }

        void OchreSlab(Vector3 p, float yaw, float w, float depth, float height)
        {
            var x = Out(yaw);
            var z = Vector3.Cross(x, Up);
            var center = p + (Up + x * .13f) * height;
            Vector3 Corner(int i, int layer)
            {
                var dir = Out((i % 8) * 45 + 22.5f);
                float noise = Mathf.Sin(i % 8 * 17.3f + yaw);
                float scarp = layer switch { 0 => 1, 1 => .96f, 2 => .965f, _ => .79f };
                float h = layer switch { 0 => 0, 1 => .37f, 2 => .52f, _ => .90f };
                // Flatten the long sides and shear the top of the ledge.
                var plane = x * (dir.x * w) + z * (Mathf.Clamp(dir.z, -.73f, .73f) * depth);
                return p + plane * (scarp + .08f * noise) +
                    (Up * (1 + .114f * dir.z + .09f * noise) + x * .13f) * (height * h);
            }
            int top = vertices.Count;
            for (int j = 0; j < 8; j++) Vertex(Corner(j, 3), j % 2 == 0 ? 0xf59b54u : 0xc55128u);
            Cap(top, 8, center, 0xfbb758);
            for (int i = 0; i < 8; ++i)
            {
                var a = Corner(i, 0); var b = Corner(i + 1, 0);
                var c = Corner(i, 1); var d = Corner(i + 1, 1);
                var e = Corner(i, 2); var f = Corner(i + 1, 2);
                Facet(a, c, d, b, 0x50262a, i % 2 == 0 ? 0x8c3831u : 0xaa4728u);
                Facet(c, e, f, d, 0xf28b40, 0xffcc7a);
                Facet(e, Corner(i, 3), Corner(i + 1, 3), f, 0xa53624,
                    (i + 1) % 3 == 0 ? 0xfdb456u : 0xe26d31u);
            }
        }

        void Crystals(Vector3 p, bool mica)
        {
            // A low host rock sets off the transparent-looking edge colours.
            Ring(p, X * .31f, Z * .24f, 9, 0x313449, 0x464251);
            Ring(p + Up * .066f, X * .265f, Z * .184f, 9, 0x615866, 0x987d6c, true, .12f);
            Cap(vertices.Count - 9, 9, p + Up * .128f, 0x413d56);
            for (int i = 0; i < (mica ? 9 : 7); ++i)
            {
                float angle = 139 * i + 18;
                var dir = Out(angle);
                var side = Vector3.Cross(dir, Up);
                var foot = p + dir * (.032f + i * .031f);
                var d = (Up + dir * (mica ? 1.04f : .15f + i * .106f)).normalized;
                var wide = side * (mica ? .163f - i * .007f : .088f - i * .006f);
                var narrow = Vector3.Cross(side, d) * (mica ? .019f : .081f - i * .006f);
                float h = (mica ? .372f - .019f * i : .567f - i * .063f);
                var shoulder = foot + d * h;
                var apex = shoulder + d * (mica ? .023f : .129f) + narrow * .41f;
                Vector3 Side(int j)
                {
                    var v = Out(j * 60);
                    return wide * v.x + narrow * v.z;
                }
                for (int j = 0; j < 6; j++)
                {
                    var a = Side(j); var b = Side(j + 1);
                    uint face = mica ? (i + j) % 2 == 0 ? 0xe8ceb6u : 0xb5e2dcu :
                        (i + j) % 3 == 0 ? 0xabf3edu : 0x55babc;
                    uint glint = mica ? 0xfff5d5u : 0xdafef8u;
                    var lo = shoulder + a; var hi = shoulder + b;
                    // The mica flakes carry a thin pale line along their edges.
                    if (mica)
                    {
                        Facet(foot + a * .64f, lo - d * .017f, hi - d * .017f, foot + b * .64f,
                            0x4d3450, face);
                        Facet(lo - d * .017f, lo, hi, hi - d * .017f, 0x897a97, glint);
                    }
                    else Facet(foot + a, lo, hi, foot + b, j % 2 == 0 ? 0x185666u : 0x244679u, face);
                    int n = vertices.Count;
                    Vertex(lo, face); Vertex(apex, glint); Vertex(hi, face);
                    Tri(n, n + 1, n + 2);
                }
            }
        }

        void Pearl(Vector3 p)
        {
            // Two fluted valves sharing a hinge, with the pearl resting in the cup.
            var hinge = p + Up * .047f + Z * .245f;
            for (int valve = 0; valve < 2; valve++)
            {
                Vector3 forward = valve == 0 ? -Z : (Up - Z * .19f).normalized;
                Vector3 inside = valve == 0 ? Up : (-Z - Up * .19f).normalized;
                int n = vertices.Count;
                for (int i = 0; i <= 20; i++)
                {
                    var dir = Out((i - 10) * 6.2f);
                    float rib = i % 2 == 0 ? 1 : 0;
                    var ray = (X * (.35f * dir.z) + forward * (.52f * dir.x)) * (1 - .025f * rib);
                    var lip = hinge + ray + inside * (.08f + .016f * rib);
                    var mid = hinge + ray * .61f - inside * (.028f - .019f * rib);
                    Vertex(hinge + ray * .17f, 0x786069);
                    Vertex(mid, rib > 0 ? 0xffe2c6u : 0xad98b1u);
                    Vertex(lip, 0xffedca);
                    Vertex(lip - inside * .022f, 0x4e8792);
                    Vertex(mid - inside * .027f, rib > 0 ? 0x1f404eu : 0x50736bu);
                    if (i == 0) continue;
                    int a = n + 5 * (i - 1);
                    for (int j = 0; j < 5; j++)
                    {
                        int b = (j + 1) % 5;
                        // The inside of the upper valve faces down towards the pearl.
                        int first = valve == 0 ? b : j, next = valve == 0 ? j : b;
                        Tri(a + first, a + next, a + first + 5);
                        Tri(a + next, a + next + 5, a + first + 5);
                    }
                }
            }
            var c = p - Z * .075f + Up * .158f;
            Ring(c - Up * .101f, X * .089f, Z * .089f, 10, 0xaa7597, 0xb795a8);
            Ring(c, X * .135f, Z * .135f, 10, 0xf3c9b1, 0xffdfc0, true);
            Ring(c + Up * .101f, X * .089f, Z * .089f, 10, 0xfff5d8, 0xfcf1d7, true);
            Cap(vertices.Count - 10, 10, c + Up * .135f, 0xfffefa);
            Cap(vertices.Count - 31, 10, c - Up * .135f, 0x9f726b, true);
            Kernel(c + (X - Z + Up) * .073f, .023f, .022f, 0xfff8db, 0xfffbe4, 0xffffff);
        }

        void GroveDeposit(Vector3 p, K kind)
        {
            if (kind == K.LakePearl) Pearl(p);
            else if (kind == K.PottersOchre)
            {
                OchreSlab(p + Z * .096f - X * .062f, -17, .344f, .23f, .274f);
                OchreSlab(p + X * .118f - Z * .173f, 8, .236f, .175f, .157f);
                OchreSlab(p - X * .246f - Z * .111f, -49, .128f, .129f, .092f);
                for (int i = 0; i < 9; i++)
                {
                    var a = Out(41 * i);
                    float span = .018f + i % 3 * .011f;
                    Kernel(p + a * (.405f - .018f * (i % 3)) + Up * span * .42f,
                        span * 1.24f, span * .48f, 0x812522, 0xdf5a2b, 0xffbe59, 4);
                }
            }
            else Crystals(p, kind == K.RidgeMica);
        }

        void Brushbean(Vector3 p, float s, float a, int stage)
        {
            var top = p + (Up * .791f + Out(a) * .048f) * s;
            Shoot(p, top, .028f * s, .014f * s, 0x57381d, 0x7db442);
            for (int j = 0; j < 4 + stage; j++)
            {
                float yaw = a + j * 137;
                var dir = Out(yaw);
                var node = Vector3.Lerp(p, top, .22f + .124f * j);
                var branch = node + (dir * (.211f - j * .014f) + Up * .066f) * s;
                Shoot(node, branch, .015f * s, .01f * s, 0x64522b, 0xa6c552);
                for (int k = -1; k <= 1; ++k)
                    Sprout(branch, Out(yaw + k * 68), .176f * s, (.127f - .063f * Mathf.Abs(k)) * s,
                        .073f * s, 0x244025, j % 2 == 0 ? 0x508638u : 0x679336u, 0xcddc6a, .68f);

                if (stage < 2 || j <= 1 || j > 2 * stage) continue;
                if (stage == 2 || j == 6)
                {
                    Flower(branch + Up * .021f * s, (Up + dir).normalized, .087f * s, 4, 0xcf75a1, 0xffc7c3, 0xfff5de);
                    continue;
                }
                // Four pale swells down each pod, tapering into a hooked tip.
                var x = Vector3.Cross(dir, Up);
                for (int i = 0; i <= 8; ++i)
                {
                    float radius = i == 0 ? .014f : i % 2 == 0 ? .028f : .04f;
                    var c = branch + (dir * (.027f * i - .0022f * i * i) - Up * (.032f * i)) * s;
                    Ring(c, x * (radius * s), dir * (radius * .7f * s), 6,
                        i % 2 == 0 ? 0x4b8026u : 0x7da838u, 0xbad947, i != 0);
                }
                Cap(vertices.Count - 6, 6, branch + (dir * .051f - Up * .296f) * s, 0x789333);
            }
        }

        void Mushrooms(Vector3 p, float s, float a, int stage)
        {
            for (int i = 0; i <= Mathf.Min(stage, 2); i++)
            {
                var d = Out(a + i * 124);
                var foot = p + d * (.126f * s);
                float t = (1 - .20f * i) * s;
                var neck = foot + (Up * .397f + d * .10f) * t;
                var x = Vector3.Cross(d, Up);
                var z = (-d + Up * .17f).normalized;
                Ring(foot, x * .099f * t, -d * .099f * t, 8, 0x80442f, 0xc18c56);
                Ring(foot + Up * .157f * t, x * .061f * t, -d * .061f * t, 8, 0xe8be86, 0xfde5b3, true);
                Ring(neck, x * .044f * t, z * .044f * t, 8, 0x944328, 0xe69346, true);
                // The lip curves down past the orange gills.
                Ring(neck, x * .045f * t, z * .045f * t, 24, 0x9b3519, 0xfb7532);
                var brim = neck - Up * .044f * t;
                Ring(brim, x * .208f * t, z * .208f * t, 24, 0xc54719, 0xffb139, true, .067f);
                Ring(neck, x * .225f * t, z * .225f * t, 24, 0xffcc8a, 0xffe4ac, true, .029f);
                Ring(neck + Up * .108f * t, x * .158f * t, z * .158f * t, 24, 0xf6dca9, 0xffe7b6, true);
                Cap(vertices.Count - 24, 24, neck + Up * .151f * t, 0xda853d);
                for (int j = 0; j < 5; ++j)
                {
                    var axis = Out(j * 72 + i * 39);
                    var dot = neck + (Up * .118f + (x * axis.x + z * axis.z) * .121f) * t;
                    Kernel(dot, .028f * t, .016f * t, 0xde9b5c, 0xffefbc, 0xfff7da, 4);
                }
            }
        }

        void Lily(Vector3 p, float s, float a, int stage, int depth)
        {
            var tip = p + Up * (Mathf.Max(.2f, depth - .116f) * s);
            Shoot(p, tip, .025f * s, .017f * s, 0x452d33, 0x578135);
            for (int i = 0; i < (stage == 0 ? 1 : 3); i++)
            {
                float r = i == 0 ? .241f : .144f;
                float yaw = a + i * 122;
                var center = tip + (Out(yaw) * (i == 0 ? .152f : .212f) - Up * (.025f * i)) * s;
                Shoot(Vector3.Lerp(p, tip, .72f), center, .012f * s, .011f * s, 0x753546, 0x58723e);
                int start = vertices.Count;
                // A deep notch at the stalk, with raised veins radiating to a scalloped rim.
                for (int j = 0; j < 18; j++)
                {
                    var ray = Out(yaw + 180f + j * 20);
                    float width = j == 0 ? .15f : j % 2 == 0 ? 1 : .965f;
                    Vertex(center + (ray * (r * width) + Up * (j % 2 == 0 ? .017f : .008f)) * s,
                        j % 2 == 0 ? 0xa4ca56u : 0x408948u);
                }
                Cap(start, 18, center, 0x176557);
                Cap(start, 18, center - Up * .018f * s, 0x812743, true);
            }
            if (stage < 3) Kernel(tip + Up * .061f * s, .051f * s, .067f * s, 0x588029, 0xc6cd63, 0xffdd72);
            else
            {
                Flower(tip, Up, .166f * s, 9, 0xffab32, 0xffeee1, 0xfff8dc);
                Flower(tip + Up * .032f * s, Up, .096f * s, 6, 0xff9132, 0xffcc50, 0xffe486);
            }
        }
        void Grow(Vector3 p, GardenView view, GardenDefinition d)
        {
            K k = view.Kind;
            uint tip = view.Dormant ? 0x928369 : d.Tint;
            uint stem = view.Dormant ? 0x685940u : d.Group == GardenGroup.Brine ? 0x347873u :
                d.Aquatic ? 0x3d884eu : 0x508234u;
            float scale = .26f + view.Stage * .24f;
            int count = 3 + view.Stage;
            int offset = (view.Floor.X * 11 + view.Floor.Z * 5) % 12;
            bool ripe = view.Stage == GardenCatalog.Mature;
            bool tall = k is K.TideKelp or K.GlassleafEelgrass or K.CrownBladderweed;
            if (k == K.ButtonLily && !view.Dormant)
            {
                float h = Mathf.Max(.2f, view.Depth - .12f) * scale;
                var top = p + h * Up;
                Rod(p, top, .022f, stem);
                Bud(top - .03f * Up, .33f * scale, .035f, stem);
                if (ripe)
                {
                    for (int i = 0; i < 5; i++) Bud(top + Out(i * 72) * .09f, .085f, .064f, 0xffeaa8);
                    Bud(top + .06f * Up, .068f, .05f, tip);
                }
                return;
            }
            if (k == K.DeeplampCap)
            {
                for (int i = 0; i < 3; i++)
                {
                    var foot = p + Out(offset + 120 * i) * .19f * scale;
                    var crown = foot + Up * ((.47f - i * .12f) * scale);
                    Rod(foot, crown, .048f * scale, 0xe1ccb0);
                    Bud(crown, .165f * scale, .068f * scale, tip);
                    Bud(crown + .04f * Up * scale, .176f * scale, .093f * scale, 0xead4a2);
                }
                return;
            }
            if (k is K.Copperroot or K.RimeTurnip or K.GoldcapSquash)
            {
                if (k == K.GoldcapSquash)
                {
                    for (int i = 0; i < 6; i++)
                        Bud(p + scale * (Out(i * 60) * .128f + Up * .182f), .17f * scale, .21f * scale,
                            ripe ? (i % 2 == 0 ? tip : 0xe68e1eu) : stem);
                    Rod(p, p + .42f * Up * scale, .036f, 0x735031);
                }
                else Bud(p + .035f * Up, .18f * scale, .19f * scale, ripe ? tip : stem);
            }
            if (k is K.Loomflax or K.Brushbean or K.ScarletBrinebrush or K.CrownBladderweed)
            {
                float h = (tall ? 2.56f : .86f) * scale;
                Vector3 crown = p + Up * h;
                Rod(p, crown, .03f * scale, stem);
                for (int i = 0; i < count; i++)
                {
                    var axis = Out(offset + i * 137);
                    var basePoint = p + Up * (h * (.16f + .12f * i));
                    Blade(basePoint, axis, .24f * scale, .19f * scale, .061f * scale,
                        stem, k == K.ScarletBrinebrush ? tip : 0x7ca147);
                    if (ripe && k != K.Loomflax)
                        Bud(basePoint + axis * .1f, .061f, k == K.Brushbean ? .136f : .078f, tip);
                }
                if (k == K.Loomflax && ripe)
                {
                    for (int i = 0; i < 5; i++) Bud(crown + Out(i * 72) * .062f, .059f, .049f, tip);
                    Bud(crown + Up * .035f, .041f, .035f, 0xf9d66a);
                }
                return;
            }
            bool fan = k is K.SiltFan or K.BrineLace or K.MirrorFan;
            bool bead = k is K.Pebblewort or K.Pearlwort or K.SaltButtons or K.ColdstreamTassel or K.CandleThread;
            float height = k switch
            {
                K.TideKelp => Mathf.Min(2.66f, view.Depth - .14f),
                K.GlassleafEelgrass => 1.72f,
                K.BluewaterMoss or K.Pearlwort => .17f,
                K.Pebblewort or K.SaltButtons or K.AnchorCress or K.GoldcapSquash => .32f,
                K.CaveNeedle or K.Inkroot => .76f,
                _ => .52f
            };
            for (int i = 0; i < count; i++)
            {
                var dir = Out(offset * 31 + i * (fan ? 180 : 137));
                float h = Mathf.Max(.08f, height * scale * (1 - i % 3 * .14f));
                float extent = scale * (fan ? .115f + i * .06f : .22f + i % 3 * .065f);
                float width = scale * (k is K.CaveNeedle or K.CandleThread ? .019f :
                    k is K.BluewaterMoss or K.SiltFan ? .137f : k == K.BrookRibbon ? .042f : .078f);
                var point = Blade(p, dir, h, extent, width, stem,
                    !d.Aquatic ? 0x8eb94du : bead && !ripe ? stem : tip);
                if (ripe && bead) Bud(point, .055f, k == K.ColdstreamTassel ? .095f : .05f, tip);
            }
        }

        void Deposit(Vector3 p, K kind, uint tint)
        {
            if (grove) { GroveDeposit(p, kind); return; }
            if (kind == K.LakePearl)
            {
                Bud(p + .05f * Up, .27f, .085f, 0x588785);
                Bud(p + .09f * Up + Z * .16f, .21f, .16f, 0x88aaa3);
                Bud(p + .16f * Up - Z * .05f, .102f, .1f, tint);
                return;
            }
            for (int i = 0; i < 5; i++)
            {
                var center = p + Out(i * 137) * (.08f + i * .057f);
                Bud(center, .135f, (kind == K.Windglass ? .24f : .08f) * (1 + i % 2 * .4f), tint);
            }
        }

        void Fixture(Vector3 p, GardenView v, uint tint, WorldSites sites)
        {
            switch (v.Kind)
            {
                case K.PlantingPeg: Peg(p); break;
                case K.NetFloat:
                    var buoy = p + Up * (v.Depth - .14f);
                    Rod(p, buoy, .012f, 0x87523a);
                    Bud(buoy, .2f, .195f, tint);
                    Bud(buoy, .215f, .06f, 0xf6d89b);
                    break;
                case K.RouteBoard:
                    Rod(p, p + Up * 1.14f, .056f, tint);
                    if (sites == null || v.Destination == 0 || v.Destination > NpcCatalog.PeopleCount) break;
                    var person = NpcCatalog.Residents[v.Destination - 1];
                    string site = person switch
                    {
                        NpcKind.Nell => WorldSites.Shelter,
                        NpcKind.Bram or NpcKind.Clara => WorldSites.Market,
                        NpcKind.Iri => WorldSites.Kiln,
                        NpcKind.Owen or NpcKind.Mara => WorldSites.Inn,
                        NpcKind.Tess => WorldSites.Landing,
                        NpcKind.Ben => WorldSites.Dock,
                        _ => WorldSites.Village
                    };
                    if (!sites.TryFind(site, out var goal)) break;
                    var toward = new Vector3(goal.X - v.Floor.X, 0, goal.Z - v.Floor.Z).normalized;
                    if (toward == Vector3.zero) toward = Z;
                    var tip = p + Up + toward * .52f;
                    Rod(p + Up - toward * .36f, tip, .105f, tint);
                    Rod(tip, tip - toward * .23f + Up * .17f, .055f, 0xffde94);
                    Rod(tip, tip - toward * .23f - Up * .17f, .055f, 0xffde94);
                    break;
                default:
                    // Glazes, pigments and inlays are removable floor medallions.
                    Bud(p, .495f, .057f, 0x6c4c39);
                    Bud(p + Up * .029f, .437f, .067f, tint);
                    for (int i = 0; i < 4; i++)
                        Bud(p + Out(i * 90 + 45) * .26f + Up * .075f, .086f, .024f, 0xf3d695);
                    break;
            }
        }

        void Peg(Vector3 p)
        {
            Rod(p, p + .54f * Up, .027f, 0x9c623d);
            Rod(p + .39f * Up, p + .5f * Up, .047f, 0xf2d08a);
            Bud(p + .54f * Up, .054f, .045f, 0x60412d);
        }

        static Vector3 Out(float angle) => new(Mathf.Cos(angle * Mathf.Deg2Rad), 0, Mathf.Sin(angle * Mathf.Deg2Rad));

        void Vertex(Vector3 p, uint tint, byte opacity = 255)
        {
            vertices.Add(p);
            paint.Add(new Color32((byte)(tint >> 16), (byte)(tint >> 8), (byte)tint, opacity));
        }

        void Tri(int a, int b, int c)
        {
            indices.Add(a); indices.Add(b); indices.Add(c);
        }

        Vector3 Blade(Vector3 p, Vector3 axis, float h, float reach, float radius, uint baseTint, uint tint)
        {
            var side = Vector3.Cross(axis, Up) * radius;
            var mid = p + Up * (h * .68f) + axis * (.31f * reach);
            var point = p + axis * reach + Up * h;
            // Separate backs give fresh normals underwater.
            for (int i = 0; i < 2; i++)
            {
                int n = vertices.Count;
                Vertex(p, baseTint);
                Vertex(mid - side, tint);
                Vertex(mid + side, tint);
                Vertex(point, tint);
                Tri(n, n + 1 + i, n + 2 - i);
                Tri(n + 2 - i, n + 1 + i, n + 3);
            }
            return point;
        }

        void Bud(Vector3 center, float r, float height, uint tint, byte opacity = 255)
        {
            int n = vertices.Count;
            Vertex(center + Up * height, tint, opacity);
            Vertex(center - Up * height, tint, opacity);
            for (int i = 0; i < 6; i++) Vertex(center + r * Out(i * 60), tint, opacity);
            for (int i = 0; i < 6; i++)
            {
                int a = n + 2 + i, b = n + 2 + (i + 1) % 6;
                Tri(n, b, a); Tri(n + 1, a, b);
            }
        }

        void Rod(Vector3 a, Vector3 b, float r, uint tint)
        {
            int n = vertices.Count;
            Vector3 axis = (b - a).normalized;
            Vector3 x = Vector3.Cross(axis, Mathf.Abs(axis.y) > .9f ? X : Up).normalized * r;
            Vector3 y = Vector3.Cross(axis, x);
            for (int i = 0; i < 6; i++)
            {
                var dir = Out(i * 60);
                Vector3 d = dir.x * x + dir.z * y;
                Vertex(a + d, tint);
                Vertex(b + d, tint);
            }
            for (int i = 0; i < 6; i++)
            {
                int p = n + 2 * i, q = n + 2 * ((i + 1) % 6);
                Tri(p, q, p + 1);
                Tri(q, q + 1, p + 1);
            }
        }
    }
}
