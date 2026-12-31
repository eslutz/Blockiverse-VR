using System;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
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

        [Test]
        public void GeneratedStairsMatchTheFinishOfEachTrail()
        {
            // A small map can have a level main road. Cover both kinds of rise across maps.
            int dirt = 0, gravel = 0;
            foreach (int seed in new[] { 6401, 2718, 671, -844396252 })
            {
                var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, seed);
                var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
                var world = preset.GenerateNewWorld();
                var trails = preset.Sites.Trails;
                var shared = trails.SelectMany(t => t).GroupBy(p => p).Where(g => g.Count() > 1)
                    .Select(g => g.Key).ToHashSet();
                foreach (var trail in trails)
                {
                    var floors = trail.Where(p => !shared.Contains(p))
                        .Select(p => p + new BlockPosition(0, -1, 0)).ToArray();
                    var finish = floors.Where(p => BlockState.CanSurface(world.GetBlock(p)))
                        .Select(p => BlockState.Surface(world.GetBlockState(p)))
                        .FirstOrDefault(f => f == PathSurface.Dirt || f == PathSurface.Gravel);
                    if (finish == PathSurface.None) continue;
                    foreach (var floor in floors.Where(p => BlockState.IsStair(world.GetBlock(p))))
                    {
                        bool wood = finish == PathSurface.Dirt;
                        Assert.That(world.GetBlock(floor),
                            Is.EqualTo(wood ? BlockRegistry.WoodenStairs : BlockRegistry.CutstoneStairs),
                            $"{finish} at {floor} in {seed}");
                        if (wood) dirt++; else gravel++;
                    }
                }
            }
            Assert.That(dirt, Is.Positive);
            Assert.That(gravel, Is.Positive);
        }

        [TestCase(128, 6401)]
        [TestCase(128, 8675309)]
        [TestCase(128, 54782)]
        [TestCase(128, 7650552)]
        [TestCase(128, -1140249302)] // A narrow site between three older ruins.
        [TestCase(128, -1018021135)] // Not enough steps between two cliff-top squares.
        [TestCase(128, -1233627622)] // The only market plot abuts a surface ruin.
        [TestCase(128, -1762919493)] // A starter tree grew directly in the road.
        [TestCase(128, 613287549)]   // A road previously walled off the kiln.
        [TestCase(128, 1804345571)]  // Two roads meet at different heights.
        [TestCase(128, -209527254)] // A workshop rain hood projected into the uphill path.
        [TestCase(192, -844396252)]
        [TestCase(192, 6401)]
        [TestCase(192, 2718)]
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
            Assert.That(sites.TryFind(WorldSites.Market, out var market), Is.True);
            Assert.That(sites.TryFind(WorldSites.Inn, out _), Is.True);
            Assert.That(sites.TryFind(WorldSites.Dock, out _), Is.True);
            Assert.That(sites.TryFind(WorldSites.LostPack, out _), Is.True);
            Assert.That(sites.TryFind(WorldSites.Shelter, out _), Is.True);
            Assert.That(sites.TryFind(WorldSites.Kiln, out var kiln), Is.True);
            Assert.That(sites.TryFind(WorldSites.SurveyCellar, out var cellar), Is.True);
            Assert.That(world.GetBlock(Offset(kiln, 0, 0, -2)), Is.EqualTo(BlockRegistry.Air));
            Assert.That(sites.Trails.Count, Is.EqualTo(sites.HasTown(WorldSites.Reedwater) ? 4 : 3));
            var linked = sites.Trails.SelectMany(route => new[] { route[0], route[^1] }).Distinct().ToArray();
            foreach (var site in sites.Landmarks.Where(s => s.IsTown))
                Assert.That(linked, Does.Contain(site.Feet), "Road network missed " + site.Id);
            Assert.That(sites.Trails.Any(route => route.Any(p => p.X / 16 != route[0].X / 16 || p.Z / 16 != route[0].Z / 16)), Is.True);
            // A generated trail can end inside a building. Test the actual
            // opened collision shapes, then start the live meeting with shut doors.
            var doors = sites.Trails.SelectMany(route => route).Distinct()
                .Where(p => world.GetBlock(p) == BlockRegistry.Doorleaf).ToArray();
            var host = BlockMutationAuthority.CreateHost(world, BlockRegistry.Default);
            foreach (var p in doors)
            {
                Assert.That(sites.IsPublicEntrance(p), Is.True, p.ToString());
                Assert.That(host.TryCommit(new BlockMutationRequest(0, p,
                    BlockRegistry.DoorleafOpen, BlockRegistry.Doorleaf)).Accepted, Is.True);
            }
            foreach (var route in sites.Trails)
            for (int i = 1; i < route.Length; i++)
            {
                var one = route[i - 1];
                var two = route[i];
                Assert.That(nav.Step(one, two.X - one.X, two.Z - one.Z, out var step) && step == two, Is.True,
                    $"Blocked path from {one} to {two}");
                Assert.That(nav.Step(two, one.X - two.X, one.Z - two.Z, out var back) && back == one, Is.True);
                // An NPC can climb a whole block. A player needs a bottom
                // tread at the low end and a full-height exit on the high end.
                CheckStair(one, two);
                CheckStair(two, one);
            }
            void CheckStair(BlockPosition from, BlockPosition to)
            {
                var floor = from + new BlockPosition(0, -1, 0);
                bool stair = BlockState.IsStair(world.GetBlock(floor));
                if (from.Y > to.Y)
                    Assert.That(stair, Is.True, $"Missing step {from} to {to} on {size}/{seed}");
                if (!stair) return;
                var face = BlockState.StairDirection(world.GetBlockState(floor));
                int run = (to.X - from.X) * face.X + (to.Z - from.Z) * face.Z;
                Assert.That(run, Is.EqualTo(to.Y < from.Y ? -1 : 1),
                    $"Stair side entry {from} to {to} on {size}/{seed}");
            }
            foreach (var p in doors)
                Assert.That(host.TryCommit(new BlockMutationRequest(0, p,
                    BlockRegistry.Doorleaf, BlockRegistry.DoorleafOpen)).Accepted, Is.True);
            var stair = Offset(kiln, 4, 0, 6);
            for (int i = 1; i <= 8; i++)
            {
                Assert.That(nav.Step(stair, 0, -1, out var below), Is.True);
                Assert.That(below.Y, Is.EqualTo(kiln.Y - i));
                stair = below;
            }
            Assert.That(nav.Walkable(cellar), Is.True);

            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            CommuteTests.EnableDoorPassage(sim, world);
            var group = new[] { new NpcPlayer("visitor", Offset(village, 0, 0, 4), new Inventory()) };
            sim.Advance(0, .39f, group);
            Assert.That(sim.Actors.Count(a => a.kind.Named()), Is.EqualTo(NpcCatalog.PeopleCount));
            var workers = sim.Actors.Where(a => a.kind.Worker()).ToArray();
            Assert.That(workers.Select(a => a.kind).Distinct().Count(), Is.EqualTo(10));
            Assert.That(workers.Length, Is.EqualTo(9 + sites.Towns.Count()));
            Assert.That(workers.Where(a => a.kind == NpcKind.Lamptender).Select(a => sites.NearestTown(a.Home)),
                Is.EquivalentTo(sites.Towns.Select(t => t.Id)));
            foreach (var site in new[] { village, market, kiln })
            {
                var local = workers.Where(a => Distance2(a.Home, site) <= 14 * 14).ToArray();
                Assert.That(local.Length, Is.InRange(3, 4), site.ToString());
                Assert.That(local.Select(a => a.variant).Distinct().Count(), Is.EqualTo(local.Length));
            }
            Assert.That(sim.Cellar, Is.EqualTo(cellar));
            var clara = sim.Actors.Single(a => a.kind == NpcKind.Clara);
            var della = sim.Actors.Single(a => a.kind == NpcKind.Della);
            bool met = false;
            for (int t = 4; t < 3600; t += NpcSimulation.Period)
            {
                var before = (clara.action, clara.facing);
                sim.Advance(t, .44f + (float)t / WorldConstants.TicksPerDay, group);
                // Speaking plants the feet, so she has to turn to Della first.
                if (clara.action == NpcAction.Talk && before.action != NpcAction.Talk)
                    Assert.That(before.facing, Is.EqualTo(clara.facing), $"Clara spoke before turning on tick {t}.");
                if (Distance2(clara.Feet, della.Feet) > 9 || Distance2(village, clara.Feet) > 36 ||
                    clara.action != NpcAction.Talk || della.action != NpcAction.Talk) continue;
                met = true;
                break;
            }
            Assert.That(met, Is.True, $"Clara at {clara.Feet}, Della at {della.Feet}");
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void MiddayDeliveryPairsFaceEachOtherAndWaitForTheListener()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            var sites = terrain.Sites;
            sites.TryFind(WorldSites.Village, out var village);
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            CommuteTests.EnableDoorPassage(sim, world);
            var group = new[] { new NpcPlayer("visitor", Offset(village, 0, 0, 3), new Inventory()) };
            sim.Advance(0, .10f, group);
            var baker = sim.Actors.Single(a => a.kind == NpcKind.Baker);
            var caretaker = sim.Actors.Single(a => a.kind == NpcKind.Caretaker);
            int speakers = 0;
            for (int tick = 4; tick < 900; tick += NpcSimulation.Period)
            {
                sim.Advance(tick, .26f + (float)tick / WorldConstants.TicksPerDay, group);
                if (baker.action == NpcAction.Talk && caretaker.action == NpcAction.Watch) speakers |= 1;
                else if (caretaker.action == NpcAction.Talk && baker.action == NpcAction.Watch) speakers |= 2;
                else continue;
                Assert.That(Distance2(baker.Feet, caretaker.Feet), Is.InRange(1, 9));
                Assert.That(baker.facing, Is.EqualTo(Facing(baker.Feet, caretaker.Feet)));
                Assert.That(caretaker.facing, Is.EqualTo(Facing(caretaker.Feet, baker.Feet)));
                if (speakers == 3) break;
            }
            Assert.That(speakers, Is.EqualTo(3), $"Baker {baker.Feet} and caretaker {caretaker.Feet} at {village}");
            sim.Storm = true;
            for (int tick = 1000; tick < 1600; tick += NpcSimulation.Period) sim.Advance(tick, .33f, group);
            Assert.That(baker.action, Is.EqualTo(NpcAction.Rest));
            Assert.That(caretaker.action, Is.EqualTo(NpcAction.Rest));
        }

        [Test]
        public void AVisitingFlockLeavesWhenTheLastPlayerGoesButThePastureAndFedAnimalsRemain()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            var sites = terrain.Sites;
            Assert.That(sites.TryFind(WorldSites.Village, out var village), Is.True);
            var sun = new Daylight();
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, sun);
            sim.Advance(0, .48f, Array.Empty<NpcPlayer>());
            sim.Profile("gardener");
            var snapshot = sim.Save();
            var herd = snapshot.actors.Where(a => a.pasture).Select(a => a.id).ToArray();
            Assert.That(herd.Length, Is.EqualTo(2));

            var high = Offset(village, 0, 6, 0);
            Assert.That(sites.InSettlement(high), Is.True);
            var flock = Enumerable.Range(0, 3).Select(i => new NpcActor
            {
                id = snapshot.nextId++, kind = NpcKind.LanternSwift, Feet = Offset(high, i, 0, 0),
                Home = Offset(high, i, 0, 0), hp = NpcCatalog.Get(NpcKind.LanternSwift).Health
            }).ToArray();
            var fed = new NpcActor
            {
                id = snapshot.nextId++, kind = NpcKind.Tuftback, Feet = Offset(village, 2, 0, 0), Home = village,
                hp = NpcCatalog.Get(NpcKind.Tuftback).Health, feeds = 1, fedDay = 0, owner = "gardener"
            };
            snapshot.actors = snapshot.actors.Concat(flock).Append(fed).ToArray();
            Assert.That(snapshot.IsValid(world.Bounds), Is.True);
            fed.pasture = true;
            Assert.That(snapshot.IsValid(world.Bounds), Is.False, "Only the two original animals have a reserved place.");
            fed.pasture = false;
            flock[0].pasture = true;
            Assert.That(snapshot.IsValid(world.Bounds), Is.False);
            flock[0].pasture = false;

            var host = new NpcPlayer("host", new BlockPosition(village.X < 96 ? 176 : 16, village.Y, village.Z), new Inventory());
            var visitor = new NpcPlayer("gardener", village, new Inventory());
            sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, sun, snapshot);
            sim.Advance(40, .48f, new[] { host, visitor });
            Assert.That(flock.All(bird => sim.Actors.Any(a => a.id == bird.id)), Is.True);
            sim.Advance(80, .48f, new[] { host });
            Assert.That(flock.Any(bird => sim.Actors.Any(a => a.id == bird.id)), Is.False);
            Assert.That(herd.All(id => sim.Actors.Any(a => a.id == id && a.pasture)), Is.True);
            Assert.That(sim.Actors.Any(a => a.id == fed.id && a.feeds == 1), Is.True);
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void InnLandingAndFerryStoriesCompleteInAnActualWorldAndPayOnlyOnce()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = terrain.GenerateNewWorld();
            var sites = terrain.Sites;
            Assert.That(sites.TryFind(WorldSites.Inn, out var inn), Is.True);
            Assert.That(sites.TryFind(WorldSites.Dock, out var dock), Is.True);
            Assert.That(sites.TryFind(WorldSites.LostPack, out var lost), Is.True);
            Assert.That(sites.TryFind(WorldSites.Landing, out var landing), Is.True);
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            const string key = "visitor";
            var bag = new Inventory();
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            long clock = 0;
            NpcPlayer At(BlockPosition feet) => new(key, feet, bag, 0);
            void Visit(BlockPosition feet, float phase, long step = NpcSimulation.Period)
            {
                clock += step;
                sim.Advance(clock, phase, new[] { At(feet) });
            }
            NpcResult Ask(NpcKind kind, NpcRequest request = NpcRequest.Quest)
            {
                var person = sim.Actors.Single(n => n.kind == kind);
                var result = sim.Request(At(person.Feet), person.id, request);
                Assert.That(result.Accepted, Is.True, kind + " " + result.Text);
                return result;
            }
            void Complete(NpcKind kind, ItemId reward, int amount)
            {
                int before = bag.CountOf(reward);
                Assert.That(Ask(kind).InventoryChanged, Is.True, kind.ToString());
                Assert.That(sim.Profile(key).Done(ResidentProfile.For(kind).Quest), Is.True);
                Assert.That(Ask(kind).InventoryChanged, Is.False);
                Assert.That(bag.CountOf(reward), Is.EqualTo(before + amount));
            }
            Visit(inn, .28f);
            var residents = new[] { NpcKind.Mara, NpcKind.Owen, NpcKind.Ben, NpcKind.Tess };
            foreach (var resident in residents)
            {
                Ask(resident, NpcRequest.Talk);
                Assert.That(Ask(resident).Text, Does.Contain(NpcSimulation.Objective(ResidentProfile.For(resident).Quest)));
            }
            Assert.That(sim.Request(At(inn), 0, NpcRequest.Table).Accepted, Is.False);
            var owen = sim.Actors.Single(a => a.kind == NpcKind.Owen);
            Assert.That(sim.Request(At(owen.Feet), owen.id, NpcRequest.RestAtInn).Accepted, Is.False);
            var invalidBooking = sim.Save();
            invalidBooking.players.Single(p => p.key == key).stayingAtInn = true;
            Assert.That(invalidBooking.IsValid(world.Bounds), Is.False, "The innkeeper must offer the key first.");
            Visit(lost, .29f);
            Assert.That(sim.Request(At(lost), 0, NpcRequest.Table).Accepted, Is.True);
            Complete(NpcKind.Mara, ItemId.BerryCordial, 1);

            for (int i = 0; i < NpcSimulation.LightPathCount; i++)
            {
                var window = NpcQuestMarkers.Marker(inn, NpcQuest.Windows, i);
                Assert.That(nav.Walkable(window), Is.True, window.ToString());
                Assert.That(world.GetBlock(Offset(window, 0, 1, i == 2 ? -1 : 1)), Is.EqualTo(BlockRegistry.ClearpaneGlass));
                Assert.That(NpcQuestMarkers.MarkerLit(world, window, 0), Is.False);
                world.SetBlock(window, BlockRegistry.LumenLamp);
            }
            Assert.That(nav.Walkable(inn), Is.True);
            var entrance = Offset(inn, 0, 0, 1);
            Assert.That(world.GetBlock(entrance), Is.EqualTo(BlockRegistry.Doorleaf));
            world.ApplyPlayerEdit(new BlockChange(entrance, BlockRegistry.Doorleaf, BlockRegistry.DoorleafOpen), true);
            Assert.That(nav.Walkable(entrance), Is.True);
            Visit(inn, .37f);
            Assert.That(sim.Profile(key).Achieved(NpcQuest.Windows), Is.False);
            Visit(inn, .83f);
            Complete(NpcKind.Owen, ItemId.Bedroll, 1);
            Assert.That(sites.TryInnBed(out var bed), Is.True);
            var clearance = Offset(bed, 0, 2, 0);
            world.SetBlock(clearance, BlockRegistry.WorkPlank);
            Assert.That(sim.Request(At(owen.Feet), owen.id, NpcRequest.RestAtInn).Accepted, Is.False);
            Assert.That(sim.Profile(key).stayingAtInn, Is.False);
            world.SetBlock(clearance, BlockRegistry.Air);
            sim.PlayerUsing = position => position == bed;
            var occupied = sim.Request(At(owen.Feet), owen.id, NpcRequest.RestAtInn);
            Assert.That(occupied.Accepted, Is.False);
            Assert.That(occupied.Detail, Does.Contain("room is taken"));
            Assert.That(sim.Profile(key).stayingAtInn, Is.False);
            var path = NpcWorldPresenter.RecordingPath(NpcKind.Owen, occupied.Spoken);
            var mood = NpcMood.Calm;
            string gesture = "";
            Assert.That(NpcWorldPresenter.TryDirection(path, ref mood, ref gesture), Is.True, occupied.Text);
            sim.PlayerUsing = null;
            Assert.That(Ask(NpcKind.Owen, NpcRequest.RestAtInn).InventoryChanged, Is.False);
            var booking = sim.Save();
            Assert.That(booking.IsValid(world.Bounds), Is.True);
            sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight(), booking);
            Assert.That(sim.Profile(key).stayingAtInn, Is.True);
            Assert.That(sim.Profile("next guest").stayingAtInn, Is.False);
            sim.Profile(key).Feelings(NpcKind.Owen).affection = -50;
            Assert.That(Ask(NpcKind.Owen, NpcRequest.CheckOut).InventoryChanged, Is.False);
            Assert.That(sim.Profile(key).stayingAtInn, Is.False);
            Assert.That(bag.CountOf(ItemId.Bedroll), Is.EqualTo(1));
            Assert.That(sim.Request(At(owen.Feet), owen.id, NpcRequest.RestAtInn).Accepted, Is.False);

            Visit(dock, .2f);
            Assert.That(sim.Request(At(dock), 0, NpcRequest.MarkExit).Accepted, Is.False);
            bag.Add(new ItemStack(ItemId.StoutPole, 1));
            Assert.That(sim.Request(At(dock), 0, NpcRequest.MarkExit).Accepted, Is.True);
            Assert.That(sim.Request(At(dock), 0, NpcRequest.MarkExit).Accepted, Is.False);
            var marker = NpcQuestMarkers.Marker(dock, NpcQuest.Passage, 1);
            world.SetBlock(marker, BlockRegistry.Lantern, true, LightSources.Generated);
            Assert.That(NpcQuestMarkers.MarkerLit(world, marker, 1), Is.False);
            world.SetBlock(marker, BlockRegistry.Air);
            world.SetBlock(marker, BlockRegistry.Lantern);
            Assert.That(NpcQuestMarkers.MarkerLit(world, marker, 1), Is.True);
            world.SetBlock(NpcQuestMarkers.Marker(dock, NpcQuest.Passage, 0), BlockRegistry.Glowwick);
            Visit(dock, .21f);
            Assert.That(sim.Profile(key).Achieved(NpcQuest.Passage), Is.False);
            world.SetBlock(NpcQuestMarkers.Marker(dock, NpcQuest.Passage, 2), BlockRegistry.LumenLamp);
            Visit(dock, .22f);
            Complete(NpcKind.Ben, ItemId.Lantern, 3);

            Visit(landing, .24f);
            var wild = sim.Gardens.Single(plot => plot.kind == GardenKind.BrookRibbon &&
                plot.Floor.X == landing.X - 1 && plot.Floor.Z == landing.Z + 1);
            var garden = Offset(wild.Floor, 1, 0, 0);
            if (!bag.GetSlot(0).IsEmpty) bag.SetSlot(15, bag.GetSlot(0));
            bag.SetSlot(0, ItemStack.Empty);
            var gather = sim.Tend(At(landing), wild.Floor);
            Assert.That(gather.Accepted, Is.True, gather.Text);
            Assert.That(bag.Remove(ItemId.BrookRibbon, 1), Is.True);
            if (!bag.GetSlot(0).IsEmpty) bag.SetSlot(16, bag.GetSlot(0));
            bag.SetSlot(0, new ItemStack(ItemId.BrookRibbon, 1));
            var plant = sim.Tend(At(landing), garden);
            Assert.That(plant.Accepted, Is.True, plant.Text);
            bag.SetSlot(0, new ItemStack(ItemId.GardenCompost, GardenCatalog.Mature));
            for (int stage = 0; stage < GardenCatalog.Mature; stage++)
            {
                Assert.That(sim.Tend(At(landing), garden).Accepted, Is.True);
                Visit(landing, .30f, FarmingService.GrowthIntervalTicks);
            }
            Assert.That(sim.Profile(key).Achieved(NpcQuest.Waterline), Is.False);
            var data = sim.Save();
            Assert.That(data.IsValid(world.Bounds), Is.True);
            sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight(), data.Copy());
            Assert.That(sim.Tend(At(landing), garden).Accepted, Is.True);
            Visit(landing, .32f);
            Complete(NpcKind.Tess, ItemId.GardenKit, 1);
            foreach (var resident in residents)
                Assert.That(sim.Profile(key).Feelings(resident).trust, Is.GreaterThanOrEqualTo(30));
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void EveryFinisherCollectsOneOrdinaryEverlight()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var world = preset.GenerateNewWorld();
            NpcSimulation Restore(NpcSave data) => new NpcSimulation(world, BlockRegistry.Default,
                preset.Sites, settings.SpawnPosition, new Daylight(), data);
            var sim = Restore(new NpcSave());
            sim.Advance(0, .30f, new[] { new NpcPlayer("first", settings.SpawnPosition, new Inventory()) });
            NpcActor Nell() => sim.Actors.Single(a => a.kind == NpcKind.Nell);
            NpcResult Ask(string key, Inventory pack, NpcRequest action = NpcRequest.Everlight) =>
                sim.Request(new NpcPlayer(key, Nell().Feet, pack), Nell().id, action);
            int Offers(string key)
            {
                var rows = new System.Collections.Generic.List<NpcMenuItem>();
                NpcMenu.Resident(NpcKind.Nell, sim.Profile(key), false, false, default, rows);
                return rows.Count(row => row.Request == NpcRequest.Everlight);
            }
            // Finishing first, finishing later and playing as a guest all earn the same reward.
            var bags = new[] { "first", "second", "guest-7" }.ToDictionary(key => key, _ => new Inventory());
            foreach (var (key, bag) in bags)
            {
                var p = sim.Profile(key);
                p.accepted = p.objectives = NpcProfile.StoryMask;
                p.completed = p.accepted & ~(1 << (int)NpcQuest.Sundown);
                Assert.That(Ask(key, bag).Accepted, Is.False, "The last story is still open.");
                Assert.That(Offers(key), Is.Zero);
                Assert.That(Ask(key, bag, NpcRequest.Quest).Accepted, Is.True);
                Assert.That(Offers(key), Is.EqualTo(1));
            }
            var full = new Inventory(slotCount: 1, hotbarSlotCount: 1);
            full.SetSlot(0, new ItemStack(ItemId.GrainBundle, 1));
            Assert.That(Ask("first", full).Accepted, Is.False);

            NpcSave Reload()
            {
                var data = UnityEngine.JsonUtility.FromJson<NpcSave>(UnityEngine.JsonUtility.ToJson(sim.Save()));
                Assert.That(data.TryValidate(world.Bounds, out var why), Is.True, why);
                return data;
            }
            sim = Restore(Reload());
            foreach (var (key, bag) in bags)
            {
                int lamps = bag.CountOf(ItemId.LumenLamp);
                Assert.That(Ask(key, bag).InventoryChanged, Is.True, key);
                Assert.That(bag.CountOf(ItemId.EverlightLantern), Is.EqualTo(1), key);
                Assert.That(bag.CountOf(ItemId.LumenLamp), Is.EqualTo(lamps), key);
            }
            sim = Restore(Reload());
            foreach (var (key, bag) in bags)
            {
                // It can leave the pack for good. Nell neither tracks nor replaces it.
                Assert.That(bag.Remove(ItemId.EverlightLantern, 1), Is.True);
                Assert.That(Ask(key, bag, NpcRequest.Talk).Accepted, Is.True);
                Assert.That(Offers(key), Is.Zero, key);
                Assert.That(Ask(key, bag).Accepted, Is.False, key);
                Assert.That(bag.CountOf(ItemId.EverlightLantern), Is.Zero, key);
            }
            var forged = sim.Save();
            forged.players[0].completed = 0;
            Assert.That(forged.TryValidate(world.Bounds, out _), Is.False);
        }

        [Test]
        public void AnAlphaSaveWithRetiredEverlightOwnershipStillLoads()
        {
            var bounds = new WorldBounds(192, 128, 192);
            var done = new NpcProfile
            {
                key = "keeper", accepted = NpcProfile.StoryMask, objectives = NpcProfile.StoryMask, completed = NpcProfile.StoryMask
            };
            string json = UnityEngine.JsonUtility.ToJson(new NpcSave { players = new[] { done } });
            Assert.That(json, Does.Contain("\"everlightClaimed\":false").And.Contain("\"populated\":false"));
            json = json.Replace("\"everlightClaimed\":false", "\"award\":3,\"lightX\":4,\"lightY\":5,\"lightZ\":6")
                .Replace("\"populated\":false", "\"populated\":false,\"everlightPerPlayer\":true");
            var loaded = UnityEngine.JsonUtility.FromJson<NpcSave>(json);
            Assert.That(loaded.TryValidate(bounds, out var why), Is.True, why);
            Assert.That(loaded.players.Single().AwardPending, Is.True);
        }

        [Test]
        public void DroppedEverlightCannotExpire()
        {
            var ground = new GroundItemStore();
            Assert.That(ground.TrySpawn(new ItemStack(ItemId.EverlightLantern, 1), 1, 3, 4, 0, "owner", out _), Is.True);
            Assert.That(ground.TrySpawn(new ItemStack(ItemId.LumenLamp, 1), 2, 3, 4, 0, "owner", out _), Is.True);
            Assert.That(ground.RemoveExpired(GroundItemStore.DespawnTicks + 1), Is.EqualTo(1));
            Assert.That(ground.Items.Single().Stack.ItemId, Is.EqualTo(ItemId.EverlightLantern));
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
                Assert.That(result.Accepted, Is.EqualTo(accepted), $"{actor.kind} {action} â€“ {result.Text}");
            }
            void LightTrail(BlockPosition origin, NpcQuest quest)
            {
                for (int i = 0; i < NpcSimulation.LightPathCount; ++i)
                {
                    var marker = NpcQuestMarkers.Marker(origin, quest, i);
                    Assert.That(NpcQuestMarkers.MarkerLit(world, marker), Is.False);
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
            Assert.That(bag.CountOf(ItemId.LumenLamp), Is.EqualTo(1));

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
            Assert.That(bag.CountOf(ItemId.LumenLamp), Is.EqualTo(2));
            Assert.That(sim.Profile(key).Feelings(NpcKind.Della).Standing, Is.EqualTo(Bond.CloseFriend));
            Assert.That(sim.Profile(key).Feelings(NpcKind.Clara).Standing, Is.EqualTo(Bond.CloseFriend));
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
            var b = preset.Generate(a.TerrainRevision);
            Assert.That(preset.Sites.TryFind(WorldSites.Shelter, out var again), Is.True);
            Assert.That(again, Is.EqualTo(camp));
            Assert.That(preset.Sites.Trails.SelectMany(r => r), Is.EqualTo(sites.Trails.SelectMany(r => r)));
            var arrival = sites.Trails.Single(road => road[^1] == camp);
            Assert.That(arrival[^5], Is.EqualTo(Offset(camp, 0, 0, 4)));
            Assert.That(arrival[^6], Is.EqualTo(Offset(camp, 0, 0, 5)));
            for (int i = 0; i < NpcSimulation.LightPathCount; i++)
            {
                var marker = NpcQuestMarkers.Marker(camp, NpcQuest.Sundown, i);
                Assert.That(a.GetBlock(marker), Is.EqualTo(b.GetBlock(marker)));
                Assert.That(NpcQuestMarkers.MarkerLit(a, marker), Is.False);
                a.SetBlock(marker, BlockRegistry.Glowwick);
                Assert.That(NpcQuestMarkers.MarkerLit(a, marker), Is.True);
                a.SetBlock(Offset(marker, 0, 1, 0), BlockRegistry.Freshwater);
                Assert.That(NpcQuestMarkers.MarkerLit(a, marker), Is.False);
                a.SetBlock(marker, BlockRegistry.LumenLamp);
                Assert.That(NpcQuestMarkers.MarkerLit(a, marker), Is.True);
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
                actors.players[0].Feelings(NpcKind.Della).trust = 3;
                actors.players[0].seen = 1UL << (int)NpcKind.Saltclaw;
                actors.players[0].accepted = 1 << (int)NpcQuest.Passage;
                actors.actors[0].target = "do not serialize";
                actors.actors[0].warningEnd = 500;
                var pending = preset.Sites.Entrances.First();
                actors.pendingDoors = new[] { new NpcDoorClose(pending, 240) };
                var service = new WorldSaveService();
                var snapshot = service.CaptureSnapshot(path, "Garden", world, worldTimeTicks: 220,
                    extras: new WorldSaveExtras { Population = actors });
                actors.players[0].Feelings(NpcKind.Della).trust = 0;
                actors.actors[0].id = -1;
                actors.pendingDoors[0].due = 0;
                service.Save(snapshot);
                var loaded = service.Load(path);
                Assert.That(loaded.Success, Is.True, loaded.Error);
                var data = loaded.Data.Population;
                Assert.That(data, Is.Not.Null);
                Assert.That(data.players[0].Feelings(NpcKind.Della).trust, Is.EqualTo(3));
                Assert.That(data.players[0].Knows(NpcKind.Saltclaw), Is.True);
                Assert.That(data.players[0].Started(NpcQuest.Passage), Is.True);
                Assert.That(data.actors[0].id, Is.Positive);
                Assert.That(data.pendingDoors.Single().Position, Is.EqualTo(pending));
                Assert.That(data.pendingDoors[0].due, Is.EqualTo(240));
                Assert.That(data.actors[0].warningEnd, Is.Zero);
                Assert.That(data.actors[0].target, Is.Null.Or.Empty);
                Assert.That(data.actors.Length, Is.EqualTo(sim.Actors.Count));
                Assert.Throws<InvalidDataException>(() => service.CaptureSnapshot(path, "Invalid", world,
                    extras: new WorldSaveExtras { Population = actors }));
                string manifest = Path.Combine(path, "manifest.json");
                string saved = File.ReadAllText(manifest);
                foreach (var incompatible in new[]
                {
                    saved.Replace("\"PopulationCatalogHash\"", "\"oldHash\""),
                    saved.Replace(NpcCatalog.Fingerprint, "unknown_catalog")
                })
                {
                    File.WriteAllText(manifest, incompatible);
                    var mismatch = service.Load(path);
                    Assert.That(mismatch.Success, Is.False);
                    Assert.That(mismatch.Error, Is.EqualTo(WorldSaveService.IncompatibleMap));
                    Assert.That(File.ReadAllText(manifest), Is.EqualTo(incompatible));
                }
                File.WriteAllText(manifest, saved.Replace("\"Population\"", "\"Unsupported\""));
                byte[] original = File.ReadAllBytes(manifest);
                var old = service.Load(path);
                Assert.That(old.Success, Is.False);
                Assert.That(old.Error, Is.EqualTo(WorldSaveService.IncompatibleMap));
                Assert.That(File.ReadAllBytes(manifest), Is.EqualTo(original));
            }
            finally
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }
    }
}
