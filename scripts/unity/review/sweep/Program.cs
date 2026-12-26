using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Tests.EditMode;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

internal static class Program
{
    sealed class Daylight : INpcEnvironment
    {
        public int LightAt(BlockPosition feet) => 15;
    }

    static readonly string[] Stops =
    {
        WorldSites.Shelter, WorldSites.Village, WorldSites.Market, WorldSites.Kiln, WorldSites.SurveyCellar,
        WorldSites.Inn, WorldSites.Dock, WorldSites.LostPack, WorldSites.Landing
    };

    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--profile") return ScenarioProfile.Run(args[1]);
        if (args.Length == 1 && args[0] == "--wildlife") return Wildlife.Run();
        if (args.Length == 1 && args[0] == "--frontier") return FrontierSweep.Run();
        bool full = args.Length == 1 && args[0] == "--full";
        bool single = args.Length == 2 && int.TryParse(args[0], out _) &&
            int.TryParse(args[1], out int size) && size is 128 or 192 or 256;
        if (!full && !single && args.Length != 0)
        {
            Console.Error.WriteLine("Use no arguments, --full, --wildlife, --frontier, --profile <scenario.json>, or a signed seed followed by width 128, 192 or 256.");
            return 2;
        }

        // Finish shared registry initialization before any workers start.
        _ = BlockRegistry.Default;
        _ = ItemRegistry.Default;
        _ = CraftingRecipeBook.Default;
        _ = GardenCatalog.All;
        _ = NpcCatalog.Residents;

        var cases = single ? new[] { (seed: int.Parse(args[0]), width: int.Parse(args[1])) } : Worlds(full).Distinct();
        int total = 0, failed = 0;
        var report = new object();
        Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 3 }, pair =>
        {
            string[] reasons = Inspect(pair.seed, pair.width).ToArray();
            lock (report)
            {
                if (reasons.Length != 0)
                {
                    failed++;
                    Console.Error.WriteLine($"Seed {pair.seed}, width {pair.width}  {string.Join(" | ", reasons)}");
                }
                if (++total % 500 == 0) Console.WriteLine($"Checked {total}. Failures {failed}.");
            }
        });
        Console.WriteLine($"{total} worlds, {failed} failed. Checked {CraftingRecipeBook.Default.All.Count} recipes.");
        return failed == 0 ? 0 : 1;
    }

    static IEnumerable<(int seed, int width)> Worlds(bool full)
    {
        // Replay the field captures and failures before drawing the wider sample.
        foreach (int seed in new[] { 6401, 8675309, 54782, 42, -1926648, 2026, 12345, 1, 725733, -1,
            1841586844, 349, -1140249302, -1088844715, 1788458060, -626627309, -1233627622, -1762919493,
            458308500, -198455171, 613287549, 1804345571, -1018021135, -1043860642, -2102748941, -966980693 })
        {
            yield return (seed, 128);
            yield return (seed, 192);
            yield return (seed, 256);
        }
        if (!full) yield break;
        // Compact worlds have the least space for sites and the fewest chances
        // to roll rare deposits. Over-sample them with two deterministic strides.
        for (int i = 0; i < 2048; i++)
        {
            int seed = unchecked((int)(i * 0x9e3779b1));
            yield return (seed, 128);
            if (i < 256) yield return (seed, 192);
            if (i < 128) yield return (seed, 256);
        }
        for (int i = 0; i < 11264; i++)
        {
            int seed = unchecked(i * 0x6c8e9cf5 + 118643205);
            yield return (seed, 128);
            if (i < 113) yield return (seed, 192);
            if (i < 85) yield return (seed, 256);
        }
    }

    static IEnumerable<string> Inspect(int seed, int width)
    {
        var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
        var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
        var world = preset.GenerateNewWorld();
        var sites = preset.Sites;
        var nav = new NpcNavigation(world, BlockRegistry.Default);
        var simulation = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
        simulation.Advance(4, .4f, Array.Empty<NpcPlayer>());

        foreach (string stop in Stops)
            if (!sites.TryFind(stop, out _)) yield return "Missing " + stop;
        if (sites.Trails.Count != 3) yield return $"Only {sites.Trails.Count} trails";
        foreach (var road in sites.Trails)
        for (int i = 1; i < road.Length; i++)
        {
            var a = road[i - 1];
            var b = road[i];
            if (!nav.Step(a, b.X - a.X, b.Z - a.Z, out var next) || next != b ||
                !nav.Step(b, a.X - b.X, a.Z - b.Z, out var previous) || previous != a)
                yield return $"Blocked between {a} and {b}";
        }

        if (sites.Pools.Count < 3) yield return "Missing habitat";
        foreach (var bed in GardenCatalog.All)
            if (!bed.Decoration && !simulation.Gardens.Any(g => g.wild && g.kind == bed.Kind))
                yield return "No stock for " + bed.Kind;
        foreach (var rule in SurvivalRecipePaths.Blocked(world, simulation)) yield return rule;
        if (!simulation.Save().IsValid(world.Bounds)) yield return "Invalid population save";
    }
}
