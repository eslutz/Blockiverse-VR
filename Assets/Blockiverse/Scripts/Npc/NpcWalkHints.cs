using System;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Optional host adapter. It proposes one cell and cannot move an actor.
    public interface INpcWalkHints
    {
        bool TryStep(long tick, BlockPosition from, BlockPosition goal, out BlockPosition step);
    }

    public sealed partial class NpcSimulation
    {
        public INpcWalkHints WalkHints { get; set; }

        bool TryWalkHint(NpcActor actor, BlockPosition goal, out BlockPosition next)
        {
            next = default;
            if (WalkHints == null || !(actor.kind.Named() || actor.kind.Worker()) ||
                !WalkHints.TryStep(now, actor.Feet, goal, out var q) || !world.Bounds.Contains(q) ||
                occupied.Contains(q) || reservations.TryGetValue(q, out int owner) && owner != actor.id)
                return false;

            // Local flat surfaces only. For detours, elevation, a newly occupied
            // doorway or missing footing use the ordinary voxel search immediately.
            int dx = q.X - actor.x, dz = q.Z - actor.z;
            return Math.Abs(dx) + Math.Abs(dz) == 1 && actor.y == q.Y && goal.Y == actor.y &&
                Distance2(q, goal) < Distance2(actor.Feet, goal) &&
                nav.Step(actor.Feet, dx, dz, out next) && next == q;
        }
    }
}
