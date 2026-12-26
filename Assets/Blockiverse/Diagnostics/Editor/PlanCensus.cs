using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.Editor.Diagnostics
{
    /// <summary>
    /// Sizes two frame rate problems on the PC: the crop growth check in seeds 6401 and 2718, and the
    /// terrain drawn along the review route's slow walk back in seed 6401. Counts are exact. Times are
    /// the Editor's, slower than the headset's, so use them as proportions only.
    /// Run in batch mode with -executeMethod Blockiverse.Editor.Diagnostics.PlanCensus.Run; add
    /// -returnsOnly to skip the crops. The report goes to TestResults/Diagnostics/plan-census.txt.
    /// </summary>
    public static class PlanCensus
    {
        const int Core = 24;
        // Triangles of shaped parts from 12 chunks on, by block.
        static readonly Stopwatch FineTime = new(), BothTime = new();
        static int built;
        static readonly Dictionary<string, int> ShapedBy = new();
        sealed class C { public Bounds Box; public int Full, FullDraws, Plant, Far, FarDraws, Away, Coarse, CoarseAway, Up, Down, Shaped; public bool FarOk; public int X, Z; }

        public static void Run()
        {
            var report = new StringBuilder();
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-returnsOnly") < 0) { Growth(report, 6401); Growth(report, 2718); }
            Returns(report);
            report.AppendLine($"far mesh build: fine {FineTime.Elapsed.TotalMilliseconds / built:F3} ms, with coarse {BothTime.Elapsed.TotalMilliseconds / built:F3} ms, {built} chunks");
            foreach (var pair in System.Linq.Enumerable.OrderByDescending(ShapedBy, pair => pair.Value)) report.AppendLine($"shaped {pair.Key} {pair.Value}");
            Directory.CreateDirectory("TestResults/Diagnostics");
            File.WriteAllText("TestResults/Diagnostics/plan-census.txt", report.ToString());
        }

        static void Growth(StringBuilder report, int seed)
        {
            var registry = BlockRegistry.Default;
            var world = new SurvivalTerrainPreset(registry, WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, seed)).GenerateNewWorld();
            var sky = new VoxelSkyLightMap(world, registry);
            var farm = new FarmingService();
            farm.ConfigureDeterministicGrowth(seed);
            farm.ScanAndTrackCrops(world);
            var light = new Stopwatch(); var water = new Stopwatch(); int calls = 0, wet = 0, bright = 0;
            CropGrowthConditions Ask(BlockPosition p)
            {
                calls++;
                light.Start();
                int level = Mathf.RoundToInt(Mathf.Clamp01(VoxelLightSampler.SampleAirLight(world, registry, p, skyLight: sky, simulation: true)) * 15);
                light.Stop(); water.Start();
                bool moist = FarmingService.HasFreshwaterNearby(world, new BlockPosition(p.X, p.Y - 1, p.Z));
                water.Stop();
                if (moist) wet++; if (level >= 7) bright++;
                return new CropGrowthConditions(level, moist);
            }
            farm.TickGrowth(world, 0, Ask);
            for (int round = 1; round <= 4; round++)
            {
                int crops = farm.TrackedCropCount, undecided = 0;
                foreach (var stage in new[] { BlockRegistry.GrainStalk, BlockRegistry.GrainStalk_S1, BlockRegistry.GrainStalk_S2, BlockRegistry.GrainStalk_S3,
                    BlockRegistry.Berrybush, BlockRegistry.Berrybush_S1, BlockRegistry.Berrybush_S2, BlockRegistry.Berrybush_S3, BlockRegistry.Berrybush_S4,
                    BlockRegistry.Reedgrass, BlockRegistry.Reedgrass_S1, BlockRegistry.Reedgrass_S2 })
                {
                    float chance = stage.Value >= BlockRegistry.GrainStalk.Value && stage.Value <= BlockRegistry.GrainStalk_S3.Value ? .35f :
                        FarmingService.IsBerrybushStage(stage) ? .22f : .40f;
                    var at = new List<BlockPosition>(); world.CollectBlockPositions(stage, at);
                    foreach (var p in at) { double roll = DeterministicHash.UnitRoll(seed, p.X, p.Y, p.Z, stage.Value, round); if (roll >= chance * .25f && roll < chance) undecided++; }
                }
                light.Reset(); water.Reset(); calls = wet = bright = 0;
                int changed = 0; var chunks = new HashSet<(int, int, int)>();
                void Count(BlockChange c) { changed++; chunks.Add((c.Position.X >> 4, c.Position.Y >> 4, c.Position.Z >> 4)); }
                world.BlockChanged += Count;
                var all = Stopwatch.StartNew();
                farm.TickGrowth(world, (long)round * world.GrowthIntervalTicks, Ask);
                all.Stop(); world.BlockChanged -= Count;
                report.AppendLine($"growth seed {seed} round {round}: crops {crops}, asked {calls}, undecided by roll {undecided}, moist {wet}, bright {bright}, grew {changed} in {chunks.Count} chunks, total {all.Elapsed.TotalMilliseconds:F1} ms, light {light.Elapsed.TotalMilliseconds:F1}, water {water.Elapsed.TotalMilliseconds:F1}");
            }
        }

        // Triangles whose whole face direction points away from the eye for every place in the chunk.
        static int Away(IReadOnlyList<ushort> indices, Bounds box, Vector3 eye)
        {
            int count = 0;
            for (int i = 0; i < indices.Count; i += 3)
            {
                var v = DistantChunkMesh.Vertices[indices[i]];
                if (v.Nx > 100 && eye.x < box.min.x || v.Nx < -100 && eye.x > box.max.x ||
                    v.Ny > 100 && eye.y < box.min.y || v.Ny < -100 && eye.y > box.max.y ||
                    v.Nz > 100 && eye.z < box.min.z || v.Nz < -100 && eye.z > box.max.z) count++;
            }
            return count;
        }

        static void Returns(StringBuilder report)
        {
            const int Seed = 6401;
            var registry = BlockRegistry.Default;
            var world = new SurvivalTerrainPreset(registry, WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, Seed)).GenerateNewWorld();
            var frontier = new FrontierGenerator(Seed, 128);
            var stream = new FrontierStreamer(world, Seed);
            Vector2 meadow = new(609, 182), bank = new(385, 191), way = (bank - meadow).normalized;
            foreach (int second in new[] { 5, 12, 17, 20, 23, 26, 32, 45 })
            {
                var at = Vector2.Lerp(meadow, bank, second / 60f);
                int fx = Mathf.FloorToInt(at.x / 16), fz = Mathf.FloorToInt(at.y / 16), r = stream.ViewChunks;
                for (int dz = -r; dz <= r; dz++) for (int dx = -r; dx <= r; dx++)
                    if (dx * dx + dz * dz <= r * r) stream.LoadNow(fx + dx, fz + dz);
                var eye = new Vector3(at.x + .5f, Mathf.Max(frontier.SurfaceY(Mathf.RoundToInt(at.x), Mathf.RoundToInt(at.y)), WorldConstants.SeaLevel) + 2.6f, at.y + .5f);
                var view = Matrix4x4.Perspective(100, 1.12f, .05f, 500) * Matrix4x4.Scale(new Vector3(1, 1, -1)) *
                    Matrix4x4.TRS(eye, Quaternion.LookRotation(new Vector3(way.x, 0, way.y)), Vector3.one).inverse;
                var planes = GeometryUtility.CalculateFrustumPlanes(view);
                var sky = new VoxelSkyLightMap(world, registry);
                var lamps = new VoxelEmitterIndex(world, registry);
                var sight = new ChunkSightlines(world.Bounds.Height, 16);
                var columns = new HashSet<(int x, int z)>(world.FrontierColumns());
                for (int z = 0; z < Core; z++) for (int x = 0; x < Core; x++) columns.Add((x, z));
                foreach (var (x, z) in columns) for (int y = 0; y < 8; y++)
                { var c = new ChunkCoordinate(x, y, z); sight.Set(c, sight.Openings(world, registry, c)); }
                sight.Walk(eye);
                var list = new List<C>();
                foreach (var (x, z) in columns) for (int y = 0; y < 8; y++)
                {
                    var chunk = new ChunkCoordinate(x, y, z);
                    var box = new Bounds(new Vector3(x * 16 + 8, y * 16 + 8, z * 16 + 8), Vector3.one * 16);
                    if (world.IsChunkEmpty(chunk) || !sight.Reached(chunk) || !GeometryUtility.TestPlanesAABB(planes, box)) continue;
                    var solid = ChunkMeshBuilder.Build(world, registry, chunk, out var fluid, out var plants, sky, lamps);
                    if (solid.FaceCount + fluid.FaceCount + plants.FaceCount == 0) continue;
                    int wetT = 0, dryT = 0;
                    for (int i = 0; i < solid.Triangles.Count; i += 3) if (solid.WaterContact != null && solid.WaterContact[solid.Triangles[i]].y > 0) wetT++; else dryT++;
                    var c = new C { Box = box, X = x, Z = z, Plant = plants.TriangleCount,
                        Full = dryT + wetT + solid.GlassTriangleCount + solid.CutoutTriangleCount + 2 * fluid.TriangleCount,
                        FullDraws = Math.Sign(dryT) + Math.Sign(wetT) + Math.Sign(solid.CutoutTriangleCount) + Math.Sign(solid.GlassTriangleCount) + 2 * Math.Sign(fluid.TriangleCount) };
                    FineTime.Start(); DistantChunkMesh.Build(world, registry, chunk, solid, fluid); FineTime.Stop();
                    BothTime.Start(); c.FarOk = DistantChunkMesh.Build(world, registry, chunk, solid, fluid, coarse: true); BothTime.Stop(); built++;
                    if (c.FarOk) { c.Away = Away(DistantChunkMesh.SolidIndices, box, eye) + Away(DistantChunkMesh.WaterIndices, box, eye); foreach (bool wet in new[] { false, true })
                    {
                        var part = wet ? DistantChunkMesh.CoarseWaterIndices : DistantChunkMesh.CoarseSolidIndices;
                        c.Coarse += part.Count / 3; c.CoarseAway += Away(part, box, eye);
                        int fine = 0; foreach (int i in DistantChunkMesh.SolidIndices) fine = Mathf.Max(fine, i + 1); foreach (int i in DistantChunkMesh.WaterIndices) fine = Mathf.Max(fine, i + 1);
                        for (int i = 0; i < part.Count; i += 3) if (part[i] < fine)
                        {
                            c.Shaped++;
                            var v = DistantChunkMesh.Vertices; Vector3 p0 = v[part[i]].Position, n = Vector3.Cross(v[part[i + 1]].Position - p0, v[part[i + 2]].Position - p0).normalized;
                            Vector3 m = (p0 + v[part[i + 1]].Position + v[part[i + 2]].Position) / 3 - n * .02f;
                            string id = registry.Get(world.GetBlock(new BlockPosition(Mathf.FloorToInt(m.x), Mathf.FloorToInt(m.y), Mathf.FloorToInt(m.z)))).CanonicalId + (wet ? " (water)" : "");
                            if (new Vector2(box.center.x - eye.x, box.center.z - eye.z).magnitude >= 192) ShapedBy[id] = ShapedBy.GetValueOrDefault(id) + 1;
                        }
                    }
                    foreach (var indices in new[] { DistantChunkMesh.SolidIndices, DistantChunkMesh.WaterIndices })
                        for (int i = 0; i < indices.Count; i += 3) { var v = DistantChunkMesh.Vertices[indices[i]]; if (v.Ny > 100) c.Up++; else if (v.Ny < -100) c.Down++; }
                    c.Far = (DistantChunkMesh.SolidIndices.Count + DistantChunkMesh.WaterIndices.Count) / 3; c.FarDraws = Math.Sign(DistantChunkMesh.SolidIndices.Count) + Math.Sign(DistantChunkMesh.WaterIndices.Count); }
                    list.Add(c);
                }
                var row = new StringBuilder($"return {second,2} s x {at.x:F0}: ");
                foreach (int cut in new[] { 7, 6, 5, 4, 3 })
                {
                    long nearT = 0, farT = 0, plantN = 0, plantF = 0; int nearD = 0, farD = 0, plantD = 0; var merged = new HashSet<(int, int, int)>(); var far = new Dictionary<int, long>();
                    foreach (var c in list)
                    {
                        int dx = c.X - fx, dz = c.Z - fz, d2 = dx * dx + dz * dz; bool isFar = d2 >= cut * cut && c.FarOk;
                        if (c.Plant > 0) { plantD++; if (isFar) plantF += c.Plant; else plantN += c.Plant; }
                        if (isFar) { farT += c.Far; farD += c.FarDraws; if (c.Far > 0) { merged.Add((c.X, c.Z, 0)); if (c.FarDraws > 1) merged.Add((c.X, c.Z, 1)); } int ring = (int)Math.Sqrt(d2) / 6; far[ring] = far.GetValueOrDefault(ring) + c.Far; }
                        else { nearT += c.Full; nearD += c.FullDraws; }
                    }
                    row.Append($"| cut {cut}: near {nearT / 1000}k/{nearD} far {farT / 1000}k/{farD} (by column {merged.Count}) plants near {plantN / 1000}k far {plantF / 1000}k/{plantD} total {(nearT + farT + plantN + plantF) / 1000}k/{nearD + farD + plantD} ");
                    if (cut == 7) { row.Append("far rings of 6 chunks:"); foreach (var k in new SortedDictionary<int, long>(far)) row.Append($" {k.Key * 6}+:{k.Value / 1000}k"); row.Append(' '); }
                }
                foreach (var (from, to) in new[] { (7, 12), (12, 15), (15, 18), (18, 99) })
                {
                    long tri = 0, away = 0, coarse = 0, coarseAway = 0, up = 0, down = 0, plants = 0, shaped = 0;
                    foreach (var c in list)
                    {
                        double d = Math.Sqrt((c.X - fx) * (c.X - fx) + (c.Z - fz) * (c.Z - fz));
                        if (!c.FarOk || d < from || d >= to) continue;
                        tri += c.Far; away += c.Away; coarse += c.Coarse; coarseAway += c.CoarseAway; up += c.Up; down += c.Down; plants += c.Plant; shaped += c.Shaped;
                    }
                    row.Append($"| rings {from}-{to}: far {tri / 1000}k, facing away {away / 1000}k, up {up / 1000}k, down {down / 1000}k, coarse {coarse / 1000}k, of it facing away {coarseAway / 1000}k, plants {plants / 1000}k, shaped {shaped / 1000}k ");
                }
                report.AppendLine(row.ToString());
            }
        }
    }
}
