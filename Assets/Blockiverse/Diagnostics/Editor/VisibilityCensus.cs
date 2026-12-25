using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.Editor.Diagnostics
{
    /// <summary>
    /// Counts the terrain submitted at the review route's fixed views in seed 6401, and how much of
    /// it a sight line can reach. Desktop geometry only: it says nothing about milliseconds.
    /// Run in batch mode with -executeMethod Blockiverse.Editor.Diagnostics.VisibilityCensus.Run.
    /// The report goes to TestResults/Diagnostics/visibility-census.txt.
    /// </summary>
    public static class VisibilityCensus
    {
        const int Seed = 6401, Core = 24, Layers = 8;

        sealed class Counted
        {
            public Bounds Box;
            public int Dry, Wet, Leaf, Plant, Water, Draws;
        }

        public static void Run()
        {
            var registry = BlockRegistry.Default;
            var preset = new SurvivalTerrainPreset(registry, WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, Seed));
            var world = preset.GenerateNewWorld();
            var frontier = new FrontierGenerator(Seed, world.Bounds.Height);
            var stream = new FrontierStreamer(world, Seed);
            var report = new StringBuilder();
            Vector2 spawn = new(192, 192), camp = new(180, 216), hill = new(180, 324), meadow = new(609, 182), bank = new(385, 191);
            foreach (var (name, at, to) in new[] { ("spawn", spawn, spawn + Vector2.up), ("camp", camp, camp + Vector2.up),
                ("middle", (camp + hill) / 2, camp), ("hill", hill, camp), ("far", meadow, bank) })
            {
                stream.UnloadAll();
                int radius = stream.ViewChunks, fx = Mathf.FloorToInt(at.x / 16), fz = Mathf.FloorToInt(at.y / 16);
                for (int dz = -radius; dz <= radius; dz++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (dx * dx + dz * dz <= radius * radius) stream.LoadNow(fx + dx, fz + dz);
                int gx = Mathf.RoundToInt(at.x), gz = Mathf.RoundToInt(at.y);
                int ground = gx < world.Bounds.Width ? preset.Sites.SurfaceY(gx, gz) : frontier.SurfaceY(gx, gz);
                var eye = new Vector3(at.x + .5f, Mathf.Max(ground, WorldConstants.SeaLevel) + 2.6f, at.y + .5f);
                Measure(report, name, world, registry, eye, (to - at).normalized);
            }
            Directory.CreateDirectory("TestResults/Diagnostics");
            File.WriteAllText("TestResults/Diagnostics/visibility-census.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        static void Measure(StringBuilder report, string name, VoxelWorld world, BlockRegistry registry, Vector3 eye, Vector2 heading)
        {
            // About the headset's combined view, both eyes.
            var view = Matrix4x4.Perspective(100, 1.12f, .05f, 500) * Matrix4x4.Scale(new Vector3(1, 1, -1)) *
                Matrix4x4.TRS(eye, Quaternion.LookRotation(new Vector3(heading.x, 0, heading.y)), Vector3.one).inverse;
            var planes = GeometryUtility.CalculateFrustumPlanes(view);
            var sky = new VoxelSkyLightMap(world, registry);
            var lamps = new VoxelEmitterIndex(world, registry);
            var sight = new ChunkSightlines(world.Bounds.Height, world.ChunkSize);
            var columns = new HashSet<(int x, int z)>(world.FrontierColumns());
            for (int z = 0; z < Core; z++) for (int x = 0; x < Core; x++) columns.Add((x, z));
            var counted = new Dictionary<ChunkCoordinate, Counted>();
            var watch = new System.Diagnostics.Stopwatch();
            foreach (var (x, z) in columns)
                for (int y = 0; y < Layers; y++)
                {
                    var chunk = new ChunkCoordinate(x, y, z);
                    watch.Start();
                    sight.Set(chunk, sight.Openings(world, registry, chunk));
                    watch.Stop();
                    var box = new Bounds(new Vector3(x * 16 + 8, y * 16 + 8, z * 16 + 8), Vector3.one * 16);
                    if (world.IsChunkEmpty(chunk) || !GeometryUtility.TestPlanesAABB(planes, box)) continue;
                    var solid = ChunkMeshBuilder.Build(world, registry, chunk, out var fluid, out var plants, sky, lamps);
                    if (solid.FaceCount + fluid.FaceCount + plants.FaceCount == 0) continue;
                    var c = counted[chunk] = new Counted { Box = box, Leaf = solid.CutoutTriangleCount, Plant = plants.TriangleCount, Water = fluid.TriangleCount * 2 };
                    for (int i = 0; i < solid.Triangles.Count; i += 3)
                        if (solid.WaterContact != null && solid.WaterContact[solid.Triangles[i]].y > 0) c.Wet++;
                        else c.Dry++;
                    c.Dry += solid.GlassTriangleCount;
                    c.Draws = Math.Sign(c.Dry) + Math.Sign(c.Wet) + Math.Sign(c.Leaf) + Math.Sign(solid.GlassTriangleCount) + 2 * Math.Sign(c.Water) + Math.Sign(c.Plant);
                }
            double openings = watch.Elapsed.TotalMilliseconds;
            sight.Walk(eye);
            watch.Restart();
            for (int i = 0; i < 20; i++) sight.Walk(eye);
            double walk = watch.Elapsed.TotalMilliseconds / 20;
            foreach (var (label, reached, from, to) in new[] { ("in view", false, 0f, 999f), ("reached", true, 0f, 999f),
                ("reached <48", true, 0f, 48f), ("reached 48-96", true, 48f, 96f), ("reached >96", true, 96f, 999f) })
            {
                int chunks = 0, draws = 0;
                long dry = 0, wet = 0, leaf = 0, plant = 0, water = 0;
                foreach (var pair in counted)
                {
                    float distance = Mathf.Sqrt(pair.Value.Box.SqrDistance(eye));
                    if (reached && !sight.Reached(pair.Key) || distance < from || distance >= to) continue;
                    var c = pair.Value;
                    chunks++; draws += c.Draws; dry += c.Dry; wet += c.Wet; leaf += c.Leaf; plant += c.Plant; water += c.Water;
                }
                report.AppendLine($"{name,-7}{label,-14} chunks {chunks,5} draws {draws,5} triangles {dry + wet + leaf + plant + water,8} | dry {dry,7} wet {wet,7} leaf {leaf,7} plant {plant,6} water, two passes {water,7}");
            }
            report.AppendLine($"{name,-7}openings {openings:F0} ms for {columns.Count * Layers} chunks, walk {walk:F2} ms on this PC, eye {eye}");
        }
    }
}
