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
using R = Blockiverse.Npc.NpcRequest;

namespace Blockiverse.Tests.EditMode
{
    // The journal asks NpcMenu which buttons to show. Each request it offers must
    // reach the host without a refusal that the player's own profile already
    // predicted. In-character choices (a price, a resident declining a promise,
    // the time of day, a missing item or a missing bench) are still allowed.
    public sealed class NpcMenuEditModeTests
    {
        sealed class Daylight : INpcEnvironment
        {
            public int LightAt(BlockPosition p) => 15;
        }

        public enum Scenario { Friend, Dating, Jealous, Hurt, Group, Proposal, GroupVisit }

        const string Key = "traveler";
        static readonly BlockPosition Center = new(16, 1, 16);

        // Buttons the journal offers although the host refuses them for a profile reason.
        // Empty: keep it that way. An entry here must still reproduce, or the test fails.
        static readonly (K kind, R request, Scenario scenario)[] KnownGaps =
        {
        };

        sealed class Scene
        {
            public NpcSimulation Sim;
            public NpcProfile Profile;
            public Inventory Bag;
            public NpcPlayer Player => new(Key, Center, Bag, adult: true);
            public int Id(K kind) => Sim.Actors.Single(a => a.kind == kind).id;
            public NpcResult Ask(K kind, R request) => Sim.Request(Player, Id(kind), request);
        }

        static bool Groups(K kind) => (ResidentProfile.For(kind).Accepts & Arrangement.Group) != 0;

        static K Partner(K kind) => kind switch
        {
            K.Clara => K.Della,
            K.Della => K.Clara,
            K.Nell => K.Iri,
            _ => K.Nell
        };

        static IEnumerable<TestCaseData> Cases()
        {
            foreach (var kind in NpcCatalog.Residents)
            foreach (Scenario scenario in System.Enum.GetValues(typeof(Scenario)))
            {
                if (scenario is Scenario.Group or Scenario.Proposal or Scenario.GroupVisit && !Groups(kind)) continue;
                yield return new TestCaseData(kind, scenario).SetName($"OfferedRequestsAreNotRefusedForAProfileReason({kind},{scenario})");
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void OfferedRequestsAreNotRefusedForAProfileReason(K kind, Scenario scenario)
        {
            var offered = Offered(Build(kind, scenario), kind);
            Assert.That(offered, Is.Not.Empty);
            var failures = new List<string>();
            int accepted = 0;
            foreach (var request in offered)
            {
                // A fresh scene for each request, so one answer never changes the next.
                var result = Build(kind, scenario).Ask(kind, request);
                if (result.Accepted) accepted++;
                bool profile = !result.Accepted && ProfileRefusals(kind, request).Contains(result.Text);
                bool known = KnownGaps.Contains((kind, request, scenario));
                if (profile && !known) failures.Add($"{request}: {result.Text}");
                if (known && !profile) failures.Add($"{request} is listed as a known gap but answered: {result.Text}");
            }
            foreach (var gap in KnownGaps)
                if (gap.kind == kind && gap.scenario == scenario && !offered.Contains(gap.request))
                    failures.Add($"{gap.request} is listed as a known gap but is no longer offered.");
            Assert.That(failures, Is.Empty, $"{kind} {scenario}\n" + string.Join("\n", failures));
            Assert.That(accepted, Is.GreaterThan(0), "Nothing offered was accepted. The scene is not reaching the host.");
        }

        // The detector must be able to fail: requests the menu withholds are refused
        // with lines the test counts as profile refusals.
        [TestCase(K.Nell, R.Flirt, Scenario.Friend)]
        [TestCase(K.Bram, R.Deliver, Scenario.Friend)]
        [TestCase(K.Iri, R.Remember, Scenario.Friend)]
        [TestCase(K.Owen, R.CheckOut, Scenario.Dating)]
        [TestCase(K.Tess, R.Confide, Scenario.Hurt)]
        [TestCase(K.Mara, R.Reassure, Scenario.Dating)]
        [TestCase(K.Clara, R.Attraction, Scenario.Friend)]
        [TestCase(K.Della, R.Attraction, Scenario.Friend)]
        [TestCase(K.Kate, R.Invite, Scenario.Hurt)]
        public void WithheldRequestsAreRefusedForAProfileReason(K kind, R request, Scenario scenario)
        {
            var scene = Build(kind, scenario);
            Assert.That(Offered(scene, kind), Has.No.Member(request));
            var result = Build(kind, scenario).Ask(kind, request);
            Assert.That(result.Accepted, Is.False, result.Text);
            Assert.That(ProfileRefusals(kind, request), Has.Member(result.Text));
        }

        static List<NpcMenuItem> Rows(Scene scene, K kind, bool adult = true, bool escorting = false,
            ItemId held = default)
        {
            var rows = new List<NpcMenuItem>();
            NpcMenu.Resident(kind, scene.Profile, adult, escorting, held, rows);
            return rows;
        }

        static List<R> Offered(Scene scene, K kind) =>
            Rows(scene, kind).Select(row => row.Request).Distinct().ToList();

        [Test]
        public void PrivateOffersAreAbsentForPlayersWhoAreNotVerifiedAdultSolo()
        {
            foreach (var scenario in new[] { Scenario.Dating, Scenario.Group, Scenario.Proposal, Scenario.GroupVisit })
            {
                var scene = Build(K.Nell, scenario);
                var rows = Rows(scene, K.Nell, false);
                Assert.That(rows.Any(r => r.Section is VisitSection.Feelings or VisitSection.Plans ||
                    r.Request == R.JoinVisit), Is.False);
                Assert.That(Rows(scene, K.Nell).Any(r => r.Section == VisitSection.Feelings), Is.True);
            }
        }

        [Test]
        public void EveryRequestBelongsToACardOrAnExplicitWorldOrPackAction()
        {
            var seen = new HashSet<R>();
            void Inspect(IEnumerable<NpcMenuItem> rows)
            {
                Assert.That(rows.Count(r => r.Section == VisitSection.Offers), Is.LessThanOrEqualTo(3));
                foreach (var row in rows)
                {
                    Assert.That(row.Section, Is.EqualTo(Home(row.Request)), row.Request.ToString());
                    if (row.Request is R.Consent or R.Insult or R.Leave)
                        Assert.That(row.Confirm, Is.True, row.Request.ToString());
                    seen.Add(row.Request);
                }
            }
            foreach (var kind in NpcCatalog.Residents)
            {
                foreach (Scenario scenario in Enum.GetValues(typeof(Scenario)))
                {
                    if (scenario is Scenario.Group or Scenario.Proposal or Scenario.GroupVisit && !Groups(kind)) continue;
                    var scene = Build(kind, scenario);
                    Inspect(Rows(scene, kind));
                }
                var active = Build(kind, Scenario.Friend);
                var profile = active.Profile;
                var s = profile.Feelings(kind);
                s.stage = Courtship.Attraction;
                Inspect(Rows(active, kind));
                s.stage = Courtship.Flirting;
                Inspect(Rows(active, kind));
                s.friendsOnly = true;
                profile.stayingAtInn = true;
                profile.completed |= 1 << (int)NpcQuest.Windows;
                profile.completed |= (1 << (int)NpcQuest.Home) | (1 << (int)NpcQuest.Light);
                Inspect(Rows(active, kind, escorting: kind == K.Kate));
                s.affection = -44;
                Inspect(Rows(active, kind));
            }
            foreach (var award in new[] { StoryAward.Everlight, StoryAward.Lumen })
            {
                var story = Build(K.Nell, Scenario.Friend);
                story.Profile.completed = NpcProfile.StoryMask;
                story.Profile.award = award;
                var offers = Rows(story, K.Nell);
                Assert.That(offers.Count(row => row.Request == R.Everlight), Is.EqualTo(1));
                Inspect(offers);
                Assert.That(story.Ask(K.Nell, R.Everlight).Accepted, Is.True);
                Assert.That(Rows(story, K.Nell).Any(row => row.Request == R.Everlight), Is.False);
            }
            var care = new List<NpcMenuItem>();
            foreach (byte flags in new byte[] { 0, 3, 1 | 2 | 16 | 32 })
            {
                NpcMenu.Care(new NpcView(1, K.Tuftback, Center, NpcAction.Idle, 0, 0, 10, flags), true, care);
                Inspect(care);
            }
            seen.UnionWith(new[] { R.Strike, R.EquipGuard, R.Table, R.Restore, R.MarkExit });
            var missing = Enum.GetValues(typeof(R)).Cast<R>().Except(seen).ToArray();
            Assert.That(missing, Is.Empty, string.Join(", ", missing));

            static VisitSection Home(R r) => r switch
            {
                R.Talk => VisitSection.Talk,
                R.Rumor or R.Home or R.Collect or R.Pair => VisitSection.More,
                R.Appreciate or R.Remember or R.Confide => VisitSection.Kindness,
                R.Gift or R.OfferHelp or R.Deliver or R.Promise => VisitSection.Help,
                R.GiveSpace or R.Apologize or R.Clarify or R.Amends or R.Insult => VisitSection.Mend,
                R.Friendly or R.Neutral or R.Attraction or R.Date or R.Flirt or R.Reassure or R.Leave or
                R.Disclose or R.Exclusive or R.Open or R.Outing => VisitSection.Feelings,
                R.Consent or R.CancelGroup or R.ProposeGroup or R.CancelVisit or R.Meal or R.Walk or R.Garden or
                R.Celebrate or R.Excursion => VisitSection.Plans,
                _ => VisitSection.Offers
            };
        }

        [Test]
        public void HeldOffersNameOneActionAndKeepDisplacedServicesUnderMore()
        {
            foreach (var kind in NpcCatalog.Residents)
            {
                var scene = Build(kind, Scenario.Friend);
                var gift = ResidentProfile.For(kind).Gift;
                var supply = NpcGoods.Supply(kind);
                Assert.That(NpcMenu.HeldOffer(kind, scene.Profile, ItemId.None), Is.Null);
                Assert.That(NpcMenu.HeldOffer(kind, scene.Profile, gift), Is.EqualTo(R.Gift));
                Assert.That(NpcMenu.HeldOffer(kind, scene.Profile, supply),
                    Is.EqualTo(supply == gift ? R.Gift : R.OfferHelp));
                scene.Profile.Feelings(kind).promiseDue = scene.Sim.Day + 1;
                var due = Rows(scene, kind, held: supply);
                var offers = due.Where(x => x.Section == VisitSection.Offers).Select(x => x.Request).ToList();
                Assert.That(offers[0], Is.EqualTo(R.Quest));
                Assert.That(offers[1], Is.EqualTo(supply == gift ? R.Gift : R.Deliver));
                Assert.That(offers.Count, Is.LessThanOrEqualTo(3));
                if (kind == K.Mara)
                    Assert.That(due.Single(x => x.Request == R.Supper).Section, Is.EqualTo(VisitSection.More));
            }
        }

        [Test]
        public void CareRequiresTheRightFoodAndKeepsOtherPlayersPetsReadOnly()
        {
            var rows = new List<NpcMenuItem>();
            NpcView Animal(K kind, byte flags) => new(1, kind, Center, NpcAction.Idle, 0, 0, 10, flags);
            NpcMenu.Care(Animal(K.Tuftback, 2), true, rows);
            Assert.That(rows, Is.Empty);
            NpcMenu.Care(Animal(K.Sailbill, 0), false, rows);
            Assert.That(rows, Is.Empty);
            NpcMenu.Care(Animal(K.Sailbill, 3), true, rows);
            Assert.That(rows.Where(r => r.Section == VisitSection.Offers).Select(r => r.Request),
                Is.EqualTo(new[] { R.Feed, R.Follow, R.Stay }));
            NpcMenu.Care(Animal(K.Nell, 0), true, rows);
            Assert.That(rows, Is.Empty);
        }

        // Refusals that follow from the profile alone. Daily limits count only for the
        // requests whose page shows the condition, since the menu has no clock.
        static HashSet<string> ProfileRefusals(K kind, R request)
        {
            var lines = new HashSet<string>
            {
                NpcLines.PreferFriends(kind), NpcLines.TooSoon(kind), NpcLines.AskWork(kind), NpcLines.NothingDue(kind),
                NpcLines.FinishFirst(kind), NpcLines.Unavailable(kind), NpcLines.Refuse(kind), NpcLines.AllThreeReady,
                "I’ve got your key here already.", "Help me light the inn first.", "Help us both with our own work first.",
                "Let’s finish our garden walk together first.", "We make that choice together, the two of us and you.",
                "Find a natural bed at the landing first."
            };
            // Partnership and group refusals exist only for the residents who can be asked.
            foreach (Func<K, string> line in new Func<K, string>[]
                         { NpcLines.DeclineArrangement, NpcLines.NoGroup, NpcLines.ChoosePartners })
            {
                try { lines.Add(line(kind)); }
                catch (ArgumentOutOfRangeException) { }
            }
            if (request is R.Apologize or R.Clarify or R.GiveSpace) lines.Add(NpcLines.Enough(kind));
            if (request == R.Reassure) lines.Add(NpcLines.AtEase(kind));
            if (request == R.Promise) lines.Add(NpcLines.OnePromise(kind));
            if (request is R.Gift or R.OfferHelp or R.Deliver or R.Amends) lines.Add(NpcLines.TalkFirst(kind));
            return lines;
        }

        static Scene Build(K kind, Scenario scenario)
        {
            var world = new VoxelWorld(new WorldBounds(32, 12, 32), 16, 45);
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, false);
            var partner = Partner(kind);
            var cast = new[] { kind, partner }.Select((k, i) =>
            {
                var at = Offset(Center, i == 0 ? 1 : -1, 0, 0);
                return new NpcActor { id = i + 1, Feet = at, Home = at, kind = k, hp = NpcCatalog.Get(k).Health };
            }).ToArray();
            var scene = new Scene { Bag = new Inventory() };
            scene.Sim = new NpcSimulation(world, BlockRegistry.Default, new WorldSites(32, new int[1024]), Center,
                new Daylight(), new NpcSave { populated = true, actors = cast, nextId = cast.Length + 1, nextSpawn = 99999 });
            scene.Profile = scene.Sim.Profile(Key);
            foreach (var actor in scene.Sim.Actors) actor.nextDecision = 120;
            scene.Sim.Advance(20, .25f, new[] { scene.Player });
            Stock(scene.Bag, kind);
            Configure(scene, kind, partner, scenario);
            return scene;
        }

        static void Stock(Inventory bag, K kind)
        {
            var items = new HashSet<ItemId>
            {
                ResidentProfile.For(kind).Gift, NpcGoods.Supply(kind), ItemId.ReedFiber, ItemId.Flatbread,
                ItemId.GrainBundle, ItemId.BerryCluster
            };
            foreach (int price in new[] { -1, 0, 1 })
            {
                items.Add(NpcGoods.Bundle(kind, price).Cost);
                items.Add(NpcGoods.Bundle(kind, price, true).Cost);
            }
            foreach (var item in items) bag.Add(new ItemStack(item, 12));
        }

        static void Configure(Scene scene, K kind, K partner, Scenario scenario)
        {
            var p = scene.Profile;
            int day = scene.Sim.Day;
            p.gardenProgress |= 1;
            NpcRelationshipState Fresh(int score, Courtship stage) => new()
            {
                trust = score, affection = score, respect = score, interest = 80, met = true, stage = stage, lastDay = day
            };
            void Set(K resident, NpcRelationshipState state) => p.relationships[resident.ProfileIndex()] = state;
            void Finish(K resident)
            {
                int quests = 1 << (int)ResidentProfile.For(resident).Quest;
                if (resident is K.Clara or K.Della)
                    quests |= (1 << (int)NpcQuest.Home) | (1 << (int)NpcQuest.Light) | (1 << (int)NpcQuest.Lanterns);
                p.accepted |= quests;
                p.objectives |= quests;
                p.completed |= quests;
            }
            int Mask(K resident) => 1 << resident.ProfileIndex();

            switch (scenario)
            {
                case Scenario.Friend:
                    Set(kind, Fresh(30, Courtship.Friendship));
                    break;
                case Scenario.Dating:
                case Scenario.Jealous:
                    Set(kind, Fresh(80, Courtship.Dating));
                    Finish(kind);
                    if (kind is K.Clara or K.Della)
                    {
                        Set(partner, Fresh(80, Courtship.Dating));
                        Finish(partner);
                    }
                    if (scenario == Scenario.Jealous) p.Feelings(kind).jealousy = 30;
                    break;
                case Scenario.Hurt:
                    var hurt = Fresh(30, Courtship.Acquaintance);
                    hurt.affection = -20;
                    hurt.grievances = 1;
                    hurt.lastApology = day;
                    hurt.promiseDue = day;
                    hurt.dailyEvents = 1 << (int)Deed.Insult;
                    Set(kind, hurt);
                    break;
                case Scenario.Proposal:
                    foreach (var member in new[] { kind, partner })
                    {
                        Set(member, Fresh(80, Courtship.Dating));
                        Finish(member);
                    }
                    p.proposed = Mask(kind) | Mask(partner);
                    break;
                case Scenario.Group:
                case Scenario.GroupVisit:
                    foreach (var member in new[] { kind, partner })
                    {
                        var state = Fresh(80, Courtship.Partnership);
                        state.agreement = Agreement.Group;
                        Set(member, state);
                        Finish(member);
                    }
                    p.group = Mask(kind) | Mask(partner);
                    if (scenario == Scenario.GroupVisit)
                    {
                        var meal = scene.Ask(kind, R.Meal);
                        Assert.That(meal.Accepted, Is.True, meal.Text);
                        Assert.That(p.visit.Includes(kind), Is.True);
                    }
                    break;
            }
        }
    }
}
