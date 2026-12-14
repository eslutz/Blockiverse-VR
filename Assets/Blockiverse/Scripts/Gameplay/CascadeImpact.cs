using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    /// <summary>One exposed landing edge of a fed column, in world space.</summary>
    public readonly struct CascadeImpact
    {
        public readonly Vector3 Point;
        public readonly Vector3 Outward;
        public readonly FluidFamily Family;
        public readonly bool Wet;

        internal CascadeImpact(Vector3 point, Vector3 outward, FluidFamily family, bool wet)
        {
            Point = point;
            Outward = outward;
            Family = family;
            Wet = wet;
        }
    }

    /// <summary>
    /// Sample the local field once per environment poll. Keep every exposed face
    /// for spray, with a single nearest acoustic origin per kind of impact.
    /// </summary>
    public sealed class CascadeImpacts
    {
        public const int Radius = BlockiverseAudioCuePlayer.CascadeRadius;
        public Group Water { get; } = new();
        public Group Embers { get; } = new();
        public bool Any => Water.Count != 0 || Embers.Count != 0;

        public sealed class Group
        {
            // Reuse the high-water mark. No per-poll list, sort or particle objects.
            readonly List<CascadeImpact> edges = new(16);
            float best;
            int lastCount;
            public int Revision { get; private set; }
            public int Count { get; private set; }
            public CascadeImpact? Nearest { get; private set; }
            public CascadeImpact this[int i] => i >= 0 && i < Count ? edges[i] :
                throw new System.ArgumentOutOfRangeException(nameof(i));

            internal void Begin()
            {
                lastCount = Count;
                Count = 0;
                best = float.PositiveInfinity;
                Nearest = null;
            }

            internal void Add(CascadeImpact hit, Vector3 eye)
            {
                float distance = (hit.Point - eye).sqrMagnitude;
                if (distance < best)
                {
                    Nearest = hit;
                    best = distance;
                }
                if (Count == edges.Count) edges.Add(hit);
                else
                {
                    var old = edges[Count];
                    // A changing water level or nearest edge does not restart the spray.
                    if (old.Point.x != hit.Point.x || old.Point.z != hit.Point.z ||
                        Mathf.Abs(old.Point.y - hit.Point.y) > .5f || old.Family != hit.Family ||
                        old.Wet != hit.Wet) Revision++;
                    edges[Count] = hit;
                }
                Count++;
            }

            internal void End()
            {
                if (lastCount != Count) Revision++;
            }
        }

        static readonly BlockPosition[] Directions =
        {
            new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1)
        };

        public void Sample(VoxelWorld world, Vector3 eye)
        {
            Water.Begin();
            Embers.Begin();
            if (world != null && world.HasSupportedFlows) Gather(world, eye);
            Water.End();
            Embers.End();
        }

        void Gather(VoxelWorld world, Vector3 eye)
        {
            var center = VoxelWorldCoordinates.ToBlockPosition(eye);
            var bounds = world.Bounds;
            for (int y = Mathf.Max(1, center.Y - Radius); y <= Mathf.Min(bounds.Height - 1, center.Y + Radius); y++)
            for (int z = Mathf.Max(0, center.Z - Radius); z <= Mathf.Min(bounds.Depth - 1, center.Z + Radius); z++)
            for (int x = Mathf.Max(0, center.X - Radius); x <= Mathf.Min(bounds.Width - 1, center.X + Radius); x++)
            {
                var lip = new BlockPosition(x, y, z);
                var id = world.GetBlock(lip);
                if (!FluidBlocks.TryGetFamily(id, out var family)) continue;
                var origin = new Vector3(x + .5f, y, z + .5f);
                // Cull the entire column together, never just its far side.
                if ((origin - eye).sqrMagnitude > Radius * Radius) continue;
                var pool = new BlockPosition(x, y - 1, z);
                var lower = world.GetBlock(pool);
                // A static stack of source cells, or a detached film draining
                // after a world edit, must not generate motion or sound.
                if (FluidBlocks.IsFlow(id) && world.FlowLevel(lip) == 0 ||
                    !FluidBlocks.TryGetFamily(lower, out var below) || below != family ||
                    FluidBlocks.IsFlow(lower) && world.FlowLevel(pool) == 0 ||
                    FluidBlocks.IsSource(id) && FluidBlocks.IsSource(lower)) continue;

                bool hot = family == FluidFamily.Emberflow;
                foreach (var offset in Directions)
                {
                    var side = lip + offset;
                    if (!bounds.Contains(side) || world.GetBlock(side) != BlockRegistry.Air) continue;
                    var landing = pool + offset;
                    var block = world.GetBlock(landing);
                    var outward = new Vector3(offset.X, 0, offset.Z);
                    Vector3 point = origin + outward * .60f;
                    bool wet = FluidBlocks.TryGetFamily(block, out var adjacent);
                    if (wet)
                    {
                        if (hot != (adjacent == FluidFamily.Emberflow) ||
                            FluidBlocks.IsFlow(block) && world.FlowLevel(landing) == 0) continue;
                        point.y = FluidSurface.WorldY(world, landing, point.x, point.z);
                    }
                    else
                    {
                        // On the first tick against a dry floor, spray at the floor.
                        // Never mist the empty air halfway down a vertical column.
                        if (block != BlockRegistry.Air || y < 2 ||
                            !Solid(world, x, y - 2, z) || !Solid(world, landing.X, y - 2, landing.Z)) continue;
                        point.y = y - 1;
                    }
                    (hot ? Embers : Water).Add(new CascadeImpact(point, outward, family, wet), eye);
                }
            }
        }

        static bool Solid(VoxelWorld world, int x, int y, int z) =>
            BlockRegistry.Default.Get(world.GetBlock(new BlockPosition(x, y, z))).HasGroundCollider;
    }
}
