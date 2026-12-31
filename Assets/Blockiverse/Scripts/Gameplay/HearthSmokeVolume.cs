using System.Collections.Generic;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Gameplay
{
    // Client-local smoke. A coarse connected air volume feeds the renderer, independent
    // of light selection and particle lifetimes. One step per weather poll (5 Hz).
    public sealed class HearthSmokeVolume
    {
        public const int MaxSources = 8;
        public const int MaxCells = 512;
        static readonly BlockPosition Up = new(0, 1, 0);
        static readonly BlockPosition[] Directions =
        {
            Up, new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1), new(0, -1, 0)
        };

        readonly List<BlockPosition> sources = new(MaxSources);
        readonly List<BlockPosition> exits = new(MaxSources);
        readonly int[] loads = new int[MaxSources];
        readonly int[] rooms = new int[MaxSources];
        readonly int[] groups = new int[MaxSources];
        readonly float[] scales = new float[MaxSources];
        readonly List<BlockPosition> footprint = new(HearthLayout.MaxSections);
        readonly int[] rises = new int[MaxSources];
        readonly HashSet<BlockPosition> stream = new();
        readonly Dictionary<BlockPosition, int> enclosed = new(MaxCells);
        readonly Dictionary<BlockPosition, float> density = new(MaxCells);
        readonly List<BlockPosition> occupied = new(MaxCells);
        readonly List<BlockPosition> queue = new(MaxCells);
        readonly Dictionary<BlockPosition, int> parent = new(MaxCells);
        readonly float[] peak = new float[MaxSources * MaxCells];
        int refresh;

        public int Count => occupied.Count;
        public int OutletCount => exits.Count;
        public int OutletLoad(int index) => loads[index];
        public int FireCount => sources.Count;
        public int FireRise(int index) => rises[index];
        public BlockPosition Fire(int index) => sources[index];
        public bool SameHearth(int a, int b) => groups[a] == groups[b];
        public float FireScale(int index) => scales[index];
        public BlockPosition Cell(int index) => occupied[index];
        public BlockPosition Outlet(int index) => exits[index];
        public float Density(BlockPosition cell) => density.TryGetValue(cell, out float f) ? f : 0;
        public void Invalidate() => refresh = 0;

        public void Clear()
        {
            sources.Clear();
            exits.Clear();
            density.Clear();
            occupied.Clear();
            stream.Clear();
            enclosed.Clear();
            refresh = 0;
        }

        static bool Air(VoxelWorld world, BlockPosition cell)
        {
            if (!world.TryGetLoadedBlock(cell, out var block)) return false;
            if (block == B.Air) return true;
            if (block == B.Campfire || block == B.Fireplace || block == B.Chimney) return false;
            if (Furniture.IsDoor(block)) return Furniture.IsOpen(block);
            return B.Default.TryGet(block, out var def) && !def.IsSolid &&
                !def.HasGroundCollider && def.Category != BlockCategory.Fluid;
        }

        bool TopologyChanged(List<BlockPosition> fires)
        {
            // Distances can reorder the same nearby fires as the viewer turns.
            if (--refresh <= 0 || sources.Count != fires.Count) return true;
            for (int i = 0; i < sources.Count; ++i)
                if (!sources.Contains(fires[i])) return true;
            return false;
        }

        bool OpenFlue(VoxelWorld world, VoxelSkyLightMap sky, BlockPosition cell, out BlockPosition mouth)
        {
            mouth = cell + Up;
            if (!world.TryGetLoadedBlock(mouth, out var block) || block != B.Chimney) return false;
            do mouth += Up;
            while (world.TryGetLoadedBlock(mouth, out block) && block == B.Chimney);
            return Air(world, mouth) && !sky.StopsPrecipitation(mouth.X + .5f, mouth.Y + .5f, mouth.Z + .5f);
        }

        void Vent(BlockPosition p)
        {
            int i = exits.IndexOf(p);
            if (i < 0)
            {
                i = exits.Count;
                exits.Add(p);
            }
            loads[i]++;
            stream.Add(p);
        }

        // Follow the shared hood across cold sections too. Each burning cell
        // contributes one unit of draft, whether it has a private flue or not.
        // The footprint search runs only on a topology refresh and remains local.
        void TraceGroup(VoxelWorld world, VoxelSkyLightMap sky, int start)
        {
            var first = sources[start];
            var type = world.GetBlock(first);
            if (!HearthLayout.Collect(world, first, type, footprint))
            {
                // An oversized group has no shared hood. Never choose a
                // different outlet because viewer distance reordered sources.
                footprint.Clear();
                footprint.Add(first);
            }
            var hood = type == B.Fireplace ? HearthLayout.Describe(world, first) : default;
            BlockPosition? vent = null;
            if (hood.Rise == 0)
            {
                foreach (var p in footprint)
                    if (OpenFlue(world, sky, p, out var cap)) { vent = cap; break; }
            }
            for (int i = start; i < sources.Count; ++i)
            {
                var fire = sources[i];
                if (groups[i] >= 0 || !footprint.Contains(fire)) continue;
                groups[i] = start;
                scales[i] = HearthLayout.Scale(HearthLayout.Connections(world, fire, type, burningOnly: true));
                rises[i] = hood.Rise;
                // A hood has a single throat. Its exposed shoulders must
                // never become alternate outlets, even with a blocked stack.
                if (hood.Rise > 0)
                    Trace(world, sky, fire, i, MaxCells - enclosed.Count, hood.Stack);
                else if (vent.HasValue)
                    Vent(OpenFlue(world, sky, fire, out var here) ? here : vent.Value);
                else
                    Trace(world, sky, fire, i, System.Math.Min(MaxCells, MaxCells - enclosed.Count + 1));
            }
        }

        bool TrySpill(VoxelWorld world, BlockPosition fire, int top, out BlockPosition inlet)
        {
            inlet = default;
            int best = int.MaxValue;
            foreach (var cell in footprint)
            {
                int distance = System.Math.Abs(cell.X - fire.X) + System.Math.Abs(cell.Z - fire.Z);
                if (distance >= best) continue;
                for (int y = top; y >= fire.Y && distance < best; --y)
                for (int side = 1; side <= 4; ++side)
                {
                    var p = new BlockPosition(cell.X, y, cell.Z) + Directions[side];
                    if (!Air(world, p)) continue;
                    inlet = p;
                    best = distance;
                    if (best == 0) return true;
                    break;
                }
            }
            return best < int.MaxValue;
        }

        // Vertical flues are sealed to adjoining rooms. A blocked cap backs smoke
        // up into the source room, never sideways through a chimney wall.
        void Trace(VoxelWorld world, VoxelSkyLightMap sky, BlockPosition fire, int source, int limit, BlockPosition? hood = null)
        {
            var inlet = fire + Up;
            var mouth = (hood ?? fire) + Up;
            while (world.TryGetLoadedBlock(mouth, out var id) && id == B.Chimney) mouth += Up;
            if (Air(world, mouth)) inlet = mouth;
            else
            {
                // An interior fire can be ringed by cold masonry. Back up
                // through any open face of the common firebox, below its hood.
                if (!TrySpill(world, fire, hood?.Y ?? fire.Y, out inlet)) return;
            }

            if (enclosed.TryGetValue(inlet, out var layerId))
            {
                ++rooms[layerId / MaxCells];
                stream.Add(inlet);
                return;
            }
            queue.Clear();
            parent.Clear();
            queue.Add(inlet);
            parent.Add(inlet, -1);
            int ceiling = inlet.Y;
            for (int i = 0; i < queue.Count; i++)
            {
                var cell = queue[i];
                // The precipitation column includes glass roofs, unlike skylight.
                if (!sky.StopsPrecipitation(cell.X + .5f, cell.Y + .5f, cell.Z + .5f))
                {
                    Vent(cell);
                    for (int n = i; n >= 0; n = parent[queue[n]]) stream.Add(queue[n]);
                    return;
                }
                if (cell.Y > ceiling) ceiling = cell.Y;
                for (int k = 0; k < Directions.Length && queue.Count < limit; k++)
                {
                    var next = cell + Directions[k];
                    if (next.Y < fire.Y || parent.ContainsKey(next)) continue;
                    if (k == 0)
                        while (world.TryGetLoadedBlock(next, out var channel) && channel == B.Chimney)
                            next += Up;
                    if (parent.ContainsKey(next) || !Air(world, next)) continue;
                    parent.Add(next, i);
                    queue.Add(next);
                }
            }

            // A sealed volume fills downwards, with denser smoke above the fire.
            rooms[source] = 1;
            for (int i = 0; i < queue.Count && enclosed.Count < MaxCells; i++)
            {
                var p = queue[i];
                int layer = source * MaxCells + System.Math.Min(MaxCells - 1, ceiling - p.Y);
                enclosed.TryAdd(p, layer);
                if (p.X == inlet.X && p.Z == inlet.Z && p.Y >= inlet.Y) stream.Add(p);
            }
        }

        public void Step(VoxelWorld world, VoxelSkyLightMap sky, List<BlockPosition> fires)
        {
            if (world == null || sky == null) { Clear(); return; }
            if (TopologyChanged(fires))
            {
                sources.Clear();
                stream.Clear();
                exits.Clear();
                enclosed.Clear();
                refresh = 10;
                int count = System.Math.Min(fires.Count, MaxSources);
                System.Array.Clear(loads, 0, MaxSources);
                for (int i = 0; i < count; i++)
                {
                    sources.Add(fires[i]);
                    groups[i] = -1;
                }
                for (int i = 0; i < count; ++i)
                    if (groups[i] < 0) TraceGroup(world, sky, i);
            }

            // Read all layer peaks once, rather than searching the room per cell.
            if (enclosed.Count != 0)
            {
                System.Array.Clear(peak, 0, sources.Count * MaxCells);
                foreach (var pair in enclosed)
                    peak[pair.Value] = System.Math.Max(peak[pair.Value], Density(pair.Key));
            }
            // Reuse the same sparse storage while the room slowly clears.
            for (int i = occupied.Count - 1; i >= 0; --i)
            {
                var p = occupied[i];
                float current = density[p];
                bool plume = stream.Contains(p);
                bool sealedRoom = enclosed.TryGetValue(p, out int layer);
                float fill = sealedRoom && Filling(layer) ? .88f : 0f;
                float target = plume ? System.Math.Max(fill, .34f) : fill;
                int firesInRoom = sealedRoom ? rooms[layer / MaxCells] : 1;
                float next = current < target ? System.Math.Min(target, current + firesInRoom * (plume ? .085f : .012f))
                    : System.Math.Max(target, current - .038f);
                if (next > 0f && Air(world, p)) density[p] = next;
                else
                {
                    density.Remove(p);
                    occupied[i] = occupied[occupied.Count - 1];
                    occupied.RemoveAt(occupied.Count - 1);
                }
            }
            foreach (var p in stream) Add(p, .08f);
            foreach (var cell in enclosed)
                if (Filling(cell.Value))
                    Add(cell.Key, .012f * rooms[cell.Value / MaxCells]);
        }

        bool Filling(int layer) => layer % MaxCells == 0 || peak[layer - 1] >= .5f;

        void Add(BlockPosition p, float initial)
        {
            if (occupied.Count >= MaxCells || !density.TryAdd(p, initial)) return;
            occupied.Add(p);
        }
    }
}
