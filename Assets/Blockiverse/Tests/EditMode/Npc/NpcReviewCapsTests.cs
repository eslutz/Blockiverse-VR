using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Tests.EditMode
{
    // NPC review items 61 (hostile profile table), 40 (wildlife cap) and 17
    // (profile eviction). See docs/proposals/npc-review/report.md.
    public sealed class NpcReviewCapsTests
    {
        sealed class Dark : INpcEnvironment
        {
            public int LightAt(BlockPosition feet) => 0;
        }

        // ---- #61: hostile combat parameters -------------------------------------

        // kind, range, warning ticks, linear, territory, loot. Pinned to the values
        // the old kind switches produced. 2 / 16 / ReedFiber are real values here.
        static IEnumerable<TestCaseData> HostileValues()
        {
            yield return new TestCaseData(NpcKind.Veilpaw, 2, 16, false, 0, ItemId.ReedFiber);
            yield return new TestCaseData(NpcKind.Reedcaller, 2, 16, false, 0, ItemId.ReedFiber);
            yield return new TestCaseData(NpcKind.Dunewheel, 5, 16, true, 0, ItemId.FlintyShingle);
            yield return new TestCaseData(NpcKind.Hollowbell, 4, 16, false, 0, ItemId.ReedFiber);
            yield return new TestCaseData(NpcKind.Vaultback, 2, 24, false, 9, ItemId.LumenDust);
            yield return new TestCaseData(NpcKind.Shadehorn, 3, 20, true, 0, ItemId.StoneRubble);
            yield return new TestCaseData(NpcKind.Rootlurker, 2, 16, false, 5, ItemId.ResinKnot);
            yield return new TestCaseData(NpcKind.SlateRattler, 4, 20, true, 0, ItemId.StoneRubble);
            yield return new TestCaseData(NpcKind.Siltmaw, 4, 16, true, 0, ItemId.Shellgrit);
            yield return new TestCaseData(NpcKind.RimeProwler, 4, 20, true, 0, ItemId.FrostShard);
            yield return new TestCaseData(NpcKind.RiftSkimmer, 5, 24, false, 0, ItemId.LumenDust);
            yield return new TestCaseData(NpcKind.Saltclaw, 2, 24, false, 0, ItemId.Brightsalt);
        }

        [TestCaseSource(nameof(HostileValues))]
        public void HostileProfilePinsTheCombatValues(NpcKind kind, int range, int warning, bool linear, int territory, ItemId loot)
        {
            var profile = HostileProfile.For(kind);
            Assert.That(profile.Kind, Is.EqualTo(kind));
            Assert.That(profile.AttackRange, Is.EqualTo(range));
            Assert.That(profile.WarningTicks, Is.EqualTo(warning));
            Assert.That(profile.Linear, Is.EqualTo(linear));
            Assert.That(profile.Territory, Is.EqualTo(territory));
            Assert.That(profile.Guardian, Is.EqualTo(kind is NpcKind.Vaultback or NpcKind.Rootlurker));
            Assert.That(profile.Loot, Is.EqualTo(loot));
            Assert.That(NpcSimulation.Loot(kind), Is.EqualTo(loot));
        }

        [Test]
        public void EveryHostileKindHasExactlyOneProfileAndNoOtherKindHasOne()
        {
            var pinned = HostileValues().Select(c => (NpcKind)c.Arguments[0]).ToArray();
            Assert.That(pinned.Distinct().Count(), Is.EqualTo(pinned.Length));
            foreach (NpcKind kind in Enum.GetValues(typeof(NpcKind)))
            {
                if (kind.Hostile())
                {
                    Assert.That(pinned, Does.Contain(kind), $"{kind} is hostile but its values are not pinned here.");
                    Assert.DoesNotThrow(() => HostileProfile.For(kind));
                }
                else
                {
                    Assert.Throws<ArgumentOutOfRangeException>(() => HostileProfile.For(kind), kind.ToString());
                    Assert.That(NpcSimulation.Loot(kind), Is.EqualTo(ItemId.ReedFiber));
                }
            }
        }

        // ---- #40: wildlife cap ---------------------------------------------------

        [TestCase(0, 24)]
        [TestCase(1, 24)]
        [TestCase(2, 30)]
        [TestCase(3, 30)]
        [TestCase(4, 30)]
        [TestCase(5, 30)]
        [TestCase(16, 30)]
        public void TheWildlifeCapGrowsWithConnectedPlayersUpToAFixedCeiling(int players, int cap)
        {
            Assert.That(NpcSimulation.WildlifeCap(players), Is.EqualTo(cap));
            Assert.That(NpcSimulation.WildlifeCap(players), Is.LessThan(NpcCatalog.MaxActors));
        }

        [Test]
        public void MixedHabitatsTargetEighteenAndBorrowOnlyBetweenLandAndSky()
        {
            Assert.That(NpcSimulation.HabitatRoom(0, 0, 0, NpcMotion.Walk, false), Is.EqualTo(8));
            Assert.That(NpcSimulation.HabitatRoom(8, 0, 0, NpcMotion.Fly, false), Is.EqualTo(4));
            Assert.That(NpcSimulation.HabitatRoom(8, 1, 6, NpcMotion.Walk, true), Is.EqualTo(2));
            Assert.That(NpcSimulation.HabitatRoom(8, 4, 0, NpcMotion.Walk, true), Is.Zero);
            Assert.That(NpcSimulation.HabitatRoom(8, 4, 6, NpcMotion.Fly, true), Is.Zero);
            Assert.That(NpcSimulation.HabitatRoom(6, 4, 6, NpcMotion.Fly, true), Is.EqualTo(2));
        }

        [Test]
        public void PastureAndFedAnimalsDoNotCountAgainstTheWildlifeCap()
        {
            NpcActor Animal(bool pasture = false, int feeds = 0, string owner = null) =>
                new() { kind = NpcKind.Tuftback, pasture = pasture, feeds = feeds, owner = owner };
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(Animal()), Is.True);
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(new NpcActor { kind = NpcKind.GlassMinnow }), Is.True);
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(Animal(pasture: true)), Is.False);
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(Animal(feeds: 1, owner: "carer")), Is.False);
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(Animal(feeds: 2, owner: "carer")), Is.False);
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(new NpcActor { kind = NpcKind.Veilpaw }), Is.False);
            Assert.That(NpcSimulation.CountsTowardWildlifeCap(new NpcActor { kind = NpcKind.Nell }), Is.False);
        }

        // ---- #17: profile eviction ----------------------------------------------

        const string PetOwner = "pet-owner";
        VoxelWorld world;
        WorldSites sites;
        BlockPosition here;

        [SetUp]
        public void Setup()
        {
            world = new VoxelWorld(new WorldBounds(80, 12, 80), 16, 9);
            for (int x = 0; x < 80; x++)
            for (int z = 0; z < 80; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            sites = new WorldSites(80, new int[6400]);
            here = new BlockPosition(40, 1, 40);
        }

        static string Key(int i) => "player-" + i.ToString("D3");

        // A full table: PetOwner was seen first (tick 0), everyone else later.
        NpcSave FullSave(params NpcActor[] actors)
        {
            var players = new NpcProfile[NpcSimulation.MaxProfiles];
            players[0] = new NpcProfile { key = PetOwner, lastSeenTick = 0 };
            for (int i = 1; i < players.Length; i++) players[i] = new NpcProfile { key = Key(i), lastSeenTick = 10 + i };
            for (int i = 0; i < actors.Length; i++) actors[i].id = i + 1;
            return new NpcSave
            {
                players = players, actors = actors, populated = true, nextId = actors.Length + 1,
                nextSpawn = 100000, phase = .3f,
                gardens = new[]
                {
                    new GardenPlot { x = 20, y = 0, z = 20, kind = GardenKind.BrookRibbon, stage = 1, plantedBy = PetOwner }
                }
            };
        }

        NpcActor Pet(int dx, bool young = false) => new()
        {
            kind = NpcKind.Tuftback, Feet = Offset(here, dx, 0, 3), Home = Offset(here, dx, 0, 3),
            hp = NpcCatalog.Get(NpcKind.Tuftback).Health, owner = PetOwner, feeds = 2,
            following = !young, young = young, birthDay = young ? 0 : -1
        };

        [Test]
        public void AFullTableEvictsTheLeastRecentlySeenProfileAndClearsItsReferences()
        {
            var saved = FullSave(Pet(0), Pet(2, young: true));
            Assert.That(saved.TryValidate(world.Bounds, out var why), Is.True, why);
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), new Dark(), saved);

            var newcomer = sim.Profile("newcomer");
            Assert.That(newcomer, Is.Not.Null, "The 129th key must evict a stale profile, not fail.");

            var save = sim.Save();
            Assert.That(save.players.Length, Is.EqualTo(NpcSimulation.MaxProfiles));
            Assert.That(save.players.Select(p => p.key), Does.Contain("newcomer"));
            Assert.That(save.players.Select(p => p.key), Does.Not.Contain(PetOwner));
            foreach (var pet in sim.Actors)
            {
                Assert.That(pet.owner, Is.Null);
                Assert.That(pet.feeds, Is.Zero);
                Assert.That(pet.Tamed, Is.False);
                Assert.That(pet.young, Is.False);
                Assert.That(pet.following, Is.False);
                Assert.That(pet.dueDay, Is.EqualTo(-1));
            }
            Assert.That(sim.Gardens.Single().plantedBy, Is.Null);
            Assert.That(save.TryValidate(world.Bounds, out why), Is.True, why);

            // The saved last-seen tick and the freed record survive the JSON round trip.
            var loaded = JsonUtility.FromJson<NpcSave>(JsonUtility.ToJson(save));
            Assert.That(loaded.TryValidate(world.Bounds, out why), Is.True, why);
            Assert.That(loaded.players.Single(p => p.key == Key(5)).lastSeenTick, Is.EqualTo(15));
            Assert.That(loaded.gardens.Single().plantedBy, Is.Null.Or.Empty);
            var reloaded = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), new Dark(), loaded);
            Assert.That(reloaded.Save().players.Length, Is.EqualTo(NpcSimulation.MaxProfiles));
        }

        [Test]
        public void AConnectedOwnerWithoutAPoseKeepsTheirProfileAndPetsAtCapacity()
        {
            world.SetBlock(new BlockPosition(20, 0, 20), BlockRegistry.RiverSilt, false);
            world.SetBlock(new BlockPosition(20, 1, 20), BlockRegistry.Freshwater, false);
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2),
                new Dark(), FullSave(Pet(0))) { IsConnected = key => key == PetOwner };
            sim.Advance(0, .3f, Array.Empty<NpcPlayer>());
            Assert.That(sim.ExistingProfile("unobserved"), Is.Null);
            Assert.That(sim.ExistingProfile(Key(1)), Is.Not.Null);
            var player = new NpcPlayer("newcomer", here, new Inventory(), 0);
            sim.Advance(4, .3f, new[] { player });
            Assert.That(sim.ExistingProfile("newcomer"), Is.Not.Null);
            Assert.That(sim.ExistingProfile(Key(1)), Is.Null, "Only the oldest offline profile may go.");
            var save = sim.Save();
            Assert.That(save.TryValidate(world.Bounds, out var reason), Is.True, reason);
            var restored = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), new Dark(), save);
            Assert.That(restored.ExistingProfile(PetOwner), Is.Not.Null);
            Assert.That(restored.Actors.Single().owner, Is.EqualTo(PetOwner));
            Assert.That(restored.Gardens.Single().plantedBy, Is.EqualTo(PetOwner));
        }

        [Test]
        public void ATableOfFinishersEvictsLumenOwnersButNeverTheEverlightHolder()
        {
            var save = FullSave();
            foreach (var p in save.players)
            {
                p.accepted = p.objectives = p.completed = NpcProfile.StoryMask;
                p.award = p.key == Key(1) ? StoryAward.LumenClaimed : StoryAward.Lumen;
            }
            save.players[0].award = StoryAward.Issued;
            Assert.That(save.TryValidate(world.Bounds, out var why), Is.True, why);
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), new Dark(), save)
            {
                IsConnected = key => key == "newcomer"
            };

            Assert.That(sim.Profile("newcomer"), Is.Not.Null, "Finishing the story must not lock the table for good.");
            Assert.That(sim.ExistingProfile(Key(1)), Is.Null, "A claimed Lumen Lantern needs no record.");
            Assert.That(sim.Profile("another"), Is.Not.Null);
            Assert.That(sim.ExistingProfile(Key(2)), Is.Null, "An unclaimed Lumen Lantern cannot pin the table.");
            Assert.That(sim.ExistingProfile(PetOwner)?.award, Is.EqualTo(StoryAward.Issued),
                "The oldest record holds the only Everlight.");
            Assert.That(sim.Forget(PetOwner), Is.False);
            Assert.That(sim.Save().TryValidate(world.Bounds, out why), Is.True, why);
        }

        [Test]
        public void AnOlderSaveWithoutLastSeenTicksStillLoads()
        {
            var save = FullSave();
            string json = JsonUtility.ToJson(save).Replace("\"lastSeenTick\":", "\"retiredField\":");
            var loaded = JsonUtility.FromJson<NpcSave>(json);
            Assert.That(loaded.players.All(p => p.lastSeenTick == 0), Is.True);
            Assert.That(loaded.TryValidate(world.Bounds, out var why), Is.True, why);
        }

        [Test]
        public void EvictionSkipsConnectedPlayersAndReportsTheRefusalOnce()
        {
            var save = FullSave();
            save.gardens = Array.Empty<GardenPlot>();
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), new Dark(), save);
            var refused = new List<string>();
            sim.ProfileRefused += refused.Add;

            NpcPlayer Observed(int i) => new(i == 0 ? PetOwner : Key(i),
                new BlockPosition(4 + i % 64, 1, 30 + i / 64 * 4), new Inventory(), 0);
            var everyone = Enumerable.Range(0, NpcSimulation.MaxProfiles).Select(Observed).ToArray();
            sim.Advance(0, .3f, everyone);

            Assert.That(sim.Profile("late"), Is.Null, "Every profile belongs to a connected player.");
            Assert.That(sim.Profile("later"), Is.Null);
            Assert.That(refused, Is.EqualTo(new[] { "late" }), "The refusal is reported once, not on every attempt.");

            // Player 7 leaves. Everyone still connected was seen at tick 4, so only
            // player 7 (last seen at tick 0) may be evicted, even though PetOwner
            // started with the oldest record.
            sim.Advance(4, .3f, everyone.Where((_, i) => i != 7).ToArray());
            Assert.That(sim.Profile("late"), Is.Not.Null);
            var keys = sim.Save().players.Select(p => p.key).ToArray();
            Assert.That(keys, Does.Not.Contain(Key(7)));
            Assert.That(keys, Does.Contain(PetOwner));
            Assert.That(keys.Length, Is.EqualTo(NpcSimulation.MaxProfiles));
        }

        [Test]
        public void ForgetClearsAHostileTarget()
        {
            var player = here;
            var guardian = new NpcActor
            {
                kind = NpcKind.Vaultback, Feet = Offset(player, 0, 0, 1), Home = Offset(player, -9, 0, 0),
                hp = NpcCatalog.Get(NpcKind.Vaultback).Health, id = 1
            };
            var sim = new NpcSimulation(world, BlockRegistry.Default, sites, new BlockPosition(2, 1, 2), new Dark(),
                new NpcSave
                {
                    players = new[] { new NpcProfile { key = PetOwner } },
                    actors = new[] { guardian }, populated = true, nextId = 2, nextSpawn = 100000, phase = .3f
                });
            var local = new NpcPlayer(PetOwner, player, new Inventory(), 0, light: player, moving: true, adult: true);
            sim.Advance(0, .8f, new[] { local });
            var active = sim.Actors.Single();
            Assert.That(active.target, Is.EqualTo(PetOwner), "Precondition: the guardian is winding up on the player.");

            Assert.That(sim.Forget(PetOwner), Is.True);
            Assert.That(active.target, Is.Null);
            Assert.That(active.warningEnd, Is.Zero);
            Assert.That(sim.Forget(PetOwner), Is.False);
            Assert.That(sim.Save().TryValidate(world.Bounds, out var why), Is.True, why);
        }
    }
}
