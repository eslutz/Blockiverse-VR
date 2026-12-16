using System;
using System.IO;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcSettlementTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 15;
        }

        [TestCase(128, 6401)]
        [TestCase(128, 8675309)]
        [TestCase(128, 54782)]
        [TestCase(128, 7650552)]
        [TestCase(192, 6401)]
        [TestCase(192, 671)]
        [TestCase(256, 12)]
        public void AllStreetsAreWalkableAndTheEveningMeetingHappensOnTime(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            Assert.That(sites.TryFind(WorldSites.Village, out var village), Is.True);
            Assert.That(sites.TryFind(WorldSites.Market, out _), Is.True);
            Assert.That(sites.TryFind(WorldSites.Shelter, out _), Is.True);
            Assert.That(sites.TryFind(WorldSites.Kiln, out var kiln), Is.True);
            Assert.That(sites.TryFind(WorldSites.SurveyCellar, out var cellar), Is.True);
            Assert.That(world.GetBlock(Offset(kiln, 0, 0, -2)), Is.EqualTo(BlockRegistry.Air));
            Assert.That(sites.Trails.Count, Is.EqualTo(3));
            foreach (var route in sites.Trails)
            for (int i = 1; i < route.Length; i++)
            {
                var one = route[i - 1];
                var two = route[i];
                Assert.That(nav.Step(one, two.X - one.X, two.Z - one.Z, out var step) && step == two, Is.True,
                    $"Blocked path from {one} to {two}");
                Assert.That(nav.Step(two, one.X - two.X, one.Z - two.Z, out var back) && back == one, Is.True);
            }
            var stair = Offset(kiln, 4, 0, 6);
            for (int i = 1; i <= 8; i++)
            {
                Assert.That(nav.Step(stair, 0, -1, out var below), Is.True);
                Assert.That(below.Y, Is.EqualTo(kiln.Y - i));
                stair = below;
            }
            Assert.That(nav.Walkable(cellar), Is.True);

            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            var group = new[] { new NpcPlayer("visitor", Offset(village, 0, 0, 4), new Inventory()) };
            sim.Advance(0, .39f, group);
            Assert.That(sim.Actors.Count(a => a.kind.Named()), Is.EqualTo(6));
            Assert.That(sim.Actors.Count(a => a.kind == NpcKind.Caretaker), Is.InRange(3, 5));
            Assert.That(sim.Actors.Count(a => a.kind == NpcKind.Artisan), Is.InRange(5, 8));
            Assert.That(sim.Actors.Count(a => a.kind == NpcKind.Salvager), Is.InRange(1, 3));
            Assert.That(sim.Cellar, Is.EqualTo(cellar));
            var clara = sim.Actors.Single(a => a.kind == NpcKind.Clara);
            var della = sim.Actors.Single(a => a.kind == NpcKind.Della);
            bool met = false;
            for (int t = 4; t < 3600; t += NpcSimulation.Period)
            {
                sim.Advance(t, .44f + (float)t / WorldConstants.TicksPerDay, group);
                if (Distance2(clara.Feet, della.Feet) > 9 || Distance2(village, clara.Feet) > 36 ||
                    clara.action != NpcAction.Talk || della.action != NpcAction.Talk) continue;
                met = true;
                break;
            }
            Assert.That(met, Is.True, $"Clara at {clara.Feet}, Della at {della.Feet}");
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void SurveyRescueAndGardenStoriesWorkAcrossDawnAndReload()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            Assert.That(preset.Sites.TryFind(WorldSites.Village, out var village), Is.True);
            var sim = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, new Daylight());
            var bag = new Inventory();
            bag.Add(new ItemStack(ItemId.GrainBundle, 4));
            bag.Add(new ItemStack(ItemId.GlassShard, 2));
            const string key = "visitor";
            long tick = 0;
            void Visit(BlockPosition at, float phase)
            {
                sim.Advance(tick, phase, new[] { new NpcPlayer(key, at, bag) });
                tick += NpcSimulation.Period;
            }
            void Ask(NpcActor actor, NpcRequest action = NpcRequest.Quest, bool accepted = true)
            {
                var result = sim.Request(new NpcPlayer(key, actor.Feet, bag), actor.id, action);
                Assert.That(result.Accepted, Is.EqualTo(accepted), $"{actor.kind} {action} – {result.Line}");
            }
            void LightTrail(BlockPosition origin, NpcQuest quest)
            {
                for (int i = 0; i < NpcSimulation.LightPathCount; ++i)
                {
                    var marker = NpcSimulation.Marker(origin, quest, i);
                    Assert.That(NpcSimulation.MarkerLit(world, marker), Is.False);
                    world.SetBlock(marker, BlockRegistry.LumenLamp);
                }
            }
            NpcActor Resident(NpcKind kind) => sim.Actors.Single(a => a.kind == kind);

            Visit(village, .30f);
            var tuftbacks = sim.Actors.Where(a => a.kind == NpcKind.Tuftback && Distance2(a.Feet, village) <= 100).ToArray();
            Assert.That(tuftbacks.Length, Is.EqualTo(2));
            foreach (var kind in new[] { NpcKind.Clara, NpcKind.Della, NpcKind.Iri, NpcKind.Kate }) Ask(Resident(kind));
            Ask(Resident(NpcKind.Della), NpcRequest.Together, false);
            foreach (var animal in tuftbacks) Ask(animal, NpcRequest.Feed);

            Visit(sim.Kiln, .35f);
            Assert.That(sim.Profile(key).Achieved(NpcQuest.Beneath), Is.False);
            Visit(sim.Cellar, .36f);
            Ask(Resident(NpcKind.Iri));
            Assert.That(bag.CountOf(ItemId.SparkFlare), Is.EqualTo(5));
            Ask(Resident(NpcKind.Clara), accepted: false);
            Assert.That(bag.CountOf(ItemId.GlassShard), Is.EqualTo(2));
            bag.Add(new ItemStack(ItemId.LumenCrystal, 1));
            Ask(Resident(NpcKind.Clara));
            Assert.That(bag.CountOf(ItemId.GlassShard), Is.Zero);
            Assert.That(bag.CountOf(ItemId.LumenLamp), Is.EqualTo(2));

            LightTrail(sim.Kiln, NpcQuest.Rescue);
            Visit(sim.Kiln, .4f);
            Assert.That(sim.Profile(key).Achieved(NpcQuest.Rescue), Is.False);
            Visit(sim.Kiln, .7f);
            var kate = Resident(NpcKind.Kate);
            Ask(kate);
            Assert.That(bag.CountOf(ItemId.FieldBandage), Is.EqualTo(4));
            Ask(kate, NpcRequest.Invite);
            Assert.That(kate.owner, Is.EqualTo(key));
            Ask(kate, NpcRequest.Dismiss);
            Ask(kate, NpcRequest.Invite, false);

            Visit(village, .10f);
            foreach (var animal in tuftbacks)
            {
                Ask(animal, NpcRequest.Feed);
                Ask(animal, NpcRequest.Home);
            }
            Ask(tuftbacks[0], NpcRequest.Pair);
            Visit(village, .70f);
            sim = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, new Daylight(), sim.Save());
            Visit(village, .12f);
            var della = Resident(NpcKind.Della);
            Ask(della);
            Assert.That(bag.CountOf(ItemId.GrainBundle), Is.EqualTo(5));
            Ask(della, NpcRequest.Together);
            LightTrail(village, NpcQuest.Lanterns);
            Visit(village, .3f);
            Ask(della, NpcRequest.Together, false);
            Visit(village, .5f);
            Ask(della, NpcRequest.Together);
            Ask(della, NpcRequest.Together);
            Assert.That(bag.CountOf(ItemId.LumenLamp), Is.EqualTo(6));
            Assert.That(sim.Profile(key).trust[(int)NpcKind.Della], Is.EqualTo(4));
            Assert.That(sim.Profile(key).trust[(int)NpcKind.Clara], Is.EqualTo(4));
            Assert.That(sim.Profile("neighbor").Done(NpcQuest.Lanterns), Is.False);
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void RegenerationKeepsRoutesAndReplaysOnlyPlayerPlacedLights()
        {
            var settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain();
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var a = preset.GenerateNewWorld();
            var sites = preset.Sites;
            Assert.That(sites.TryFind(WorldSites.Shelter, out var camp), Is.True);
            var b = preset.Generate(TerrainRevision.SpacedVegetation);
            Assert.That(preset.Sites.TryFind(WorldSites.Shelter, out var again), Is.True);
            Assert.That(again, Is.EqualTo(camp));
            Assert.That(preset.Sites.Trails.SelectMany(r => r), Is.EqualTo(sites.Trails.SelectMany(r => r)));
            for (int i = 0; i < NpcSimulation.LightPathCount; i++)
            {
                var marker = NpcSimulation.Marker(camp, NpcQuest.Sundown, i);
                Assert.That(a.GetBlock(marker), Is.EqualTo(b.GetBlock(marker)));
                Assert.That(NpcSimulation.MarkerLit(a, marker), Is.False);
                a.SetBlock(marker, BlockRegistry.Glowwick);
                Assert.That(NpcSimulation.MarkerLit(a, marker), Is.True);
                a.SetBlock(Offset(marker, 0, 1, 0), BlockRegistry.Freshwater);
                Assert.That(NpcSimulation.MarkerLit(a, marker), Is.False);
                a.SetBlock(marker, BlockRegistry.LumenLamp);
                Assert.That(NpcSimulation.MarkerLit(a, marker), Is.True);
            }
        }

        [Test]
        public void DiskSnapshotDetachesProfilesAndRefusesUnmarkedWorlds()
        {
            string path = Path.Combine(Path.GetTempPath(), "blockiverse-npc-" + Guid.NewGuid().ToString("N") + ".vxlworld");
            try
            {
                var settings = WorldGenerationSettings.CreateDefaultSurvivalTerrain();
                var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
                var world = preset.GenerateNewWorld();
                var sim = new NpcSimulation(world, BlockRegistry.Default, preset.Sites, settings.SpawnPosition, new Daylight());
                sim.Advance(220, .25f, new[] { new NpcPlayer("local", settings.SpawnPosition, new Inventory()) });
                var actors = sim.Save();
                actors.players[0].trust[3] = 3;
                actors.actors[0].target = "do not serialize";
                actors.actors[0].warningEnd = 500;
                var service = new WorldSaveService();
                var snapshot = service.CaptureSnapshot(path, "Garden", world, worldTimeTicks: 220,
                    extras: new WorldSaveExtras { Population = actors });
                actors.players[0].trust[3] = 0;
                actors.actors[0].id = -1;
                service.Save(snapshot);
                var loaded = service.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                var data = loaded.Data.Population;
                Assert.That(data, Is.Not.Null);
                Assert.That(data.players[0].trust[3], Is.EqualTo(3));
                Assert.That(data.actors[0].id, Is.Positive);
                Assert.That(data.actors[0].warningEnd, Is.Zero);
                Assert.That(data.actors[0].target, Is.Null.Or.Empty);
                Assert.That(data.actors.Length, Is.EqualTo(sim.Actors.Count));
                Assert.Throws<InvalidDataException>(() => service.CaptureSnapshot(path, "Invalid", world,
                    extras: new WorldSaveExtras { Population = actors }));
                string manifest = Path.Combine(path, "manifest.json");
                string saved = File.ReadAllText(manifest);
                File.WriteAllText(manifest, saved.Replace("\"Population\"", "\"Unsupported\""));
                var old = service.Load(path);
                Assert.That(old.Success, Is.False);
                Assert.That(old.Error, Does.Contain("predates"));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }
    }
}
