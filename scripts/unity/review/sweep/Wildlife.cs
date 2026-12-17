using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

// Separate from the resource sweep. Give the population controller the same
// deterministic set of viewpoints, without placing actors or choosing species.
internal static class Wildlife
{
    sealed class Sky : INpcEnvironment
    {
        public int Level;
        public int LightAt(BlockPosition feet) => Level;
    }

    static readonly float[] Hours = { .09f, .18f, .35f, .47f, .55f, .8f };
    static readonly (int x, int z)[] Banks = { (-17, 0), (17, 0), (0, -17), (0, 17) };

    sealed class Census
    {
        public int Checks, Peak, Worlds;
        public readonly Dictionary<NpcKind, int> Seen = new();
        public readonly Dictionary<NpcKind, int> Seeds = new();
    }

    public static int Run()
    {
        bool passed = true;
        foreach (int width in new[] { 128, 192, 256 })
        {
            var result = new Census();
            for (int i = 0; i < 80; i++)
            {
                int seed = i == 0 ? 6401 : unchecked(i * 0x6c8e9cf5 + 118643205);
                try { Survey(seed, width, result); }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Seed {seed}, width {width}. {ex}");
                    return 1;
                }
            }

            Console.WriteLine($"Width {width}. {result.Worlds} worlds, {result.Checks} checks, " +
                $"{result.Seen.Count} kinds. Peak {result.Peak} active.");
            foreach (var kind in Enum.GetValues<NpcKind>())
            {
                if (!result.Seen.ContainsKey(kind))
                {
                    Console.Error.WriteLine($"Width {width}. No sightings of {kind}.");
                    passed = false;
                }
                else Console.WriteLine($"  {kind}   {result.Seen[kind]} individuals in {result.Seeds[kind]} worlds");
            }
        }
        return passed ? 0 : 1;
    }

    static IEnumerable<BlockPosition> Points(WorldSites sites, int width)
    {
        foreach (var pool in sites.Pools)
        foreach (var bank in Banks)
        {
            int x = pool.X + bank.x, z = pool.Z + bank.z;
            if (x > 0 && x < width - 1 && z > 0 && z < width - 1)
                yield return new BlockPosition(x, sites.SurfaceY(x, z) + 1, z);
        }
        for (int x = 9; x < width; x += 22)
        for (int z = 9; z < width; z += 22)
            yield return new BlockPosition(x, sites.SurfaceY(x, z) + 1, z);
        foreach (var site in sites.Landmarks) yield return site.Feet;
        int stride = sites.CaveFloors.Count / 40 + 1;
        for (int i = 0; i < sites.CaveFloors.Count; i += stride) yield return sites.CaveFloors[i];
    }

    static void Survey(int seed, int width, Census result)
    {
        var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
        var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
        var world = preset.GenerateNewWorld();
        var nav = new NpcNavigation(world, BlockRegistry.Default);
        var stops = Points(preset.Sites, width)
            .Select(p => nav.FindFloor(p, 3, out var floor) ? floor : (BlockPosition?)null)
            .Where(p => p.HasValue).Select(p => p.Value).Distinct().ToArray();

        var sky = new Sky { Level = 15 };
        var simulation = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, sky);
        int tick = 4;
        simulation.Advance(tick, .15f, Array.Empty<NpcPlayer>());
        var kinds = new HashSet<NpcKind>();
        var individuals = new HashSet<int>();
        var inventory = new Inventory();
        var player = new NpcPlayer[1];
        // Two spawn opportunities at alternate stops. Use the same flat sky at
        // every cell to isolate habitat selection from the renderer and emitters.
        foreach (float phase in Hours)
        {
            sky.Level = EnvironmentLightComputer.GetBaseSkyLight(phase, 0);
            simulation.Wet = phase == .55f;
            for (int i = 0; i < stops.Length; i += 2)
            for (int direction = 1; direction >= -1; direction -= 2)
            {
                player[0] = new NpcPlayer("player", stops[i], inventory, forwardZ: direction);
                simulation.Advance(tick += 40, phase, player);
                result.Peak = Math.Max(result.Peak, simulation.Actors.Count);
                result.Checks++;
                if (simulation.Actors.Count > NpcCatalog.MaxActors)
                    throw new InvalidOperationException($"Actor budget exceeded at {stops[i]}.");
                foreach (var actor in simulation.Actors)
                {
                    if (!individuals.Add(actor.id)) continue;
                    kinds.Add(actor.kind);
                    result.Seen[actor.kind] = result.Seen.GetValueOrDefault(actor.kind) + 1;
                }
            }
            if (!simulation.Save().IsValid(world.Bounds))
                throw new InvalidOperationException($"Invalid population save at phase {phase}.");
        }
        foreach (var kind in kinds) result.Seeds[kind] = result.Seeds.GetValueOrDefault(kind) + 1;
        result.Worlds++;
    }
}
