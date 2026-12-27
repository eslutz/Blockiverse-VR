using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public enum NpcMotion { Walk, Fly, Fresh, Brine, FreshBank, BrineBank, Ray, Glide, Shorebird }

    // One scratch space per host. No baked navigation mesh in a mineable world.
    public sealed partial class NpcNavigation
    {
        const int MaxNodes = 384;
        static readonly int[] Dx = { 0, 1, 0, -1 };
        static readonly int[] Dz = { 1, 0, -1, 0 };
        readonly VoxelWorld world;
        readonly BlockRegistry registry;
        // Only resident path searches can plan through a public entrance.
        // Visibility, ordinary walkability and animal searches stay physical.
        internal Func<BlockPosition, bool> CanOpenEntrance;
        // Search-local index into the bounded node arena. Nearby cells on the
        // same level usually land in distinct columns. Overlapping levels and
        // distant tiles follow a short chain and compare all three coordinates.
        // Store index + 1 so a cleared bucket is empty.
        readonly int[] buckets;
        readonly Node[] nodes;
        readonly int[] heap;
        int count, queued;

        // Nodes leave the heap only when popped for expansion.
        internal int Expanded => count - queued;

        struct Node
        {
            public BlockPosition cell, first;
            public BlockId foot;
            public int cost, priority, slot, previous, light, link;
        }

        // In uniform daylight, reuse at most three more cells of a known
        // path away from danger. There is no cache on a path to actual shade.
        internal struct DaylightPath
        {
            public BlockPosition next, after, last;
            public int light;

            public void Consume()
            {
                next = after;
                after = last;
                last = default;
            }
        }

        internal DaylightPath Continuation { get; private set; }

        public NpcNavigation(VoxelWorld world, BlockRegistry registry) : this(world, registry, MaxNodes) { }

        NpcNavigation(VoxelWorld world, BlockRegistry registry, int capacity)
        {
            int size = 1;
            while (size < capacity * 2) size <<= 1;
            buckets = new int[size];
            nodes = new Node[capacity];
            heap = new int[capacity];
            this.world = world;
            this.registry = registry;
        }

        int Bucket(BlockPosition p) =>
            ((p.X << 5) ^ p.Z ^ (p.Y * 397)) & (buckets.Length - 1);

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        bool Visited(BlockPosition p, out int index)
        {
            for (index = buckets[Bucket(p)] - 1; index >= 0; index = nodes[index].link - 1)
                if (nodes[index].cell == p) return true;
            return false;
        }

        public static BlockPosition Offset(BlockPosition p, int x, int y, int z) =>
            new(p.X + x, p.Y + y, p.Z + z);

        public static int Distance2(BlockPosition a, BlockPosition b)
        {
            int x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
            return x * x + y * y + z * z;
        }

        public static int Facing(BlockPosition from, BlockPosition to, int fallback = 0)
        {
            if (from.X == to.X && from.Z == to.Z) return fallback;
            return ((int)Math.Round(Math.Atan2(to.X - from.X, to.Z - from.Z) * 4 / Math.PI) + 8) % 8;
        }

        bool Open(BlockPosition p) => Open(p, out _);

        bool Open(BlockPosition p, out BlockId id)
        {
            id = BlockRegistry.Air;
            if (!world.Contains(p)) return false;
            id = world.GetBlock(p);
            return OpenBlock(id);
        }

        bool OpenBlock(BlockId id) =>
            id == BlockRegistry.Air || (!FluidBlocks.IsFluid(id) &&
                !registry.Get(id).HasGroundCollider && id != BlockRegistry.Campfire);

        public bool Walkable(BlockPosition p) => Walkable(p, out _);

        bool Walkable(BlockPosition p, out BlockId foot)
        {
            if (!world.TryGetVerticalSpan(p, out var floor, out foot, out var head) ||
                !OpenBlock(foot) || !OpenBlock(head)) return false;
            return registry.Get(floor).SupportsWalking && floor != BlockRegistry.Leafmoss;
        }

        // A walkable voxel can be a narrow step between solid walls.
        // Wide creatures need space for their limbs when first appearing.
        public bool SpawnClearance(BlockPosition feet, NpcKind kind)
        {
            if (!Passable(feet, kind.Motion())) return false;
            if (kind is not (NpcKind.SlateRattler or NpcKind.Rootlurker or NpcKind.Vaultback)) return true;
            for (int i = 0; i < 4; i++)
            {
                var side = Offset(feet, Dx[i], 0, Dz[i]);
                if (!Open(side) || kind == NpcKind.Vaultback && !Open(Offset(side, 0, 1, 0))) return false;
            }
            return true;
        }

        // Recorded cave centres often sit at the bottom of a shallow pit.
        // Follow real, walkable steps to the rim. Never jump a wall into
        // another tunnel or choose a disconnected cell across a drop.
        public bool FindRattlerFloor(BlockPosition start, out BlockPosition floor)
        {
            floor = start;
            if (!Walkable(start)) return false;
            if (SpawnClearance(start, NpcKind.SlateRattler)) return true;
            for (int i = 0; i < 4; i++)
            {
                if (!Step(start, Dx[i], Dz[i], out var side)) continue;
                if (SpawnClearance(side, NpcKind.SlateRattler))
                {
                    floor = side;
                    return true;
                }
                for (int j = 0; j < 4; j++)
                    if (Step(side, Dx[j], Dz[j], out var next) && next != start &&
                        SpawnClearance(next, NpcKind.SlateRattler))
                    {
                        floor = next;
                        return true;
                    }
            }
            return false;
        }

        // Escape from a cell that has become impassable without passing through
        // walls: the same column first, then one legal step to a neighbour.
        // The nearest floor can be a hole that is too narrow for a long body. Pass
        // that animal to keep looking until it can also stand there.
        public bool FindConnectedFloor(BlockPosition from, out BlockPosition cell, HashSet<BlockPosition> occupied = null,
            NpcActor body = null)
        {
            bool Free(BlockPosition p) => Walkable(p) && (occupied == null || !occupied.Contains(p)) && (body == null ||
                TryFace(p, body.kind, body.facing, out _, occupied, body.young, body.Feet));
            cell = Offset(from, 0, 1, 0);
            if (Free(cell)) return true;
            for (int dy = 1; dy <= 3; dy++)
            {
                cell = Offset(from, 0, -dy, 0);
                if (Free(cell)) return true;
                if (!Open(cell) || occupied?.Contains(cell) == true) break;
            }
            for (int i = 0; i < 4; i++)
                if (Step(from, Dx[i], Dz[i], out cell) && Free(cell)) return true;
            cell = default;
            return false;
        }

        public bool FindFloor(BlockPosition near, int radius, out BlockPosition cell, HashSet<BlockPosition> occupied = null)
        {
            for (int r = 0; r <= radius; r++)
            for (int x = -r; x <= r; x++)
            for (int z = -r; z <= r; z++)
            {
                if (Math.Max(Math.Abs(x), Math.Abs(z)) != r) continue;
                for (int dy = 0; dy <= 6; dy++)
                {
                    cell = Offset(near, x, dy % 2 == 0 ? dy / 2 : -(dy + 1) / 2, z);
                    if (Walkable(cell) && (occupied == null || !occupied.Contains(cell))) return true;
                }
            }
            cell = default;
            return false;
        }

        public bool Step(BlockPosition from, int dx, int dz, out BlockPosition next) =>
            Step(from, HingeAt(from), dx, dz, out next);

        bool Step(BlockPosition from, BlockPosition hinge, int dx, int dz, out BlockPosition next) =>
            Step(from, hinge, dx, dz, out next, out _);

        bool Step(BlockPosition from, BlockPosition hinge, int dx, int dz, out BlockPosition next, out BlockId foot)
        {
            foot = default;
            next = Offset(from, dx, 0, dz);
            if (Math.Abs(dx) + Math.Abs(dz) != 1) return false;
            if (hinge.X == dx && hinge.Z == dz) return false;
            bool walkable = Walkable(next, out foot);
            if (foot != BlockRegistry.Air && BlocksEdge(next, foot, -dx, -dz)) return false;
            if (walkable) return true;
            if (next.Y > 0 && foot == BlockRegistry.Doorleaf && CanOpenEntrance != null && CanOpenEntrance(next) &&
                registry.Get(world.GetBlock(Offset(next, 0, -1, 0))).SupportsWalking) return true;
            var riser = foot;
            if (Open(Offset(from, 0, 2, 0)) && Walkable(Offset(next, 0, 1, 0), out foot))
            {
                if (BlockState.IsStair(riser) && !AllowsRise(next, dx, dz)) return false;
                next = Offset(next, 0, 1, 0);
                return true;
            }
            if (!Open(Offset(next, 0, 1, 0))) return false;
            next = Offset(next, 0, -1, 0);
            if (!Walkable(next, out foot)) return false;
            var support = Offset(from, 0, -1, 0);
            return !world.Contains(support) || !BlockState.IsStair(world.GetBlock(support)) ||
                AllowsRise(support, -dx, -dz);
        }

        // The cell above a stair represents its high edge. A level approach from
        // the landing is legal. A change in height must cross the low edge.
        bool AllowsRise(BlockPosition support, int dx, int dz)
        {
            var uphill = BlockState.StairDirection(world.GetBlockState(support));
            return uphill.X == dx && uphill.Z == dz;
        }

        // The thin collider and interaction mesh occupy only the hinged edge
        // after opening. The shared centre of a pair stays traversable.
        BlockPosition HingeAt(BlockPosition at) =>
            world.Contains(at) ? HingeAt(at, world.GetBlock(at)) : default;

        BlockPosition HingeAt(BlockPosition at, BlockId block)
        {
            if (block != BlockRegistry.DoorleafOpen && (block != BlockRegistry.Doorleaf ||
                CanOpenEntrance == null || !CanOpenEntrance(at))) return default;
            return Furniture.DoorHinge(world, registry, at);
        }

        bool BlocksEdge(BlockPosition at, BlockId block, int dx, int dz)
        {
            var hinge = HingeAt(at, block);
            return hinge.X == dx && hinge.Z == dz;
        }

        // Supercover ray between cell centres. Check both sides of a corner:
        // a pair of touching walls cannot be used to reach through a diagonal.
        public bool CanInteract(BlockPosition feet, BlockPosition target) =>
            NpcReach.CanInteract(world, registry, feet, target);

        public bool CanRemain(BlockPosition feet, BlockPosition target) =>
            NpcReach.CanRemain(world, registry, feet, target);

        public bool Clear(BlockPosition from, BlockPosition to, bool light = false) =>
            Clear(world, registry, from, to, light);

        // Read-only journal playback uses the same sight rule without
        // allocating a navigation search or sending an interaction to the host.
        public static bool Clear(VoxelWorld world, BlockRegistry registry, BlockPosition from, BlockPosition to,
            bool light = false)
        {
            if (!world.Contains(from) || !world.Contains(to)) return false;
            int ax = Math.Abs(to.X - from.X), ay = Math.Abs(to.Y - from.Y), az = Math.Abs(to.Z - from.Z);
            int sx = Math.Sign(to.X - from.X), sy = Math.Sign(to.Y - from.Y), sz = Math.Sign(to.Z - from.Z);
            int x = 1, y = 1, z = 1;
            while (from != to)
            {
                double tx = ax == 0 ? double.MaxValue : (double)x / ax;
                double ty = ay == 0 ? double.MaxValue : (double)y / ay;
                double tz = az == 0 ? double.MaxValue : (double)z / az;
                double nearest = Math.Min(tx, Math.Min(ty, tz));
                int mask = (tx == nearest ? 1 : 0) | (ty == nearest ? 2 : 0) | (tz == nearest ? 4 : 0);
                for (int sub = mask; sub != 0; sub = (sub - 1) & mask)
                {
                    var test = Offset(from, (sub & 1) != 0 ? sx : 0, (sub & 2) != 0 ? sy : 0, (sub & 4) != 0 ? sz : 0);
                    if (test == to) continue;
                    // ADR 0013: a ray can pass through a column that is not loaded; it sees nothing.
                    if (!world.Contains(test)) return false;
                    var block = registry.Get(world.GetBlock(test));
                    if (light ? block.BlocksLight && block.LightTransmission <= 0 : block.HasGroundCollider) return false;
                }
                if ((mask & 1) != 0) { from = Offset(from, sx, 0, 0); x += 2; }
                if ((mask & 2) != 0) { from = Offset(from, 0, sy, 0); y += 2; }
                if ((mask & 4) != 0) { from = Offset(from, 0, 0, sz); z += 2; }
            }
            return true;
        }

        // With no light callback this is A*. During flight the goal is any reachable
        // dark cell. Dijkstra penalizes bright steps, allowing a short crossing if
        // that is the only exit. A partial search still makes progress on long routes.
        public bool Next(BlockPosition start, BlockPosition goal, out BlockPosition step,
            HashSet<BlockPosition> occupied = null, Func<BlockPosition, int> light = null, int budget = 96,
            BlockPosition? danger = null, NpcMotion motion = NpcMotion.Walk)
        {
            step = start;
            Continuation = default;
            count = queued = 0;
            if (light == null && start == goal) return false;
            Array.Clear(buckets, 0, buckets.Length);
            int best = light == null ? Estimate(start, goal) : light(start);
            OfferKnown(start, start, 0, 0, -1, -1, best);
            int distance = danger.HasValue ? Distance2(start, danger.Value) : 0;
            int fallback = -1;
            int choices = motion == NpcMotion.Walk ? 4 : 6;
            while (queued > 0 && budget-- > 0 && count <= MaxNodes - choices)
            {
                int current = heap[0];
                ref readonly Node n = ref Pop();
                int score = light == null ? Estimate(n.cell, goal) : n.light;
                // On an evenly lit plain the nearest shadow can be beyond this
                // search. Keep moving away from the threat while looking for shade.
                if (danger.HasValue && score <= best && Distance2(n.cell, danger.Value) > distance)
                {
                    distance = Distance2(n.cell, danger.Value);
                    fallback = current;
                }
                if (score < best)
                {
                    best = score;
                    step = n.first;
                    if (light == null ? score == 0 : score <= NpcCatalog.Dark) break;
                }
                // Edges share the origin's hinge for this decision. Avoid
                // probing it for every direction or for closed search nodes.
                // Step already read this cell. Reuse that block only inside this synchronous
                // search. A resumed route still checks the live world on each decision.
                var hinge = motion != NpcMotion.Walk ? default :
                    n.previous < 0 ? HingeAt(n.cell) : HingeAt(n.cell, n.foot);
                for (int i = 0; i < choices; i++)
                {
                    // Local searches run entirely within one decision. A level
                    // walk destination already reached by this search needs no
                    // further voxel or light probes. Recompute grade changes
                    // from the actual source, including overhead clearance.
                    BlockPosition at;
                    BlockId foot = default;
                    int old;
                    bool known;
                    if (motion == NpcMotion.Walk)
                    {
                        var level = Offset(n.cell, Dx[i], 0, Dz[i]);
                        at = level;
                        known = Visited(level, out old);
                        if (known)
                        {
                            if (nodes[old].slot < 0 || nodes[old].cost <= n.cost + 10) continue;
                            foot = nodes[old].foot;
                            if (hinge.X == Dx[i] && hinge.Z == Dz[i] ||
                                BlocksEdge(level, foot, -Dx[i], -Dz[i])) continue;
                        }
                        else
                        {
                            if (!Step(n.cell, hinge, Dx[i], Dz[i], out at, out foot)) continue;
                            if (at != level) known = Visited(at, out old);
                        }
                    }
                    else
                    {
                        if (!Neighbor(n.cell, i, motion, out at)) continue;
                        known = Visited(at, out old);
                    }
                    if (known && nodes[old].slot < 0) continue;
                    if (n.previous < 0 && occupied != null && occupied.Contains(at)) continue;
                    int cost = n.cost + 10 + Math.Abs(n.cell.Y - at.Y) * 3;
                    int value = light == null ? 0 : known ? nodes[old].light : light(at);
                    if (light != null) cost += Math.Max(0, value - NpcCatalog.Dark) * 2;
                    OfferKnown(at, n.previous < 0 ? at : n.first, cost, cost + (light == null ? Estimate(at, goal) : 0),
                        current, known ? old : -1, value, foot);
                }
            }
            if (step == start && fallback >= 0)
            {
                step = nodes[fallback].first;
                if (light != null)
                {
                    var path = new DaylightPath { light = best };
                    for (int i = fallback; nodes[i].cell != step; i = nodes[i].previous)
                    {
                        path.last = path.after;
                        path.after = path.next;
                        path.next = nodes[i].cell;
                    }
                    Continuation = path;
                }
            }
            return step != start;
        }

        static int Estimate(BlockPosition a, BlockPosition b) =>
            10 * (Math.Abs(a.X - b.X) + Math.Abs(a.Z - b.Z)) + 3 * Math.Abs(a.Y - b.Y);

        void Offer(BlockPosition at, BlockPosition first, int cost, int priority, int previous)
        {
            OfferKnown(at, first, cost, priority, previous, Visited(at, out int index) ? index : -1, 0);
        }

        void OfferKnown(BlockPosition at, BlockPosition first, int cost, int priority, int previous, int i, int light, BlockId foot = default)
        {
            int slot, link;
            if (i >= 0)
            {
                if (nodes[i].cost <= cost || nodes[i].slot < 0) return;
                slot = nodes[i].slot;
                link = nodes[i].link;
            }
            else
            {
                i = count++;
                int bucket = Bucket(at);
                link = buckets[bucket];
                buckets[bucket] = i + 1;
                slot = queued++;
            }
            nodes[i] = new Node { cell = at, first = first, cost = cost, priority = priority, previous = previous, light = light, link = link, foot = foot };
            while (slot > 0)
            {
                int parent = (slot - 1) / 2;
                if (nodes[heap[parent]].priority <= priority) break;
                Set(slot, heap[parent]);
                slot = parent;
            }
            Set(slot, i);
        }

        void Set(int slot, int i)
        {
            heap[slot] = i;
            nodes[i].slot = slot;
        }

        ref readonly Node Pop()
        {
            int i = heap[0], last = heap[--queued], slot = 0;
            while (slot * 2 + 1 < queued)
            {
                int child = slot * 2 + 1;
                if (child + 1 < queued && nodes[heap[child + 1]].priority < nodes[heap[child]].priority) child++;
                if (nodes[last].priority <= nodes[heap[child]].priority) break;
                Set(slot, heap[child]);
                slot = child;
            }
            if (queued != 0) Set(slot, last);
            nodes[i].slot = -1;
            return ref nodes[i];
        }
    }

    // One rule for "close enough to talk", shared by the host and every client gate.
    // Measured from the player's feet cell to the resident's interaction cell.
    public static class NpcReach
    {
        // The card, pointer and host all use the player's feet for distance and
        // the same line of sight, including seated and sleeping residents.
        public static bool CanInteract(VoxelWorld world, BlockRegistry registry,
            BlockPosition feet, BlockPosition interactionCell) =>
            Eligible(world, registry, feet, interactionCell, NpcCatalog.Reach);

        // Extra room to lean is for an established meeting only. Every action
        // (including a second Talk) must still pass the ordinary host check.
        public static bool CanRemain(VoxelWorld world, BlockRegistry registry,
            BlockPosition feet, BlockPosition interactionCell) =>
            Eligible(world, registry, feet, interactionCell, NpcCatalog.PresenceRadius);

        static bool Eligible(VoxelWorld world, BlockRegistry registry,
            BlockPosition feet, BlockPosition interactionCell, float radius) =>
            world != null && registry != null && Within(feet, interactionCell, radius) &&
            NpcNavigation.Clear(world, registry, NpcNavigation.Offset(feet, 0, 1, 0),
                NpcNavigation.Offset(interactionCell, 0, 1, 0));

        public static bool Within(BlockPosition playerFeet, BlockPosition interactionCell, float radius = NpcCatalog.Reach) =>
            NpcNavigation.Distance2(playerFeet, interactionCell) <= radius * radius;

        // A head-mounted viewer stands one cell below its eye.
        public static BlockPosition FeetFromEye(BlockPosition eye) => NpcNavigation.Offset(eye, 0, -1, 0);
    }
}
