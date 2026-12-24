using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

// Synchronous CPU cost of the engine-free stages along the review route's centreline.
// It intentionally omits worker contention, renderer callbacks and the streaming radius.
internal static class FrontierSweep
{
    const int Seed = 6401, Width = 384, Height = 128, Edge = WorldConstants.ChunkSize;
    // (385,191) -> (609,182). Every visited point lies in the same row.
    const int First = 385 / Edge, Last = 609 / Edge, Row = 191 / Edge;
    const int Warmup = 2, Passes = 16;

    sealed class Samples
    {
        readonly List<double> times = new(), bytes = new();
        long start, allocated;

        public void Begin()
        {
            allocated = GC.GetAllocatedBytesForCurrentThread();
            start = Stopwatch.GetTimestamp();
        }

        public void End(bool record)
        {
            long elapsed = Stopwatch.GetTimestamp() - start;
            long size = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (!record) return;
            times.Add(elapsed * 1000d / Stopwatch.Frequency);
            bytes.Add(size);
        }

        static object Distribution(List<double> items)
        {
            items.Sort();
            double At(int p) => items[(items.Count * p - 1) / 100];
            return new { samples = items.Count, p50 = At(50), p95 = At(95), p99 = At(99), max = items[^1] };
        }

        public object Summary() => new { elapsedMs = Distribution(times), allocatedBytes = Distribution(bytes) };
    }

    public static int Run()
    {
        var world = new VoxelWorld(new WorldBounds(Width, Height, Width), Edge, Seed, TerrainRevision.SpacedVegetation);
        var sky = new VoxelSkyLightMap(world, BlockRegistry.Default);
        var lamps = new VoxelEmitterIndex(world, BlockRegistry.Default);
        var generator = new FrontierGenerator(Seed, Height);
        var lights = new List<BlockPosition>();
        var generate = new Samples();
        var adopt = new Samples();
        var exposure = new Samples();
        var emitters = new Samples();
        var release = new Samples();
        // Exercise palette misses as well as saved emitters and replays.
        for (int x = First; x <= Last; x += 3)
            world.RecordUnloadedChange(Lamp(x), BlockRegistry.Glowwick);
        int restored = 0;
        for (int pass = -Warmup; pass < Passes; pass++)
        {
            bool record = pass >= 0;
            for (int i = 0; i <= Last - First; i++)
            {
                int x = pass % 2 == 0 ? First + i : Last - i;
                generate.Begin();
                var column = new VoxelWorld(new WorldBounds(1, Height, 1), Edge, Seed, world.TerrainRevision);
                column.LoadFrontierColumn(x, Row);
                generator.Generate(column, x, Row);
                generate.End(record);

                adopt.Begin();
                world.AdoptFrontierColumn(column, x, Row);
                int edits = world.ReapplyChanges(x, Row);
                adopt.End(record);

                exposure.Begin();
                sky.LoadColumn(x, Row);
                exposure.End(record);

                emitters.Begin();
                lamps.LoadColumn(x, Row);
                emitters.End(record);

                bool edited = (x - First) % 3 == 0;
                if (edits != (edited ? 1 : 0) || !world.IsFrontierColumnLoaded(x, Row))
                    throw new InvalidOperationException($"Column {x} did not restore the expected edits.");
                if (!edited) continue;
                lights.Clear();
                lamps.CollectInRange(Lamp(x), Lamp(x), lights);
                if (lights.Count != 1 || world.GetBlock(Lamp(x)) != BlockRegistry.Glowwick)
                    throw new InvalidOperationException($"Missing or duplicated saved lamp in column {x}.");
                if (record) restored++;
            }
            for (int x = First; x <= Last; x++)
            {
                release.Begin();
                world.UnloadFrontierColumn(x, Row);
                sky.UnloadColumn(x, Row);
                lamps.UnloadColumn(x, Row);
                release.End(record);
            }
            if (lamps.Count != 0 || lamps.BucketCount != 0 || world.FrontierColumnCount != 0)
                throw new InvalidOperationException("Frontier resources remained after release.");
        }
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            scope = "Desktop CPU only, isolated column operations. No Unity, devices, frames or rendering.",
            runtime = Environment.Version.ToString(), seed = Seed, terrainRevision = world.TerrainRevision.ToString(),
            firstColumn = First, lastColumn = Last, row = Row,
            warmups = Warmup, passes = Passes, savedLampsVerified = restored,
            stages = new
            {
                generation = generate.Summary(), adoptionAndReplay = adopt.Summary(), sky = exposure.Summary(),
                emitterIndex = emitters.Summary(), release = release.Summary()
            }
        }, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    static BlockPosition Lamp(int x) => new BlockPosition(x * Edge + 8, Height - 2, Row * Edge + 8);
}
