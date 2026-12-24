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
    internal sealed class GardenPresentation : IDisposable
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

        public GardenPresentation(Transform owner, Material material)
        {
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
                case K.WaterproofStakeLamp:
                    Rod(p, p + .79f * Up, .047f, 0x76533e);
                    Bud(p + Up * .59f, .16f, .07f, 0x945222);
                    Bud(p + Up * .73f, .14f, .21f, tint, 16);
                    Bud(p + Up * .9f, .18f, .095f, 0xb66b36);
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
