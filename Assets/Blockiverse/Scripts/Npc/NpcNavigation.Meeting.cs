using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public sealed partial class NpcNavigation
    {
        // A single, time-sliced reverse search serves the whole gathering. An
        // ordinary local search can stop on the roof directly above a cellar,
        // or keep choosing a road on the wrong side of a doorway.
        const int MeetingLimit = 12288;
        BlockPosition[] wave;
        Dictionary<BlockPosition, int> walkingDistance;
        int first, last, remaining;

        internal void StartMeeting(BlockPosition destination)
        {
            wave ??= new BlockPosition[MeetingLimit];
            walkingDistance ??= new Dictionary<BlockPosition, int>(MeetingLimit);
            walkingDistance.Clear();
            wave[0] = destination;
            walkingDistance.Add(destination, 0);
            first = 0;
            last = 1;
        }

        internal void MeetingBudget() => remaining = 96;

        internal bool TowardMeeting(BlockPosition from, HashSet<BlockPosition> occupied,
            out BlockPosition step, out BlockPosition blocked)
        {
            step = blocked = from;
            if (walkingDistance == null) return false;
            while (remaining > 0 && first < last && last <= MeetingLimit - 4 && !walkingDistance.ContainsKey(from))
            {
                remaining--;
                var cell = wave[first++];
                int distance = walkingDistance[cell] + 1;
                for (int i = 0; i < 4; i++)
                {
                    if (!Step(cell, Dx[i], Dz[i], out var n) || walkingDistance.ContainsKey(n) ||
                        !Step(n, -Dx[i], -Dz[i], out var reverse) || reverse != cell) continue;
                    walkingDistance.Add(n, distance);
                    wave[last++] = n;
                }
            }
            if (!walkingDistance.TryGetValue(from, out int best)) return false;
            // Only live, unoccupied cells may be used, even when the route was
            // calculated before a player mined or built on the path.
            for (int i = 0; i < 4; i++)
            {
                if (!Step(from, Dx[i], Dz[i], out var n) ||
                    !walkingDistance.TryGetValue(n, out int distance) || distance >= best) continue;
                if (occupied.Contains(n)) blocked = n;
                else
                {
                    best = distance;
                    step = n;
                }
            }
            if (step == from && blocked == from && best > 0)
            {
                // The former downhill neighbor is no longer walkable. Rebuild
                // the field within the same per-tick limit after terrain edits.
                StartMeeting(wave[0]);
                return false;
            }
            return step != from;
        }
    }
}
