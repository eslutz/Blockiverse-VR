using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public sealed partial class NpcNavigation
    {
        internal enum RouteResult { Step, Waiting, Deferred, Obstructed, Unreachable }

        // One sliced A* workspace serves every traveller. Cache only the
        // current segment on a walker. No path goes into a save or packet.
        internal sealed class WalkRoute
        {
            public readonly BlockPosition[] steps = new BlockPosition[256];
            public BlockPosition goal, segment, from, avoid;
            public int left, waits;
            public long retry;
            public bool pending;
        }

        WalkRoute planning;
        const int RouteNodes = 4096;
        int routeBudget;
        readonly Queue<WalkRoute> requests = new();
        internal int QueueDepth => requests.Count + (planning == null ? 0 : 1);
        IReadOnlyList<BlockPosition[]> trails;
        readonly List<BlockPosition> junctions = new();
        readonly HashSet<BlockPosition> trailCells = new();
        int[,] distances;

        internal NpcNavigation ForCommuters(IReadOnlyList<BlockPosition[]> paths)
        {
            var navigator = new NpcNavigation(world, registry, RouteNodes) { CanOpenEntrance = this.CanOpenEntrance };
            navigator.Connect(paths);
            return navigator;
        }

        // Generated trail endpoints form a tiny graph (currently five towns).
        // Freeze only its distances. Individual steps still check live terrain,
        // bridges, doors and occupancy, including when a path has been edited.
        void Connect(IReadOnlyList<BlockPosition[]> paths)
        {
            trails = paths;
            foreach (var path in paths)
            {
                foreach (var cell in path) trailCells.Add(cell);
                if (!junctions.Contains(path[0])) junctions.Add(path[0]);
                if (!junctions.Contains(path[^1])) junctions.Add(path[^1]);
            }
            int n = junctions.Count;
            distances = new int[n, n];
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                distances[i, j] = i == j ? 0 : int.MaxValue / 4;
            foreach (var path in paths)
            {
                int start = junctions.IndexOf(path[0]), end = junctions.IndexOf(path[^1]);
                distances[start, end] = distances[end, start] = path.Length - 1;
            }
            for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                distances[i, j] = Math.Min(distances[i, j], distances[i, k] + distances[k, j]);
        }

        BlockPosition Segment(BlockPosition feet, BlockPosition goal)
        {
            const int span = 32;
            if (Distance2(feet, goal) <= span * span) return goal;
            int town = -1, nearest = 24 * 24;
            for (int i = 0; i < junctions.Count; i++)
            {
                int distance = Distance2(junctions[i], goal);
                if (distance >= nearest) continue;
                nearest = distance;
                town = i;
            }
            if (town < 0 || Distance2(feet, junctions[town]) <= 16 * 16) return goal;
            var target = goal;
            int best = int.MaxValue / 4;
            for (int index = 0; index < trails.Count; index++)
            {
                var path = trails[index];
                int last = path.Length - 1;
                int left = distances[junctions.IndexOf(path[0]), town];
                int right = distances[junctions.IndexOf(path[last]), town];
                for (int i = 0; i <= last; i++)
                {
                    int distance = Distance2(feet, path[i]);
                    if (distance > 24 * 24) continue;
                    bool forward = right + last - i < left + i;
                    int score = distance + (forward ? right + last - i : left + i);
                    if (score >= best) continue;
                    var at = path[forward ? Math.Min(i + span, last) : Math.Max(i - span, 0)];
                    if (Distance2(feet, at) < 9 || !Walkable(at)) continue;
                    best = score;
                    target = at;
                }
            }
            return target;
        }

        internal void BeginRoadTick(long tick, HashSet<BlockPosition> occupied)
        {
            routeBudget = 96;
            if (planning != null) Extend(tick, occupied);
            while (planning == null && routeBudget > 0 && requests.Count > 0)
                Start(requests.Dequeue(), tick, occupied);
        }

        void Start(WalkRoute trip, long tick, HashSet<BlockPosition> occupied)
        {
            trip.pending = false;
            trip.segment = Segment(trip.from, trip.goal);
            planning = trip;
            count = queued = 0;
            Array.Clear(buckets, 0, buckets.Length);
            Offer(trip.from, default, 0, 0, -1);
            Extend(tick, occupied);
        }

        void Extend(long tick, HashSet<BlockPosition> occupied)
        {
            while (queued > 0 && count <= nodes.Length - 4)
            {
                if (routeBudget == 0) return;
                routeBudget--;
                int index = heap[0];
                ref readonly var n = ref Pop();
                if (n.cell == planning.segment)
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
                var hinge = HingeAt(n.cell);
                for (int i = 0; i < 4; i++)
                {
                    if (!Step(n.cell, hinge, Dx[i], Dz[i], out var at) || at == planning.avoid) continue;
                    // A person ahead can move before we arrive. Prefer the
                    // clear lane when one exists, but keep the crossing usable.
                    int cost = n.cost + 10 + Math.Abs(n.cell.Y - at.Y) * 3 + (occupied.Contains(at) ? 20 : 0);
                    // Graph waypoints alone let A* cut across the field between bends.
                    // Charge a soft shoulder cost, retaining a way around a broken bridge.
                    if (!trailCells.Contains(at) && Distance2(planning.from, planning.goal) > 100)
                        cost += 12;
                    Offer(at, default, cost, cost + Estimate(at, planning.segment), index);
                }
            }
            // A failed search must not keep the detour constraint. Otherwise every
            // retry floods the whole node budget around the same blocked cell.
            planning.retry = tick + 160;
            planning.avoid = default;
            planning = null;
        }

        internal RouteResult Route(NpcActor actor, BlockPosition goal, long tick, HashSet<BlockPosition> occupied,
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
                if (trip != null && planning == trip) return RouteResult.Waiting;
                if (trip != null && trip.retry > tick || !Walkable(goal)) return RouteResult.Unreachable;
                trip = actor.commute ??= new WalkRoute();
                trip.from = actor.Feet;
                trip.goal = goal;
                if (trip.pending) return RouteResult.Deferred;
                if (planning != null || routeBudget == 0)
                {
                    requests.Enqueue(trip);
                    trip.pending = true;
                    return RouteResult.Deferred;
                }
                Start(trip, tick, occupied);
                if (trip.left == 0) return planning == trip ? RouteResult.Waiting : RouteResult.Unreachable;
            }
            var to = trip.steps[trip.left - 1];
            // A new wall, opened door, missing bridge or occupied step can
            // invalidate a cached route. Never teleport across the obstruction.
            if (!Step(actor.Feet, to.X - actor.x, to.Z - actor.z, out var step) || step != to)
            {
                trip.left = 0;
                return RouteResult.Obstructed;
            }
            next = to;
            return RouteResult.Step;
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
                roads = residentNav.ForCommuters(sites.Trails);
                roads.BeginRoadTick(now, occupied);
            }
            var result = roads.Route(actor, destination, now, occupied, out var step);
            if (result == NpcNavigation.RouteResult.Unreachable)
            {
                sample.FailedPaths++;
                return false;
            }
            if (result != NpcNavigation.RouteResult.Step)
            {
                if (result == NpcNavigation.RouteResult.Obstructed) sample.BlockedPaths++;
                else sample.DeferredPaths++;
                RecordDuty(actor, result switch
                {
                    NpcNavigation.RouteResult.Waiting => DutyReason.Planning,
                    NpcNavigation.RouteResult.Deferred => DutyReason.Deferred,
                    _ => DutyReason.Obstructed
                }, destination);
                actor.nextDecision = now + Period;
                actor.action = NpcAction.Idle;
                return true;
            }
            var trip = actor.commute;
            if (occupied.Contains(step) && (step == destination || !MakeRoom(actor.Feet, step, default, 0)))
            {
                sample.BlockedPaths++;
                RecordDuty(actor, DutyReason.Obstructed, step);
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
            if (RepeatingApproach(actor, destination, step)) return true;
            if (!StepTo(actor, step, NpcAction.Walk, 10))
            {
                trip.left = 0;
                trip.avoid = step;
                sample.BlockedPaths++;
                RecordDuty(actor, DutyReason.Obstructed, step);
                return true;
            }
            trip.waits = 0;
            trip.avoid = default;
            trip.left--;
            trip.from = step;
            return true;
        }
    }
}
