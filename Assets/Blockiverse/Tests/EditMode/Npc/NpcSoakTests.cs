using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    // NPC review item 19: residents, players and spawning running together across
    // several in-game days. Every other fixture pins nextSpawn far in the future;
    // this one leaves spawning on. See docs/planning/proposals/settlements.md.
    public sealed class NpcSoakTests
    {
        // Full daylight by day, darkness at night, so hostiles spawn and hunt.
        sealed class Sky : INpcEnvironment
        {
            public int Light = 15;
            public int LightAt(BlockPosition feet) => Light;
        }

        const int Day = WorldConstants.TicksPerDay;
        const int PlayerDays = 3;
        const int EmptySegment = 2;   // the third day runs with nobody connected
        const int RestoreAfter = 1;   // swap in a JSON-restored simulation after the second day
        const int TourStop = 2000;    // ticks the touring player spends at each stop
        const int ValidateEvery = 1000;

        [Test]
        public void ResidentsPlayersAndSpawningKeepTheirInvariantsAcrossSeveralDays()
        {
            var clock = Stopwatch.StartNew();
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var spawn = settings.SpawnPosition;
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            var sky = new Sky();
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, spawn, sky);
            var none = System.Array.Empty<NpcPlayer>();

            // Start at mid-morning of day 0. The first step populates the world
            // with nobody connected, so no resident is placed on a player's cell.
            long start = (long)(.3f * Day);
            Assert.That(sim.Advance(start, Phase(start), none), Is.True);
            Assert.That(sim.Actors.Count(a => a.kind.Named()), Is.GreaterThan(0), "the generated world has residents");

            var stops = new List<BlockPosition>();
            foreach (var id in new[] { WorldSites.Shelter, WorldSites.Village, WorldSites.Market, WorldSites.Kiln,
                         WorldSites.Landing, WorldSites.Dock })
                if (sites.TryFind(id, out var at)) stops.Add(at);
            Assert.That(stops.Count, Is.GreaterThanOrEqualTo(3));

            var taken = new HashSet<BlockPosition>(sim.Actors.Select(a => a.Feet));
            Assert.That(nav.FindFloor(spawn, 4, out var homeFeet, taken), Is.True);
            var resting = new NpcPlayer("soak-resting", homeFeet, new Inventory());
            NpcPlayer touring = default;
            foreach (var stop in stops)
                if (Visit(nav, sim, resting, stop, ref touring)) break;
            Assert.That(touring.Key, Is.Not.Null, "no free floor near any stop");
            var cells = new HashSet<BlockPosition>();
            int expectedDay = 0, mostHostiles = 0, mostWildlife = 0;
            float previous = Phase(start);

            for (int segment = 0; segment < PlayerDays + 1; segment++)
            {
                bool empty = segment == EmptySegment;
                long from = start + segment * (long)Day, to = from + Day;
                for (long t = System.Math.Max(from, start + NpcSimulation.Period); t < to; t += NpcSimulation.Period)
                {
                    float phase = Phase(t);
                    sky.Light = WorldConstants.IsDay(phase) ? 15 : 0;
                    if (!empty && t % TourStop == 0)
                        Visit(nav, sim, resting, stops[(int)(t / TourStop % stops.Count)], ref touring);
                    var players = empty ? none : new[] { resting, touring };

                    if (!sim.Advance(t, phase, players)) Assert.Fail($"Tick {t}: a Period step was skipped.");
                    if (WorldConstants.IsNight(previous) && WorldConstants.IsDay(phase)) expectedDay++;
                    previous = phase;
                    if (sim.Day != expectedDay) Assert.Fail($"Tick {t}: day {sim.Day}, expected {expectedDay} (one per dawn).");

                    CheckInvariants(sim, nav, world, players, t, cells, ref mostHostiles, ref mostWildlife);
                    if (t % ValidateEvery == 0 && !sim.Save().TryValidate(world.Bounds, out var reason))
                        Assert.Fail($"Tick {t}: the save does not validate: {reason}");
                }

                Assert.That(sim.Day, Is.EqualTo(segment + 1), $"day count after segment {segment}");
                var restored = RoundTrip(sim, world, sites, spawn, sky);
                if (segment == RestoreAfter) sim = restored;
            }

            Assert.That(expectedDay, Is.EqualTo(PlayerDays + 1), "each segment crosses exactly one dawn");
            Assert.That(mostHostiles, Is.GreaterThan(0), "spawning produced at least one hostile");
            Assert.That(mostWildlife, Is.GreaterThan(0), "spawning produced at least one wild animal");
            TestContext.WriteLine($"Soak finished in {clock.Elapsed.TotalSeconds:F1} s; " +
                $"peak hostiles {mostHostiles}, peak wildlife {mostWildlife}, final actors {sim.Actors.Count}.");
        }

        static float Phase(long tick) => (float)(tick % Day) / Day;

        // Teleport the touring player to a free floor near the next stop. A stop
        // with no free floor keeps the player where they are.
        static bool Visit(NpcNavigation nav, NpcSimulation sim, NpcPlayer resting, BlockPosition stop, ref NpcPlayer touring)
        {
            var taken = new HashSet<BlockPosition>(sim.Actors.Select(a => a.Feet)) { resting.Feet };
            if (!nav.FindFloor(stop, 4, out var feet, taken)) return false;
            touring = new NpcPlayer("soak-touring", feet, touring.Bag ?? new Inventory());
            return true;
        }

        static void CheckInvariants(NpcSimulation sim, NpcNavigation nav, VoxelWorld world, IReadOnlyList<NpcPlayer> players,
            long tick, HashSet<BlockPosition> cells, ref int mostHostiles, ref int mostWildlife)
        {
            var actors = sim.Actors;
            if (actors.Count > NpcCatalog.MaxActors) Assert.Fail($"Tick {tick}: {actors.Count} actors over the cap.");
            cells.Clear();
            for (int i = 0; i < players.Count; i++)
                if (!cells.Add(players[i].Feet)) Assert.Fail($"Tick {tick}: two players share {players[i].Feet}.");
            int hostiles = 0, wildlife = 0;
            foreach (var a in actors)
            {
                if (a.kind.Hostile()) hostiles++;
                if (NpcSimulation.CountsTowardWildlifeCap(a)) wildlife++;
                if (!cells.Add(a.Feet))
                    Assert.Fail($"Tick {tick}: {a.kind} #{a.id} ({a.action}) shares {a.Feet} with another actor or a player.");
                if (world.Contains(a.Feet) && !nav.Passable(a.Feet, a.kind.Motion()))
                    Assert.Fail($"Tick {tick}: {a.kind} #{a.id} ({a.action}) is in an impassable cell {a.Feet} " +
                        $"holding {world.GetBlock(a.Feet)}.");
            }
            if (hostiles > NpcCatalog.MaxHostiles) Assert.Fail($"Tick {tick}: {hostiles} hostiles over the cap.");
            if (players.Count > 0 && wildlife > NpcSimulation.WildlifeCap(players.Count))
                Assert.Fail($"Tick {tick}: {wildlife} wild animals over the cap for {players.Count} players.");
            if (hostiles > mostHostiles) mostHostiles = hostiles;
            if (wildlife > mostWildlife) mostWildlife = wildlife;
        }

        // The save validates, survives JSON and rebuilds a simulation that
        // saves the same population again.
        static NpcSimulation RoundTrip(NpcSimulation sim, VoxelWorld world, WorldSites sites, BlockPosition spawn, Sky sky)
        {
            var save = sim.Save();
            Assert.That(save.TryValidate(world.Bounds, out var why), Is.True, why);
            var loaded = JsonUtility.FromJson<NpcSave>(JsonUtility.ToJson(save));
            Assert.That(loaded.TryValidate(world.Bounds, out why), Is.True, why);
            Assert.That(loaded.day, Is.EqualTo(save.day));
            Assert.That(loaded.nextSpawn, Is.EqualTo(save.nextSpawn));
            Assert.That(loaded.actors.Select(a => (a.id, a.kind, a.Feet)), Is.EqualTo(save.actors.Select(a => (a.id, a.kind, a.Feet))));
            Assert.That(loaded.players.Select(p => p.key), Is.EquivalentTo(save.players.Select(p => p.key)));

            var restored = new NpcSimulation(world, BlockRegistry.Default, sites, spawn, sky, loaded);
            Assert.That(restored.Day, Is.EqualTo(sim.Day));
            Assert.That(restored.Actors.Select(a => a.id), Is.EqualTo(sim.Actors.Select(a => a.id)));
            Assert.That(restored.Save().TryValidate(world.Bounds, out why), Is.True, why);
            return restored;
        }
    }
}
