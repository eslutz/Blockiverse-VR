using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    // Regression tests for the Phase 1 fixes from docs/planning/proposals/settlements.md.
    public sealed class NpcReviewFixesTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition p) => 15;
        }

        const string Key = "traveler";
        static readonly BlockPosition Center = new(16, 1, 16);
        VoxelWorld world;
        NpcSimulation sim;
        Inventory bag;

        void Start(params NpcKind[] kinds)
        {
            bag = new Inventory();
            world = new VoxelWorld(new WorldBounds(32, 12, 32), 16, 45);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            var actors = kinds.Select((k, i) =>
            {
                var at = Offset(Center, i + 1, 0, 0);
                return new NpcActor { id = i + 1, Feet = at, Home = at, kind = k, hp = NpcCatalog.Get(k).Health };
            }).ToArray();
            sim = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(32, new int[1024]), Center,
                new Daylight(), new NpcSave { populated = true, actors = actors, nextId = actors.Length + 1, nextSpawn = 999999 });
        }

        NpcPlayer Player => new(Key, Center, bag);

        [Test]
        public void DetailLevelHoldsItsTierInsideAOneMetreDeadBand()
        {
            Assert.That(NpcWorldPresenter.DetailLevel(8.5f * 8.5f, -1), Is.EqualTo(1));
            Assert.That(NpcWorldPresenter.DetailLevel(8.5f * 8.5f, 0), Is.EqualTo(0), "a near rig stays near until 9 m");
            Assert.That(NpcWorldPresenter.DetailLevel(9.5f * 9.5f, 0), Is.EqualTo(1));
            Assert.That(NpcWorldPresenter.DetailLevel(7.5f * 7.5f, 1), Is.EqualTo(1), "a mid rig does not return to near until 7 m");
            Assert.That(NpcWorldPresenter.DetailLevel(20.5f * 20.5f, 1), Is.EqualTo(1));
            Assert.That(NpcWorldPresenter.DetailLevel(19.5f * 19.5f, 2), Is.EqualTo(2));
            Assert.That(NpcWorldPresenter.DetailLevel(18.5f * 18.5f, 2), Is.EqualTo(1));
        }

        [Test]
        public void ActorsOccupyTheirFeetAndEveryCellTheirHeightReaches()
        {
            Start(NpcKind.Nell);
            var nell = sim.Actors[0];
            Assert.That(sim.ActorOccupies(nell.Feet), Is.True);
            Assert.That(sim.ActorOccupies(Offset(nell.Feet, 0, 1, 0)), Is.True, "head cell");
            Assert.That(sim.ActorOccupies(Offset(nell.Feet, 0, 2, 0)), Is.False);
            Assert.That(sim.ActorOccupies(Offset(nell.Feet, 1, 0, 0)), Is.False);
        }

        void Dawn(ref long tick, params NpcPlayer[] players)
        {
            sim.Advance(tick += 20, .9f, players);
            sim.Advance(tick += 20, .3f, players);
        }

        [Test]
        public void APromiseDoesNotExpireWhileItsPlayerIsAway()
        {
            Start(NpcKind.Mara);
            sim.Advance(0, .3f, new[] { Player });
            var state = sim.Profile(Key).Feelings(NpcKind.Mara);
            state.met = true;
            state.promiseDue = sim.Day + 2;
            state.trust = 50;
            int trust = state.trust;
            long tick = 0;
            for (int i = 0; i < 4; i++) Dawn(ref tick);
            Assert.That(state.promiseDue, Is.GreaterThanOrEqualTo(sim.Day), "the deadline moved with the absence");
            Assert.That(state.trust, Is.EqualTo(trust));
            Assert.That(sim.Save().IsValid(world.Bounds), Is.True);
            for (int i = 0; i < 4; i++) Dawn(ref tick, Player);
            Assert.That(state.promiseDue, Is.EqualTo(-1), "a present player still breaks an overdue promise");
            Assert.That(state.trust, Is.LessThan(trust));
        }

        [Test]
        public void TalkingDoesNotExtendKatesEscortCooldown()
        {
            Start(NpcKind.Kate);
            sim.Advance(0, .3f, new[] { Player });
            var kate = sim.Actors[0];
            kate.restUntil = 0;
            sim.Request(new NpcPlayer(Key, Offset(kate.Feet, 1, 0, 0), bag), kate.id, NpcRequest.Talk);
            Assert.That(kate.action, Is.EqualTo(NpcAction.Talk));
            Assert.That(kate.restUntil, Is.Zero, "talk holds the pose with its own timer");
            Assert.That(kate.talkUntil, Is.GreaterThan(0));
        }

        [Test]
        public void AnInvalidPopulationSaysWhichPartFailed()
        {
            Start(NpcKind.Nell, NpcKind.Bram);
            var save = sim.Save();
            Assert.That(save.TryValidate(world.Bounds, out string reason), Is.True);
            Assert.That(reason, Is.Null);
            save.actors[1].kind = NpcKind.Nell;
            Assert.That(save.TryValidate(world.Bounds, out reason), Is.False);
            StringAssert.Contains("Nell", reason);
            Assert.That(NpcCatalog.Fingerprint, Has.Length.EqualTo(16));
            Assert.That(NpcCatalog.Fingerprint, Is.EqualTo(NpcCatalog.Fingerprint));
        }

        [Test]
        public void AnActorWithABlockInItsHeadCellStepsAsideInsteadOfThroughTheCeiling()
        {
            var nav = new NpcNavigation(world = Flat(), BlockRegistry.Default);
            var at = Center;
            // A room with a low ceiling over the actor: the only plausible exit is sideways.
            world.SetBlock(Offset(at, 0, 1, 0), BlockRegistry.Graystone);
            for (int x = -2; x <= 2; x++)
            for (int z = -2; z <= 2; z++)
                world.SetBlock(Offset(at, x, 3, z), BlockRegistry.Graystone);
            Assert.That(nav.Walkable(at), Is.False);
            Assert.That(nav.FindConnectedFloor(at, out var cell), Is.True);
            Assert.That(cell.Y, Is.EqualTo(at.Y), "never onto the roof");
            Assert.That(Distance2(cell, at), Is.LessThanOrEqualTo(2));
            Assert.That(nav.Walkable(cell), Is.True);
        }

        static VoxelWorld Flat()
        {
            var w = new VoxelWorld(new WorldBounds(32, 12, 32), 16, 45);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
                w.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            return w;
        }

        [Test]
        public void DirectionHintsAreRelativeToTheViewer()
        {
            var eye = new Vector3(10.5f, 2.6f, 10.5f);
            var place = new BlockPosition(10, 1, 20);
            StringAssert.StartsWith("10 blocks ahead", NpcJournalController.DescribeDirection(eye, Vector3.forward, place));
            StringAssert.StartsWith("10 blocks behind", NpcJournalController.DescribeDirection(eye, Vector3.back, place));
            StringAssert.StartsWith("10 blocks left", NpcJournalController.DescribeDirection(eye, Vector3.right, place));
            StringAssert.StartsWith("Here", NpcJournalController.DescribeDirection(eye, Vector3.forward, new BlockPosition(10, 1, 10)));
        }

        [Test]
        public void ResidentRadiiLeaveAMarginBeyondWhatPlayersCanSee()
        {
            Assert.That(NpcCatalog.UnseenRadius, Is.GreaterThanOrEqualTo(NpcCatalog.ViewRadius + 4),
                "catch-up relocation lands up to three cells inside the unseen radius");
        }
    }
}
