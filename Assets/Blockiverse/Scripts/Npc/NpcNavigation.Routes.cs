using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public sealed partial class NpcNavigation
    {
        // Long walks can start on the opposite side of a bridge or doorway
        // from the goal. Compute the whole route with a single shared A*
        // workspace, sliced over host ticks. Only the remaining steps belong
        // to the individual walker. They never go into a save or a packet.
        internal sealed class WalkRoute
        {
            public readonly BlockPosition[] steps = new BlockPosition[256];
            public BlockPosition goal, from, avoid;
            public int left, waits;
            public long retry;
        }

        WalkRoute planning;
        const int RouteNodes = 4096;
        int routeBudget;
        internal bool RouteBusy => planning != null || routeBudget == 0;

        internal NpcNavigation ForCommuters() =>
            new(world, registry, RouteNodes) { CanOpenEntrance = this.CanOpenEntrance };

        internal void BeginRoadTick(long tick, HashSet<BlockPosition> occupied)
        {
            routeBudget = 96;
            if (planning != null) Extend(tick, occupied);
        }

        void Extend(long tick, HashSet<BlockPosition> occupied)
        {
            while (queued > 0 && count <= nodes.Length - 4)
            {
                if (routeBudget == 0) return;
                routeBudget--;
                int index = heap[0];
                var n = Pop();
                if (n.cell == planning.goal)
                {
                    // A route longer than the step buffer keeps its first steps: the walker
                    // follows them and plans the rest from where they end. Steps are read
                    // back from the goal, so skip the far end first.
                    int total = 0;
                    for (int k = index; nodes[k].previous >= 0; k = nodes[k].previous) total++;
                    for (int skip = total - planning.steps.Length; skip > 0; skip--)
                        index = nodes[index].previous;
                    int length = 0;
                    while (nodes[index].previous >= 0)
                    {
                        planning.steps[length++] = nodes[index].cell;
                        index = nodes[index].previous;
                    }
                    planning.left = length;
                    planning = null;
                    return;
                }
                for (int i = 0; i < 4; i++)
                {
                    if (!Step(n.cell, Dx[i], Dz[i], out var at) || at == planning.avoid) continue;
                    // A person ahead can move before we arrive. Prefer the
                    // clear lane when one exists, but keep the crossing usable.
                    int cost = n.cost + 10 + Math.Abs(n.cell.Y - at.Y) * 3 + (occupied.Contains(at) ? 20 : 0);
                    Offer(at, default, cost, cost + Estimate(at, planning.goal), index);
                }
            }
            // A failed search must not keep the detour constraint. Otherwise every
            // retry floods the whole node budget around the same blocked cell.
            planning.retry = tick + 160;
            planning.avoid = default;
            planning = null;
        }

        internal bool Route(NpcActor actor, BlockPosition goal, long tick, HashSet<BlockPosition> occupied,
            out BlockPosition next)
        {
            next = actor.Feet;
            var trip = actor.commute;
            if (trip != null && (trip.goal != goal || trip.from != actor.Feet))
            {
                if (planning == trip) planning = null;
                trip.left = 0;
                if (trip.goal != goal)
                {
                    trip.retry = 0;
                    trip.avoid = default;
                }
            }
            if (trip == null || trip.left == 0)
            {
                if (trip != null && planning == trip) return true;
                if (planning != null || routeBudget == 0 || trip != null && trip.retry > tick || !Walkable(goal))
                    return false;
                trip = actor.commute ??= new WalkRoute();
                trip.from = actor.Feet;
                trip.goal = goal;
                planning = trip;
                count = queued = 0;
                visited.Clear();
                Offer(trip.from, default, 0, 0, -1);
                Extend(tick, occupied);
                if (trip.left == 0) return planning == trip;
            }
            var to = trip.steps[trip.left - 1];
            // A new wall, opened door, missing bridge or occupied step can
            // invalidate a cached route. Never teleport across the obstruction.
            if (!Step(actor.Feet, to.X - actor.x, to.Z - actor.z, out var step) || step != to)
            {
                trip.left = 0;
                return false;
            }
            next = to;
            return true;
        }
    }

    public sealed partial class NpcSimulation
    {
        NpcNavigation roads;
        const int CommuteWaits = 3;

        bool Commute(NpcActor actor, BlockPosition destination)
        {
            if (roads == null)
            {
                roads = residentNav.ForCommuters();
                roads.BeginRoadTick(now, occupied);
            }
            if (!roads.Route(actor, destination, now, occupied, out var step)) return false;
            if (step == actor.Feet)
            {
                actor.action = NpcAction.Idle;
                return true;
            }
            var trip = actor.commute;
            if (occupied.Contains(step) && (step == destination || !MakeRoom(actor.Feet, step, default, 0)))
            {
                if (step == destination)
                {
                    trip.left = 0;
                    return false;
                }
                // Someone in the lane usually moves on. Wait a few decisions on the
                // planned route before paying for a full detour search.
                actor.action = NpcAction.Idle;
                if (++trip.waits < CommuteWaits) return true;
                trip.waits = 0;
                trip.left = 0;
                trip.avoid = step;
                return true;
            }
            trip.waits = 0;
            trip.avoid = default;
            trip.left--;
            trip.from = step;
            StepTo(actor, step, NpcAction.Walk, 10);
            return true;
        }
    }
}
