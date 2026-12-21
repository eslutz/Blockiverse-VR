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

        // Offered today and refused for a profile reason. The journal explains the
        // first in the Feelings text; the second is a follow-up. Remove an entry once
        // NpcMenu hides that button; the test fails if an entry stops reproducing.
        static readonly (K kind, R request, Scenario scenario)[] KnownGaps =
        {
            (K.Clara, R.Attraction, Scenario.Friend),
            (K.Della, R.Attraction, Scenario.Friend),
            (K.Kate, R.Invite, Scenario.Hurt),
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
                bool profile = !result.Accepted && ProfileRefusals(kind, request).Contains(result.Line);
                bool known = KnownGaps.Contains((kind, request, scenario));
                if (profile && !known) failures.Add($"{request}: {result.Line}");
                if (known && !profile) failures.Add($"{request} is listed as a known gap but answered: {result.Line}");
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
        public void WithheldRequestsAreRefusedForAProfileReason(K kind, R request, Scenario scenario)
        {
            var scene = Build(kind, scenario);
            Assert.That(Offered(scene, kind), Has.No.Member(request));
            var result = Build(kind, scenario).Ask(kind, request);
            Assert.That(result.Accepted, Is.False, result.Line);
            Assert.That(ProfileRefusals(kind, request), Has.Member(result.Line));
        }

        [Test]
        public void PrivatePagesFallBackToFriendshipWithoutAnEligibleAdult()
        {
            foreach (var topic in new[] { NpcMenuTopic.Heart, NpcMenuTopic.Agreement, NpcMenuTopic.Circle, NpcMenuTopic.Plans })
            {
                Assert.That(NpcMenu.Resolve(topic, false), Is.EqualTo(NpcMenuTopic.Friendship));
                Assert.That(NpcMenu.Resolve(topic, true), Is.EqualTo(topic));
            }
            var items = new List<NpcMenuItem>();
            var scene = Build(K.Nell, Scenario.Dating);
            NpcMenu.Topic(NpcMenuTopic.Friendship, K.Nell, scene.Profile, false, items);
            Assert.That(items.Any(i => i.Navigates && i.Opens == NpcMenuTopic.Heart), Is.False);
            items.Clear();
            NpcMenu.Topic(NpcMenuTopic.Friendship, K.Nell, scene.Profile, true, items);
            Assert.That(items.Any(i => i.Navigates && i.Opens == NpcMenuTopic.Heart), Is.True);
            Assert.That(items[0].Label, Is.EqualTo(NpcMenuLabel.Back));
        }

        // Everything an eligible adult could reach from the biography page: the
        // invitation, the services and every relationship page linked from Friendship.
        static List<R> Offered(Scene scene, K kind)
        {
            var items = new List<NpcMenuItem>();
            NpcMenu.Visit(kind, scene.Profile, true, true, items);
            NpcMenu.Services(kind, scene.Profile, false, items);
            var seen = new HashSet<NpcMenuTopic>();
            var pages = new Queue<NpcMenuTopic>();
            pages.Enqueue(NpcMenuTopic.Friendship);
            while (pages.Count > 0)
            {
                var topic = NpcMenu.Resolve(pages.Dequeue(), true);
                if (topic == NpcMenuTopic.Main || !seen.Add(topic)) continue;
                int start = items.Count;
                NpcMenu.Topic(topic, kind, scene.Profile, true, items);
                for (int i = start; i < items.Count; i++)
                    if (items[i].Navigates) pages.Enqueue(items[i].Opens);
            }
            return items.Where(i => !i.Navigates).Select(i => i.Request).Distinct().ToList();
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
                ResidentProfile.For(kind).Gift, NpcSimulation.Supply(kind), ItemId.ReedFiber, ItemId.Flatbread,
                ItemId.GrainBundle, ItemId.BerryCluster
            };
            foreach (int price in new[] { -1, 0, 1 })
            {
                items.Add(NpcSimulation.Bundle(kind, price).Cost);
                items.Add(NpcSimulation.Bundle(kind, price, true).Cost);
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
                        Assert.That(meal.Accepted, Is.True, meal.Line);
                        Assert.That(p.visit.Includes(kind), Is.True);
                    }
                    break;
            }
        }
    }
}
