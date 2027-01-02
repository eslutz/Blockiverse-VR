using System;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Npc
{
    public static class RestPlace
    {
        public static bool Valid(byte state, NpcKind kind) => state == 0 ||
            (kind.Named() || kind.Worker()) && (state & 15) is >= 1 and <= 4 && (state >> 4) <= 12;

        public static BlockPosition At(BlockPosition feet, int side) => side switch
        {
            1 => Offset(feet, 0, 0, 1), 2 => Offset(feet, 1, 0, 0),
            3 => Offset(feet, 0, 0, -1), 4 => Offset(feet, -1, 0, 0),
            5 => Offset(feet, 1, 0, 1), 6 => Offset(feet, 1, 0, -1),
            7 => Offset(feet, -1, 0, -1), 8 => Offset(feet, -1, 0, 1),
            // A table can be directly beyond the chair, two cells from the approach.
            9 => Offset(feet, 0, 0, 2), 10 => Offset(feet, 2, 0, 0),
            11 => Offset(feet, 0, 0, -2), 12 => Offset(feet, -2, 0, 0),
            _ => feet
        };

        // Benches and stools each occupy one cell. Find the closest open
        // edge to the side the player approached from, without crossing
        // diagonal corners or stepping up onto the furniture.
        public static bool TryStand(VoxelWorld world, BlockRegistry registry, BlockPosition seat,
            BlockPosition approach, int clearance, Func<BlockPosition, bool> occupied, out BlockPosition feet)
        {
            feet = default;
            int best = int.MaxValue;
            for (int side = 1; side <= 4; side++)
            {
                var candidate = At(seat, side);
                int distance = Distance2(approach, candidate);
                if (distance >= best || !StandClear(world, registry, candidate, clearance, occupied)) continue;
                best = distance;
                feet = candidate;
            }
            if (best != int.MaxValue) return true;
            // A mined seat can leave a clear floor at its own former site.
            feet = seat;
            return StandClear(world, registry, feet, clearance, occupied);
        }

        public static bool StandClear(VoxelWorld world, BlockRegistry registry, BlockPosition feet,
            int clearance, Func<BlockPosition, bool> occupied)
        {
            var support = Offset(feet, 0, -1, 0);
            if (clearance is < 2 or > 3 || !world.Contains(support)) return false;
            var floor = world.GetBlock(support);
            var definition = registry.Get(floor);
            if (!Furniture.CanStandOn(definition)) return false;
            for (int y = 0; y < clearance; y++)
            {
                var cell = Offset(feet, 0, y, 0);
                if (!world.Contains(cell) || occupied?.Invoke(cell) == true) return false;
                var block = world.GetBlock(cell);
                if (block != B.Air && (!registry.Get(block).IsPassable || FluidBlocks.IsFluid(block) ||
                    block == B.Campfire || Furniture.IsWoodwork(block) || Furniture.IsBed(block))) return false;
            }
            return true;
        }

        public static bool Usable(VoxelWorld world, BlockPosition p, bool sleep)
        {
            if (!world.Contains(p) || !Vacant(p)) return false;
            var b = world.GetBlock(p);
            if (!sleep) return Furniture.IsSeat(b) && Vacant(Offset(p, 0, 1, 0));
            return b == B.Bedroll ? Furniture.BedrollLegsClear(world, p) :
                Furniture.TryUsableWoodenBed(world, p, out _);

            bool Vacant(BlockPosition cell)
            {
                var top = Offset(cell, 0, 1, 0);
                return world.Contains(top) && world.GetBlock(top) == B.Air;
            }
        }
    }

    public sealed partial class NpcSimulation
    {
        // A bed can be removed after the last decision, before this tick's
        // occupancy rebuild. Never infer a direction from air or a new block.
        bool TrySleeperFoot(NpcActor actor, out BlockPosition foot)
        {
            foot = default;
            if (actor.action != NpcAction.Sleep || actor.furniture == 0) return false;
            var head = actor.InteractionCell;
            if (!world.Contains(head)) return false;
            var id = world.GetBlock(head);
            if (id != B.Bedroll && id != B.WoodenBed) return false;
            foot = Furniture.SleepFoot(head, id, world.GetBlockState(head));
            return true;
        }

        public bool ResidentUsing(BlockPosition place)
        {
            foreach (var a in actors)
                if (a.furniture != 0 && (RestPlace.At(a.Feet, a.furniture & 15) == place ||
                    a.furniture >= 16 && RestPlace.At(a.Feet, a.furniture >> 4) == place)) return true;
            return false;
        }

        // True when any actor's body is in the cell: feet, the cell it interacts
        // from, and every cell its height reaches. Placement and door closing use
        // this so a block is never committed into a creature or resident.
        public bool ActorOccupies(BlockPosition cell)
        {
            foreach (var a in actors)
            {
                if (a.Feet == cell || a.InteractionCell == cell) return true;
                // The approach is retained for wake-up. A bedroll occupies a
                // single voxel, but a sleeper's legs also block placement.
                if (cell.Y == a.y && TrySleeperFoot(a, out var foot) && cell == foot) return true;
                if (cell.Y < a.y || Math.Abs(cell.X - a.x) > 1 || Math.Abs(cell.Z - a.z) > 1) continue;
                float scale = a.young ? .62f : 1;
                var shape = new NpcFootprint(a.kind, a.action);
                if (cell.Y >= a.y + Math.Max(1, (int)Math.Ceiling(shape.Height * scale))) continue;
                if (cell.X == a.x && cell.Z == a.z || a.kind.Animal() &&
                    shape.OverlapsNeighbor(cell.X - a.x, cell.Z - a.z, a.facing, scale)) return true;
            }
            return false;
        }

        public bool ReservedInnBed(BlockPosition p, string visitorKey = null)
        {
            if (sites.TryInnBed(out var guest) && p == guest)
                foreach (var profile in profiles.Values)
                    if (profile.stayingAtInn && profile.key != visitorKey) return true;
            return false;
        }

        bool Available(BlockPosition p, bool bed) => PlayerUsing?.Invoke(p) != true &&
            RestPlace.Usable(world, p, bed) && (!bed || !sites.PilotGuestBed(p) && !ReservedInnBed(p));

        // Choose a free side, then physically walk there. Never claim a seat
        // across a wall. Every route step is checked against the live world.
        bool TakeBreak(NpcActor a, bool rest, BlockPosition destination)
        {
            // Finish the trip home before settling down. Otherwise the closest
            // bunk at the end of a visit can keep a resident in another town.
            if (!rest) a.arrivedHome = false;
            else if (a.kind.Named() && !a.arrivedHome)
            {
                if (Distance2(a.Feet, destination) > 16 && a.stuck < 4) return false;
                a.arrivedHome = true;
            }
            bool meal = phase >= .35f && phase < .39f || phase >= .414f && phase < .44f;
            if (!rest && !meal) return false;
            // A short meal must not send a commuter back across a bridge to
            // their home table. Finish the trip, then eat near the workstation.
            if (!rest && a.commute is { } trip && trip.from == a.Feet &&
                (trip.left > 0 || trip.pending) && Distance2(a.Feet, trip.goal) > 16) return false;
            if (a.kind.Worker() || !rest) destination = a.Home;
            int best = int.MaxValue;
            var approach = default(BlockPosition);
            var choice = default(BlockPosition);
            int side = 0;
            var places = world.RestPlaces();
            while (places.MoveNext())
            {
                var p = places.Current;
                int distance = Distance2(p, destination);
                if (!rest && Distance2(p, a.Feet) > 24 * 24) continue;
                if (distance > 24 * 24 && Distance2(p, a.Feet) > 24 * 24) continue;
                if (p == a.failedPlace && now < a.retryPlace || !Available(p, rest) || ResidentUsing(p)) continue;
                if (rest)
                {
                    var foot = Furniture.SleepFoot(p, world.GetBlock(p), world.GetBlockState(p));
                    if (reservedBodies.Contains(foot) || foot != a.Feet && occupied.Contains(foot)) continue;
                }
                for (int i = 1; i <= 4; i++)
                {
                    var stand = RestPlace.At(p, i);
                    if (!nav.Walkable(stand) || stand != a.Feet && occupied.Contains(stand) ||
                        reservations.TryGetValue(stand, out int owner) && owner != a.id) continue;
                    int score = distance * 16 + Math.Min(256, Distance2(a.Feet, stand));
                    if (score >= best) continue;
                    best = score;
                    approach = stand;
                    choice = p;
                    side = (i + 1) % 4 + 1;
                }
            }
            if (side == 0) return false;
            if (approach != a.Feet)
            {
                if (Commute(a, approach)) return true;
                a.failedPlace = choice;
                a.retryPlace = now + 160;
                return false;
            }

            a.action = rest ? NpcAction.Sleep : NpcAction.Sit;
            if (rest) occupied.Add(Furniture.SleepFoot(choice, world.GetBlock(choice), world.GetBlockState(choice)));
            a.facing = (byte)Facing(choice, approach);
            int surface = 0;
            int nearest = int.MaxValue;
            for (int i = 1; i <= 12; i++)
            {
                var spot = RestPlace.At(approach, i);
                int reach = Distance2(choice, spot);
                if (reach > 2 || reach >= nearest) continue;
                var above = Offset(spot, 0, 1, 0);
                if (!world.Contains(above) || world.GetBlock(above) != B.Air ||
                    !Furniture.IsSurface(world.GetBlock(spot)) || ResidentUsing(spot) ||
                    !nav.Clear(Offset(choice, 0, 1, 0), above)) continue;
                nearest = reach;
                surface = i;
                if (!rest) a.facing = (byte)Facing(choice, spot);
            }
            a.furniture = (byte)(side | surface << 4);
            RecordDuty(a, rest ? DutyReason.Sleep : DutyReason.Meal, choice);
            a.nextMove = now + 16;
            return true;
        }
    }
}
