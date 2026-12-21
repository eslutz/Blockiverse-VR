using System;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        static bool GardenHours(float time) => time >= .44f && time < .61f;
        static bool RestHours(float time) => time >= .62f || time < WorldConstants.DayStartNormalizedTime;
        // Allow time for the whole crossing. Begin the trip to the lodge
        // before dawn so Kate can meet Nell on the morning rounds.
        // The clock decides the road warden's alternate days, so the journal can
        // predict them from the world tick without the host's NPC day counter.
        static bool HarbourPatrol(bool harbour, long tick) =>
            harbour && (tick / WorldConstants.TicksPerDay & 1) == 1;

        // The town each resident works in and is known by. Some sleep elsewhere:
        // Iri rooms in Glassway. Small worlds have no harbour town.
        public static string HomeTown(NpcKind kind, bool harbour) => kind switch
        {
            NpcKind.Nell or NpcKind.Kate or NpcKind.Lamptender => WorldSites.Shelter,
            NpcKind.Della or NpcKind.Caretaker or NpcKind.Baker => WorldSites.Village,
            NpcKind.Tess or NpcKind.Ben or NpcKind.Pondkeeper => harbour ? WorldSites.Reedwater :
                kind == NpcKind.Ben ? WorldSites.Market : WorldSites.Village,
            NpcKind.Iri or NpcKind.Mason or NpcKind.Salvager or NpcKind.Archivist => WorldSites.Kiln,
            _ => WorldSites.Market
        };

        static int PatrolStop(float time) => time switch
        {
            < .12f => 0, < .23f => 1, < .40f => 2, < .52f => 1,
            < .65f => 0, < .76f => 1, < .87f => 2, < .95f => 1, _ => 0
        };

        // Beyond the replicated area the field journal can suggest a destination
        // without needing actor positions from the other side of the world.
        public static string DailySite(NpcKind kind, float time, bool harbour = false, long tick = 0) => kind switch
        {
            NpcKind.Nell => WorldSites.Shelter,
            NpcKind.Della => WorldSites.Village,
            NpcKind.Mara => WorldSites.Inn,
            NpcKind.Owen => time >= .1f && time < .21f ? WorldSites.Market : WorldSites.Inn,
            NpcKind.Ben => time < .31f || harbour && RestHours(time) ? WorldSites.Landing : WorldSites.Dock,
            NpcKind.Tess => WorldSites.Landing,
            NpcKind.Clara when GardenHours(time) => WorldSites.Village,
            NpcKind.Iri when !RestHours(time) => WorldSites.Kiln,
            NpcKind.Kate => PatrolStop(time) switch
            {
                0 => WorldSites.Shelter, 1 => HarbourPatrol(harbour, tick) ? WorldSites.Reedwater : WorldSites.Village,
                _ => WorldSites.Market
            },
            _ => WorldSites.Market
        };

        // Short-lived attention only. Never serialize a conversation lock or
        // send a second gameplay request just to keep a resident facing the player.
        int listener;
        long attentiveUntil;
        BlockPosition attention;

        public void ListenTo(int actorId, BlockPosition at)
        {
            listener = actorId;
            attention = at;
            attentiveUntil = now + 30;
        }

        void Routine(NpcActor a, bool near)
        {
            if (reservations.TryGetValue(a.intent, out int holder) && holder == a.id &&
                (now >= a.nextMove || a.activityPlayer != null || a.id == listener && now < attentiveUntil))
                reservations.Remove(a.intent);
            if (a.furniture != 0)
            {
                var p = RestPlace.At(a.Feet, a.furniture & 15);
                if (now >= a.nextMove || a.activityPlayer != null || a.id == listener && now < attentiveUntil ||
                    !Available(p, a.action == NpcAction.Sleep) ||
                    a.furniture >= 16 && (!world.Contains(RestPlace.At(a.Feet, a.furniture >> 4)) ||
                        !Furniture.IsSurface(world.GetBlock(RestPlace.At(a.Feet, a.furniture >> 4)))))
                {
                    a.furniture = 0;
                    a.nextMove = now;
                    a.action = NpcAction.Idle;
                }
                else return;
            }
            if (a.id == listener && now < attentiveUntil && Distance2(a.Feet, attention) <= 16)
            {
                a.action = NpcAction.Talk;
                RecordDuty(a, DutyReason.Conversation, attention);
                a.facing = (byte)Facing(a.Feet, attention, a.facing);
                return;
            }
            if (a.action == NpcAction.Talk && HoldConversation(a)) return;
            if (VisitRoutine(a, near)) return;
            if (a.kind == NpcKind.Kate && Patrol(a)) return;
            // Look toward a player digging or building nearby, between decisions too.
            if (a.action != NpcAction.Walk && a.furniture == 0) NoticeNoise(a);
            if (now < a.nextMove) return;
            bool evening = GardenHours(phase);
            bool rest = RestHours(phase);
            if (a.kind == NpcKind.Mara) rest = phase >= .02f && phase < .31f;
            if (a.kind == NpcKind.Owen) rest = phase < .1f;
            // Everyone but the road warden goes to their rest place in a storm,
            // so the shelter label always matches somewhere indoors.
            bool sheltering = Storm && a.kind != NpcKind.Kate;
            // Shelter indoors without going to bed: furniture still follows the clock.
            bool sleepHours = rest;
            if (sheltering)
            {
                rest = true;
                evening = false;
            }
            int turn = ((int)(phase * 48) + a.id) % 4;
            BlockPosition destination = a.Home;
            NpcAction atWork = NpcAction.Watch;
            switch (a.kind)
            {
                case NpcKind.Nell:
                    if (!rest) destination = Offset(camp, turn < 2 ? -1 : 1, 0, turn == 0 ? -1 : 2);
                    break;
                case NpcKind.Bram:
                    if (!rest && turn == 2) destination = Offset(market, -8, 0, 0);
                    break;
                case NpcKind.Iri:
                    destination = rest ? Offset(market, 0, 0, -10) : Offset(yard, turn - 2, 0, 1);
                    break;
                case NpcKind.Clara:
                    if (evening) destination = Offset(village, 1, 0, 3);
                    else if (!rest && turn == 3) destination = Offset(market, 7, 0, -1);
                    break;
                case NpcKind.Della:
                    if (evening) destination = Offset(village, -1, 0, 3);
                    else if (!rest) destination = Offset(village, turn < 2 ? -5 : 5, 0, 0);
                    else destination = Offset(village, -6, 0, 6);
                    break;
                case NpcKind.Kate:
                    // The road warden walks out to the harbour on alternate days.
                    destination = PatrolStop(phase) switch
                    {
                        0 => camp, 1 => HarbourPatrol(harbour, now) ? reedwater : village, 2 => market, _ => Offset(market, 0, 0, 5)
                    };
                    atWork = NpcAction.Guard;
                    break;
                case NpcKind.Mara:
                    destination = Offset(inn, rest ? 1 : turn < 2 ? -1 : 1, 0, rest ? 6 : 3 + turn % 2);
                    break;
                case NpcKind.Owen:
                    destination = Storm ? Offset(inn, -1, 0, 6) :
                        phase >= .1f && phase < .21f ? Offset(market, -5, 0, 1) :
                        evening ? Offset(inn, -1, 0, 0) : Offset(inn, -1, 0, rest ? 4 : 5);
                    break;
                case NpcKind.Tess:
                    destination = rest ? harbour ? Offset(reedwater, -6, 0, 3) : Offset(village, 6, 0, -5) :
                        Offset(landing, turn - 1, 0, 0);
                    break;
                case NpcKind.Ben:
                    destination = rest ? harbour ? Offset(reedwater, -5, 0, -3) : Offset(market, 10, 0, -9) :
                        phase < .31f ? Offset(landing, 2, 0, -1) : Offset(dock, -turn % 2, 0, turn - 1);
                    break;
            }

            if (Threatened(a))
            {
                destination = NearestSafe(a.Feet);
                atWork = NpcAction.Warn;
                RecordDuty(a, DutyReason.Threat, destination);
            }
            if (atWork != NpcAction.Warn)
            {
                if (!rest && a.kind == NpcKind.Nell && GreetKate(a)) return;
                var request = new DutyRequest(this, a, sleepHours, evening, destination);
                if (request.Resolve()) return;
                RecordDuty(a, sheltering ? DutyReason.WeatherShelter : rest ? DutyReason.Evening : DutyReason.Routine, destination);
            }
            if (a.kind.Worker())
            {
                WorkShift(a, near, atWork == NpcAction.Warn, destination);
                return;
            }
            // Offscreen schedule catch-up never moves a person into or out of view.
            if (!near && !NearAny(destination, NpcCatalog.UnseenRadius) && Distance2(a.Feet, destination) > 9)
                Relocate(a, destination, 3);
            if (Distance2(a.Feet, destination) > 0)
            {
                if (a.kind.Named() && atWork != NpcAction.Warn && Distance2(a.Feet, destination) > 4 &&
                    Commute(a, destination)) return;
                var next = a.kind.Named() ? RoadWaypoint(a.Feet, destination) : destination;
                if (Move(a, next, NpcAction.Walk, 10, urgent: atWork == NpcAction.Warn)) return;
                if (a.stuck > 3 && nav.FindFloor(destination, 3, out var detour, occupied))
                    Move(a, detour, NpcAction.Walk, 12);
            }
            if (!rest && atWork != NpcAction.Warn && a.kind != NpcKind.Kate)
            {
                if (Greet(a)) return;
                // The evening couple keeps its own conversation below.
                if (!(evening && Partners(a.kind)) && Pastime(a, destination)) return;
            }
            a.action = rest && a.kind != NpcKind.Kate && atWork != NpcAction.Warn ? NpcAction.Rest : atWork;
            a.facing = (byte)Facing(a.Feet, destination, (a.id + turn) % 8);
            if (evening && atWork != NpcAction.Warn && Partners(a.kind))
            {
                foreach (var other in actors)
                {
                    if (a == other || (other.kind != NpcKind.Clara && other.kind != NpcKind.Della) ||
                        Distance2(a.Feet, other.Feet) > 9) continue;
                    a.facing = (byte)Facing(a.Feet, other.Feet);
                    a.action = NpcAction.Talk;
                    break;
                }
            }
            a.nextMove = now + (searchRefused ? Period : 20 + a.id % 12);
            searchRefused = false;
        }

        // A short local search cannot see a distant bridge around a bend. Aim a
        // few steps ahead along the seeded trail. Each step still checks live blocks.
        BlockPosition RoadWaypoint(BlockPosition feet, BlockPosition destination)
        {
            // When leaving the underground survey room, first clear the
            // staircase. A horizontal target at the surface points into rock.
            if (feet.Y < yard.Y && destination.Y >= yard.Y && cellar != default &&
                Distance2(feet, cellar) <= 100 && sites.TryFind(WorldSites.SurveyCellar, out _))
                return Offset(yard, 4, 0, 6);
            if (Distance2(feet, destination) < 100 ||
                Distance2(destination, market) <= 16 * 16 && Distance2(feet, market) <= 16 * 16)
                return destination;
            var aim = destination;
            if (destination == camp && Distance2(feet, market) < Distance2(feet, village)) aim = village;
            int best = 24 * 24;
            var result = destination;
            for (int j = 0; j < sites.Trails.Count; j++)
            {
                var path = sites.Trails[j];
                int last = path.Length - 1;
                int end = Distance2(path[0], aim) < Distance2(path[last], aim) ? 0 : last;
                if (Distance2(path[end], aim) > 16 * 16 || Distance2(path[end], feet) < 36) continue;
                int direction = end == 0 ? -1 : 1;
                for (int i = last - end; i != end; i += direction)
                {
                    int distance = Distance2(path[i], feet);
                    if (distance > best) continue;
                    int advance = distance == 0 && !occupied.Contains(path[i + direction]) ? 1 :
                        Math.Min(4, Math.Abs(i - end));
                    var point = path[i + advance * direction];
                    if (!nav.Walkable(point)) continue;
                    best = distance;
                    result = point;
                }
            }
            return result;
        }

        // Release builds have no attention RPC. A resident who was just spoken to
        // keeps facing that player while they stay within reach in clear view,
        // up to a minute, and lets go at once for a threat or a storm.
        const int ConversationCap = 1200;

        bool HoldConversation(NpcActor a)
        {
            if (a.talkUntil > now) return true;
            if (a.talkingTo == null || now - a.talkStarted > ConversationCap || Storm && a.kind != NpcKind.Kate ||
                Threatened(a) || !FindPlayer(a.talkingTo, out var player) ||
                !NpcReach.Within(player.Feet, a.InteractionCell) ||
                !nav.Clear(Offset(player.Feet, 0, 1, 0), Offset(a.InteractionCell, 0, 1, 0)))
            {
                a.talkingTo = null;
                return false;
            }
            a.facing = (byte)Facing(a.Feet, player.Feet, a.facing);
            return true;
        }

        // A hostile in clear view nearby. Kate handles threats with her patrol instead.
        bool Threatened(NpcActor a)
        {
            if (a.kind == NpcKind.Kate) return false;
            foreach (var other in actors)
                if (other.kind.Hostile() && !other.fleeing && Distance2(other.Feet, a.Feet) < 64 &&
                    nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(other.Feet, 0, 1, 0))) return true;
            return false;
        }

        BlockPosition NearestSafe(BlockPosition feet)
        {
            BlockPosition safe = Distance2(feet, village) <= Distance2(feet, market) ? village : market;
            return Distance2(feet, safe) <= Distance2(feet, camp) ? safe : camp;
        }

        bool Patrol(NpcActor a)
        {
            if (a.restUntil > now)
            {
                a.action = NpcAction.Recover;
                return true;
            }
            bool accompanying = !string.IsNullOrEmpty(a.owner);
            NpcPlayer player = default;
            if (accompanying && (now >= a.endTrip || !FindPlayer(a.owner, out player)))
            {
                a.owner = null;
                a.following = false;
                a.restUntil = now + 400;
                a.action = NpcAction.Rest;
                return true;
            }
            if (a.nextCall <= now)
            {
                foreach (var hostile in actors)
                {
                    if (!hostile.kind.Hostile() || hostile.fleeing || Distance2(a.Feet, hostile.Feet) > 16 ||
                        !nav.Clear(Offset(a.Feet, 0, 1, 0), Offset(hostile.Feet, 0, 1, 0))) continue;
                    // Create breathing space without finishing an encounter for a player.
                    if (!a.workbench.Equipped()) return false;
                    hostile.hp = Math.Max(1, hostile.hp - 4);
                    hostile.warningEnd = 0;
                    hostile.restUntil = now + 32;
                    a.facing = (byte)Facing(a.Feet, hostile.Feet);
                    a.action = NpcAction.Guard;
                    a.nextCall = now + 100;
                    a.nextMove = now + 16;
                    return true;
                }
            }
            if (!accompanying) return false;
            if (Distance2(a.Feet, player.Feet) > 5) Move(a, player.Feet, NpcAction.Guide, 6);
            else a.action = NpcAction.Guard;
            return true;
        }

        // Four turns: news, a tip, an anecdote, then a line that depends on how
        // close you are. Kate's flirting takes the news and anecdote turns only,
        // and an opening line is offered at most once a day.
        NpcResult Speak(NpcKind kind, NpcProfile p, bool adult)
        {
            int turn = p.NextReply(kind);
            var state = p.Feelings(kind);
            if (state.Standing == Bond.Hostile) return NpcResult.Yes(NpcLines.Space(kind));
            if (state.Standing == Bond.Disliked) return NpcResult.Yes(NpcLines.Wary(kind));
            if (adult && !state.friendsOnly && state.jealousy >= 10)
                return NpcResult.Yes(NpcLines.Uneasy(kind));
            var profile = ResidentProfile.For(kind);
            if (adult && !state.friendsOnly && state.stage == Courtship.Friendship && state.initiativeDay != day &&
                state.affection >= profile.Initiative && turn == 0 && (!Partners(kind) || PairReady(p)))
            {
                state.initiativeDay = day;
                return NpcResult.Yes(NpcLines.Initiative(kind));
            }
            if (kind == NpcKind.Kate && adult && state.stage >= Courtship.Flirting && turn is 0 or 2)
                return NpcResult.Yes(NpcLines.KateChallenge((day + turn / 2) % 3));
            if (turn == 0 && p.Done(profile.Quest)) return NpcResult.Yes(NpcLines.QuestNews(kind));
            if (turn == 1) return NpcResult.Yes(NpcLines.Tip(kind));
            if (turn == 2) return NpcResult.Yes(NpcLines.Anecdote(kind));
            if (state.Standing < Bond.CloseFriend) return NpcResult.Yes(NpcLines.Musing(kind));
            // Mara, Owen, Tess and Ben answer closeness with their own confidence.
            return NpcResult.Yes(kind is NpcKind.Mara or NpcKind.Owen or NpcKind.Tess or NpcKind.Ben
                ? Confidence(kind) : NpcLines.Fondness(kind));
        }
    }
}
