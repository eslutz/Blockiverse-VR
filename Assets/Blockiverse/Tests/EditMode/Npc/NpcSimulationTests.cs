using System;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class NpcSimulationTests
    {
        sealed class TestLight : INpcEnvironment
        {
            public Func<BlockPosition, int> Read = _ => 0;
            public int LightAt(BlockPosition feet) => Read(feet);
        }

        [Test]
        public void OnlyThreeResidentsChangeHairOnTheWorldDay()
        {
            foreach (NpcKind kind in Enum.GetValues(typeof(NpcKind)))
            {
                var actor = new NpcActor { kind = kind, variant = 5 };
                bool rotates = kind == NpcKind.Clara || kind == NpcKind.Kate || kind == NpcKind.Della;
                for (int day = 0; day < 8; day++)
                {
                    int expected = rotates ? day % 4 : 5;
                    Assert.That(new NpcView(actor, "guest", day, 0).Variant, Is.EqualTo(expected), kind.ToString());
                    Assert.That(new NpcView(actor, "host", day, 15).Variant, Is.EqualTo(expected));
                }
                Assert.That(actor.variant, Is.EqualTo(5));
            }
        }

        const string Owner = "gardener";
        TestLight light;
        VoxelWorld world;
        WorldSites sites;
        Inventory bag;
        BlockPosition player;
        NpcSimulation simulation;

        [SetUp]
        public void Setup()
        {
            light = new TestLight();
            world = new VoxelWorld(new WorldBounds(80, 12, 80), 16, 9);
            for (int x = 0; x < 80; x++)
            for (int z = 0; z < 80; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            sites = new WorldSites(80, new int[6400]);
            player = new BlockPosition(40, 1, 40);
            bag = new Inventory();
        }

        NpcActor Actor(NpcKind kind, int dx = 1, int dz = 0) => new()
        {
            Feet = Offset(player, dx, 0, dz), Home = Offset(player, dx, 0, dz),
            kind = kind, hp = NpcCatalog.Get(kind).Health
        };

        void Start(params NpcActor[] actors)
        {
            for (int i = 0; i < actors.Length; i++) actors[i].id = i + 1;
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), light,
                new NpcSave
                {
                    players = new[] { new NpcProfile { key = Owner } },
                    actors = actors, populated = true, nextId = actors.Length + 1, nextSpawn = 100000, phase = .3f
                });
        }

        NpcPlayer Local(int emission = 0) => new(Owner, player, bag, 0, light: player, emission: emission, moving: true, adult: true);
        void Tick(int tick, float time = .8f, int emission = 0) => simulation.Advance(tick, time, new[] { Local(emission) });

        [TestCase(false, 16)]
        [TestCase(true, 0)]
        public void VaultbackRechecksChamberBoundaryDuringWarning(bool stepOutside, int expectedDamage)
        {
            var guardian = Actor(NpcKind.Vaultback, 0, 1);
            guardian.Home = Offset(player, -9, 0, 0);
            Start(guardian);
            float total = 0;
            simulation.Damage += (_, amount) => total += amount;
            Tick(0);
            var active = simulation.Actors.Single();
            Assert.That(active.action, Is.EqualTo(NpcAction.Telegraph));
            // Stay inside the attack radius in both cases. Only the home
            // boundary changes when stepping one cell beyond the warning.
            if (stepOutside) player = Offset(player, 1, 0, 0);
            Tick(24);
            Assert.That(active.warningEnd, Is.Zero);
            Assert.That(total, Is.EqualTo(expectedDamage));
            if (stepOutside) Assert.That(active.action, Is.EqualTo(NpcAction.Hesitate));
        }

        [TestCase(NpcKind.Veilpaw, 6)]
        [TestCase(NpcKind.Reedcaller, 6)]
        [TestCase(NpcKind.Dunewheel, 10)]
        [TestCase(NpcKind.Hollowbell, 8)]
        [TestCase(NpcKind.Vaultback, 16)]
        public void TelegraphPrecedesDamageAndHeldLightInterrupts(NpcKind kind, int expected)
        {
            Start(Actor(kind));
            float total = 0;
            simulation.Damage += (_, damage) => total += damage;
            for (int t = 0; t < 80 && total == 0; t += 4)
            {
                Tick(t);
                if (t < NpcCatalog.AttackWarning) Assert.That(total, Is.Zero);
            }
            Assert.That(total, Is.EqualTo(expected));
            Start(Actor(kind));
            total = 0;
            simulation.Damage += (_, damage) => total += damage;
            Tick(0);
            Tick(12);
            var actor = simulation.Actors.Single();
            Assert.That(actor.action, Is.EqualTo(NpcAction.Telegraph));
            Tick(16, emission: 9);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Recoil));
            Assert.That(actor.warningEnd, Is.Zero);
            for (int t = 20; t <= 44; t += 4) Tick(t, emission: 9);
            Assert.That(total, Is.Zero);
            Assert.That(actor.hp, Is.EqualTo(NpcCatalog.Get(kind).Health));
            Assert.That(Distance2(actor.Feet, player), Is.GreaterThan(9));
            Assert.That(actor.fleeing, Is.True);
        }

        [Test]
        public void ARecoveredHunterWaitsInShadeUntilThePlayerLeavesTheLight()
        {
            Start(Actor(NpcKind.Veilpaw));
            Tick(0);
            var actor = simulation.Actors.Single();
            Assert.That(actor.action, Is.EqualTo(NpcAction.Telegraph));
            Tick(4, emission: 9);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Recoil));
            for (int t = 8; t <= 160; t += NpcSimulation.Period)
            {
                Tick(t, emission: 9);
                Assert.That(actor.action, Is.Not.EqualTo(NpcAction.Recoil), "Repeated reaction to one steady light.");
                Assert.That(actor.target, Is.Null);
                Assert.That(actor.warningEnd, Is.Zero);
            }
            Assert.That(actor.fleeing, Is.False);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Watch));
            Assert.That(simulation.LightAt(actor.Feet), Is.LessThanOrEqualTo(NpcCatalog.Dark));
            Tick(164);
            Assert.That(actor.target, Is.EqualTo(Owner));
            Assert.That(actor.action, Is.EqualTo(NpcAction.Stalk));
        }

        [Test]
        public void DawnDrivesMobsAcrossBrightGroundWithoutDamageOrAttacks()
        {
            Start(Actor(NpcKind.Veilpaw));
            var a = simulation.Actors.Single();
            float damage = 0;
            simulation.Damage += (_, amount) => damage += amount;
            Tick(0);
            Assert.That(a.action, Is.EqualTo(NpcAction.Telegraph));
            light.Read = _ => 12;
            Tick(4, .35f);
            Assert.That(a.action, Is.EqualTo(NpcAction.Recoil));
            int distance = Distance2(a.Feet, player);
            for (int t = 8; t <= 32; t += 4)
            {
                Tick(t, .35f);
                Assert.That(a.action, Is.EqualTo(NpcAction.Retreat));
                Assert.That(Distance2(a.Feet, player), Is.GreaterThan(distance));
                distance = Distance2(a.Feet, player);
            }
            Assert.That(damage, Is.Zero);
            Assert.That(a.hp, Is.EqualTo(NpcCatalog.Get(a.kind).Health));
        }

        [Test]
        public void ChimehornSoundsTheAlarmAtNightButRestsAfterTheDangerLeaves()
        {
            Start(Actor(NpcKind.Chimehorn, 4), Actor(NpcKind.Veilpaw, 2), Actor(NpcKind.Tuftback, -1));
            Tick(0);
            Assert.That(simulation.Actors[0].action, Is.EqualTo(NpcAction.Warn));
            Assert.That(simulation.Actors[2].action, Is.EqualTo(NpcAction.Retreat));
            Tick(40, emission: 10);
            Assert.That(simulation.Actors[0].action, Is.EqualTo(NpcAction.Rest));
            Assert.That(simulation.Actors[2].action, Is.EqualTo(NpcAction.Rest));
        }

        [Test]
        public void ReachableDarknessBeatsLightBehindWallAndBlockedActorsCower()
        {
            var nav = new NpcNavigation(world, BlockRegistry.Default);
            for (int y = 1; y <= 3; y++)
                world.SetBlock(Offset(player, 1, y - 1, 0), BlockRegistry.Graystone);
            Assert.That(nav.Clear(player, Offset(player, 2, 0, 0), true), Is.False);
            Assert.That(nav.Next(player, default, out var step, light: p => p.X == 42 || p.X == 37 ? 2 : 10), Is.True);
            Assert.That(step, Is.EqualTo(Offset(player, -1, 0, 0)));
            Start(Actor(NpcKind.Veilpaw, -2));
            var actor = simulation.Actors.Single();
            foreach (var d in new[] { (0, 1), (0, -1), (-1, 0), (1, 0) })
            for (int y = 0; y < 2; y++) world.SetBlock(Offset(actor.Feet, d.Item1, y, d.Item2), BlockRegistry.Graystone);
            light.Read = _ => 12;
            Tick(0);
            Tick(4);
            Assert.That(actor.action, Is.EqualTo(NpcAction.Cower));
            light.Read = _ => 4;
            Tick(8);
            Tick(44);
            Assert.That(actor.fleeing, Is.True);
            Tick(48);
            Assert.That(actor.fleeing, Is.False);
        }

        [Test]
        public void LightFiveHesitatesAndOnlyOneCreatureCanWindUp()
        {
            Start(Actor(NpcKind.Veilpaw), Actor(NpcKind.Veilpaw, -1));
            light.Read = _ => 5;
            Tick(0);
            Assert.That(simulation.Actors.All(a => a.action == NpcAction.Hesitate), Is.True);
            light.Read = _ => 4;
            Tick(4);
            Assert.That(simulation.Actors.Count(a => a.action == NpcAction.Telegraph), Is.EqualTo(1));
            simulation.Protect(Owner);
            Assert.That(simulation.Actors.Any(a => a.warningEnd > 0), Is.False);
        }

        [Test]
        public void NoSurfaceSpawnAtNoonAndNightCrowdsAreBounded()
        {
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), light);
            for (int tick = 0; tick < 400; tick += 40) Tick(tick, .25f);
            Assert.That(simulation.Actors.Any(a => a.kind.Hostile()), Is.False);
            for (int tick = 400; tick < 1200; tick += 40) Tick(tick);
            var attackers = simulation.Actors.Where(a => a.kind.Hostile()).ToList();
            Assert.That(attackers.Count, Is.InRange(1, 3));
            Assert.That(attackers.All(a => Distance2(a.Home, player) >= 144 && Distance2(a.Home, player) <= 1024), Is.True);
        }

        [Test]
        public void TwoDistinctFeedingDaysOwnershipAndDawnBirthSurviveReload()
        {
            Start(Actor(NpcKind.Tuftback), Actor(NpcKind.Tuftback, -1));
            bag.Add(new ItemStack(ItemId.GrainBundle, 6));
            Tick(0, .3f);
            foreach (int id in new[] { 1, 2 })
            {
                Assert.That(simulation.Request(Local(), id, NpcRequest.Feed).Accepted, Is.True);
                Assert.That(simulation.Request(Local(), id, NpcRequest.Feed).Accepted, Is.False);
                Assert.That(simulation.Request(Local(), id, NpcRequest.Follow).Accepted, Is.False);
            }
            Assert.That(bag.CountOf(ItemId.GrainBundle), Is.EqualTo(4));
            Tick(4);
            Tick(8, .1f);
            foreach (int id in new[] { 1, 2 })
                Assert.That(simulation.Request(Local(), id, NpcRequest.Feed).Accepted, Is.True);
            simulation.Profile("visitor");
            Assert.That(simulation.Request(new NpcPlayer("visitor", player, bag), 1, NpcRequest.Collect).Accepted, Is.False);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Collect).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Collect).Accepted, Is.False);
            Assert.That(bag.CountOf(ItemId.ReedFiber), Is.EqualTo(3));
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Pair).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 2, NpcRequest.Pair).Accepted, Is.False);
            Tick(12);
            simulation = new NpcSimulation(world, BlockRegistry.Default, sites, default, light, simulation.Save());
            Tick(16, .2f);
            Assert.That(simulation.Actors.Count(a => a.young && a.owner == Owner), Is.EqualTo(1));
            Assert.That(simulation.Profile(Owner).Achieved(NpcQuest.Home), Is.True);
        }

        [Test]
        public void TradeIsAtomicAndQuestRewardsAreOneTime()
        {
            Start(Actor(NpcKind.Della));
            Tick(0);
            for (int i = 0; i < bag.SlotCount; i++) bag.SetSlot(i, new ItemStack(ItemId.ReedFiber, 8));
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Trade).Accepted, Is.False);
            Assert.That(bag.CountOf(ItemId.ReedFiber), Is.EqualTo(8 * bag.SlotCount));
            bag.Clear();
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Quest).Accepted, Is.True);
            simulation.Profile(Owner).Mark(NpcQuest.Home);
            simulation.Request(Local(), 1, NpcRequest.Quest);
            simulation.Request(Local(), 1, NpcRequest.Quest);
            Assert.That(bag.CountOf(ItemId.GrainBundle), Is.EqualTo(5));
        }

        [TestCase(NpcKind.Nell)]
        [TestCase(NpcKind.Bram)]
        [TestCase(NpcKind.Iri)]
        [TestCase(NpcKind.Della)]
        [TestCase(NpcKind.Clara)]
        [TestCase(NpcKind.Kate)]
        public void ConversationsVaryWithoutIncreasingTrustForRepeatClicks(NpcKind kind)
        {
            Start(Actor(kind));
            var lines = Enumerable.Range(0, 3).Select(i => simulation.Request(Local(), 1, NpcRequest.Talk).Line).ToList();
            Assert.That(lines.Distinct().Count(), Is.EqualTo(3));
            var profile = simulation.Profile(Owner);
            Assert.That(profile.trust[(int)kind], Is.EqualTo(1));
            profile.accepted = profile.objectives = profile.completed = 1 << (int)kind;
            Assert.That(lines, Does.Not.Contain(simulation.Request(Local(), 1, NpcRequest.Talk).Line));
        }

        [Test]
        public void KateRemembersTheBoundaryWithoutChangingRewards()
        {
            Start(Actor(NpcKind.Kate));
            Tick(0);
            Assert.That(simulation.Request(new NpcPlayer(Owner, player, bag), 1, NpcRequest.Flirt).Accepted, Is.False);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Flirt).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Friendly).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Flirt).Accepted, Is.False);
            Assert.That(simulation.Profile(Owner).trust[(int)NpcKind.Kate], Is.Zero);
            var saved = simulation.Save();
            Assert.That(saved.players.Single().banter, Is.EqualTo(BanterChoice.Friendly));
            saved.players[0].trust[0] = 7;
            Assert.That(saved.IsValid(world.Bounds), Is.False);
            Assert.That(simulation.Profile(Owner).trust[0], Is.Zero);
        }

        [Test]
        public void GearWearGuardAndStrikeCooldownAreAuthoritative()
        {
            Start(Actor(NpcKind.Vaultback));
            bag.SetSlot(0, ItemRegistry.Default.CreateItemStack(ItemId.BronzeStriker));
            bag.SetSlot(1, ItemRegistry.Default.CreateItemStack(ItemId.DeepsteelGuard));
            Tick(0);
            simulation.Request(Local(), 1, NpcRequest.EquipGuard);
            float damage = 0;
            simulation.Damage += (_, d) => damage = d;
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Strike).Accepted, Is.True);
            Assert.That(simulation.Request(Local(), 1, NpcRequest.Strike).Accepted, Is.False);
            Assert.That(simulation.Actors.Single().hp, Is.EqualTo(40));
            Tick(24);
            Assert.That(damage, Is.EqualTo(11.2f).Within(.001f));
            Assert.That(bag.GetSlot(1).Durability, Is.EqualTo(479));
            Assert.That(bag.GetSlot(0).Durability, Is.EqualTo(159));
        }
    }
}
