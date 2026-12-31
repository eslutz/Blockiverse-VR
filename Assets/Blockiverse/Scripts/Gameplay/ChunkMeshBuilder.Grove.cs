using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Gameplay
{
    // Grove uses the same cutout stream, lighting attributes and target layers as
    // the flat artwork. These templates are built once, then only read by mesh
    // workers. The reduced mesh shares vertices and draws just the main forms.
    public static partial class ChunkMeshBuilder
    {
        static class GrovePlants
        {
            readonly struct Point
            {
                public readonly Vector3 Position, Normal;
                public readonly Vector2 Uv;
                public Point(Vector3 p, Vector3 n, Vector2 uv) =>
                    (Position, Normal, Uv) = (p, n.normalized, uv);
            }

            sealed class Template
            {
                public readonly Point[] Points;
                public readonly int[] Main, Detail;

                public Template(Shape shape)
                {
                    Points = shape.Points.ToArray();
                    Main = shape.Main.ToArray();
                    Detail = shape.Detail.ToArray();
                }
            }

            // Pick texel centres in the opaque cores of the authored Grove
            // artwork. Constant UV per solid gives a faceted colour without
            // alpha holes or a new material. Keep all four lighting channels.
            static Vector2 Paint(BlockId tile, int x, int y)
            {
                int index = BlockVisualAtlas.GetTileIndex(tile);
                float u = index % BlockVisualAtlas.Columns * BlockVisualAtlas.TileStridePixels;
                float v = index / BlockVisualAtlas.Columns * BlockVisualAtlas.TileStridePixels;
                const float centre = BlockVisualAtlas.TilePaddingPixels + .5f;
                return new Vector2((u + x + centre) / BlockVisualAtlas.AtlasWidthPixels,
                    1f - (v + y + centre) / BlockVisualAtlas.AtlasHeightPixels);
            }

            static readonly Vector2
                leaf = Paint(B.MeadowTuft, 14, 16), lime = Paint(B.MeadowTuft, 10, 16),
                dark = Paint(B.MeadowTuft, 10, 26), wood = Paint(B.BranchwoodLog, 16, 18),
                bark = Paint(B.LooseLoam, 11, 25), straw = Paint(B.DrygrassTuft, 15, 27),
                strawTip = Paint(B.DrygrassTuft, 11, 17), orange = Paint(B.FallenLeaves, 24, 17),
                berry = Paint(B.Berrybush_S5, 16, 20), cream = Paint(B.SaltReed, 11, 9),
                golden = Paint(B.GrainStalk_S4, 15, 8), sage = Paint(B.WindrootShrub, 13, 5),
                ice = Paint(B.FrostFern, 15, 10), cold = Paint(B.FrostFern, 7, 21);

            static readonly Vector3 Up = Vector3.up;
            static readonly Dictionary<BlockId, Template> models = Catalog();

            static Dictionary<BlockId, Template> Catalog()
            {
                var result = new Dictionary<BlockId, Template>();
                void Add(BlockId id, Shape shape) => result.Add(id, new Template(shape));

                Add(B.MeadowTuft, Tuft(false));
                Add(B.DrygrassTuft, Tuft(true));
                Add(B.WildflowerCluster, Flowers());
                Add(B.FrostFern, Fern());
                Add(B.Thornbrush, Shrub(true, false));
                Add(B.DuneSage, Shrub(false, true));
                Add(B.WindrootShrub, Shrub(false, false));
                Add(B.HangingReed, Hanging());
                Add(B.SaltReed, Reeds(3, true));
                Add(B.MossCarpet, Carpet(false));
                Add(B.SnowLichen, Carpet(true));
                Add(B.FallenLeaves, Litter());

                void Stages(BlockId[] chain, System.Func<int, Shape> make)
                {
                    for (int stage = 0; stage < chain.Length; stage++) Add(chain[stage], make(stage));
                }

                Stages(new[] { B.GrainStalk, B.GrainStalk_S1, B.GrainStalk_S2, B.GrainStalk_S3, B.GrainStalk_S4 }, Grain);
                Stages(new[] { B.Berrybush, B.Berrybush_S1, B.Berrybush_S2, B.Berrybush_S3, B.Berrybush_S4, B.Berrybush_S5 }, Bush);
                Stages(new[] { B.Reedgrass, B.Reedgrass_S1, B.Reedgrass_S2, B.Reedgrass_S3 }, stage => Reeds(stage, false));
                Stages(new[] { B.Sapling, B.Sapling_S1, B.Sapling_S2 }, Sapling);
                return result;
            }

            static Vector3 Radial(float degrees) =>
                new(Mathf.Cos(degrees * Mathf.Deg2Rad), 0f, Mathf.Sin(degrees * Mathf.Deg2Rad));

            // Four shared vertices for a tapered blade, six for a triangular
            // stem or a little angular crown. Bias normals skyward so thin
            // foliage retains the daylight and indirect light of its cell.
            sealed class Shape
            {
                public readonly List<Point> Points = new();
                public readonly List<int> Main = new(), Detail = new();

                public void Blade(Vector3 root, Vector3 tip, float width, Vector2 paint, bool detail = false)
                {
                    Vector3 axis = (tip - root).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, axis);
                    side = side.sqrMagnitude < .0001f ? Vector3.right : side.normalized;
                    Vector3 vein = Vector3.Cross(axis, side);
                    if (vein.y < 0) vein = -vein;
                    int i = Points.Count;
                    Points.Add(new Point(root - side * width, Vector3.up - side, paint));
                    Points.Add(new Point(root + side * width, Vector3.up + side, paint));
                    Points.Add(new Point(Vector3.Lerp(root, tip, .36f) + vein * (.68f * width), Vector3.up + vein, paint));
                    Points.Add(new Point(tip, Vector3.up + axis * .34f, paint));
                    var indices = detail ? Detail : Main;
                    Tri(indices, i, i + 2, i + 1);
                    Tri(indices, i, i + 3, i + 2);
                    Tri(indices, i + 2, i + 3, i + 1);
                    Tri(indices, i + 1, i + 3, i);
                }

                // A paired spray shares a raised midrib. Six vertices keep even
                // the five-fruit bush inside the near-mesh budget of 96 vertices.
                public void Spray(Vector3 root, Vector3 outward, float size, Vector2 paint)
                {
                    int i = Points.Count;
                    Vector3 side = Vector3.Cross(Up, outward);
                    Points.Add(new Point(root, Up, paint));
                    Points.Add(new Point(root + (outward * .42f + Up * .49f) * size, Up, paint));
                    for (int n = 0; n < 2; n++)
                    {
                        Vector3 d = side * (n == 0 ? -1 : 1);
                        Points.Add(new Point(root + (outward * .18f + d * .65f + Up * .16f) * size, Up + d, paint));
                        Points.Add(new Point(root + (outward * .81f + d * .92f + Up * (n == 0 ? .23f : .68f)) * size,
                            Up + outward * .7f + d * .32f, paint));
                        int a = i + 2 + n * 2, b = a + 1;
                        if (n == 0) (a, b) = (b, a);
                        Tri(Detail, i, i + 1, a);
                        Tri(Detail, i, a, b);
                        Tri(Detail, i, b, i + 1);
                        Tri(Detail, i + 1, b, a);
                    }
                }

                public void Stem(Vector3 root, Vector3 tip, float width, Vector2 paint, bool detail = false)
                {
                    int i = Points.Count;
                    var indices = detail ? Detail : Main;
                    for (int k = 0; k < 3; k++)
                    {
                        Vector3 n = Radial(120 * k);
                        Points.Add(new Point(root + n * width, Vector3.up + n, paint));
                        Points.Add(new Point(tip + n * width * .72f, Vector3.up + n, paint));
                        int a = i + k * 2, b = i + (k + 1) % 3 * 2;
                        Tri(indices, a, a + 1, b);
                        Tri(indices, b, a + 1, b + 1);
                    }
                    Tri(indices, i + 1, i + 5, i + 3);
                    Tri(indices, i, i + 2, i + 4);
                }

                public void Bud(Vector3 p, float radius, float height, Vector2 paint, bool detail = false)
                {
                    int i = Points.Count;
                    var indices = detail ? Detail : Main;
                    Points.Add(new Point(p + Vector3.up * height, Vector3.up, paint));
                    Points.Add(new Point(p - Vector3.up * height, Vector3.up, paint));
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 n = Radial(90 * k + 45);
                        Points.Add(new Point(p + n * radius, Vector3.up * .65f + n, paint));
                        int a = i + 2 + k, b = i + 2 + (k + 1) % 4;
                        Tri(indices, i, b, a);
                        Tri(indices, i + 1, a, b);
                    }
                }

                static void Tri(List<int> list, int a, int b, int c)
                {
                    list.Add(a);
                    list.Add(b);
                    list.Add(c);
                }
            }

            static Shape Tuft(bool dry)
            {
                var s = new Shape();
                for (int k = 0; k < 9; k++)
                {
                    Vector3 d = Radial(137 * k);
                    bool fringe = k >= 4;
                    Vector2 paint = dry ? (k % 2 == 0 ? straw : strawTip) : (k % 3 == 1 ? lime : k % 2 == 0 ? leaf : dark);
                    float height = (dry ? .62f : .5f) - (fringe ? .16f : 0) - (k % 4) * .046f;
                    var root = Radial(120 * (k % 3)) * .055f;
                    s.Blade(root, root + d * (fringe ? .27f : .13f) + Up * height, fringe ? .031f : .039f, paint, fringe);
                }
                return s;
            }

            static Shape Flowers()
            {
                var s = new Shape();
                for (int i = 0; i < 2; i++)
                {
                    var basePoint = Radial(180 * i) * .11f;
                    var head = basePoint * 1.3f + Up * (.56f - i * .14f);
                    s.Stem(basePoint, head, .014f, dark, i != 0);
                    var fork = Vector3.Lerp(basePoint, head, .56f);
                    var bud = fork + Radial(i * 180 + 91) * .118f + Up * .112f;
                    s.Stem(fork, bud, .009f, leaf, true);
                    s.Bud(bud, .036f, .048f, i == 0 ? strawTip : cream, true);
                    s.Blade(basePoint + Up * .05f, basePoint + Radial(i * 180 + 58) * .19f + Up * .29f, .062f, leaf, i != 0);
                    s.Bud(head + Up * .025f, .049f, .04f, golden, i != 0);
                    for (int j = 0; j < 5; j++)
                        s.Blade(head + Radial(72 * j) * .135f + Up * (.033f + .012f * (j % 2)),
                            head, .047f, i == 0 ? cream : strawTip, i != 0);
                }
                return s;
            }

            static Shape Fern()
            {
                var s = new Shape();
                for (int i = 0; i < 4; i++)
                {
                    var d = Radial(i * 137);
                    var end = d * (.2f + .05f * i) + Up * (.6f - .09f * i);
                    s.Blade(Vector3.zero, end, .072f, i % 2 == 0 ? ice : cold, i > 1);
                    for (int j = 0; j < 4; j++)
                    {
                        var p = end * (.25f + .14f * j);
                        s.Blade(p, p + Radial(i * 137 + (j % 2 == 0 ? -68 : 68)) * (.16f - .018f * j) + Up * .076f,
                            .047f, j % 2 == 0 ? ice : cold, true);
                    }
                }
                return s;
            }

            static Shape Shrub(bool thorny, bool sandy)
            {
                var s = new Shape();
                Vector3 trunk = Up * (thorny ? .43f : sandy ? .235f : .37f);
                // Windroot grows with a pronounced lean. Dune sage hugs the sand.
                Vector3 lean = thorny || sandy ? Vector3.zero : Vector3.right * .13f;
                trunk += lean * .52f;
                s.Stem(Vector3.zero, trunk, .06f, bark);
                s.Bud(trunk, sandy ? .31f : .24f, sandy ? .142f : .22f, thorny ? straw : sage);
                for (int i = 0; i < 5; i++)
                {
                    var d = Radial(137 * i);
                    var end = d * (sandy ? .29f : .25f) + lean +
                        Up * (sandy ? .19f + i * .033f : .26f + i * .073f);
                    s.Stem(trunk * .36f, end, .028f, wood, true);
                    s.Bud(end, .18f, sandy ? .104f : .145f, sandy && i % 2 == 0 ? straw : sage, true);
                    s.Blade(end, end + d * .112f + lean * .4f + Up * (thorny ? .25f : sandy ? .096f : .17f),
                        thorny ? .028f : .079f, thorny ? cream : sandy ? strawTip : lime, true);
                }
                return s;
            }

            static Shape Hanging()
            {
                var s = new Shape();
                for (int i = 0; i < 4; i++)
                {
                    var foot = Radial(103 * i) * .21f;
                    var end = foot * 1.2f + Up * (.93f - i * .14f);
                    s.Stem(foot, end, .024f, dark, i > 1);
                    s.Blade(end, end + Radial(103 * i) * .18f - Up * .32f, .075f, leaf, i > 1);
                    s.Blade(end - Up * .16f, end + Radial(103 * i + 80) * .15f - Up * .46f, .048f, lime, true);
                }
                return s;
            }

            static Shape Reeds(int stage, bool salt)
            {
                var s = new Shape();
                for (int i = 0; i <= stage; i++)
                {
                    var d = Radial(140 * i);
                    var foot = d * (salt ? .145f : .096f);
                    var end = foot * 1.53f + Up * ((salt ? .249f : .22f) + .207f * stage - .062f * i);
                    s.Stem(foot, end, salt ? .022f : .017f, salt ? sage : dark, i >= 2);
                    var node = Vector3.Lerp(foot, end, .42f);
                    s.Blade(node, node + Radial(140 * i + 75) * (salt ? .19f : .105f) +
                        Up * (salt ? .081f : .135f), .032f, salt ? cold : leaf, true);
                    s.Blade(foot, end * .74f + d * .20f, .06f, salt ? dark : lime, i > 0);
                    if (stage == 3)
                        s.Bud(end, salt ? .063f : .039f, salt ? .074f : .128f, salt ? cream : strawTip, i > 0);
                }
                return s;
            }

            static Shape Carpet(bool lichen)
            {
                var s = new Shape();
                var shade = lichen ? Paint(B.SnowLichen, 8, 19) : Paint(B.MossCarpet, 17, 5);
                var light = lichen ? Paint(B.SnowLichen, 6, 17) : Paint(B.MossCarpet, 10, 5);
                s.Bud(Up * .015f, lichen ? .31f : .42f, lichen ? .031f : .049f, shade);
                for (int i = 0; i < 4; i++)
                    s.Bud(Radial((lichen ? 126 : 99) * i) * .24f + Up * .019f,
                        lichen ? .157f : .21f, (lichen ? .049f : .071f) - .009f * i, i % 2 == 0 ? light : shade, true);
                return s;
            }

            static Shape Litter()
            {
                var s = new Shape();
                for (int i = 0; i < 4; i++)
                {
                    var p = Radial(137 * i) * .22f + Up * .017f;
                    var d = Radial(137 * i + 83) * .165f;
                    s.Blade(p - d, p + d + Up * .012f, .092f, i == 0 ? orange : i == 1 ? straw : wood, i > 1);
                }
                return s;
            }

            static Shape Grain(int stage)
            {
                var s = new Shape();
                for (int i = 0; i <= stage / 2; i++)
                {
                    var d = Radial(129 * i);
                    var foot = d * .08f;
                    var tip = d * .13f + Up * (.17f + .166f * stage - i * .06f);
                    s.Stem(foot, tip, .024f, stage == 4 ? straw : leaf, i != 0);
                    for (int k = 0; k <= stage; k++)
                    {
                        var joint = Vector3.Lerp(foot, tip, .1f + k * .12f);
                        s.Blade(joint, joint + Radial(127 * k + 129 * i) * .135f + Up * (.105f + stage * .021f),
                            .044f, stage == 4 ? strawTip : lime, i + k > 0);
                    }
                    if (stage >= 3) s.Bud(tip, .067f, .135f, stage == 4 ? golden : sage, i != 0);
                }
                return s;
            }

            static Shape Bush(int stage)
            {
                var s = new Shape();
                var trunk = Up * (.208f + stage * .089f);
                s.Stem(Vector3.zero, trunk, .03f, bark);
                s.Bud(trunk, .125f + stage * .024f, .098f + stage * .016f, leaf);
                for (int i = 0; i < 3; i++)
                {
                    var axis = Radial(120 * i);
                    var tip = trunk * (.74f + .08f * i) + axis * (.126f + stage * .033f);
                    s.Stem(trunk * .31f, tip, .018f, wood, true);
                    s.Bud(tip, .124f + stage * .012f, .09f + stage * .014f, i == 1 ? sage : dark);
                    s.Spray(tip + Up * (.042f + .007f * stage), axis, .142f + .012f * stage, i == 2 ? leaf : lime);
                }
                for (int i = 0; i < stage; i++)
                {
                    var axis = Radial(120 * (i % 3));
                    var point = trunk * (.74f + .08f * (i % 3)) + axis * (.126f + stage * .033f);
                    s.Bud(point + Radial(120 * (i % 3) + (i < 3 ? -32 : 32)) *
                        (.107f + stage * .011f) + Up * (i < 3 ? .056f : -.035f), .061f, .066f, berry, true);
                }
                return s;
            }

            static Shape Sapling(int stage)
            {
                var s = new Shape();
                var top = Up * (.246f + stage * .256f);
                s.Stem(Vector3.zero, top, .047f + stage * .017f, wood);
                s.Bud(top, .137f + stage * .071f, .116f + stage * .054f, lime);
                for (int i = 0; i < 2 + 2 * stage; i++)
                {
                    var basePoint = top * (.35f + i * .092f);
                    var end = basePoint + Radial(137 * i) * (.118f + stage * .053f) + Up * .067f;
                    s.Stem(basePoint, end, .022f, bark, true);
                    s.Bud(end, .103f + stage * .038f, .081f + stage * .027f, i % 2 == 0 ? leaf : dark, true);
                }
                return s;
            }


            public static bool Draw(Buffers buffers, BlockPosition position, BlockId id, Color color,
                bool decal, out int faceCount)
            {
                faceCount = 0;
                if (!models.TryGetValue(id, out var model)) return false;
                float yaw = PlacePlantTarget(buffers.FoliageTargets, position, decal, out var centre, out float height) * 2f;
                float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);

                int start = buffers.FoliageVertices.Count;
                foreach (var point in model.Points)
                {
                    var p = point.Position;
                    var n = point.Normal;
                    buffers.FoliageVertices.Add(centre + new Vector3(
                        c * p.x - s * p.z, Mathf.Max(0, p.y) * height, s * p.x + c * p.z));
                    buffers.FoliageNormals.Add(new Vector3(c * n.x - s * n.z, n.y, s * n.x + c * n.z));
                    buffers.FoliageUvs.Add(point.Uv);
                    buffers.FoliageColors.Add(color);
                }
                foreach (int i in model.Main) buffers.FoliageTriangles.Add(start + i);
                foreach (int i in model.Detail) buffers.FoliageDetail.Add(start + i);
                faceCount = (model.Main.Length + model.Detail.Length) / 3;
                return true;
            }
        }
    }
}
