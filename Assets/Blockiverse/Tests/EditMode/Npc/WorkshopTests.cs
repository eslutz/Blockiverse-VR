using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using B = Blockiverse.Voxel.BlockRegistry;
using I = Blockiverse.Survival.ItemId;
using K = Blockiverse.Npc.NpcKind;
using S = Blockiverse.WorldGen.SettlementFurnishings;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WorkshopTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 15;
        }

        VoxelWorld world;
        WorldSites sites;
        BlockPosition spawn;
        NpcSimulation sim;
        NpcPlayer[] players;
        int tick;

        [SetUp]
        public void Start()
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(192, 128, 192, 16, 6401);
            spawn = settings.SpawnPosition;
            var preset = new SurvivalTerrainPreset(B.Default, settings);
            world = preset.GenerateNewWorld();
            sites = preset.Sites;
            sim = new NpcSimulation(world, B.Default, sites, spawn, new Daylight());
            CommuteTests.EnableDoorPassage(sim, world);
            sim.Advance(0, .1f, Array.Empty<NpcPlayer>());
            players = new[] { new NpcPlayer("observer", Offset(Post(S.Furnace), 1, 0, 4), new Inventory()) };
            tick = 0;
        }

        BlockPosition Post(S.Post post)
        {
            Assert.That(post.Locate(sites, out var position), Is.True);
            Assert.That(world.GetBlock(position), Is.EqualTo(post.Block));
            return position;
        }

        void Run(int ticks, float phase = .1f)
        {
            for (int t = 0; t < ticks; t += NpcSimulation.Period)
                sim.Advance(tick += NpcSimulation.Period, phase, players);
        }

        NpcWorkshopState Job(K kind) => sim.Actors.Single(a => a.kind == kind).Copy().workshop;
        NpcView View(K kind) => new(sim.Actors.Single(a => a.kind == kind), "observer", sim.Day, 15);
        static int Count(NpcWorkshopState job, I id) =>
            job.stock.Where(s => s.item == id.Value).Sum(s => s.count);

        void Restore(NpcSave save)
        {
            Assert.That(save.IsValid(world.Bounds), Is.True);
            sim = new NpcSimulation(world, B.Default, sites, spawn, new Daylight(), save);
            CommuteTests.EnableDoorPassage(sim, world);
        }

        [Test]
        public void TradesCompleteWithRegisteredItemsAndExchangeSuppliesAtMidday()
        {
            var observers = new[] { WorldSites.Shelter, WorldSites.Market, WorldSites.Kiln, WorldSites.Village };
            players = observers.Select(id =>
            {
                Assert.That(sites.TryFind(id, out var point), Is.True);
                return new NpcPlayer(id, point, new Inventory());
            }).ToArray();
            var staff = sim.Actors.Where(a => a.kind.Worker() || a.kind.Named()).ToArray();
            Assert.That(staff.Length, Is.EqualTo(19 + sites.Towns.Count()));
            Assert.That(world.GetChangedBlocks().Count(c => c.NewBlock == B.WoodenBed), Is.GreaterThanOrEqualTo(staff.Length));
            foreach (var person in staff)
                Assert.That(person.Copy().workshop.stock.Length, Is.Positive, person.kind.ToString());
            Assert.That(Count(Job(K.Kate), I.BronzeStriker), Is.EqualTo(1));
            Assert.That(Count(Job(K.Kate), I.BronzeGuard), Is.EqualTo(1));
            Run(2400);
            Run(1000, .26f);
            Assert.That(Job(K.Caretaker).handedOff, Is.True);
            Assert.That(Count(Job(K.Caretaker), I.GrainBundle), Is.Zero);
            Assert.That(Count(Job(K.Baker), I.GrainBundle), Is.EqualTo(4));
            Restore(sim.Save().Copy());
            Run(320, .28f);
            Assert.That(Count(Job(K.Baker), I.GrainBundle), Is.EqualTo(4), "A conversation is not a second delivery.");
            Run(3000, .4f);
            foreach (var person in staff)
                if (person.kind != K.Kate)
                    Assert.That(sim.Actors.Single(a => a.id == person.id).Copy().workshop.completed, Is.Positive, person.kind.ToString());
            Assert.That(Count(Job(K.Mason), I.CutstoneBlock), Is.Positive);
            Assert.That(Count(Job(K.Artisan), I.ToolRack), Is.Positive);
            Assert.That(Count(Job(K.Netmender), I.NetFloat), Is.Positive);
            Assert.That(Count(Job(K.Mara), I.BerryCordial), Is.Positive);
            Assert.That(Count(Job(K.Tess), I.BrookRibbon), Is.Positive);
            Assert.That(Count(Job(K.Ben), I.RouteBoard), Is.Positive);
            Assert.That(Count(Job(K.Baker), I.Flatbread), Is.Positive);
            Assert.That(Count(Job(K.Nell), I.Glowwick), Is.Positive);
            foreach (var observer in players) Assert.That(observer.Bag.CountOf(I.Flatbread), Is.Zero);
        }

        [Test]
        public void ColdCookingHearthsPauseBakingAndResumeAfterRefueling()
        {
            var cooks = new[] { K.Baker, K.Owen };
            var ovens = new[] { Post(S.Oven), Post(S.Hearth) };
            var missing = new HashSet<K>();
            sim.DutyChanged += (_, kind, reason, _) =>
            {
                if (reason == DutyReason.SuppliesMissing) missing.Add(kind);
            };
            players = new[] { WorldSites.Village, WorldSites.Market }.Select(id =>
            {
                Assert.That(sites.TryFind(id, out var point), Is.True);
                return new NpcPlayer(id, point, new Inventory());
            }).ToArray();
            foreach (var oven in ovens) world.SetBlock(oven, B.Fireplace, true, FireplaceFuel.EmptyState);
            Run(1600, .32f);
            foreach (var kind in cooks)
            {
                Assert.That(missing, Does.Contain(kind));
                Assert.That(Job(kind).completed, Is.Zero);
            }
            foreach (var oven in ovens)
            {
                Assert.That(world.GetBlockState(oven), Is.EqualTo(FireplaceFuel.EmptyState));
                Assert.That(FireplaceFuel.TryAdd(FireplaceFuel.EmptyState, FireplaceFuel.Wood, out int filled), Is.True);
                world.SetBlock(oven, B.Fireplace, true, filled);
            }
            Run(3000, .32f);
            foreach (var kind in cooks)
            {
                Assert.That(Job(kind).completed, Is.Positive, kind.ToString());
                Assert.That(Count(Job(kind), I.Flatbread), Is.Positive, kind.ToString());
            }
        }

        [Test]
        public void BusyPostsLeaveSuppliesAloneAndWorkersReturnFromSecondaryDuties()
        {
            var observers = new[] { WorldSites.Shelter, WorldSites.Market, WorldSites.Kiln, WorldSites.Village };
            players = observers.Select(id =>
            {
                Assert.That(sites.TryFind(id, out var point), Is.True);
                return new NpcPlayer(id, point, new Inventory());
            }).ToArray();
            var waiting = new List<K>();
            var resumed = new HashSet<K>();
            var fallback = new HashSet<K>();
            sim.DutyChanged += (_, kind, reason, _) =>
            {
                if (reason == "workstation_occupied") waiting.Add(kind);
                if (reason == "routine" && kind.Worker()) fallback.Add(kind);
                if (reason == "work") resumed.Add(kind);
            };
            sim.StationInUse = _ => true;
            Run(640, .32f);
            foreach (var person in sim.Actors.Where(a => a.kind.Named() || a.kind.Worker()))
            {
                var kind = person.kind;
                if (kind == K.Kate) continue;
                Assert.That(waiting.Count(k => k == kind), Is.EqualTo(kind == K.Lamptender ? sites.Towns.Count() : 1), kind.ToString());
                Assert.That(person.Copy().workshop.completed, Is.Zero, kind.ToString());
                if (kind.Worker()) Assert.That(fallback, Does.Contain(kind));
            }
            Assert.That(Count(Job(K.Clara), I.Embercoal), Is.EqualTo(6));
            Assert.That(waiting.Count, Is.EqualTo(18 + sites.Towns.Count()));
            sim.StationInUse = null;
            Run(3000, .32f);
            Assert.That(resumed.Count, Is.EqualTo(19), string.Join(", ", waiting.Except(resumed)));
            foreach (var person in sim.Actors.Where(a => resumed.Contains(a.kind)))
                Assert.That(person.Copy().workshop.completed, Is.EqualTo(1), person.kind.ToString());
        }

        [Test]
        public void ThreeFueledFiringsSurviveInterruptionAndDoNotDoubleCharge()
        {
            var kiln = Post(S.Furnace);
            var shelf = Post(S.CoolingShelf);
            var start = Job(K.Clara);
            Assert.That(Count(start, I.PaleSand), Is.EqualTo(8));
            Assert.That(Count(start, I.Embercoal), Is.EqualTo(6));
            sim.StationInUse = p => p == kiln;
            Run(360);
            Assert.That(Count(Job(K.Clara), I.Embercoal), Is.EqualTo(6));
            Assert.That(View(K.Clara).AtWorkshop, Is.False);
            sim.StationInUse = null;
            Run(100);
            var load = Job(K.Clara);
            Assert.That(load.firing, Is.EqualTo(I.GlassShard.Value));
            Assert.That(View(K.Clara).AtWorkshop, Is.True);
            Assert.That(View(K.Clara).FinishedBatch, Is.False);
            Assert.That(load.progress, Is.InRange(1, 159));
            Assert.That(Count(load, I.PaleSand), Is.EqualTo(6));
            Assert.That(Count(load, I.Embercoal), Is.EqualTo(5));
            var save = sim.Save();
            var invalid = save.Copy();
            invalid.actors.Single(a => a.kind == K.Clara).workshop.progress = 160;
            Assert.That(invalid.IsValid(world.Bounds), Is.False);
            Restore(save);
            world.SetBlock(shelf, B.Air);
            Run(400);
            Assert.That(Job(K.Clara).progress, Is.EqualTo(load.progress));
            world.SetBlock(shelf, B.Shelf);
            world.SetBlock(kiln, B.Air);
            Run(400);
            Assert.That(Job(K.Clara).progress, Is.EqualTo(load.progress));
            world.SetBlock(kiln, B.ClayKiln);
            for (int i = 0; i < 300 && !View(K.Clara).FinishedBatch; i++) Run(NpcSimulation.Period);
            Assert.That(View(K.Clara).FinishedBatch, Is.True);
            var pane = Job(K.Clara);
            Assert.That(Count(pane, I.ClearpaneGlass), Is.EqualTo(1));
            Assert.That(Count(pane, I.PaleSand), Is.EqualTo(4));
            Assert.That(Count(pane, I.GlassShard), Is.Zero);
            Assert.That(Count(pane, I.Shellgrit), Is.EqualTo(1));
            Assert.That(Count(pane, I.Embercoal), Is.EqualTo(3));
            Run(1200, .4f);
            Assert.That(Count(Job(K.Clara), I.ClearpaneGlass), Is.EqualTo(2));
            Run(100, .7f);
            sim.Advance(tick += NpcSimulation.Period, .1f, Array.Empty<NpcPlayer>());
            Restore(sim.Save());
            Assert.That(Count(Job(K.Clara), I.ClearpaneGlass), Is.Zero);
            Assert.That(Count(Job(K.Clara), I.Embercoal), Is.EqualTo(6));
            Assert.That(Job(K.Clara).deliveryDay, Is.EqualTo(1));
        }

        [TestCase("glass_tongs")]
        [TestCase("embercoal")]
        [TestCase("pale_sand")]
        public void MissingSuppliesNeverComeFromThePlayerOrAnUnrelatedBag(string missing)
        {
            var save = sim.Save();
            var clara = save.actors.Single(a => a.kind == K.Clara);
            clara.workshop.stock = clara.workshop.stock.Where(s => s.item != missing).ToArray();
            Restore(save);
            var bag = players[0].Bag;
            bag.Add(new ItemStack(I.PaleSand, 32));
            bag.Add(new ItemStack(I.Embercoal, 12));
            Run(900);
            Assert.That(Job(K.Clara).completed, Is.Zero);
            Assert.That(Job(K.Clara).progress, Is.Zero);
            Assert.That(bag.CountOf(I.PaleSand), Is.EqualTo(32));
            Assert.That(bag.CountOf(I.Embercoal), Is.EqualTo(12));
        }

        [Test]
        public void BramNeedsARealBenchForHisAndThePlayersRepairs()
        {
            var bram = sim.Actors.Single(a => a.kind == K.Bram);
            var bench = Post(S.Workshop);
            var bag = new Inventory();
            bag.SetSlot(0, new ItemStack(I.FlintSickle, 1).WithDurability(1));
            bag.SetSlot(1, new ItemStack(I.FlintyShingle, 1));
            var player = new NpcPlayer("visitor", Offset(bench, 1, 0, -1), bag, 0);
            players = new[] { player };
            sim.Profile(player.Key);
            world.SetBlock(bench, B.Air);
            Assert.That(sim.Request(player, bram.id, NpcRequest.Mend).Accepted, Is.False);
            Assert.That(bag.GetSlot(0).Durability, Is.EqualTo(1));
            Assert.That(bag.CountOf(I.FlintyShingle), Is.EqualTo(1));
            Run(80, .15f);
            Assert.That(Job(K.Bram).completed, Is.Zero);
            world.SetBlock(bench, B.MendBench);
            // A batch takes NpcWorkshop.WorkTicks of hands-on time. Stop as it finishes,
            // while Bram is still at the bench.
            for (int t = 0; t < 600 && Job(K.Bram).completed == 0; t += NpcSimulation.Period) Run(NpcSimulation.Period, .15f);
            Assert.That(Job(K.Bram).completed, Is.EqualTo(1));
            Assert.That(View(K.Bram).AtWorkshop, Is.True);
            Assert.That(Count(Job(K.Bram), I.FlintyShingle), Is.EqualTo(1));
            Assert.That(bag.GetSlot(0).Durability, Is.EqualTo(1));
            var repair = sim.Request(player, bram.id, NpcRequest.Mend);
            Assert.That(repair.Accepted, Is.True, repair.Text);
            Assert.That(bag.GetSlot(0).ItemId, Is.EqualTo(I.FlintSickle));
            Assert.That(bag.GetSlot(0).Durability, Is.EqualTo(1 +
                MendBenchRepair.RepairAmount(ItemRegistry.Default.Get(I.FlintSickle).MaxDurability)));
            Assert.That(bag.CountOf(I.FlintyShingle), Is.Zero);
            Assert.That(sim.Request(player, bram.id, NpcRequest.Mend).Accepted, Is.False);
            Assert.That(Count(Job(K.Bram), I.FlintyShingle), Is.EqualTo(1));
        }

        [Test]
        public void GuestsAcceptOnlyPhysicalWorkFlagsForTheTwoToolUsers()
        {
            Assert.That(NpcView.ValidWorkFlags(K.Clara, NpcAction.Work, 64), Is.True);
            Assert.That(NpcView.ValidWorkFlags(K.Bram, NpcAction.Work, 192), Is.True);
            Assert.That(NpcView.ValidWorkFlags(K.Clara, NpcAction.Work, 128), Is.False);
            Assert.That(NpcView.ValidWorkFlags(K.Bram, NpcAction.Walk, 64), Is.False);
            Assert.That(NpcView.ValidWorkFlags(K.Tuftback, NpcAction.Work, 64), Is.False);
        }
    }
}
