using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;
using static Blockiverse.Npc.NpcQuestMarkers;
using static Blockiverse.Npc.NpcWhereabouts;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        // Numbers the spoken lines restate. NpcLinesNumberTests pins each one
        // to the word its recording says, so changing a value means rewording
        // (and re-recording) the line too.
        public const int LightPathCount = 3;
        public const int ForgeBricks = 4;
        public const int LightShards = 2;
        public const int ExpeditionTicks = 3 * 60 * WorldConstants.TicksPerSecond;

        public static string Objective(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => "At dusk or night, light three places along the camp path.",
            NpcQuest.Forge => "Bring four fired bricks to the ruined kiln yard. Restore the hearth there.",
            NpcQuest.Beneath => "Visit the ruined kiln yard, then the underground survey point.",
            NpcQuest.Home => "Befriend two tuftbacks with grain. Pair them at home and wait for a birth at dawn.",
            NpcQuest.Light => "Visit the kiln yard with a glass shard. Bring two glass shards and a lumen crystal to Clara.",
            NpcQuest.Rescue => "Light the three markers beside the kiln yard and meet the salvage crew there at night.",
            NpcQuest.EmptyTable => "Collect the marked pack beside the market road, then bring it to Mara.",
            NpcQuest.Windows => "Light all three marked windows and meet Owen at the inn after dark.",
            NpcQuest.Waterline => "Plant Brook Ribbon in the shallows, trim your own first crop and bring a clipping to Tess.",
            NpcQuest.Passage => "Mark the dry exit at the dock with a pole, then light three points along the bank.",
            NpcQuest.Lanterns => "Light the three garden markers at Mossroot, then meet Clara or Della there in the evening.",
            _ => throw new ArgumentOutOfRangeException(nameof(quest))
        };

        // Marker, Destination, HasLightPath, and MarkerLit live in NpcQuestMarkers.

        bool ThreeLights(BlockPosition center, NpcQuest quest)
        {
            int radius = quest == NpcQuest.Windows ? 0 : 1;
            for (int i = 0; i < LightPathCount; i++)
            {
                var at = NpcQuestMarkers.Marker(sites, center, quest, i);
                if (!MarkerLit(world, at, radius)) return false;
            }
            return true;
        }

        // Follow the actual worn stack in the same host transaction that
        // moved it. In particular, swapping two guards must not equip the other.
        public void MoveWornGuard(string key, int from, int to = -1)
        {
            if (!profiles.TryGetValue(key, out var profile) || profile.bodySlot < 0) return;
            if (profile.bodySlot == from) profile.bodySlot = to;
            else if (profile.bodySlot == to) profile.bodySlot = from;
            else return;
            ProfileChanged?.Invoke(key);
        }

        void Observe(NpcPlayer player, NpcProfile p)
        {
            ulong oldSeen = p.seen;
            int oldObjectives = p.objectives, oldProgress = p.trailProgress, oldSlot = p.bodySlot;
            if (p.bodySlot >= 0 && (player.Bag == null || p.bodySlot >= player.Bag.SlotCount ||
                FieldGear.GuardPercent(player.Bag.GetSlot(p.bodySlot).ItemId) == 0)) p.bodySlot = -1;
            foreach (var a in actors)
            {
                if (p.Knows(a.kind) || Distance2(a.Feet, player.Feet) > (a.kind.Named() ? 16 : 100)) continue;
                if (nav.Clear(Offset(player.Feet, 0, 1, 0), Offset(a.Feet, 0, 1, 0), true)) p.seen |= 1UL << (int)a.kind;
            }
            if (!world.CreationOptions.StoryEnabled)
            {
                if (oldSeen != p.seen || oldSlot != p.bodySlot) ProfileChanged?.Invoke(p.key);
                return;
            }
            if (Distance2(player.Feet, yard) <= 9 * 9)
            {
                if (p.Started(NpcQuest.Beneath)) p.trailProgress |= 1;
                if (p.Started(NpcQuest.Light) && player.Bag?.CountOf(ItemId.GlassShard) > 0) p.Mark(NpcQuest.Light);
                if (p.Started(NpcQuest.Rescue) && !p.Achieved(NpcQuest.Rescue) &&
                    WorldConstants.IsNight(phase) && ThreeLights(yard, NpcQuest.Rescue))
                {
                    foreach (var a in actors)
                        if (a.kind == NpcKind.Salvager && Distance2(player.Feet, a.Feet) <= 25)
                        {
                            p.Mark(NpcQuest.Rescue);
                            p.rescuedAt = now;
                            a.action = NpcAction.Celebrate;
                            a.nextMove = now + 40;
                            break;
                        }
                }
            }
            if ((p.trailProgress & 1) != 0 && cellar != default && Distance2(player.Feet, cellar) <= 16)
                p.Mark(NpcQuest.Beneath);
            if (p.Started(NpcQuest.Sundown) && !p.Achieved(NpcQuest.Sundown) &&
                (phase >= 0.46f || phase < 0.05f) && Distance2(player.Feet, camp) <= 100 && ThreeLights(camp, NpcQuest.Sundown))
                p.Mark(NpcQuest.Sundown);
            if (p.Started(NpcQuest.Lanterns) && !p.Achieved(NpcQuest.Lanterns) && AtGardenMeeting(player.Feet) &&
                ThreeLights(village, NpcQuest.Lanterns))
                p.Mark(NpcQuest.Lanterns);
            if (p.Started(NpcQuest.Windows) && !p.Achieved(NpcQuest.Windows) && AtLitInn(player.Feet)) p.Mark(NpcQuest.Windows);
            if (p.Started(NpcQuest.Passage) && !p.Achieved(NpcQuest.Passage) && (p.trailProgress & 2) != 0 &&
                Distance2(player.Feet, dock) <= 100 && ThreeLights(dock, NpcQuest.Passage)) p.Mark(NpcQuest.Passage);
            if (p.Started(NpcQuest.Waterline) && (p.gardenProgress & 6) == 6 &&
                player.Bag?.CountOf(ItemId.BrookRibbonReed) > 0) p.Mark(NpcQuest.Waterline);
            if (oldSeen != p.seen || oldObjectives != p.objectives || oldProgress != p.trailProgress || oldSlot != p.bodySlot)
                ProfileChanged?.Invoke(p.key);
        }

        public NpcResult Request(NpcPlayer player, int id, NpcRequest request)
        {
            if (player.Bag == null || !world.Contains(player.Feet) || request > NpcRequest.Last ||
                !profiles.TryGetValue(player.Key, out var p)) return NpcResult.No("Wait for the world to be ready.");
            if (!world.CreationOptions.StoryEnabled && request is NpcRequest.Restore or NpcRequest.Table
                or NpcRequest.MarkExit or NpcRequest.Everlight)
                return NpcResult.No("Stories are disabled in this world.");
            if (request == NpcRequest.CancelVisit && id == 0 && EligibleSolo(player) && p.visit.Active)
            {
                CancelVisit(p);
                ProfileChanged?.Invoke(p.key);
                return NpcResult.Yes("Visit canceled.");
            }
            if (request == NpcRequest.EquipGuard)
            {
                if (id < -1 || id >= player.Bag.SlotCount || (id >= 0 &&
                    (FieldGear.GuardPercent(player.Bag.GetSlot(id).ItemId) == 0 || player.Bag.GetSlot(id).Durability < 1)))
                    return NpcResult.No("Choose a guard in your pack.");
                p.bodySlot = id;
                ProfileChanged?.Invoke(p.key);
                return NpcResult.Yes(id < 0 ? "Guard removed." : "Guard equipped.");
            }
            if (request == NpcRequest.Table || request == NpcRequest.MarkExit)
            {
                bool recover = request == NpcRequest.Table;
                var at = recover ? pack : dock;
                var story = recover ? NpcQuest.EmptyTable : NpcQuest.Passage;
                if (!p.Started(story) || p.Achieved(story) || Distance2(player.Feet, at) > 9 ||
                    !nav.Walkable(at) || !nav.Clear(Offset(player.Feet, 0, 1, 0), at))
                    return NpcResult.No("Stand by the marked spot on dry ground.");
                if (recover) p.Mark(story);
                else
                {
                    if ((p.trailProgress & 2) != 0 || !player.Bag.Remove(ItemId.StoutPole, 1))
                        return NpcResult.No("One stout pole marks the exit.");
                    p.trailProgress |= 2;
                }
                ProfileChanged?.Invoke(p.key);
                return NpcResult.Yes(recover ? "Pack recovered. Take it to Mara." : "Dry exit marked.", !recover);
            }
            if (request == NpcRequest.Restore)
            {
                if (!p.Started(NpcQuest.Forge) || p.Achieved(NpcQuest.Forge) || Distance2(player.Feet, yard) > 36)
                    return NpcResult.No("Visit the ruined kiln yard with Bram’s task active.");
                if (player.Bag.CountOf(ItemId.FiredBrick) < ForgeBricks) return NpcResult.No("Bring four fired bricks.");
                var hearth = Offset(yard, 0, 0, -2);
                if (!world.Contains(hearth) || Distance2(player.Feet, hearth) > 9 ||
                    !nav.Clear(Offset(player.Feet, 0, 1, 0), hearth) ||
                    (world.GetBlock(hearth) != BlockRegistry.ClayKiln &&
                    (world.GetBlock(hearth) != BlockRegistry.Air || RestoreKiln == null || !RestoreKiln(player, hearth))))
                    return NpcResult.No("Move within three blocks of the old hearth and clear it.");
                player.Bag.Remove(ItemId.FiredBrick, ForgeBricks);
                p.Mark(NpcQuest.Forge);
                ProfileChanged?.Invoke(p.key);
                return NpcResult.Yes("Hearth restored. Return to Bram.", true);
            }
            foreach (var a in actors)
            {
                if (a.id != id || a.kind.Worker()) continue;
                var target = a.InteractionCell;
                if (!nav.CanInteract(player.Feet, target)) break;
                // Storms interrupt attention but also enable sheltered visits.
                // Only an actual threat prevents a new interaction.
                if (a.kind.Named() && request is not (NpcRequest.Dismiss or NpcRequest.CancelVisit or NpcRequest.CheckOut) &&
                    HostileInSight(a))
                    return NpcResult.No(NpcLines.Unavailable(a.kind), detail: "A hostile is nearby. Return when it is safe.");
                p.seen |= 1UL << (int)a.kind;
                if (request == NpcRequest.Strike)
                {
                    lightCache.Clear();
                    return Strike(a, player, p);
                }
                var result = a.kind.Animal() ? Care(a, player, p, request) : a.kind.Named() ?
                    Talk(a, player, p, request) : NpcResult.No("Keep your distance.");
                if (result.Accepted)
                {
                    if (a.action is not (NpcAction.Sit or NpcAction.Sleep)) a.furniture = 0;
                    if (a.kind.Named())
                    {
                        var feelings = p.Feelings(a.kind);
                        if (request is not (NpcRequest.GiveSpace or NpcRequest.Quest or NpcRequest.Together or
                            NpcRequest.Deliver or NpcRequest.Leave or NpcRequest.Friendly or NpcRequest.Dismiss))
                            feelings.givingSpace = false;
                        Reconsider(p, a.kind);
                    }
                    ProfileChanged?.Invoke(p.key);
                }
                return result;
            }
            return NpcResult.No("Move closer and keep a clear line of sight.");
        }

        static NpcResult ClaimStoryAward(NpcKind kind, NpcProfile p, Inventory bag)
        {
            if (kind != NpcKind.Nell || !p.AwardPending)
                return NpcResult.No(NpcLines.DoneAlready(kind), "No story reward is waiting.");
            if (!bag.TryAddAll(new ItemStack(ItemId.EverlightLantern, 1))) return NpcResult.No(NpcLines.RewardSpace(kind));
            p.everlightClaimed = true;
            return NpcResult.Yes(NpcLines.Celebration(kind), true, detail: "Received the Everlight Lantern.");
        }

        NpcResult Talk(NpcActor a, NpcPlayer player, NpcProfile p, NpcRequest request)
        {
            var state = p.Feelings(a.kind);
            var resident = ResidentProfile.For(a.kind);
            if (request == NpcRequest.Everlight) return ClaimStoryAward(a.kind, p, player.Bag);
            if (request == NpcRequest.Quest) return Quest(a.kind, p, resident.Quest, player);
            if (request == NpcRequest.Together && (a.kind == NpcKind.Della || a.kind == NpcKind.Clara))
                return Quest(a.kind, p, NpcQuest.Lanterns, player);
            // Returning the key is always allowed, even if Owen now refuses new bookings.
            if (a.kind == NpcKind.Owen && request == NpcRequest.CheckOut)
            {
                if (!p.stayingAtInn) return NpcResult.No("I’ve got your key here already.");
                p.stayingAtInn = false;
                return NpcResult.Yes("I’ll hang your key up. Safe travels, now.");
            }
            if (state.Standing == Bond.Hostile && request is NpcRequest.Trade or NpcRequest.Invite or
                NpcRequest.Mend or NpcRequest.Provisions or NpcRequest.Supper or NpcRequest.Meal or NpcRequest.RestAtInn or NpcRequest.Rumor)
                return NpcResult.No(NpcLines.Refuse(a.kind));
            if ((a.kind == NpcKind.Mara && request == NpcRequest.Supper) ||
                (a.kind == NpcKind.Owen && request == NpcRequest.Provisions))
                return Trade(a.kind, p, player.Bag, kitchen: true);
            if (a.kind == NpcKind.Mara && request == NpcRequest.Rumor)
            {
                // Name a place worth the walk: never a town, and never by raw id or coordinates (#69).
                var news = new System.Collections.Generic.List<WorldSites.Site>();
                foreach (var landmark in sites.Landmarks)
                    if (!landmark.IsTown && landmark.Id != WorldSites.SurveyCellar) news.Add(landmark);
                if (news.Count == 0) return NpcResult.No("Quiet night. No news yet.");
                var site = news[(day + (p.Done(NpcQuest.EmptyTable) ? 1 : 0)) % news.Count];
                return NpcResult.Yes("Check the route board. Someone’s been out exploring.",
                    detail: WorldSites.Describe(site.Id, player.Feet, site.Feet) + ".");
            }
            if (a.kind == NpcKind.Owen && request == NpcRequest.RestAtInn)
            {
                if (!p.Done(NpcQuest.Windows)) return NpcResult.No("Help me light the inn first.");
                if (!sites.TryInnBed(out var bed))
                    return NpcResult.No(NpcLines.Unavailable(a.kind), detail: "There’s no room ready at the inn.");
                bool upstairs = sites.PilotGuestBed(bed);
                if (!sites.TryInnSpawn(world, out _))
                    return upstairs
                        ? NpcResult.No(NpcLines.Unavailable(a.kind),
                            detail: "The upstairs guest bed needs both halves and room to stand beside it.")
                        : NpcResult.No("Check the bed by the back window. It needs a bedroll and room to stand.");
                if (ReservedInnBed(bed, p.key) || ResidentUsing(bed) || PlayerUsing?.Invoke(bed) == true)
                    return NpcResult.No(NpcLines.Unavailable(a.kind), detail: "The room is taken. Try again when the bed is free.");
                p.stayingAtInn = true;
                return upstairs
                    ? NpcResult.Yes(NpcLines.Musing(a.kind),
                        detail: "The upstairs guest room is yours. Respawn at Inn brings you back there while you’re checked in.")
                    : NpcResult.Yes("The room by the back window is yours. I’ll keep the lamp on.",
                        detail: "Respawn at Bedroll now favors the inn. Check out with Owen to change back.");
            }
            if (request == NpcRequest.Trade)
            {
                if (a.kind == NpcKind.Tess && (p.gardenProgress & 1) == 0)
                    return NpcResult.No("Find a natural bed at the landing first.");
                return Trade(a.kind, p, player.Bag);
            }
            if (request == NpcRequest.Mend && a.kind == NpcKind.Bram)
            {
                if (!a.workbench.Equipped() || !ReachableMendBench(a.Feet))
                    return NpcResult.No(NpcLines.Unavailable(a.kind), detail: "Meet Bram at a Mend Bench with room to stand beside it.");
                var repair = MendBenchRepair.TryRepair(ItemRegistry.Default, player.Bag, player.EquippedSlot, CraftingStation.MendBench);
                if (repair.Succeeded) state.Apply(a.kind, Deed.Craft, day);
                return repair.Succeeded ? NpcResult.Yes("Good as a new morning.", true) :
                    NpcResult.No("Select worn gear and bring its matching material.");
            }
            if (a.kind == NpcKind.Kate)
            {
                if (request == NpcRequest.Invite)
                {
                    // Standing has its own answer. The other causes share the recorded line.
                    if (state.Standing < Bond.Friendly) return NpcResult.No(NpcLines.TooSoon(a.kind));
                    if (a.restUntil > now || !string.IsNullOrEmpty(a.owner) || a.activityPlayer != null || p.expeditionDay == day)
                        return NpcResult.No("I go out with friends once a day. Let me get some rest first.");
                    a.owner = player.Key;
                    p.expeditionDay = day;
                    a.following = true;
                    // Zero persists a pending departure if saved before Patrol runs.
                    a.endTrip = 0;
                    a.restUntil = 0;
                    ChangeDuty(a, DutyReason.Escort, player.Feet);
                    return NpcResult.Yes(NpcLines.ExpeditionStart);
                }
                if (request == NpcRequest.Dismiss && a.owner == player.Key)
                {
                    EndEscort(a, DutyReason.Cancelled, recover: false);
                    return NpcResult.Yes("See you back on the road.");
                }
            }
            if (request != NpcRequest.Talk) return Social(a, player, p, request);
            state.met = true;
            a.action = NpcAction.Talk;
            a.facing = (byte)Facing(a.Feet, player.Feet);
            a.talkUntil = now + 60;
            a.talkingTo = player.Key;
            a.talkStarted = now;
            return Speak(a.kind, p, EligibleSolo(player));
        }

        public static string Thanks(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => "See those three lights? I can find my way back even in the rain now.",
            NpcQuest.Forge => "Hear that? Good draw. That hearth will outlast both of us.",
            NpcQuest.Beneath => "You made it all the way down! Here, mark the passage on my map.",
            NpcQuest.Home => "Look at those wobbly knees. Give the little one a moment to find its feet.",
            NpcQuest.Light => "Hold the glass up to the light. There, that little star is yours.",
            NpcQuest.Rescue => "I counted every one of them in. I’d trust you on my flank anytime.",
            NpcQuest.EmptyTable => "Lucky you found that pack. You’ve earned a seat at my table.",
            NpcQuest.Windows => "No one will miss the turn tonight. Come on in and get warm.",
            NpcQuest.Waterline => "A clean cut and the crown still growing. I’ll start a second bed with this.",
            NpcQuest.Passage => "There’s the way home, clear as day. Let’s get the ferry moving.",
            NpcQuest.Lanterns => "We met on this walk. Now every garden lantern carries a little of that evening.",
            _ => throw new ArgumentOutOfRangeException(nameof(quest))
        };

        public static ItemStack Reward(NpcQuest quest) => quest switch
        {
            NpcQuest.Sundown => new(ItemId.Glowwick, 6),
            NpcQuest.Forge => new(ItemId.BronzeBar, 2),
            NpcQuest.Beneath => new(ItemId.SparkFlare, 5),
            NpcQuest.Home => new(ItemId.GrainBundle, 5),
            NpcQuest.Light => new(ItemId.LumenLamp, 1),
            NpcQuest.Rescue => new(ItemId.FieldBandage, 4),
            NpcQuest.EmptyTable => new(ItemId.BerryCordial, 1),
            NpcQuest.Windows => new(ItemId.Bedroll, 1),
            NpcQuest.Waterline => new(ItemId.GardenKit, 1),
            NpcQuest.Passage => new ItemStack(ItemId.Lantern, 3).WithDurability(LanternFuel.StarterState),
            NpcQuest.Lanterns => new(ItemId.LumenLamp, 1),
            _ => throw new ArgumentOutOfRangeException(nameof(quest))
        };

        // The garden walk meets in the village during garden hours. Observe adds
        // the three lit markers; the hand-in deliberately does not recheck them.
        bool AtGardenMeeting(BlockPosition feet) => GardenHours(phase) && Distance2(feet, village) <= 144;

        // Owen's windows count only at night, near the inn, with all three lit.
        bool AtLitInn(BlockPosition feet) =>
            WorldConstants.IsNight(phase) && Distance2(feet, inn) <= 64 && ThreeLights(inn, NpcQuest.Windows);

        NpcResult Quest(NpcKind kind, NpcProfile p, NpcQuest quest, NpcPlayer player)
        {
            if (p.Done(quest)) return NpcResult.Yes(NpcLines.DoneAlready(kind));
            if (quest == NpcQuest.Lanterns && (!p.Done(NpcQuest.Home) || !p.Done(NpcQuest.Light)))
                return NpcResult.No("Help us both with our own work first.");
            string request = quest == NpcQuest.Lanterns
                ? "Light the garden path for us. We’ll meet you there this evening."
                : NpcLines.Quest(kind);
            if (!p.Started(quest))
            {
                p.accepted |= 1 << (int)quest;
                return NpcResult.Yes(request, detail: Objective(quest));
            }
            Observe(player, p);
            if (!p.Achieved(quest)) return NpcResult.No(request, detail: Objective(quest));
            if (quest == NpcQuest.Lanterns && !AtGardenMeeting(player.Feet))
                return NpcResult.No("Meet us in the village garden this evening.");
            if (quest == NpcQuest.Windows && !AtLitInn(player.Feet)) return NpcResult.No("Meet me at the lit inn after dark.");
            var staged = player.Bag.Copy();
            if (quest == NpcQuest.Waterline && !staged.Remove(ItemId.BrookRibbonReed, 1))
                return NpcResult.No("Bring a clipping from your Brook Ribbon bed.");
            if (quest == NpcQuest.Light && (!staged.Remove(ItemId.GlassShard, LightShards) || !staged.Remove(ItemId.LumenCrystal, 1)))
                return NpcResult.No("Bring two glass shards and a lumen crystal.");
            ItemStack gift = Reward(quest);
            // Lanterns carry individual charge, so allocate each one on the staged bag.
            int units = gift.ItemId == ItemId.Lantern ? gift.Count : 1;
            for (int i = 0; i < units; i++)
                if (!staged.TryAddAll(units > 1 ? gift.WithCount(1) : gift))
                    return NpcResult.No(NpcLines.RewardSpace(kind));
            player.Bag.RestoreFrom(staged);
            p.completed |= 1 << (int)quest;
            if (quest == NpcQuest.Lanterns)
            {
                p.Feelings(NpcKind.Clara).Apply(NpcKind.Clara, Deed.Lanterns, day);
                p.Feelings(NpcKind.Della).Apply(NpcKind.Della, Deed.Lanterns, day);
            }
            else p.Feelings(kind).Apply(kind, Deed.Quest, day);
            // The recording exporter excludes journal-only text under detail:.
            return NpcResult.Yes(Thanks(quest), true,
                detail: "Received " + gift.Count + " × " + ItemRegistry.Default.Get(gift.ItemId).Name + "." +
                    (p.AwardPending ? " Visit Nell for your story reward." : ""));
        }
    }
}
