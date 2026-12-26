using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.Profiling;
using static Blockiverse.Npc.NpcNavigation;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Tests.EditMode
{
    public sealed class PopulationLoadTests
    {
        sealed class Sky : INpcEnvironment
        {
            public int Light;
            public int Queries;
            public int LightAt(BlockPosition p)
            {
                Queries++;
                return Light;
            }
        }

        [TestCase(-1, 2)]
        [TestCase(1, 6)]
        public void RestoredTuftbackTurnsClearOfTheWallAndReservesBothEnds(int side, int facing)
        {
            var sky = new Sky { Light = 15 };
            var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 6401);
            var sites = new WorldSites(16, new int[256]);
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            {
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
                if (x == 8)
                    for (int y = 1; y <= 3; y++) world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
            }
            var feet = new BlockPosition(8 + side, 1, 8);
            var animal = new NpcActor { id = 1, kind = K.Tuftback, Feet = feet, Home = feet, facing = (byte)facing };
            var save = new NpcSave { actors = new[] { animal }, nextId = 2, populated = true, nextSpawn = 80000 };
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            for (int pass = 0; pass < 2; pass++)
            {
                var sim = new NpcSimulation(world, BlockRegistry.Default, sites, feet, sky, save);
                var restored = sim.Actors[0];
                Assert.That(restored.Feet, Is.EqualTo(feet));
                Assert.That(restored.facing, Is.EqualTo(0).Or.EqualTo(4));
                Assert.That(sim.ActorOccupies(Offset(feet, -side, 0, 0)), Is.False);
                foreach (int z in new[] { -1, 1 })
                {
                    Assert.That(sim.ActorOccupies(Offset(feet, 0, 0, z)), Is.True);
                    Assert.That(nav.Step(feet, 0, z, out var next) && nav.TryFace(next, K.Tuftback,
                        restored.facing, out _), Is.True, "The wall has a connected exit.");
                }
                save = sim.Save();
            }
        }

        // A controlled upper bound on simultaneous updates. All 64 are on the
        // same walkable surface. Even the eight hunters can move on every tick.
        // Fixed light isolates AI and pathfinding from rendering and world light.
        [TestCase(2)]
        [TestCase(15)]
        public void FullPopulationKeepsItsLimitsInDarknessAndSunlight(int level)
        {
            var sky = new Sky { Light = level };
            var center = new BlockPosition(24, 2, 24);
            const int width = 48;
            var world = new VoxelWorld(new WorldBounds(width, 16, width), 16, 6401);
            for (int x = 0; x < width; x++)
            for (int z = 0; z < width; z++)
                world.SetBlock(new BlockPosition(x, 1, z), BlockRegistry.MeadowTurf, false);
            var party = new[] { new NpcPlayer("walker", center, new Inventory(), moving: true) };
            var cast = new List<NpcActor>();
            void Place(K kind)
            {
                int slot = cast.Count;
                var cell = Offset(center, (slot % 8) * 2 - 7, 0, (slot / 8) * 2 - 7);
                cast.Add(new NpcActor
                {
                    id = slot + 1, kind = kind, Feet = cell, Home = cell, hp = NpcCatalog.Get(kind).Health
                });
            }
            foreach (var kind in NpcCatalog.Residents) Place(kind);
            var kinds = Enum.GetValues(typeof(K)).Cast<K>().ToArray();
            foreach (var kind in kinds.Where(k => k.Worker()))
            {
                Place(kind);
                Place(kind);
            }
            foreach (var kind in kinds.Where(k => k.Hostile() && k.Motion() == NpcMotion.Walk).Take(NpcCatalog.MaxHostiles))
                Place(kind);
            for (int i = 0; i < NpcCatalog.MaxPets; i++)
            {
                Place(K.Tuftback);
                cast[^1].feeds = 2;
                cast[^1].owner = party[0].Key;
                cast[^1].fedDay = 0;
            }
            foreach (var kind in kinds.Where(k => k.Animal() && k.Motion() == NpcMotion.Walk)) Place(kind);
            while (cast.Count < NpcCatalog.MaxActors) Place(K.Caretaker);
            var sim = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(width, new int[width * width]),
                new BlockPosition(1, 2, 1), sky, new NpcSave
                {
                    actors = cast.ToArray(), populated = true, nextId = cast.Count + 1,
                    players = new[] { new NpcProfile { key = party[0].Key } }
                });
            Assert.That(cast.Count(k => k.kind.Hostile()), Is.EqualTo(NpcCatalog.MaxHostiles));
            var phase = level > 4 ? .25f : .75f;
            for (int i = 0; i < 6; ++i) sim.Advance(i * NpcSimulation.Period, phase, party);
            int peak = 0, probes = 0, minCount = int.MaxValue;
            int localSearches = 0, localNodes = 0;
            var frames = new long[160];
            int allocations;
            using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GC.Alloc", 4096,
                ProfilerRecorderOptions.CollectOnlyOnCurrentThread))
            {
                for (int i = 0; i < frames.Length; i++)
                {
                    sim.Wet = i % 40 < 10;
                    sky.Queries = 0;
                    var started = Stopwatch.GetTimestamp();
                    sim.Advance((i + 6) * NpcSimulation.Period, phase, party);
                    frames[i] = Stopwatch.GetTimestamp() - started;
                    peak = Math.Max(peak, sky.Queries);
                    probes += sky.Queries;
                    localSearches += sim.LastDecision.LocalSearches;
                    localNodes += sim.LastDecision.LocalNodes;
                    minCount = Math.Min(minCount, sim.Actors.Count);
                }
                recorder.Stop();
                allocations = recorder.Count;
            }
            Array.Sort(frames);
            double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;
            UnityEngine.Debug.Log($"[Living World] {minCount} actors, light {level}, {frames.Length} host steps. " +
                $"Median {Ms(frames[80]):F3} ms, P95 {Ms(frames[151]):F3} ms, max {Ms(frames[^1]):F3} ms. " +
                $"{probes} probes in total, peak {peak}, {allocations} managed allocation events. " +
                $"{localSearches} local searches expanded {localNodes} nodes.");
            Assert.That(localSearches, Is.Positive);
            Assert.That(localNodes, Is.InRange(1, localSearches * 144), "Local path expansion budget");
            Assert.That(minCount, Is.EqualTo(NpcCatalog.MaxActors));
            // Daylight used to require over 83,000 probes for this scene. Keep
            // the search budget deterministic across machines and editor loads.
            Assert.That(probes, Is.LessThan(frames.Length * 400));
            Assert.That(peak, Is.InRange(1, NpcCatalog.MaxHostiles * 576));
            Assert.That(sim.Actors.Select(a => a.Feet).Distinct().Count(), Is.EqualTo(minCount));
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
            if (level >= NpcCatalog.Repel)
                foreach (var a in sim.Actors.Where(a => a.kind.Hostile()))
                {
                    Assert.That(a.warningEnd, Is.Zero);
                    Assert.That(a.hp, Is.EqualTo(NpcCatalog.Get(a.kind).Health));
                }
        }
    }
}
