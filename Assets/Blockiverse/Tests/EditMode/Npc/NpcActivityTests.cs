using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using K = Blockiverse.Npc.NpcKind;

namespace Blockiverse.Tests.EditMode
{
    // Phase 2 of docs/planning/proposals/settlements.md: the day plan, reactions,
    // and the specified reactions the review found untested (#18).
    public sealed class NpcActivityTests
    {
        sealed class Sky : INpcEnvironment
        {
            public int Light = 15;
            public int LightAt(BlockPosition p) => Light;
        }

        const string Key = "traveler";
        static readonly BlockPosition Center = new(16, 1, 16);
        readonly Sky sky = new();
        VoxelWorld world;
        NpcSimulation sim;
        Inventory bag;
        long tick;

        void Start(params (K kind, BlockPosition at)[] cast)
        {
            tick = 0;
            bag = new Inventory();
            world = new VoxelWorld(new WorldBounds(32, 12, 32), 16, 45);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            var actors = cast.Select((c, i) => new NpcActor
            {
                id = i + 1, Feet = c.at, Home = c.at, kind = c.kind, hp = NpcCatalog.Get(c.kind).Health
            }).ToArray();
            sim = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(32, new int[1024]), Center, sky,
                new NpcSave
                {
                    populated = true, actors = actors, nextId = actors.Length + 1, nextSpawn = long.MaxValue / 2,
                    players = new[] { new NpcProfile { key = Key } }
                });
        }

        NpcPlayer At(BlockPosition feet) => new(Key, feet, bag);

        void Run(int ticks, float phase, params NpcPlayer[] players)
        {
            for (int t = 0; t < ticks; t += NpcSimulation.Period)
                sim.Advance(tick += NpcSimulation.Period, phase, players);
        }

        NpcActor Get(K kind) => sim.Actors.Single(a => a.kind == kind);

        [Test]
        public void ActivityChoiceIsSeedStableAndVariesFromDayToDay()
        {
            int first = NpcActivities.Choose(6401, 3, 7, K.Della, NpcSlot.Midday, false, _ => true);
            Assert.That(NpcActivities.Choose(6401, 3, 7, K.Della, NpcSlot.Midday, false, _ => true), Is.EqualTo(first));
            var picks = Enumerable.Range(0, 40)
                .Select(day => NpcActivities.Choose(6401, day, 7, K.Della, NpcSlot.Midday, false, _ => true)).Distinct();
            Assert.That(picks.Count(), Is.GreaterThan(1));
            Assert.That(NpcActivities.Choose(6401, 3, 7, K.Kate, NpcSlot.Midday, false, _ => true), Is.EqualTo(-1),
                "Kate keeps her patrol");
            Assert.That(NpcActivities.Choose(6401, 3, 7, K.Della, NpcSlot.Night, false, _ => true), Is.EqualTo(-1));
        }

        [Test]
        public void RainRulesOutOutdoorActivitiesAndAPlaceQueryCanRuleOutTheRest()
        {
            for (int day = 0; day < 30; day++)
            {
                int pick = NpcActivities.Choose(1, day, 4, K.Ben, NpcSlot.Afternoon, true, _ => true);
                Assert.That(pick, Is.GreaterThanOrEqualTo(0));
                Assert.That(NpcActivities.All[pick].Dry, Is.False);
            }
            Assert.That(NpcActivities.Choose(1, 0, 4, K.Ben, NpcSlot.Afternoon, false, _ => false), Is.EqualTo(-1));
        }

        [Test]
        public void TheDayPlanCoversEveryPhaseAndEveryActivityHasSomeoneToDoIt()
        {
            for (float t = 0; t < 1; t += .001f)
                Assert.That(NpcSchedule.Rest(t), Is.EqualTo(t >= .62f || t < WorldConstants.DayStartNormalizedTime), $"{t}");
            var people = Enum.GetValues(typeof(K)).Cast<K>().Where(k => k.Named() || k.Worker()).ToArray();
            foreach (var activity in NpcActivities.All)
            {
                Assert.That(people.Any(activity.For), Is.True, activity.Id);
                Assert.That(activity.Slot, Is.Not.EqualTo(NpcSlot.Night), activity.Id);
                Assert.That(activity.Action, Is.LessThanOrEqualTo(NpcAction.Last));
            }
            foreach (var action in new[] { NpcAction.Eat, NpcAction.Sweep, NpcAction.Fish, NpcAction.Play, NpcAction.Read })
                Assert.That(NpcActivities.All.Any(a => a.Action == action), Is.True, action.ToString());
        }

        [Test]
        public void EveryResidentsFavouriteDeedCanBeEarnedWithoutThePilot()
        {
            foreach (var kind in NpcCatalog.Residents)
                Assert.That(ResidentProfile.For(kind).Favorite, Is.Not.EqualTo(Deed.Tease).And.Not.EqualTo(Deed.Thanks),
                    $"{kind} values a deed only the private pilot can award");
        }

        [Test]
        public void AResidentKeepsTalkingWhileThePlayerStaysAndLetsGoWhenTheyLeave()
        {
            Start((K.Nell, Center));
            var nell = Get(K.Nell);
            var close = At(Offset(Center, 2, 0, 0));
            Run(8, .3f, close);
            Assert.That(sim.Request(close, nell.id, NpcRequest.Talk).Accepted, Is.True);
            Run(400, .3f, close);
            Assert.That(nell.action, Is.EqualTo(NpcAction.Talk), "held past the three second reply");
            var away = At(Offset(Center, 10, 0, 0));
            Run(80, .3f, away);
            Assert.That(nell.action, Is.Not.EqualTo(NpcAction.Talk));
        }

        [TestCase("storm", false)]
        [TestCase("storm", true)]
        [TestCase("threat", false)]
        [TestCase("threat", true)]
        [TestCase("leave", false)]
        [TestCase("leave", true)]
        [TestCase("wall", false)]
        [TestCase("wall", true)]
        public void InterruptionsTakePriorityOverTheFirstReplyAndRenewedAttention(string reason, bool listening)
        {
            Start((K.Nell, Center), (K.Veilpaw, Offset(Center, -12, 0, 0)));
            sky.Light = 2;
            var resident = Get(K.Nell);
            var player = new NpcPlayer(Key, Offset(Center, 2, 0, 0), bag, adult: true);
            resident.nextMove = 500;
            Run(4, .3f, player);
            Assert.That(sim.Request(player, resident.id, NpcRequest.Talk).Accepted, Is.True);
            Assert.That(sim.CanSpeak(player, resident.id, resident.kind), Is.True);
            if (reason == "storm") sim.Storm = true;
            if (reason == "threat") Get(K.Veilpaw).Feet = Offset(Center, -3, 0, 0);
            if (reason == "leave") player = new NpcPlayer(Key, Offset(Center, 9, 0, 0), bag, adult: true);
            if (reason == "wall") world.SetBlock(Offset(Center, 1, 1, 0), BlockRegistry.Graystone);
            if (listening) sim.ListenTo(resident.id, player.Feet);
            Run(4, .3f, player);
            Assert.That(resident.action, Is.Not.EqualTo(NpcAction.Talk));
            Assert.That(resident.talkingTo, Is.Null);
            Assert.That(resident.talkUntil, Is.Zero);
            Assert.That(sim.CanSpeak(player, resident.id, resident.kind), Is.False);
        }

        [Test]
        public void KateReturnsToGuardingInsteadOfShelteringWhenConversationIsInterrupted()
        {
            Start((K.Kate, Center));
            var kate = Get(K.Kate);
            var player = At(Offset(Center, 2, 0, 0));
            Run(4, .3f, player);
            Assert.That(sim.Request(player, kate.id, NpcRequest.Talk).Accepted, Is.True);
            kate.owner = Key;
            kate.following = true;
            kate.endTrip = tick + 100;
            sim.Storm = true;
            sim.ListenTo(kate.id, player.Feet);
            Run(4, .3f, player);
            Assert.That(kate.action, Is.EqualTo(NpcAction.Guard).Or.EqualTo(NpcAction.Guide));
            Assert.That(kate.following, Is.True);
        }

        [Test]
        public void AResidentFleesTowardSafetyFromAHostileInView()
        {
            Start((K.Nell, Center), (K.Veilpaw, Offset(Center, 4, 0, 0)));
            sky.Light = 2;
            Run(12, .7f, At(Offset(Center, 0, 0, 8)));
            Assert.That(Get(K.Nell).action, Is.EqualTo(NpcAction.Warn).Or.EqualTo(NpcAction.Walk));
        }

        [Test]
        public void KatesTripEndsWhenItsTimeRunsOut()
        {
            Start((K.Kate, Center));
            var kate = Get(K.Kate);
            var player = At(Offset(Center, 2, 0, 0));
            Run(8, .3f, player);
            kate.owner = Key;
            kate.following = true;
            kate.endTrip = tick + 40;
            Run(80, .3f, player);
            Assert.That(kate.owner, Is.Null);
            Assert.That(kate.following, Is.False);
            Assert.That(kate.restUntil, Is.GreaterThan(tick));
        }

        [Test]
        public void KateDrivesBackAHostileWithoutFinishingIt()
        {
            Start((K.Kate, Center), (K.Veilpaw, Offset(Center, 3, 0, 0)));
            sky.Light = 0;
            var kate = Get(K.Kate);
            var hostile = Get(K.Veilpaw);
            int hp = hostile.hp;
            Run(40, .7f, At(Offset(Center, 0, 0, 6)));
            Assert.That(hostile.hp, Is.LessThan(hp).And.AtLeast(1));
            Assert.That(kate.nextCall, Is.GreaterThan(tick));
        }

        [Test]
        public void AGrazingAnimalNoticesAPredatorMidGraze()
        {
            Start((K.Tuftback, Center), (K.Veilpaw, Offset(Center, 6, 0, 0)));
            sky.Light = 0;
            var tuft = Get(K.Tuftback);
            tuft.action = NpcAction.Graze;
            tuft.idleUntil = long.MaxValue;
            Run(24, .7f, At(Offset(Center, -6, 0, 0)));
            Assert.That(tuft.action, Is.Not.EqualTo(NpcAction.Graze));
        }

        [Test]
        public void ASiftfootDigsBesideAnExposedSeam()
        {
            Start((K.Siftfoot, Center));
            world.SetBlock(Offset(Center, 1, -1, 0), BlockRegistry.RosycopperBloom);
            Run(40, .3f, At(Offset(Center, -5, 0, 0)));
            Assert.That(Get(K.Siftfoot).action, Is.EqualTo(NpcAction.Dig).Or.EqualTo(NpcAction.Walk));
        }

        [Test]
        public void AFollowingPetThatFallsFarBehindRejoinsFromOutOfSight()
        {
            Start((K.Tuftback, new BlockPosition(2, 1, 2)));
            var pet = Get(K.Tuftback);
            pet.owner = Key;
            pet.feeds = 2;
            pet.following = true;
            // The owner faces away from the pet, toward +z, at the far side of the map.
            var owner = new NpcPlayer(Key, new BlockPosition(28, 1, 28), bag, forwardX: 0, forwardZ: 1);
            int before = Distance2(pet.Feet, owner.Feet);
            Run(200, .3f, owner);
            Assert.That(Distance2(pet.Feet, owner.Feet), Is.LessThan(before));
            Assert.That(Distance2(pet.Feet, owner.Feet), Is.LessThanOrEqualTo(12 * 12));
        }

        [Test]
        public void ResidentsGreetALikedPlayerOnceADayAndWatchNearbyWork()
        {
            Start((K.Della, Center));
            var della = Get(K.Della);
            var player = At(Offset(Center, 2, 0, 1));
            Run(8, .2f, player);
            var feelings = sim.Profile(Key).Feelings(K.Della);
            feelings.met = true;
            feelings.trust = feelings.affection = feelings.respect = 60;
            var seen = new List<NpcAction>();
            for (int i = 0; i < 300; i += NpcSimulation.Period)
            {
                Run(NpcSimulation.Period, .2f, player);
                seen.Add(della.action);
            }
            Assert.That(seen.Count(a => a == NpcAction.Wave), Is.GreaterThan(0));
            int greetings = seen.Where((a, i) => a == NpcAction.Wave && (i == 0 || seen[i - 1] != NpcAction.Wave)).Count();
            Assert.That(greetings, Is.EqualTo(1), "one greeting per day");
            Assert.That(feelings.Standing, Is.AtLeast(Bond.Friendly));
        }

        // A multi-day run on a generated world with spawning on (#19): no
        // overlapping actors, valid saves, a restore mid-run, a day with nobody
        // present, and residents visibly doing something other than rest or work.
        [Test]
        public void SeveralDaysOnARealSeedStayValidAndShowTheDayPlan()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            var preset = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            world = preset.GenerateNewWorld();
            var sites = preset.Sites;
            Assert.That(sites.TryFind(WorldSites.Shelter, out var camp));
            // A joining host can already occupy a resident's normal start
            // cell on the very first population tick.
            var arriving = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, sky);
            arriving.Advance(0, .25f, new[] { new NpcPlayer("guest", camp, new Inventory()) });
            var nell = arriving.Actors.Single(a => a.kind == NpcKind.Nell);
            Assert.That(nell.Home, Is.Not.EqualTo(camp), "Initial placement must reserve player feet.");
            Assert.That(arriving.Actors.Any(a => a.Feet == camp), Is.False);
            Assert.That(NpcReach.CanInteract(world, BlockRegistry.Default, camp, nell.Feet), Is.True);
            var walker = new NpcPlayer("walker", Offset(camp, 0, 0, -4), new Inventory(), moving: true);
            sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, sky);
            var seen = new HashSet<NpcAction>();
            int startDay = -1;
            long t = 0;
            for (int step = 0; step < 3 * WorldConstants.TicksPerDay / NpcSimulation.Period; step++)
            {
                t += NpcSimulation.Period;
                float phase = (.2f + (float)t / WorldConstants.TicksPerDay) % 1f;
                sky.Light = WorldConstants.IsNight(phase) ? 3 : 15;
                // The second day has nobody in the world.
                bool empty = t / WorldConstants.TicksPerDay == 1;
                sim.Advance(t, phase, empty ? Array.Empty<NpcPlayer>() : new[] { walker });
                if (startDay < 0) startDay = sim.Day;
                foreach (var a in sim.Actors) seen.Add(a.action);
                if (step % 250 != 0) continue;
                Assert.That(sim.Actors.Select(a => a.Feet).Distinct().Count(), Is.EqualTo(sim.Actors.Count), $"overlap at {t}");
                var save = sim.Save();
                Assert.That(save.TryValidate(world.Bounds, out string reason), Is.True, reason);
                if (step == 3000)
                    sim = new NpcSimulation(world, BlockRegistry.Default, sites, settings.SpawnPosition, sky, save);
            }
            Assert.That(sim.Day - startDay, Is.EqualTo(3));
            var plan = new[] { NpcAction.Eat, NpcAction.Sweep, NpcAction.Fish, NpcAction.Play, NpcAction.Read, NpcAction.Carry };
            Assert.That(plan.Count(seen.Contains), Is.AtLeast(3), string.Join(", ", seen));
        }
    }
}
