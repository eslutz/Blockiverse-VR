using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    /// <summary>
    /// Finds the chunks a viewer could possibly see through open cells. Caves and buried rock
    /// fill most of the view volume and none of the picture.
    ///
    /// The answer is conservative: a chunk it leaves out cannot contribute a pixel. A sight line
    /// is straight, so along each axis it only ever moves away from the eye. The walk follows every
    /// such path from chunk to chunk, and passes through a chunk only between faces that open cells
    /// connect. Unknown chunks count as open.
    /// </summary>
    public sealed class ChunkSightlines
    {
        /// <summary>Six bits for each entry face: the faces that open cells connect it to.</summary>
        public const ulong Open = (1UL << 36) - 1;
        // Eyes sit either side of the head, and the near plane ahead of it.
        const float SeedMargin = .5f;
        const int Cells = 4096;
        /// <summary>How far the walk goes. Farther chunks count as reached: the camera's far plane is nearer.</summary>
        public const int RangeChunks = 34;

        // Pairs share an axis, so face ^ 1 is the opposite side.
        static readonly int[] StepX = { 1, -1, 0, 0, 0, 0 };
        static readonly int[] StepY = { 0, 0, 1, -1, 0, 0 };
        static readonly int[] StepZ = { 0, 0, 0, 0, 1, -1 };

        readonly Dictionary<(int x, int z), ulong[]> columns = new();
        readonly int layers, chunkSize;
        readonly Scratch scratch = new();
        ulong[][] grid = Array.Empty<ulong[]>();
        byte[] entered = Array.Empty<byte>();
        int[] queue = Array.Empty<int>();
        int minX, minZ, width, depth;

        /// <summary>Working memory for <see cref="Openings(VoxelWorld, BlockRegistry, ChunkCoordinate, Scratch)"/>, one per thread.</summary>
        public sealed class Scratch
        {
            internal readonly bool[] Open = new bool[Cells];
            internal readonly int[] Stack = new int[Cells];
            // Kept here so a rebuild does not allocate them again.
            internal readonly Predicate<BlockId> Hides, Passes;
            internal BlockRegistry Registry;

            public Scratch()
            {
                Hides = id => HidesBehind(Registry.Get(id));
                Passes = id => !HidesBehind(Registry.Get(id));
            }
        }

        public ChunkSightlines(int worldHeight, int chunkSize)
        {
            if (chunkSize != 16) throw new ArgumentException("Sight lines need 16-block chunks.", nameof(chunkSize));
            this.chunkSize = chunkSize;
            layers = (worldHeight + chunkSize - 1) / chunkSize;
        }

        // A chimney over a hearth is an open frame or a hood, and the mesher draws what is behind it.
        // Its shape depends on blocks in other chunks, so every chimney counts as open here.
        static bool HidesBehind(BlockDefinition block) => block.OccludesFaces && block.Id != BlockRegistry.Chimney;

        /// <summary>Which faces of a chunk are joined by cells that hide nothing behind them.</summary>
        public ulong Openings(VoxelWorld world, BlockRegistry registry, ChunkCoordinate chunk) =>
            Openings(world, registry, chunk, scratch);

        public static ulong Openings(VoxelWorld world, BlockRegistry registry, ChunkCoordinate chunk, Scratch scratch)
        {
            const int chunkSize = 16;
            bool[] open = scratch.Open;
            int[] stack = scratch.Stack;
            scratch.Registry = registry;
            if (!world.ChunkPaletteMatches(chunk, scratch.Hides)) return Open;
            int x0 = chunk.X * chunkSize, y0 = chunk.Y * chunkSize, z0 = chunk.Z * chunkSize;
            // Solid ground is the most common chunk of all, and its palette already says so.
            if (world.Contains(new BlockPosition(x0, y0, z0)) && world.Contains(new BlockPosition(x0 + 15, y0 + 15, z0 + 15)) &&
                !world.ChunkPaletteMatches(chunk, scratch.Passes)) return 0;
            int free = 0;
            for (int i = 0; i < Cells; i++)
            {
                var cell = new BlockPosition(x0 + (i & 15), y0 + (i >> 8), z0 + (i >> 4 & 15));
                if (open[i] = !world.Contains(cell) || !HidesBehind(registry.Get(world.GetBlock(cell)))) free++;
            }
            if (free == 0) return 0;
            ulong links = 0;
            for (int start = 0; start < Cells && links != Open; start++)
            {
                if (!open[start]) continue;
                ulong faces = 0;
                int top = 0;
                stack[top++] = start;
                open[start] = false;
                while (top > 0)
                {
                    int cell = stack[--top], x = cell & 15, z = cell >> 4 & 15, y = cell >> 8;
                    for (int f = 0; f < 6; f++)
                    {
                        int nx = x + StepX[f], ny = y + StepY[f], nz = z + StepZ[f];
                        if (((nx | ny | nz) & ~15) != 0)
                        {
                            faces |= 1UL << f;
                            continue;
                        }
                        int next = nx | nz << 4 | ny << 8;
                        if (!open[next]) continue;
                        open[next] = false;
                        stack[top++] = next;
                    }
                }
                for (int f = 0; f < 6; f++)
                    if ((faces >> f & 1) != 0) links |= faces << 6 * f;
            }
            return links;
        }

        /// <summary>Records a chunk's openings. Returns true if it gained one, which can reveal chunks.</summary>
        public bool Set(ChunkCoordinate chunk, ulong openings)
        {
            if (chunk.Y < 0 || chunk.Y >= layers) return false;
            if (!columns.TryGetValue((chunk.X, chunk.Z), out var column))
            {
                columns[(chunk.X, chunk.Z)] = column = new ulong[layers];
                Array.Fill(column, Open);
            }
            bool gained = (openings & ~column[chunk.Y]) != 0;
            column[chunk.Y] = openings;
            return gained;
        }

        public void ForgetColumn(int x, int z) => columns.Remove((x, z));
        public void Clear() => columns.Clear();

        /// <summary>The chunks a walk from this eye starts in. The answer only depends on these.</summary>
        public void EyeChunks(Vector3 eye, out Vector3Int low, out Vector3Int high)
        {
            low = new Vector3Int(Chunk(eye.x - SeedMargin), Mathf.Clamp(Chunk(eye.y - SeedMargin), -1, layers), Chunk(eye.z - SeedMargin));
            high = new Vector3Int(Chunk(eye.x + SeedMargin), Mathf.Clamp(Chunk(eye.y + SeedMargin), -1, layers), Chunk(eye.z + SeedMargin));
        }

        /// <summary>Walks outward from the eye. <see cref="Reached"/> answers from the last walk.</summary>
        public void Walk(Vector3 eye)
        {
            // One open layer below and one above the world, for an eye outside it.
            EyeChunks(eye, out var low, out var high);
            int ax = low.x, ay = low.y, az = low.z, bx = high.x, by = high.y, bz = high.z;
            int maxX = bx, maxZ = bz;
            // Paths only lead away from the eye, so nothing inside the range is missed by stopping there.
            int lowX = ax - RangeChunks, highX = bx + RangeChunks, lowZ = az - RangeChunks, highZ = bz + RangeChunks;
            minX = ax;
            minZ = az;
            foreach (var key in columns.Keys)
            {
                if (key.x < lowX || key.x > highX || key.z < lowZ || key.z > highZ) continue;
                minX = Math.Min(minX, key.x);
                minZ = Math.Min(minZ, key.z);
                maxX = Math.Max(maxX, key.x);
                maxZ = Math.Max(maxZ, key.z);
            }
            width = maxX - minX + 1;
            depth = maxZ - minZ + 1;
            int area = width * depth, tall = layers + 2, count = area * tall;
            if (grid.Length < area) grid = new ulong[area][];
            else Array.Clear(grid, 0, grid.Length);
            if (entered.Length < count) entered = new byte[count];
            else Array.Clear(entered, 0, entered.Length);
            foreach (var pair in columns)
            {
                int x = pair.Key.x - minX, z = pair.Key.z - minZ;
                if (x >= 0 && x < width && z >= 0 && z < depth) grid[x + z * width] = pair.Value;
            }

            int head = 0, tail = 0;
            // Bit 6 marks an eye chunk. Bit 7 marks a chunk waiting in the queue.
            for (int y = ay; y <= by; y++)
            for (int z = az; z <= bz; z++)
            for (int x = ax; x <= bx; x++)
            {
                int at = x - minX + width * (z - minZ + depth * (y + 1));
                entered[at] = 1 << 6 | 1 << 7;
                Push(at);
            }
            while (head != tail)
            {
                int at = queue[head];
                head = (head + 1) % queue.Length;
                byte state = entered[at] &= 0x7f;
                int cell = at % area, y = at / area - 1, x = cell % width + minX, z = cell / width + minZ;
                ulong links = y < 0 || y >= layers || grid[cell] == null ? Open : grid[cell][y];
                ulong exits = (state & 1 << 6) != 0 ? 63UL : 0UL;
                for (int f = 0; f < 6 && exits != 63; f++)
                    if ((state >> f & 1) != 0) exits |= links >> 6 * f & 63;
                if ((exits & 1) != 0 && x >= ax && x < maxX) Enter(at + 1, 1);
                if ((exits & 2) != 0 && x <= bx && x > minX) Enter(at - 1, 0);
                if ((exits & 4) != 0 && y >= ay && y < layers) Enter(at + area, 3);
                if ((exits & 8) != 0 && y <= by && y >= 0) Enter(at - area, 2);
                if ((exits & 16) != 0 && z >= az && z < maxZ) Enter(at + width, 5);
                if ((exits & 32) != 0 && z <= bz && z > minZ) Enter(at - width, 4);
            }

            void Enter(int at, int face)
            {
                byte state = entered[at];
                if ((state >> face & 1) != 0) return;
                entered[at] = (byte)(state | 1 << face | 1 << 7);
                // Already queued: the new entry is handled with the others.
                if ((state & 1 << 7) == 0) Push(at);
            }

            void Push(int at)
            {
                // A queued chunk is never queued twice, so the count of chunks bounds the ring.
                if (queue.Length <= count)
                {
                    queue = new int[count + 1];
                    head = tail = 0;
                }
                queue[tail] = at;
                tail = (tail + 1) % queue.Length;
            }
        }

        /// <summary>Whether the last walk reached a chunk. Chunks outside its area count as reached.</summary>
        public bool Reached(ChunkCoordinate chunk)
        {
            int x = chunk.X - minX, z = chunk.Z - minZ, y = chunk.Y + 1;
            if (x < 0 || z < 0 || y < 0 || x >= width || z >= depth || y >= layers + 2) return true;
            return entered[x + width * (z + depth * y)] != 0;
        }

        int Chunk(float at) => Mathf.FloorToInt(at / chunkSize);
    }
}
