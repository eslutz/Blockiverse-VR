using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

// Replay the positions in a Review scenario receipt against newly generated terrain.
// This is a host CPU and geometry control. It cannot reproduce a renderer or a save.
internal static class ScenarioProfile
{
    sealed class Sky : INpcEnvironment
    {
        public int Level, Queries;
        public int LightAt(BlockPosition p) { ++Queries; return Level; }
    }

    // Nominal pose in BlockiverseReviewRoute.Position, before any tracking correction.
    const float StandingEye = 1.7f;
    const int SwimDepth = 2;

    public static int Run(string path)
    {
        try
        {
            return Profile(path);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or JsonException or
            KeyNotFoundException or FormatException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Cannot profile Review receipt: {ex.Message}");
            return 2;
        }
    }

    static int Profile(string path)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        using var receipt = JsonDocument.Parse(File.ReadAllBytes(path));
        var root = receipt.RootElement;
        if (root.GetProperty("status").GetString() != "complete" ||
            root.GetProperty("package").GetString() != "dev.ericslutz.blockiversevr.review")
            throw new InvalidDataException("Expected a completed Review scenario receipt.");
        int seed = root.GetProperty("seed").GetInt32();
        var legs = new Dictionary<string, JsonElement>();
        foreach (var leg in root.GetProperty("legs").EnumerateArray())
        {
            string name = leg.GetProperty("name").GetString();
            if (string.IsNullOrWhiteSpace(name) || !legs.TryAdd(name, leg))
                throw new InvalidDataException("Missing or duplicated scenario name.");
        }
        if (!legs.TryGetValue("day-camp", out var camp) || !legs.TryGetValue("underwater", out var swim))
            throw new InvalidDataException("Both day-camp and underwater are required.");
        var settings = WorldGenerationSettings.CreateSurvivalTerrain(384, 128, 384, 16, seed);
        var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
        var world = preset.GenerateNewWorld();
        var from = camp.GetProperty("from");
        int x = (int)MathF.Round(Coordinate(from, "x", world.Bounds.Width));
        int z = (int)MathF.Round(Coordinate(from, "y", world.Bounds.Depth));
        int y = Math.Max(preset.Sites.SurfaceY(x, z), WorldConstants.SeaLevel) + 1;
        var feet = new BlockPosition(x, y, z);
        Console.Error.WriteLine($"Seed {seed}, camp {feet}. Static water and controlled light. No rendering.");
        CheckWater(world, swim, root.GetProperty("hz").GetDouble());
        var sky = new Sky();
        var host = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, sky);
        var player = new[] { new NpcPlayer("walker", feet, new Inventory()) };

        // Keep timing independent of console I/O. Record setup separately from
        // a whole day. Use the game's longer daylight and shorter night.
        int step = NpcSimulation.Period, warmup = 60 * WorldConstants.TicksPerSecond;
        var samples = new Sample[(warmup + WorldConstants.TicksPerDay) / step];
        double offset = SimulationTime.SolarTick(camp.GetProperty("phase").GetSingle()) - warmup;
        for (int i = 0; i < samples.Length; ++i)
        {
            int tick = i * step;
            float phase = SimulationTime.SolarPhase(tick, offset);
            sky.Level = WorldConstants.IsDay(phase) ? 15 : 3;
            sky.Queries = 0;
            long startBytes = GC.GetAllocatedBytesForCurrentThread();
            long begin = Stopwatch.GetTimestamp();
            bool ran = host.Advance(tick, phase, player);
            long duration = Stopwatch.GetTimestamp() - begin;
            long bytes = GC.GetAllocatedBytesForCurrentThread() - startBytes;
            if (!ran || host.Actors.Count > NpcCatalog.MaxActors)
                throw new InvalidOperationException($"Simulation cadence or population changed at tick {tick}.");
            int inRange = 0, close = 0;
            for (int j = 0; j < host.Actors.Count; j++)
            {
                var at = host.Actors[j].Feet;
                float dy = (at.Y + .8f) - (feet.Y + StandingEye);
                float d = (at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z) + dy * dy;
                if (d <= NpcCatalog.ViewRadius * NpcCatalog.ViewRadius) ++inRange;
                if (d <= 100) ++close;
            }
            samples[i] = new Sample
            {
                Tick = tick - warmup, Light = sky.Level, Total = host.Actors.Count, InRange = inRange,
                Close = close, Probes = sky.Queries, Work = host.LastDecision,
                Microseconds = duration * 1e6 / Stopwatch.Frequency, Bytes = bytes
            };
        }

        Console.WriteLine("tick,light,total,inRange,within10,decisions,searches,nodes,probes,deferred,blocked,failed,queued,us,bytes");
        foreach (var s in samples)
        {
            var d = s.Work;
            Console.WriteLine($"{s.Tick},{s.Light},{s.Total},{s.InRange},{s.Close},{d.Decisions},{d.LocalSearches}," +
                $"{d.LocalNodes},{s.Probes},{d.DeferredPaths},{d.BlockedPaths},{d.FailedPaths},{d.QueuedPaths},{s.Microseconds:F3},{s.Bytes}");
        }
        return 0;
    }

    struct Sample
    {
        public int Tick, Light, Total, InRange, Close, Probes;
        public long Bytes;
        public double Microseconds;
        public NpcDecisionSample Work;
    }

    static float Coordinate(JsonElement point, string axis, int size)
    {
        float value = point.GetProperty(axis).GetSingle();
        if (!(value >= 0 && value <= size - 1))
            throw new InvalidDataException("Waypoint outside the starting world.");
        return value;
    }

    static void CheckWater(VoxelWorld world, JsonElement swim, double hz)
    {
        var from = swim.GetProperty("from");
        var to = swim.GetProperty("to");
        double duration = swim.GetProperty("seconds").GetDouble();
        if (!(hz > 0 && hz <= 240 && duration > 0 && duration <= 120))
            throw new InvalidDataException("Invalid route frequency or duration.");
        int steps = (int)Math.Round(hz * duration);
        if (steps < 1) throw new InvalidDataException("No swim samples.");
        bool wet = false;
        FluidFamily previous = default;
        float y = WorldConstants.SeaLevel - SwimDepth - 1 + StandingEye;
        float startX = Coordinate(from, "x", world.Bounds.Width);
        float startZ = Coordinate(from, "y", world.Bounds.Depth);
        float dx = Coordinate(to, "x", world.Bounds.Width) - startX;
        float dz = Coordinate(to, "y", world.Bounds.Depth) - startZ;
        int changes = 0, dry = 0;
        for (int i = 0; i <= steps; i++)
        {
            float fraction = (float)i / steps;
            float x = startX + dx * fraction + .5f, z = startZ + dz * fraction + .5f;
            bool next = FluidSubmersion.TrySampleEye(world, x, y, z, wet, out var family);
            if (!next) ++dry;
            if (i == 0 || wet != next || next && family != previous)
            {
                if (i > 0) ++changes;
                Console.Error.WriteLine($"At {duration * fraction:F3} s eye ({x:F3},{y:F3},{z:F3}) {(next ? family.ToString() : "air")}");
            }
            wet = next;
            previous = family;
        }
        Console.Error.WriteLine($"Nominal swim samples {steps + 1}, dry {dry}, immersion or family changes {changes}.");
    }
}
