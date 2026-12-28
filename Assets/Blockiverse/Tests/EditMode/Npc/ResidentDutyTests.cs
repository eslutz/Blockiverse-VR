using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ResidentDutyTests : INpcEnvironment
    {
        public int LightAt(BlockPosition p) => 15;
        VoxelWorld world;
        readonly BlockPosition home = new(8, 1, 8);
        readonly NpcPlayer[] player = { new("guest", new BlockPosition(11, 1, 10), new Inventory()) };

        [SetUp]
        public void SetUp()
        {
            world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 77);
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
        }

        NpcSimulation Simulation(NpcSave saved = null)
        {
            var nell = new NpcActor { id = 1, kind = NpcKind.Nell, Home = home, Feet = home,
                hp = NpcCatalog.Get(NpcKind.Nell).Health };
            var sim = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(16, new int[256]), home, this,
                saved ?? new NpcSave { actors = new[] { nell }, nextId = 2, nextSpawn = 80000, populated = true });
            return sim;
        }

        [Test]
        public void AResidentSharesAPlayerBuiltSeatAndReturnsTheSamePropToTheHand()
        {
            var seat = Offset(home, 0, 0, 1);
            var desk = Offset(home, 1, 0, 0);
            var sim = Simulation();
            world.SetBlock(seat, BlockRegistry.Stool);
            world.SetBlock(desk, BlockRegistry.Table);
            sim.Advance(0, .36f, player);
            var a = sim.Actors[0];
            Assert.That(a.action, Is.EqualTo(NpcAction.Sit));
            Assert.That(sim.ResidentUsing(seat) && sim.ResidentUsing(desk), Is.True);
            var rig = new NpcRig(null);
            try
            {
                rig.SetModel(new NpcRigArt(NpcKind.Nell, 0, 0));
                rig.UpdateView(new NpcView(a, "guest", 0, 15), 0, world);
                rig.Animate(1, 1);
                var prop = rig.Root.GetComponentInChildren<MeshFilter>();
                Assert.That(prop, Is.Not.Null);
                Assert.That(prop.GetComponent<MeshRenderer>().bounds.min.y, Is.EqualTo(desk.Y + .79f).Within(.015f));
                world.SetBlock(seat, BlockRegistry.Air);
                sim.Advance(24, .36f, player);
                Assert.That(sim.ResidentUsing(seat) || sim.ResidentUsing(desk), Is.False);
                rig.UpdateView(new NpcView(a, "guest", 0, 15), 2, world);
                rig.Animate(3, 1);
                Assert.That(prop.transform.localPosition.magnitude, Is.LessThan(.001f));
                Assert.That(rig.Root.GetComponentsInChildren<MeshFilter>().Length, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(rig.Root.gameObject); }
        }

        [Test]
        public void InnLateShiftRestIncludesTheObservedMiddayHour()
        {
            float noonVisit = (6 * 60 + 57.5f) / 1440;
            Assert.That(WorldTimeClock.ClockMinutes(noonVisit), Is.EqualTo(12 * 60 + 57));
            Assert.That(NpcWhereabouts.SleepHours(NpcKind.Mara, noonVisit), Is.True);
            Assert.That(NpcWhereabouts.SleepHours(NpcKind.Mara, .31f), Is.False);
            Assert.That(NpcWhereabouts.SleepHours(NpcKind.Nell, noonVisit), Is.False);
            Assert.That(NpcWhereabouts.SleepHours(NpcKind.Lamptender, .7f), Is.True);
            Assert.That(NpcWhereabouts.SleepHours(NpcKind.Lamptender, .96f), Is.False);
        }

        [Test]
        public void SleepClaimsSurviveLoadAndReleaseAtDawnOrOnFlooding()
        {
            var bed = Offset(home, 0, 0, 1);
            world.SetBlock(bed, BlockRegistry.WoodenBed);
            world.SetBlock(Offset(bed, 0, 0, 1), BlockRegistry.WoodenBedFoot);
            var sim = Simulation();
            sim.Advance(0, .8f, player);
            Assert.That(sim.Actors[0].action, Is.EqualTo(NpcAction.Sleep));
            var save = sim.Save();
            sim = Simulation(save);
            Assert.That(sim.ResidentUsing(bed), Is.True);
            sim.Advance(20, .08f, player);
            Assert.That(sim.ResidentUsing(bed), Is.False);
            sim = Simulation(save);
            world.SetBlock(Offset(bed, 0, 1, 1), BlockRegistry.Freshwater);
            sim.Advance(20, .8f, player);
            Assert.That(sim.ResidentUsing(bed), Is.False);
        }

        [Test]
        public void BedrollFootClearanceSurvivesWorldEditsAndMatchesTheInn()
        {
            var roll = Offset(home, 1, 0, 0);
            var foot = Offset(roll, 0, 0, -1);
            world.SetBlock(roll, BlockRegistry.Bedroll);
            foreach (var obstruction in new[] { foot, Offset(foot, 0, 1, 0) })
            {
                world.SetBlock(obstruction, BlockRegistry.Table);
                Assert.That(RestPlace.Usable(world, roll, true), Is.False);
                Assert.That(WorldSites.UsableBed(world, roll), Is.False);
                world.SetBlock(obstruction, BlockRegistry.Air);
                Assert.That(RestPlace.Usable(world, roll, true));
                Assert.That(WorldSites.UsableBed(world, roll));
            }
        }

        [Test]
        public void RemovingASleepingMatCannotClaimAnUnrelatedCellBeforeTheNextDecision()
        {
            var mat = Offset(home, 1, 0, 0);
            var feet = Offset(mat, 0, 0, -1);
            var beyondHead = Offset(mat, 0, 0, 1);
            world.SetBlock(mat, BlockRegistry.Bedroll);
            var sim = Simulation();
            sim.Advance(0, .8f, player);
            Assert.That(sim.ResidentUsing(mat), Is.True);
            Assert.That(sim.ActorOccupies(feet), Is.True);
            Assert.That(sim.ActorOccupies(beyondHead), Is.False);
            world.SetBlock(mat, BlockRegistry.Air);
            Assert.That(sim.ActorOccupies(feet), Is.False);
            Assert.That(sim.ActorOccupies(beyondHead), Is.False);
            sim.Advance(20, .8f, player);
            Assert.That(sim.ResidentUsing(mat), Is.False);
        }

        [Test]
        public void ClaimsRespectPlayers()
        {
            var bed = Offset(home, 1, 0, 0);
            world.SetBlock(bed, BlockRegistry.Bedroll);
            var host = Simulation();
            host.PlayerUsing = p => p == bed;
            host.Advance(0, .8f, player);
            Assert.That(host.ResidentUsing(bed), Is.False);
            host.PlayerUsing = null;
            for (int t = 4; t < 100; t += NpcSimulation.Period)
                host.Advance(t, .8f, player);
            Assert.That(host.ResidentUsing(bed), Is.True);
        }

        [Test]
        public void OrdinaryWorldTicksReachDawnAndHonorAnInterruptionInsideABatch()
        {
            var go = new GameObject();
            try
            {
                BlockiverseRuntimeState.Reset();
                var clock = go.AddComponent<WorldTimeClock>();
                clock.Configure(1200, .6f, 1);
                int ticks = 0;
                clock.Ticked += delta => { Assert.That(delta, Is.EqualTo(1)); ticks++; };
                Assert.That(clock.AdvanceSleep(96, stillSleeping: () => ticks < 7), Is.EqualTo(7));
                clock.AdvanceSleep(24000);
                Assert.That(ticks, Is.InRange(10800, 10801));
                Assert.That(clock.TotalElapsedTicks, Is.EqualTo(ticks));
                Assert.That(clock.AdvanceSleep(96), Is.Zero);
                Assert.That(WorldTimeClock.IsDay(clock.NormalizedTime), Is.True);
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
