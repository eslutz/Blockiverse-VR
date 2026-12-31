using System.Linq;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using static Blockiverse.Npc.NpcNavigation;
using K = Blockiverse.Npc.NpcKind;
using R = Blockiverse.Npc.NpcRequest;

namespace Blockiverse.Tests.EditMode
{
    public sealed class VisitTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition p) => 15;
        }

        const string Key = "traveler";
        static readonly BlockPosition Center = new(16, 1, 16);
        Inventory bag;
        NpcSimulation simulation;
        VoxelWorld world;
        NpcProfile profile;
        int tick;

        NpcPlayer Player(bool entitled = true) => new(Key, Center, bag, adult: entitled);
        NpcRelationshipState Feeling(K k) => profile.Feelings(k);
        NpcActor Person(K kind) => simulation.Actors.Single(a => a.kind == kind);
        NpcResult Ask(K kind, R action) => simulation.Request(Player(), Person(kind).id, action);

        void Advance(params NpcPlayer[] players)
        {
            foreach (var actor in simulation.Actors) actor.nextDecision = tick + 100;
            simulation.Advance(tick += 20, .25f, players);
        }

        void Start(params K[] kinds)
        {
            tick = 0;
            bag = new Inventory();
            world = new VoxelWorld(new WorldBounds(32, 12, 32), 16, 45);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            var actors = kinds.Select((k, i) =>
            {
                var at = Offset(Center, i == 0 ? 1 : i == 1 ? -1 : 0, 0, i == 2 ? 1 : 0);
                return new NpcActor { id = i + 1, Feet = at, Home = at, kind = k, hp = NpcCatalog.Get(k).Health };
            }).ToArray();
            simulation = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(32, new int[1024]), Center,
                new Daylight(), new NpcSave { populated = true, actors = actors, nextId = actors.Length + 1, nextSpawn = 99999 });
            profile = simulation.Profile(Key);
            foreach (var k in kinds)
            {
                var s = Feeling(k);
                s.trust = s.respect = s.affection = s.interest = 80;
                s.met = true;
                s.stage = Courtship.Dating;
                profile.accepted |= 1 << (int)ResidentProfile.For(k).Quest;
            }
            if (kinds.Contains(K.Della) && kinds.Contains(K.Clara)) profile.accepted |= 1 << (int)NpcQuest.Lanterns;
            profile.completed = profile.objectives = profile.accepted;
        }

        [Test]
        public void VisitTakesOverFromTalkAndCancellationReleasesItsMembers()
        {
            Start(K.Bram);
            Advance(Player());
            var host = Person(K.Bram);
            Assert.That(Ask(K.Bram, R.Talk).Accepted, Is.True);
            Assert.That(Ask(K.Bram, R.Outing).Accepted, Is.True);
            simulation.ListenTo(host.id, Center, Key);
            simulation.Advance(tick + NpcSimulation.Period, .25f, new[] { Player() });
            Assert.That(host.action, Is.EqualTo(NpcAction.Watch));
            Assert.That(host.talkingTo, Is.Null);
            Assert.That(host.activityPlayer, Is.EqualTo(Key));
            Assert.That(Ask(K.Bram, R.CancelVisit).Accepted, Is.True);
            Assert.That(host.activityPlayer, Is.Null);
            Assert.That(host.activityUntil, Is.Zero);
        }

        [TestCase(K.Mara, -20, 3, 1)]
        [TestCase(K.Mara, 0, 2, 1)]
        [TestCase(K.Mara, 80, 2, 2)]
        [TestCase(K.Owen, -20, 4, 2)]
        [TestCase(K.Owen, 0, 3, 2)]
        [TestCase(K.Owen, 80, 2, 2)]
        public void KitchenQuotesTheSelectedTradeAndChargesExactlyWhatTheJournalShows(K resident, int liking, int cost, int quantity)
        {
            Start(resident);
            Feeling(resident).affection = liking;
            bool meal = resident == K.Mara;
            var request = meal ? R.Supper : R.Provisions;
            var posted = NpcGoods.InnBundle(resident, profile);
            Assert.That(posted.Cost, Is.EqualTo(meal ? ItemId.GrainBundle : ItemId.BerryCluster));
            Assert.That(posted.Goods, Is.EqualTo(meal ? ItemId.TrailRation : ItemId.RawMorsel));
            Assert.That(posted.Count, Is.EqualTo(cost));
            Assert.That(posted.Quantity, Is.EqualTo(quantity));

            var regular = NpcGoods.Bundle(resident, Feeling(resident).Price, true);
            bag.Add(new ItemStack(regular.Cost, regular.Count));
            bag.Add(new ItemStack(posted.Cost, cost - 1));
            var shortfall = Ask(resident, request);
            Assert.That(shortfall.Accepted || shortfall.InventoryChanged, Is.False);
            Assert.That(shortfall.Spoken, Does.Contain(meal ? "grain" : "berry").IgnoreCase);
            Assert.That(shortfall.Detail, Is.EqualTo(posted.Label));
            Assert.That(shortfall.Text, Does.EndWith("\n" + posted.Label));
            Assert.That(bag.CountOf(posted.Cost), Is.EqualTo(cost - 1));

            bag.Add(new ItemStack(posted.Cost, 1));
            var served = Ask(resident, request);
            Assert.That(served.Accepted && served.InventoryChanged, Is.True, served.Text);
            Assert.That(served.Text, Does.Contain(meal ? "supper" : "morsels").IgnoreCase);
            Assert.That(bag.CountOf(posted.Cost), Is.Zero);
            Assert.That(bag.CountOf(posted.Goods), Is.EqualTo(quantity));
            Assert.That(bag.CountOf(regular.Cost), Is.EqualTo(regular.Count));
            Assert.That(Ask(resident, R.Trade).Accepted, Is.True);
            Assert.That(bag.CountOf(regular.Goods), Is.EqualTo(regular.Quantity));
        }

        [Test]
        public void EligibilityRequiresAnIdentifiedAdultAloneForBothOffersAndResponses()
        {
            Start(K.Kate);
            Feeling(K.Kate).stage = Courtship.Friendship;
            Assert.That(Ask(K.Kate, R.Attraction).Accepted, Is.False);
            Advance(Player(false));
            Assert.That(Ask(K.Kate, R.Attraction).Accepted, Is.False);
            Advance(new NpcPlayer("other", Center, new Inventory(), adult: true));
            Assert.That(Ask(K.Kate, R.Attraction).Accepted, Is.False);
            Advance(Player(), new NpcPlayer("other", Center, new Inventory()));
            for (int i = 0; i < 4; i++)
                Assert.That(Ask(K.Kate, R.Talk).Text, Does.Not.Contain("date"));
            Advance(Player());
            Assert.That(Ask(K.Kate, R.Talk).Text, Does.Contain("date"));
            Assert.That(Ask(K.Kate, R.Attraction).Accepted, Is.True);
            Advance(Player(false));
            Assert.That(Ask(K.Kate, R.Leave).Accepted, Is.False);
        }

        [Test]
        public void PartnersWaitForTheGardenAndBothBoundariesBeforeInitiating()
        {
            Start(K.Clara, K.Della);
            Feeling(K.Clara).stage = Feeling(K.Della).stage = Courtship.Friendship;
            profile.completed &= ~(1 << (int)NpcQuest.Lanterns);
            Advance(Player());
            Assert.That(Ask(K.Clara, R.Talk).Text, Does.Not.Contain("sit down with Della"));
            Assert.That(Ask(K.Della, R.Attraction).Accepted, Is.False);
            profile.completed = profile.accepted;
            Assert.That(Ask(K.Clara, R.Friendly).Accepted, Is.True);
            Assert.That(Ask(K.Della, R.Neutral).Accepted, Is.True);
            Assert.That(Ask(K.Della, R.Attraction).Accepted, Is.False);
            Assert.That(Ask(K.Clara, R.Neutral).Accepted, Is.True);
            Assert.That(Ask(K.Della, R.Attraction).Accepted, Is.True);
        }

        [Test]
        public void VoteAndPairInvariantsAreValidatedOnLoad()
        {
            Start(K.Della, K.Clara, K.Nell);
            Advance(Player());
            Assert.That(Ask(K.Clara, R.ProposeGroup).Accepted, Is.True);
            Assert.That(Ask(K.Della, R.Consent).Accepted, Is.True);
            var save = simulation.Save();
            Assert.That(save.IsValid(world.Bounds), Is.True);
            var p = save.players.Single();
            int votes = p.proposed;
            p.proposed = p.consent;
            p.consent = 0;
            Assert.That(save.IsValid(world.Bounds), Is.False);
            p.proposed = p.consent = votes;
            Assert.That(save.IsValid(world.Bounds), Is.False);
            p.consent = p.proposed = 0;
            p.Feelings(K.Della).stage = Courtship.Friendship;
            Assert.That(save.IsValid(world.Bounds), Is.False);
            p.Feelings(K.Della).stage = Courtship.Dating;
            p.Feelings(K.Nell).stage = Courtship.Partnership;
            Assert.That(save.IsValid(world.Bounds), Is.False);
            p.Feelings(K.Nell).agreement = Agreement.Open;
            Assert.That(save.IsValid(world.Bounds), Is.True);
            p.proposed = 1 << K.Owen.ProfileIndex();
            p.Feelings(K.Owen).stage = Courtship.Dating;
            Assert.That(save.IsValid(world.Bounds), Is.False);
        }

        [Test]
        public void OneJointDisclosureIsOneEventAndItCanHappenAgainAfterARealBreakup()
        {
            Start(K.Nell, K.Clara, K.Della);
            Advance(Player());
            var nell = Feeling(K.Nell);
            Assert.That(Ask(K.Nell, R.Disclose).Accepted, Is.True);
            Assert.That(nell.jealousy, Is.EqualTo(ResidentProfile.For(K.Nell).Jealousy));
            Assert.That(Ask(K.Clara, R.Leave).Accepted, Is.True);
            Assert.That(nell.disclosed, Is.Zero);
            Assert.That(Ask(K.Nell, R.Reassure).Accepted, Is.True);
            Assert.That(Ask(K.Nell, R.Exclusive).Accepted, Is.True);
            Feeling(K.Clara).friendsOnly = Feeling(K.Della).friendsOnly = false;
            Feeling(K.Clara).stage = Feeling(K.Della).stage = Courtship.Dating;
            Assert.That(Ask(K.Nell, R.Disclose).Accepted, Is.True);
            Assert.That(nell.grievances, Is.EqualTo(1));
            Assert.That(nell.agreement, Is.EqualTo(Agreement.None));
            Assert.That(Ask(K.Nell, R.Disclose).Accepted, Is.True);
            Assert.That(nell.grievances, Is.EqualTo(1));
        }

        void Group()
        {
            Start(K.Kate, K.Mara);
            Advance(Player());
            foreach (var kind in new[] { K.Kate, K.Mara })
                Assert.That(Ask(kind, R.ProposeGroup).Accepted, Is.True);
            Assert.That(Ask(K.Kate, R.Consent).Accepted, Is.True);
            Assert.That(Ask(K.Mara, R.Consent).Accepted, Is.True);
        }

        [Test]
        public void CancellationDistanceAndLostEligibilityNeverSpendTheBreadOrReplayAMeal()
        {
            Group();
            bag.Add(new ItemStack(ItemId.Flatbread, 1));
            Assert.That(Ask(K.Kate, R.Meal).Accepted, Is.True);
            Assert.That(profile.JournalCopy().visit.Active, Is.True);
            Assert.That(simulation.Save().players[0].visit.Active, Is.False);
            var mara = Person(K.Mara);
            var start = mara.Feet;
            mara.Feet = Offset(start, -6, 0, 0);
            Assert.That(Ask(K.Kate, R.JoinVisit).Accepted, Is.False);
            Assert.That(simulation.Request(Player(), 0, R.CancelVisit).Accepted, Is.True);
            Assert.That(Ask(K.Kate, R.Meal).Accepted, Is.True);
            Advance(Player(false));
            Assert.That(profile.visit.Active, Is.False);
            Assert.That(bag.CountOf(ItemId.Flatbread), Is.EqualTo(1));
            Assert.That(Feeling(K.Mara).experiences, Is.Zero);
            mara.Feet = start;
            Advance(Player());
            Assert.That(Ask(K.Mara, R.Meal).Accepted, Is.True);
            Assert.That(Ask(K.Kate, R.JoinVisit).Accepted, Is.True);
            Assert.That(bag.CountOf(ItemId.Flatbread), Is.Zero);
            Assert.That(Ask(K.Kate, R.JoinVisit).Accepted, Is.False);
            Assert.That(Ask(K.Mara, R.Walk).Accepted, Is.False);
            Assert.That(simulation.Save().players[0].Feelings(K.Mara).milestones, Is.EqualTo(2));
            Assert.That(Feeling(K.Kate).experiences, Is.EqualTo(1));
        }

        [Test]
        public void AResidentCanWithdrawAfterMistreatmentWithoutAffectingOtherFriendships()
        {
            Group();
            Assert.That(Ask(K.Kate, R.ProposeGroup).Accepted, Is.True);
            Assert.That(Ask(K.Kate, R.Consent).Accepted, Is.True);
            int voted = profile.consent;
            Assert.That(voted, Is.Not.Zero);
            Assert.That(Ask(K.Kate, R.Walk).Accepted, Is.True);
            var kate = Feeling(K.Kate);
            kate.grievances = 2;
            kate.affection = -1;
            Assert.That(Ask(K.Kate, R.Insult).Accepted, Is.True);
            Assert.That(kate.Standing, Is.EqualTo(Bond.Hostile));
            Assert.That(kate.agreement, Is.EqualTo(Agreement.None));
            Assert.That(profile.group | profile.proposed | profile.consent, Is.Zero);
            Assert.That(profile.visit.Active, Is.False);
            Assert.That(Feeling(K.Mara).trust, Is.EqualTo(80));
            Assert.That(Feeling(K.Mara).stage, Is.EqualTo(Courtship.Dating));
            Assert.That(simulation.Save().IsValid(world.Bounds), Is.True);
        }

        [Test]
        public void AWallBuiltAfterTheInvitationBlocksTheMeetingUntilTheDoorOpens()
        {
            Group();
            var mara = Person(K.Mara);
            mara.Feet = Offset(Center, -7, 0, 0);
            Assert.That(Ask(K.Kate, R.Garden).Accepted, Is.True);
            simulation.Advance(40, .25f, new[] { Player() });
            int x = Center.X - 3;
            for (int z = 0; z < 32; z++)
            for (int y = 1; y <= 3; y++) world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.CutstoneBlock);
            for (int t = 44; t <= 460; t += 4) simulation.Advance(t, .25f, new[] { Player() });
            Assert.That(mara.Feet.X, Is.LessThan(x));
            Assert.That(Ask(K.Kate, R.JoinVisit).Accepted, Is.False);
            for (int y = 1; y <= 3; y++) world.SetBlock(new BlockPosition(x, y, Center.Z + 2), BlockRegistry.Air);
            for (int t = 464; t <= 960; t += 4) simulation.Advance(t, .25f, new[] { Player() });
            Assert.That(Ask(K.Kate, R.JoinVisit).Accepted, Is.True, $"Mara is at {mara.Feet}");
        }

        [TestCase(128, 6401)]
        [TestCase(128, 8675309)]
        [TestCase(256, 12)]
        [TestCase(192, 6401)]
        [TestCase(128, 54782)]
        [TestCase(128, 7650552)]
        [TestCase(192, 671)]
        public void EveryoneCanReachTheMeetingInAPopulatedWorld(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var map = terrain.GenerateNewWorld();
            var sites = terrain.Sites;
            var sim = new NpcSimulation(map, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            CommuteTests.EnableDoorPassage(sim, map);
            sim.Advance(0, .25f, System.Array.Empty<NpcPlayer>());
            var p = sim.Profile(Key);
            p.completed = p.accepted = p.objectives = NpcCatalog.QuestMask;
            var save = sim.Save();
            var errors = new System.Collections.Generic.List<string>();
            foreach (var kind in NpcCatalog.Residents)
            {
                // Each meeting starts from the same morning. The previous
                // meeting can end with residents still in a doorway.
                foreach (var door in sim.Save().pendingDoors)
                    Assert.That(sim.CloseEntrance(door.Position), Is.True);
                sim = new NpcSimulation(map, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight(), save);
                CommuteTests.EnableDoorPassage(sim, map);
                sim.Storm = kind == K.Owen;
                p = sim.Profile(Key);
                var bag = new Inventory();
                var player = new NpcPlayer[1];
                var actor = sim.Actors.Single(a => a.kind == kind);
                foreach (var member in sim.Actors)
                {
                    member.nextDecision = 4;
                    if (!member.kind.Named()) continue;
                    var s = p.Feelings(member.kind);
                    s.trust = s.respect = s.affection = s.interest = 80;
                    s.stage = Courtship.Dating;
                }
                float phase = kind switch { K.Kate or K.Mara => .81f, K.Nell or K.Ben => .49f, _ => .24f };
                player[0] = new NpcPlayer(Key, actor.Feet, bag, adult: true);
                sim.Advance(0, phase, player);
                Assert.That(sim.Request(player[0], actor.id, R.Outing).Accepted, Is.True, kind.ToString());
                var start = actor.Feet;
                var meeting = p.visit;
                player[0] = new NpcPlayer(Key, meeting.At, bag, adult: true);
                bool success = false;
                for (int frame = NpcSimulation.Period; frame < meeting.Until; frame += NpcSimulation.Period)
                {
                    sim.Advance(frame, phase, player);
                    if (Distance2(actor.Feet, meeting.At) > 9 || frame % 20 != 0) continue;
                    if (!sim.Request(player[0], actor.id, R.JoinVisit).Accepted) continue;
                    success = true;
                    break;
                }
                if (!success)
                {
                    string group = string.Join(", ", sim.Actors.Where(a => meeting.Includes(a.kind))
                        .Select(a => $"{a.kind} at {a.Feet} · {a.stuck} missed steps"));
                    foreach (var actorInGroup in sim.Actors.Where(a => meeting.Includes(a.kind)))
                    {
                        string neighbors = string.Join(", ", sim.Actors.Where(a => a != actorInGroup && Distance2(a.Feet, actorInGroup.Feet) <= 4)
                            .Select(a => $"{a.kind} at {a.Feet}"));
                        errors.Add($"{kind} from {start} to {meeting.At} · {group}. Near {actorInGroup.kind} · {neighbors}");
                    }
                    continue;
                }
                foreach (var guest in sim.Actors.Where(a => meeting.Includes(a.kind)))
                    Assert.That(p.Feelings(guest.kind).experiences, Is.EqualTo(1), guest.kind.ToString());
                Assert.That(sim.Save().IsValid(map.Bounds), Is.True, kind.ToString());
                if (kind != K.Iri) continue;
                long resume = meeting.Until + 20;
                for (long t = resume; t < resume + 1800 && actor.Feet.Y < sim.Kiln.Y; t += NpcSimulation.Period)
                    sim.Advance(t, phase, player);
                if (actor.Feet.Y < sim.Kiln.Y) errors.Add($"Iri still underground at {actor.Feet} after the outing.");
            }
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

        [TestCase(128, 6401)]
        [TestCase(192, 671)]
        [TestCase(128, 8675309)]
        [TestCase(256, 12)]
        [TestCase(192, 6401)]
        [TestCase(128, 54782)]
        [TestCase(128, 7650552)]
        public void MaximumConsentingGroupCanGatherAtEveryMeeting(int size, int seed)
        {
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(size, 128, size, 16, seed);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            var map = terrain.GenerateNewWorld();
            var sites = terrain.Sites;
            var sim = new NpcSimulation(map, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight());
            CommuteTests.EnableDoorPassage(sim, map);
            sim.Advance(0, .25f, System.Array.Empty<NpcPlayer>());
            var p = sim.Profile(Key);
            p.completed = p.accepted = p.objectives = NpcCatalog.QuestMask;
            foreach (var kind in NpcCatalog.Residents)
            {
                if ((ResidentProfile.For(kind).Accepts & Arrangement.Group) == 0) continue;
                var state = p.Feelings(kind);
                state.trust = state.respect = state.affection = state.interest = 78;
                state.stage = Courtship.Partnership;
                state.agreement = Agreement.Group;
                p.group |= 1 << kind.ProfileIndex();
            }
            var save = sim.Save();
            Assert.That(save.IsValid(map.Bounds), Is.True);
            var errors = new System.Collections.Generic.List<string>();
            foreach (var activity in new[] { R.Meal, R.Garden, R.Walk, R.Excursion, R.Celebrate })
            {
                // Each meeting starts from the same morning. The previous
                // meeting can end with residents still in a doorway.
                foreach (var door in sim.Save().pendingDoors)
                    Assert.That(sim.CloseEntrance(door.Position), Is.True);
                sim = new NpcSimulation(map, BlockRegistry.Default, sites, settings.SpawnPosition, new Daylight(), save);
                CommuteTests.EnableDoorPassage(sim, map);
                p = sim.Profile(Key);
                var bag = new Inventory();
                bag.Add(new ItemStack(ItemId.Flatbread, 1));
                var player = new NpcPlayer[1];
                var actor = sim.Actors.Single(a => a.kind == K.Mara);
                player[0] = new NpcPlayer(Key, actor.Feet, bag, adult: true);
                sim.Advance(0, .25f, player);
                Assert.That(sim.Request(player[0], actor.id, activity).Accepted, Is.True, activity.ToString());
                var visit = p.visit;
                player[0] = new NpcPlayer(Key, visit.At, bag, adult: true);
                for (int frame = NpcSimulation.Period; frame < visit.Until; frame += NpcSimulation.Period)
                {
                    sim.Advance(frame, .25f, player);
                    if (frame % 40 == 0 && sim.Request(player[0], actor.id, R.JoinVisit).Accepted) break;
                }
                if (p.visit.Active)
                {
                    var far = sim.Actors.Where(a => visit.Includes(a.kind) || Distance2(a.Feet, visit.At) <= 9);
                    errors.Add($"{activity} at {visit.At} waiting on " +
                        string.Join(", ", far.Select(a => $"{a.kind} {a.Feet}")));
                    continue;
                }
                Assert.That(p.Feelings(K.Mara).experiences, Is.EqualTo(1), activity.ToString());
                Assert.That(p.Feelings(K.Owen).experiences, Is.Zero);
                Assert.That(bag.CountOf(ItemId.Flatbread), Is.EqualTo(activity == R.Meal ? 0 : 1));
                Assert.That(sim.Save().IsValid(map.Bounds), Is.True, activity.ToString());
            }
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
        }

    }
}
