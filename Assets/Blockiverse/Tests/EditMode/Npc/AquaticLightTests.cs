using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using static Blockiverse.Survival.GardenCatalog;

namespace Blockiverse.Tests.EditMode
{
    public sealed class AquaticLightTests
    {
        [Test]
        public void HarvestedWildBedsCanRegrowThroughNaturalChangesInLight()
        {
            var root = new GameObject("Gardens under the sky");
            root.SetActive(false);
            try
            {
                var clock = root.AddComponent<WorldTimeClock>();
                clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, WorldTimeClock.DefaultStartNormalizedTime, 1);
                var runtime = root.AddComponent<CreativeWorldManager>();
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
                var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
                runtime.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    preset.GenerateNewWorld(), CreativeWorldGenerationPreset.SurvivalGradedSettlements,
                    preset.ContainerLoot, preset.Sites));
                var sim = new NpcSimulation(runtime.World, runtime.Registry, runtime.Sites, settings.SpawnPosition, runtime);
                sim.Advance(0, clock.NormalizedTime, Array.Empty<NpcPlayer>());
                var beds = sim.Gardens.Where(b => GardenCatalog.Get(b.kind).Aquatic).ToArray();
                var species = GardenCatalog.All.Where(d => d.Aquatic).Select(d => d.Kind).ToArray();
                Assert.That(beds.Select(b => b.kind).Distinct(), Is.EquivalentTo(species));
                foreach (var bed in beds)
                {
                    var player = new NpcPlayer("diver", Up(bed.Floor), new Inventory(), 0);
                    var result = sim.Tend(player, bed.Floor);
                    Assert.That(result.Accepted, Is.True, bed.kind + " " + result.Text);
                }

                var harvested = sim.Save();
                var stalled = new List<string>();
                const int interval = FarmingService.GrowthIntervalTicks;
                for (int start = 0; start < interval; start += 100)
                {
                    var trial = harvested.Copy();
                    foreach (var bed in trial.gardens) if (bed.stage < GardenCatalog.Mature) bed.nextCheck += start;
                    sim = new NpcSimulation(runtime.World, runtime.Registry, runtime.Sites, settings.SpawnPosition, runtime, trial);
                    for (int tick = interval + start; tick <= WorldConstants.TicksPerDay * 8 + start; tick += interval)
                    {
                        clock.RestoreElapsedTicks(tick);
                        sim.Advance(tick, clock.NormalizedTime, Array.Empty<NpcPlayer>());
                    }
                    var ready = sim.Gardens.Where(b => b.stage == GardenCatalog.Mature).Select(b => b.kind);
                    foreach (var kind in species.Except(ready)) stalled.Add($"{kind} at offset {start}");
                }
                Assert.That(stalled, Is.Empty, string.Join(", ", stalled));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }
}
