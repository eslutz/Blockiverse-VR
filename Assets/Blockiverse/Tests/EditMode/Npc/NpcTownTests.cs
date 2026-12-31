using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using B = Blockiverse.Voxel.BlockRegistry;
using K = Blockiverse.Npc.NpcKind;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Tests.EditMode
{
    // Phase 3 of docs/planning/proposals/settlements.md: several towns.
    public sealed class NpcTownTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 15;
        }

        static (VoxelWorld world, WorldSites sites, BlockPosition spawn) Generate(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            var world = preset.GenerateNewWorld();
            return (world, preset.Sites, settings.SpawnPosition);
        }

        static int Chebyshev(BlockPosition a, BlockPosition b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Z - b.Z));

        [Test]
        public void SmallWorldsKeepThePierBesideMossroot()
        {
            var (world, sites, _) = Generate(192, 6401);
            Assert.That(sites.HasTown(WorldSites.Reedwater), Is.False);
            Assert.That(sites.TryFind(WorldSites.Village, out var village));
            Assert.That(sites.TryFind(WorldSites.Landing, out var pier));
            Assert.That(pier, Is.EqualTo(Offset(village, 6, 0, 4)));
            Assert.That(sites.TownOf(WorldSites.Landing), Is.EqualTo(WorldSites.Village));
            Assert.That(S.Landing.Locate(sites, out var board) && world.GetBlock(board) == B.PrepBoard, Is.True);
            Assert.That(board, Is.EqualTo(Offset(village, 4, 0, 3)), "unchanged from before the towns");
            Assert.That(sites.Towns.Select(t => t.Id), Is.EqualTo(new[]
                { WorldSites.Shelter, WorldSites.Village, WorldSites.Market, WorldSites.Kiln }));
        }

        [TestCase(6401)]
        [TestCase(12)]
        [TestCase(671)]
        public void MediumWorldsAddAHarbourTownWithItsPierAndRoad(int seed)
        {
            var (world, sites, _) = Generate(256, seed);
            Assert.That(sites.HasTown(WorldSites.Reedwater), Is.True);
            Assert.That(sites.TryFind(WorldSites.Reedwater, out var harbour));
            Assert.That(sites.TryFind(WorldSites.Village, out var village));
            Assert.That(sites.TryFind(WorldSites.Landing, out var pier));
            Assert.That(pier, Is.EqualTo(Offset(harbour, 6, 0, 4)));
            Assert.That(NpcJournalController.ConversationSiteAt(sites, pier), Is.EqualTo("landing_pier"));
            Assert.That(NpcJournalController.ConversationSiteAt(sites, harbour), Is.EqualTo("reedwater_landing"));
            Assert.That(NpcJournalController.ConversationSiteAt(sites, Offset(pier, 0, 30, 0)), Is.EqualTo("on_the_road"));
            Assert.That(S.Landing.Locate(sites, out var board) && world.GetBlock(board) == B.PrepBoard, Is.True);
            Assert.That(S.Fishery.Locate(sites, out var table) && world.GetBlock(table) == B.BuildTable, Is.True);
            // Mossroot no longer carries a second pier.
            Assert.That(world.GetBlock(Offset(village, 4, 0, 3)), Is.Not.EqualTo(B.PrepBoard));
            foreach (var a in sites.Towns)
            foreach (var b in sites.Towns)
                if (a.Id != b.Id) Assert.That(Chebyshev(a.Feet, b.Feet), Is.GreaterThan(a.Radius + b.Radius), $"{a.Id} and {b.Id}");
            Assert.That(sites.Trails.Any(r => Chebyshev(r[0], harbour) <= 10 || Chebyshev(r[^1], harbour) <= 10), Is.True,
                "a road reaches the harbour");
            Assert.That(sites.NearestTown(harbour), Is.EqualTo(WorldSites.Reedwater));
            Assert.That(WorldSites.TownName(WorldSites.Kiln), Is.EqualTo("Kiln Hollow"));
        }

        [Test]
        public void LargeWorldsSpreadTheTownsFurtherApart()
        {
            var (_, small, _) = Generate(256, 6401);
            var (_, large, _) = Generate(384, 6401);
            Assert.That(small.TryFind(WorldSites.Village, out var v1));
            Assert.That(small.TryFind(WorldSites.Market, out var m1));
            Assert.That(large.TryFind(WorldSites.Village, out var v2));
            Assert.That(large.TryFind(WorldSites.Market, out var m2));
            Assert.That(Chebyshev(v2, m2), Is.GreaterThan(Chebyshev(v1, m1)));
            Assert.That(large.Trails.Count, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void HarbourResidentsLiveInReedwaterAndBenCommutesToTheDock()
        {
            var (world, sites, spawn) = Generate(256, 6401);
            Assert.That(sites.TryFind(WorldSites.Reedwater, out var harbour));
            Assert.That(sites.TryFind(WorldSites.Dock, out var dock));
            var sim = new NpcSimulation(world, B.Default, sites, spawn, new Daylight());
            // Someone at the camp keeps the world running, well away from both towns.
            Assert.That(sites.TryFind(WorldSites.Shelter, out var camp));
            var nobody = new[] { new NpcPlayer("observer", camp, new Inventory()) };
            long tick = 0;
            var asleep = new Dictionary<K, BlockPosition>();
            bool benAtDock = false;
            // Afternoon through the night: Ben works the dock, then everyone sleeps at home.
            for (int i = 0; i < WorldConstants.TicksPerDay * 3 / 4; i += NpcSimulation.Period)
            {
                float phase = (.33f + (float)i / WorldConstants.TicksPerDay) % 1f;
                sim.Advance(tick += NpcSimulation.Period, phase, nobody);
                foreach (var a in sim.Actors)
                {
                    if (a.kind == K.Ben && phase is > .33f and < .6f && Distance2(a.Feet, dock) <= 64) benAtDock = true;
                    if (a.kind is K.Tess or K.Ben or K.Pondkeeper && phase is > .8f and < .95f &&
                        a.action is NpcAction.Sleep or NpcAction.Rest)
                        asleep[a.kind] = a.Feet;
                }
            }
            Assert.That(benAtDock, Is.True, "Ben works the Glassway dock in the afternoon");
            foreach (var kind in new[] { K.Tess, K.Ben, K.Pondkeeper })
            {
                Assert.That(asleep.ContainsKey(kind), Is.True, $"{kind} never went to bed");
                Assert.That(Chebyshev(asleep[kind], harbour), Is.LessThanOrEqualTo(14), $"{kind} slept at {asleep[kind]}");
                Assert.That(NpcWhereabouts.HomeTown(kind, true), Is.EqualTo(WorldSites.Reedwater));
            }
            Assert.That(NpcWhereabouts.HomeTown(K.Tess, false), Is.EqualTo(WorldSites.Village));
        }

        [Test]
        public void TheRoadWardenVisitsTheHarbourOnAlternateDays()
        {
            float patrol = .2f; // The middle stop of the morning patrol.
            var even = NpcWhereabouts.DailySite(K.Kate, patrol, true, 0);
            var odd = NpcWhereabouts.DailySite(K.Kate, patrol, true, WorldConstants.TicksPerDay);
            Assert.That(new[] { even, odd }, Does.Contain(WorldSites.Reedwater));
            Assert.That(even, Is.Not.EqualTo(odd));
            Assert.That(NpcWhereabouts.DailySite(K.Kate, patrol, false, WorldConstants.TicksPerDay), Is.Not.EqualTo(WorldSites.Reedwater));
        }

        [Test]
        public void RumoursNamePlacesByDistanceAndDirection()
        {
            Assert.That(WorldSites.Compass(new BlockPosition(0, 0, 0), new BlockPosition(0, 0, 10)), Is.EqualTo("north"));
            Assert.That(WorldSites.Compass(new BlockPosition(0, 0, 0), new BlockPosition(10, 0, -10)), Is.EqualTo("south-east"));
            Assert.That(WorldSites.Describe("ruined_kiln_yard", new BlockPosition(0, 0, 0), new BlockPosition(-30, 0, 40)),
                Is.EqualTo("Ruined Kiln Yard, about 50 blocks north-west"));

            var (world, sites, spawn) = Generate(192, 6401);
            Assume.That(sites.Landmarks.Any(l => !l.IsTown && l.Id != WorldSites.SurveyCellar));
            var sim = new NpcSimulation(world, B.Default, sites, spawn, new Daylight());
            Assert.That(sites.TryFind(WorldSites.Inn, out var inn));
            var player = new NpcPlayer("visitor", Offset(inn, 0, 0, 2), new Inventory());
            sim.Advance(NpcSimulation.Period, .3f, new[] { player });
            var mara = sim.Actors.Single(a => a.kind == K.Mara);
            player = new NpcPlayer("visitor", Offset(mara.Feet, 1, 0, 0), new Inventory());
            sim.Advance(2 * NpcSimulation.Period, .3f, new[] { player });
            var reply = sim.Request(player, mara.id, NpcRequest.Rumor);
            Assert.That(reply.Accepted, Is.True, reply.Text);
            Assert.That(reply.Text, Does.Contain("blocks").And.Not.Contain("_").And.Not.Contain("("));
            foreach (string town in WorldSites.TownIds)
                Assert.That(reply.Text, Does.Not.Contain(WorldSites.TownName(town)));
        }
    }
}
