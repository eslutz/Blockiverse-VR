using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using static Blockiverse.Npc.NpcNavigation;
using R = Blockiverse.Npc.NpcRequest;
using K = Blockiverse.Npc.NpcKind;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    // Replayable examples use the same requests, ticks, save validation and
    // lighting logic as the game. The web review never calculates a score.
    public sealed class LivingWorldReviewTests
    {
        const string Key = "traveler";
        readonly BlockPosition center = new(15, 1, 15);
        readonly WorldSites sites = new(32, new int[32 * 32]);
        readonly LightGrid lights = new();
        Inventory bag;
        VoxelWorld world;
        NpcSimulation sim;
        int tick;

        sealed class LightGrid : INpcEnvironment
        {
            public int Level;
            public bool Shade;
            public int LightAt(BlockPosition feet) => Shade && feet.X >= 19 ? 2 : Level;
        }

        [Serializable]
        sealed class Reading
        {
            public string id, action, caption, standing, mood, offer, arrangement;
            public bool accepted;
            public int day;
        }

        [Serializable]
        sealed class Pathway
        {
            public string resident, title, intro;
            public List<Reading> steps = new();
        }

        [Serializable]
        sealed class Frame
        {
            public int tick, x, z, height, light;
            public string action;
        }

        [Serializable]
        sealed class Encounter
        {
            public string id, habitat, motion;
            public int light;
            public bool hasRefuge;
            public List<Frame> frames = new();
        }

        [Serializable]
        sealed class Collection
        {
            public List<Pathway> paths = new();
            public List<Encounter> encounters = new();
            public List<PlantTrial> plants = new();
        }

        void Scene(params K[] kinds)
        {
            tick = 0;
            lights.Shade = false;
            lights.Level = 0;
            bag = new Inventory();
            world = new VoxelWorld(new WorldBounds(32, 12, 32), 16, 196);
            var motion = kinds[0].Motion();
            for (int x = 0; x < 32; x++)
            for (int z = 0; z < 32; z++)
            {
                world.SetBlock(new BlockPosition(x, 0, z), B.MeadowTurf, false);
                if (x >= center.X && motion is NpcMotion.BrineBank or NpcMotion.FreshBank)
                    world.SetBlock(new BlockPosition(x, 1, z), motion == NpcMotion.BrineBank ? B.Brine : B.Freshwater, false);
            }
            var cast = kinds.Select((k, i) =>
            {
                var at = i switch { 0 => Offset(center, 1, 0, 0), 1 => Offset(center, -1, 0, 0), _ => Offset(center, 0, 0, 1) };
                return new NpcActor { id = i + 1, kind = k, hp = NpcCatalog.Get(k).Health, Feet = at, Home = at };
            }).ToArray();
            sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(1, 1, 1), lights,
                new NpcSave
                {
                    actors = cast, players = new[] { new NpcProfile { key = Key } }, populated = true,
                    nextId = cast.Length + 1, phase = .25f, nextSpawn = 100000
                });
        }

        [Test]
        public void ResidentRepliesMatchRecordingsAcrossStandingAndStoryChanges()
        {
            // The authoring tool extracts lines from source. Exercise the game
            // dispatch separately, including refusals, to catch a wrong speaker
            // or a branch that a literal extractor could miss.
            var missing = new HashSet<string>();
            var heard = new HashSet<string>();
            var actions = new[]
            {
                R.Talk, R.Quest, R.Trade, R.Gift, R.OfferHelp, R.Remember, R.Promise, R.Deliver,
                R.Insult, R.Apologize, R.Clarify, R.Amends, R.Appreciate, R.GiveSpace, R.Confide,
                R.Neutral, R.Friendly, R.Attraction, R.Flirt, R.Date, R.Reassure, R.Disclose,
                R.Exclusive, R.Open, R.ProposeGroup, R.Consent, R.CancelGroup, R.Outing, R.Meal,
                R.Walk, R.Garden, R.Celebrate, R.Excursion, R.Leave
            };

            foreach (var kind in NpcCatalog.Residents)
            {
                var extra = kind switch
                {
                    K.Kate => new[] { R.Invite, R.Dismiss },
                    K.Bram => new[] { R.Mend },
                    K.Della or K.Clara => new[] { R.Together },
                    K.Mara => new[] { R.Rumor, R.Supper },
                    K.Owen => new[] { R.Provisions, R.RestAtInn, R.CheckOut },
                    _ => Array.Empty<R>()
                };
                Scene(kind);
                sim.Actors.Single().nextDecision = 200;
                sim.Advance(4, .25f, new[] { Visitor() });
                var p = Journal;
                int count = heard.Count;
                foreach (var level in new[] { -60, -22, 0, 23, 51, 82 })
                foreach (var action in actions.Concat(extra))
                {
                    int repetitions = action == R.Talk ? 16 : 3;
                    for (int i = 0; i < repetitions; i++)
                    {
                        bag = new Inventory();
                        p.visit = default;
                        p.consent = p.group = p.proposed = 0;
                        p.accepted = p.objectives = p.completed = i == 0 ? 0 : NpcCatalog.QuestMask;
                        var state = new NpcRelationshipState
                        {
                            affection = level, trust = Math.Max(0, level), respect = Math.Max(0, level),
                            met = i > 0, interest = 60,
                            stage = level <= 0 ? Courtship.Acquaintance :
                                i < 5 && action == R.Talk ? Courtship.Friendship : (i % 3) switch
                                {
                                    0 => Courtship.Flirting, 1 => Courtship.Attraction, _ => Courtship.Dating
                                }
                        };
                        if (action == R.Talk)
                        {
                            if (i < 4) p.accepted = p.objectives = p.completed = 0;
                            if (i >= 8 && i < 12) state.jealousy = 22;
                            if (i >= 12) state.friendsOnly = true;
                        }
                        if (i == 1 && action == R.Deliver) state.promiseDue = sim.Day + 1;
                        if (i == 2 && action == R.Amends) { state.grievances = 1; state.lastApology = sim.Day; }
                        if (i != 0)
                        {
                            var offer = NpcGoods.Bundle(kind, state.Price, true);
                            foreach (var item in new[] { NpcGoods.Supply(kind), ResidentProfile.For(kind).Gift,
                                offer.Cost, ItemId.ReedFiber, ItemId.BerryCluster, ItemId.GrainBundle })
                                bag.Add(new ItemStack(item, 4));
                        }
                        // Exercise a missing bench, an invalid repair, then a real repair.
                        if (action == R.Mend)
                        {
                            world.SetBlock(Offset(center, 2, 0, 0), i == 0 ? B.Air : B.MendBench);
                            if (i == 2)
                            {
                                bag.SetSlot(0, new ItemStack(ItemId.FlintSickle, 1).WithDurability(1));
                                bag.SetSlot(1, new ItemStack(ItemId.FlintyShingle, 1));
                            }
                        }
                        p.relationships[kind.ProfileIndex()] = state;
                        var result = sim.Request(Visitor(), 1, action);
                        if (action == R.Mend && level == 0)
                        {
                            if (i == 0) Assert.That(result.Text, Does.Contain("Mend Bench"));
                            Assert.That(result.Accepted, Is.EqualTo(i == 2), result.Text);
                        }
                        Assert.That(result.Spoken, Does.Not.Contain("\n"), $"{kind} {action}");
                        Assert.That(result.Text.Length, Is.LessThanOrEqualTo(NpcResult.MaxText), $"{kind} {action} · {result.Text}");
                        string words = result.Spoken.Trim();
                        var path = NpcWorldPresenter.RecordingPath(kind, words);
                        if (!heard.Add(path)) continue;
                        var expression = NpcMood.Calm;
                        string gesture = "";
                        if (!NpcWorldPresenter.TryDirection(path, ref expression, ref gesture))
                            missing.Add($"{kind} {action} · {words}");
                    }
                }
                Assert.That(heard.Count - count, Is.GreaterThan(35), kind.ToString());
            }
            Assert.That(missing, Is.Empty, string.Join("\n", missing));
        }

        void NextDay()
        {
            // Deadlines only run while their player is in the world.
            int before = sim.Day;
            // Keep the cast on their marks, as Visit does.
            var present = new[] { new NpcPlayer(Key, center, bag) };
            foreach (var a in sim.Actors) a.nextDecision = tick + 100;
            sim.Advance(tick += 20, .8f, present);
            sim.Advance(tick += 20, .25f, present);
            Assert.That(sim.Day, Is.EqualTo(before + 1));
        }

        NpcPlayer Visitor(bool adult = true) => new(Key, center, bag, 0, moving: true, adult: adult);
        NpcProfile Journal => sim.Profile(Key);
        NpcRelationshipState State(K kind) => Journal.Feelings(kind);
        static string Id(K kind) => NpcCatalog.Get(kind).Id;
        static string Name(ItemId id) => ItemRegistry.Default.Get(id).Name;

        void Reload()
        {
            var save = sim.Save();
            Assert.That(save.IsValid(world.Bounds), Is.True);
            sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(1, 1, 1), lights, save);
        }

        void Visit(Pathway path, K kind, R action, string label, bool accept = true)
        {
            var actor = sim.Actors.Single(a => a.kind == kind);
            // Keep the cast on their marks. Record the same adult observer
            // that a solo world must supply before any private interaction.
            foreach (var a in sim.Actors) a.nextDecision = tick + 100;
            sim.Advance(tick += 20, sim.Save().phase, new[] { Visitor() });
            var result = sim.Request(Visitor(), actor.id, action);
            Assert.That(result.Accepted, Is.EqualTo(accept), $"{kind} {path.title} {label} on {sim.Day}. {result.Text}");
            var s = State(kind);
            Assert.That(Journal.RelationshipsValid(sim.Day), Is.True, $"{kind} {action}");
            Assert.That(result.Text, Is.Not.Null.And.Not.Empty);
            path.steps.Add(new Reading
            {
                id = Id(kind), day = sim.Day + 1, action = label, accepted = result.Accepted,
                caption = result.Spoken, standing = s.Description, mood = s.mood.ToString(),
                arrangement = s.agreement == Agreement.None ? s.stage.ToString() : s.agreement.ToString(),
                offer = s.Standing == Bond.Hostile ? "No optional trades" : NpcGoods.Offer(kind, Journal)
            });
        }

        static Pathway Begin(Collection index, K kind, string title, string intro)
        {
            var path = new Pathway { resident = Id(kind), title = title, intro = intro };
            index.paths.Add(path);
            return path;
        }

        void FirstVisits(Collection index, K kind)
        {
            Scene(kind);
            var path = Begin(index, kind, "A first visit", "Meet a resident and bring something they like. Try the same gift twice before the end of the day.");
            var gift = ResidentProfile.For(kind).Gift;
            bag.Add(new ItemStack(gift, 3));
            Visit(path, kind, R.Talk, "Say hello");
            Visit(path, kind, R.Talk, "Talk again");
            Assert.That(State(kind).affection, Is.Zero);
            Visit(path, kind, R.Quest, "Ask about work");
            Visit(path, kind, R.Remember, "Remember a detail");
            Visit(path, kind, R.Gift, "Give a gift · " + Name(gift));
            int affection = State(kind).affection;
            Reload();
            Visit(path, kind, R.Gift, "Offer the same gift after a reload", false);
            Assert.That(bag.CountOf(gift), Is.EqualTo(2));
            Assert.That(State(kind).affection, Is.EqualTo(affection));
            NextDay();
            Visit(path, kind, R.Appreciate, "Thank them the next morning");
            Visit(path, kind, R.Gift, "Offer a new gift");
            Assert.That(State(kind).affection, Is.GreaterThan(affection));
        }

        void EarnTrust(Collection index, K kind)
        {
            Scene(kind);
            var path = Begin(index, kind, "Keep a promise", "A delivery every day, a little help and a few thoughtful gifts. Watch the relationship and the trade change.");
            var supply = NpcGoods.Supply(kind);
            var gift = ResidentProfile.For(kind).Gift;
            bag.Add(new ItemStack(supply, 12));
            bag.Add(new ItemStack(gift, 6));
            Visit(path, kind, R.Talk, "Introduce yourself");
            for (int day = 0; day < 5; day++)
            {
                if (day != 0) NextDay();
                Visit(path, kind, R.Promise, "Promise a delivery");
                Visit(path, kind, R.Deliver, "Deliver · " + Name(supply));
                Visit(path, kind, R.OfferHelp, "Help with work · " + Name(supply));
                Visit(path, kind, R.Gift, "A small gift · " + Name(gift));
                if (day == 1) Visit(path, kind, R.Confide, "Ask for a personal story");
            }
            Assert.That(State(kind).Standing, Is.EqualTo(Bond.Trusted));
            string offer = NpcGoods.Offer(kind, Journal);
            Visit(path, kind, R.Confide, "Check in with a trusted friend");
            var reward = bag.CountOf(ItemId.TrailRation);
            Reload();
            Assert.That(NpcGoods.Offer(kind, Journal), Is.EqualTo(offer));
            Visit(path, kind, R.Confide, "Talk again after a reload");
            Assert.That(bag.CountOf(ItemId.TrailRation), Is.EqualTo(reward));
            Assert.That(sim.Profile("someone_else").Feelings(kind).Standing, Is.EqualTo(Bond.Neutral));
        }

        void Repair(Collection index, K kind)
        {
            Scene(kind);
            var path = Begin(index, kind, "Make amends", "Miss three deadlines. The resident can refuse a trade, but still accepts help and will hear an apology.");
            bag.Add(new ItemStack(ItemId.ReedFiber, 6));
            Visit(path, kind, R.Talk, "Say hello");
            for (int i = 0; i < 3; i++)
            {
                if (i != 0) NextDay();
                Visit(path, kind, R.Promise, "Offer to bring supplies");
                NextDay(); NextDay(); NextDay();
                Visit(path, kind, R.Talk, "Return after the deadline");
            }
            Reload();
            Assert.That(State(kind).Standing, Is.EqualTo(Bond.Hostile));
            Visit(path, kind, R.Trade, "Ask for a trade", false);
            Visit(path, kind, R.GiveSpace, "Give them some space");
            Visit(path, kind, R.Quest, "Ask about the essential task");
            Reload();
            Assert.That(State(kind).givingSpace, Is.True);
            for (int i = 0; i < 3; i++)
            {
                NextDay();
                Assert.That(State(kind).RespectedSpace, Is.True);
                Visit(path, kind, R.Apologize, "Apologize");
                Visit(path, kind, R.Amends, "Help with a repair");
            }
            Reload();
            Assert.That(State(kind).grievances, Is.Zero);
            Assert.That(State(kind).Standing, Is.AtLeast(Bond.Neutral));
            Visit(path, kind, R.Talk, "Visit after making amends");
        }

        // A save after the personal quests is the starting point for these
        // examples. The preceding examples earn a close friendship from zero.
        void Established(params K[] kinds)
        {
            Scene(kinds);
            foreach (var actor in sim.Actors)
            {
                var s = State(actor.kind);
                s.met = true;
                s.trust = 72; s.affection = 64; s.respect = 50;
                s.stage = Courtship.Friendship;
                Journal.accepted |= 1 << (int)ResidentProfile.For(actor.kind).Quest;
            }
            if (kinds.Contains(K.Clara) && kinds.Contains(K.Della))
                Journal.accepted |= 1 << (int)NpcQuest.Lanterns;
            Journal.completed = Journal.objectives = Journal.accepted;
            Reload();
        }

        void CourtshipPath(Collection index, K kind)
        {
            bool pair = kind is K.Della or K.Clara;
            var other = kind == K.Clara ? K.Della : K.Clara;
            Established(pair ? new[] { kind, other } : new[] { kind });
            var path = Begin(index, kind, pair ? "Three voices" : "Time together",
                "Eligible solo story after the personal quests. " + (pair
                    ? "Clara and Della are life partners. Both take part in every decision."
                    : "From close friends to a partnership, then back to friendship."));
            Assert.That(sim.Request(Visitor(false), 1, R.Attraction).Accepted, Is.False);
            Visit(path, kind, R.Attraction, "Express an interest");
            if (pair) Visit(path, other, R.Attraction, "Talk to " + other);
            NextDay();
            Visit(path, kind, R.Flirt, "Flirt");
            if (pair) Visit(path, other, R.Flirt, "Flirt with " + other);
            NextDay();
            Visit(path, kind, R.Date, "Ask for a date");
            if (pair) Assert.That(State(other).stage, Is.EqualTo(Courtship.Dating));
            float time = kind switch
            {
                K.Nell or K.Ben => .5f,
                K.Kate or K.Mara => .8f,
                _ => .25f
            };
            sim.Storm = kind == K.Owen;
            sim.Advance(tick += 20, time, Array.Empty<NpcPlayer>());
            Visit(path, kind, R.Outing, ResidentProfile.For(kind).Experience);
            Assert.That(State(kind).experiences, Is.Zero);
            Visit(path, kind, R.JoinVisit, Journal.visit.Moment);
            Assert.That(State(kind).experiences, Is.EqualTo(1));
            Assert.That(Journal.visit.Active, Is.False);
            if (pair)
            {
                Visit(path, kind, R.Exclusive, "Ask about exclusivity", false);
                Visit(path, kind, R.ProposeGroup, "Discuss the group");
                Visit(path, kind, R.Consent, "Hear from " + kind);
                Assert.That(Journal.group, Is.Zero);
                Reload();
                Visit(path, other, R.Consent, "Hear from " + other);
                NextDay();
                Visit(path, kind, R.Celebrate, "Celebrate together");
                Visit(path, kind, R.JoinVisit, Journal.visit.Moment);
                Assert.That(State(other).experiences, Is.EqualTo(2));
            }
            else
            {
                Visit(path, kind, R.Exclusive, "Agree to be exclusive");
                if (ResidentProfile.For(kind).Accepts.HasFlag(Arrangement.Open))
                    Visit(path, kind, R.Open, "Agree to an open relationship");
            }
            Reload();
            Assert.That(State(kind).stage, Is.EqualTo(Courtship.Partnership));
            int trust = State(kind).trust;
            Visit(path, kind, R.Leave, "Return to friendship");
            Assert.That(State(kind).trust, Is.EqualTo(trust));
            Assert.That(State(kind).stage, Is.EqualTo(Courtship.Friendship));
            Assert.That(Journal.group, Is.Zero);
            if (pair) Assert.That(State(other).stage, Is.EqualTo(Courtship.Friendship));
        }

        void SharedPath(Collection index)
        {
            Established(K.Kate, K.Mara, K.Ben);
            var path=Begin(index, K.Kate, "Changing the invitation",
                "Three close friends are dating the same eligible solo player. Changing an invitation means asking everyone again.");
            foreach (var actor in sim.Actors)
            {
                State(actor.kind).stage = Courtship.Dating;
                State(actor.kind).interest = 60;
            }
            Visit(path, K.Kate, R.ProposeGroup, "Ask Kate about a group");
            Visit(path, K.Mara, R.ProposeGroup, "Ask Mara");
            Visit(path, K.Kate, R.Consent, "Kate agrees to this group");
            Visit(path, K.Ben, R.ProposeGroup, "Add Ben to the invitation");
            Assert.That(Journal.consent, Is.Zero);
            foreach (K k in new[] { K.Mara, K.Ben, K.Kate })
            {
                Assert.That(Journal.group, Is.Zero);
                Visit(path, k, R.Consent, "Check with " + k);
            }
            Reload();
            bag.Add(new ItemStack(ItemId.Flatbread, 1));
            foreach (var action in new[] { R.Meal, R.Walk, R.Garden, R.Celebrate, R.Excursion })
            {
                NextDay();
                Visit(path, K.Kate, action, "Share an activity · " + action);
                Assert.That(sim.Actors.All(a => a.activity == action && a.activityUntil > tick), Is.True);
                Visit(path, K.Kate, R.JoinVisit, Journal.visit.Moment);
            }
            Assert.That(State(K.Ben).experiences, Is.EqualTo(5));
            Assert.That(bag.CountOf(ItemId.Flatbread), Is.Zero);
            Visit(path, K.Ben, R.Leave, "Ben leaves the group");
            Assert.That(State(K.Kate).agreement, Is.EqualTo(Agreement.Group));
            Visit(path, K.Mara, R.Leave, "Mara leaves the group");
            Assert.That(Journal.group, Is.Zero);
            Reload();
        }

        void Disclosure(Collection index, bool open)
        {
            Established(K.Nell, K.Iri);
            var path = Begin(index, K.Nell, open ? "An open agreement" : "A broken agreement",
                "An established couple and a second relationship. No information travels between residents until the player shares it.");
            var nell = State(K.Nell);
            nell.stage = Courtship.Dating;
            nell.interest = 50;
            Visit(path, K.Nell, open ? R.Open : R.Exclusive, open ? "Agree to see other people" : "Promise exclusivity");
            int trust = nell.trust;
            // The second relationship started out of sight.
            State(K.Iri).stage = Courtship.Dating;
            State(K.Iri).interest = 50;
            Assert.That(nell.jealousy, Is.Zero);
            Visit(path, K.Nell, R.Disclose, "Tell Nell about Iri");
            Assert.That(nell.trust < trust, Is.EqualTo(!open));
            Assert.That(nell.jealousy > 0, Is.EqualTo(!open));
            if (!open)
            {
                Visit(path, K.Nell, R.Reassure, "Offer reassurance");
                Assert.That(nell.grievances, Is.Positive);
                Visit(path, K.Nell, R.Apologize, "Acknowledge the broken promise");
                bag.Add(new ItemStack(ItemId.ReedFiber, 1));
                Visit(path, K.Nell, R.Amends, "Mend a lamp binding");
            }
            Reload();
            Assert.That(State(K.Nell).grievances, Is.Zero);
        }

        [Serializable]
        sealed class PlantTrial
        {
            public string id, water, floor, alternate, product, stock, tool;
            public int minDepth, maxDepth, minLight, maxLight, interval, stages, yield, starts;
            public bool floats, regrows;
            public List<int> lightAtDepth = new();
        }

        void Cultivate(Collection index, GardenDefinition d)
        {
            Scene(K.Tess);
            var floor = new BlockPosition(center.X + 1, 0, center.Z);
            var salt = d.Group == GardenGroup.Brine;
            var liquid = salt ? B.Brine : B.Freshwater;
            var test = new PlantTrial
            {
                id = d.Stock.Value, stock = Name(d.Stock), product = Name(d.Product),
                water = d.Group.ToString(), minDepth = d.MinDepth, maxDepth = d.MaxDepth,
                floor = B.Default.Get(d.Anchor).Name, alternate = d.Alternate == B.Air ? "" : B.Default.Get(d.Alternate).Name,
                minLight = d.MinLight, maxLight = d.MaxLight, tool = d.Tool.ToString(),
                interval = FarmingService.GrowthIntervalTicks / WorldConstants.TicksPerSecond,
                stages = GardenCatalog.Mature
            };
            world.SetBlock(floor, d.Anchor);
            // Capture the game result for each water, depth and light combination.
            // Include the dry and too-deep extremes so players can try both.
            foreach (var water in new[] { B.Freshwater, B.Brine })
            for (int depth = 0; depth <= GardenCatalog.MaxDepth + 1; depth++)
            {
                for (int h = 1; h <= GardenCatalog.MaxDepth + 1; h++)
                    world.SetBlock(GardenCatalog.Up(floor, h), h <= depth ? water : B.Air);
                int mask = 0;
                for (int light = 0; light <= 15; light++)
                {
                    bool suitable = GardenCatalog.Suitable(world, floor, d, light);
                    bool within = water == liquid && depth >= d.MinDepth && depth <= d.MaxDepth &&
                        light >= d.MinLight && light <= d.MaxLight;
                    Assert.That(suitable, Is.EqualTo(within), d.Kind.ToString());
                    if (suitable) mask |= 1 << light;
                }
                test.lightAtDepth.Add(mask);
            }
            for (int h = 1; h <= GardenCatalog.MaxDepth + 1; h++)
                world.SetBlock(GardenCatalog.Up(floor, h), h <= d.MinDepth ? liquid : B.Air);
            lights.Level = d.MinLight;
            bag.SetSlot(0, new ItemStack(d.Stock, 1));
            var planting = sim.Tend(Visitor(), floor);
            Assert.That(planting.Accepted, Is.True, $"{d.Kind} {planting.Text}");
            bag.SetSlot(0, new ItemStack(ItemId.GardenCompost, test.stages));
            for (int stage = 1; stage <= test.stages; stage++)
            {
                Assert.That(sim.Tend(Visitor(), floor).Accepted, Is.True);
                Reload();
                sim.Advance(stage * FarmingService.GrowthIntervalTicks, .25f, Array.Empty<NpcPlayer>());
                Assert.That(sim.Gardens.Single().stage, Is.EqualTo(stage));
            }
            if (d.Tool != HarvestToolKind.Hand)
                bag.SetSlot(0, ItemRegistry.Default.CreateItemStack(d.Tool == HarvestToolKind.Sickle ? ItemId.FlintSickle : ItemId.FlintSpade));
            int atSurface = 0;
            sim.Drop += (_, stack, p) =>
            {
                Assert.That(stack.ItemId, Is.EqualTo(d.Product));
                Assert.That(p, Is.EqualTo(GardenCatalog.Up(floor, d.MinDepth + 1)));
                atSurface += stack.Count;
            };
            Assert.That(sim.Tend(Visitor(), floor).Accepted, Is.True);
            test.floats = atSurface != 0;
            test.yield = bag.CountOf(d.Product) + atSurface;
            test.starts = bag.CountOf(d.Stock);
            test.regrows = sim.HasBed(floor);
            Assert.That(test.regrows, Is.EqualTo(d.Regrows));
            Assert.That(test.yield, Is.Positive);
            Assert.That(test.starts, Is.Positive);
            Assert.That(test.floats, Is.EqualTo(d.Kind == GardenKind.CrownBladderweed));
            for (int i = 1; i <= d.MinDepth; i++)
                Assert.That(world.GetBlock(GardenCatalog.Up(floor, i)), Is.EqualTo(liquid));
            index.plants.Add(test);
        }

        void LightTrials(Collection index, K kind)
        {
            for (int layout = 0; layout < 2; layout++)
            {
                Scene(kind);
                if (layout == 1)
                {
                    // A bright open plain still permits flight. Here the traveler
                    // occupies the only exit and the ceiling blocks vertical escape.
                    // A glider needs one clear side on both ends of its wingspan.
                    int end = kind.Motion() == NpcMotion.Glide ? 3 : 2;
                    for (int dx = 1; dx <= end; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    for (int y = 0; y <= 2; y++)
                        if (dz != 0 || dx == end || y == 2)
                            world.SetBlock(Offset(center, dx, y, dz), B.Graystone, false);
                }
                var initial = sim.Save();
                var visitors = new[] { Visitor() };
                for (int level = 0; level <= 15; level++)
                {
                    sim = new NpcSimulation(world, B.Default, sites, new BlockPosition(1, 1, 1), lights, initial);
                    var actor = sim.Actors.Single();
                    var trial = new Encounter { id = Id(kind), habitat = NpcCatalog.Get(kind).Habitat,
                        light = level, motion = kind.Motion().ToString(), hasRefuge = layout == 0 };
                    float damage = 0;
                    sim.Damage += (_, amount) => damage += amount;
                    lights.Shade = trial.hasRefuge;
                    lights.Level = 0;
                    // Start with a pending warning to exercise interruption, even
                    // when the darkness appears to be on the other side of a pool.
                    actor.nextCall = 100000;
                    for (int i = 0; i <= 52; i += NpcSimulation.Period)
                    {
                        if (i == NpcSimulation.Period) lights.Level = level;
                        sim.Advance(i, .8f, visitors);
                        Assert.That(actor.hp, Is.EqualTo(NpcCatalog.Get(kind).Health));
                        trial.frames.Add(new Frame { tick=i, action=actor.action.ToString(), light=lights.LightAt(actor.Feet),
                            x=actor.x-center.X,z=actor.z-center.Z,height=actor.y-center.Y });
                        if (i == 0) Assert.That(actor.action, Is.EqualTo(NpcAction.Telegraph),kind.ToString());
                        if (level >= 5 && i > 0) Assert.That(actor.warningEnd, Is.Zero,kind.ToString());
                        if (i == NpcSimulation.Period && level >= 6)
                            Assert.That(actor.action, Is.EqualTo(NpcAction.Recoil));
                        if (i > 0 && level == 5) Assert.That(actor.action, Is.EqualTo(NpcAction.Hesitate));
                    }
                    if (level <= 4)
                        Assert.That(trial.frames.Any(f=>f.action == "Strike"), Is.True,kind.ToString());
                    else Assert.That(damage, Is.Zero,kind.ToString());
                    if (level >= 6)
                    {
                        if (trial.hasRefuge) Assert.That(lights.LightAt(actor.Feet), Is.AtMost(4),kind.ToString());
                        else Assert.That(actor.action, Is.EqualTo(NpcAction.Cower),kind.ToString());
                    }
                    index.encounters.Add(trial);
                }
            }
        }

        [Test]
        public void CaptureRealRequestsAndLightResponsesForTheOfflineReview()
        {
            var results = new Collection();
            foreach (var kind in NpcCatalog.Residents)
            {
                FirstVisits(results, kind);
                EarnTrust(results, kind);
                Repair(results, kind);
                CourtshipPath(results, kind);
            }
            SharedPath(results);
            Disclosure(results, false);
            Disclosure(results, true);
            foreach (K kind in Enum.GetValues(typeof(K)))
                if (kind.Hostile()) LightTrials(results, kind);
            foreach (var plant in GardenCatalog.All)
                if (plant.Aquatic) Cultivate(results, plant);
            var folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../TestResults/Unity/FieldGuide"));
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Playtests.json"), JsonUtility.ToJson(results));
        }
    }
}
