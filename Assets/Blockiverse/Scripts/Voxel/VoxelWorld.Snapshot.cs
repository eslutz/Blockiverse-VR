using System;
using System.Collections.Generic;

namespace Blockiverse.Voxel
{
    public sealed partial class VoxelWorld
    {
        /// <summary>
        /// The blocks around one chunk as they are right now, for a worker thread to read while the
        /// game goes on changing the world. It shares the stored blocks instead of copying them: a
        /// write to a shared piece first gives the live world its own copy of that piece.
        ///
        /// Take and release it on the thread that owns the world. In between, one other thread may
        /// read <see cref="World"/>. Columns outside the window read as air or as not loaded, so take
        /// a window as wide as the reader looks. It always holds the full height.
        /// </summary>
        public sealed class Snapshot
        {
            readonly VoxelWorld source;
            readonly List<Chunk> shared = new();
            readonly List<int> filled = new();
            readonly List<long> loaded = new();
            readonly Stack<Chunk[]> spare = new();
            readonly Dictionary<BlockPosition, int> flows = new();

            public Snapshot(VoxelWorld source)
            {
                this.source = source ?? throw new ArgumentNullException(nameof(source));
                World = new VoxelWorld(source.Bounds, source.ChunkSize, source.Seed, source.TerrainRevision);
            }

            /// <summary>Read only. Editing it would reach into the live world's blocks.</summary>
            public VoxelWorld World { get; }
            public bool Taken { get; private set; }

            /// <summary>Copies the columns between two corners, both included. Heights of running
            /// water are copied only in the box between <paramref name="flowMin"/> and
            /// <paramref name="flowMax"/>, rounded out to whole pieces.</summary>
            public void Take(int minX, int minZ, int maxX, int maxZ, BlockPosition flowMin, BlockPosition flowMax)
            {
                if (Taken) throw new InvalidOperationException("Release the snapshot first.");
                Taken = true;
                World.levels = source.levels == null ? null : flows;
                for (int cz = minZ >> Shift; cz <= maxZ >> Shift; cz++)
                for (int cx = minX >> Shift; cx <= maxX >> Shift; cx++)
                {
                    bool core = cx >= 0 && cz >= 0 && cx < source.chunksX && cz < source.chunksZ;
                    Chunk[] from = core ? source.chunks : source.Column(cx, cz), to = World.chunks;
                    if (from == null) continue;
                    if (!core)
                    {
                        to = spare.Count > 0 ? spare.Pop() : new Chunk[source.chunksY];
                        World.frontier.Add(ColumnKey(cx, cz), to);
                        loaded.Add(ColumnKey(cx, cz));
                    }
                    bool flowing = source.levels != null && source.levels.Count > 0 &&
                        cx >= flowMin.X >> Shift && cx <= flowMax.X >> Shift && cz >= flowMin.Z >> Shift && cz <= flowMax.Z >> Shift;
                    for (int cy = 0; cy < source.chunksY; cy++)
                    {
                        int at = core ? source.ChunkIndex(cx, cy, cz) : cy;
                        var chunk = from[at];
                        if (chunk == null) continue;
                        to[at] = chunk;
                        chunk.Readers++;
                        shared.Add(chunk);
                        if (core) filled.Add(at);
                        if (flowing && cy >= flowMin.Y >> Shift && cy <= flowMax.Y >> Shift) CopyFlows(chunk, cx << Shift, cy << Shift, cz << Shift);
                        if (source.blockStates.Count > 0) CopyFacings(chunk, cx << Shift, cy << Shift, cz << Shift);
                    }
                }
                World.lastKey = long.MinValue;
            }

            // Copy sparse orientation along with the palette, never read the
            // mutable state map from a worker. Most palettes have no stairs.
            void CopyFacings(Chunk chunk, int x, int y, int z)
            {
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (!BlockState.IsStair(chunk.Palette[i])) continue;
                    for (int j = 0; j < CellsPerChunk; j++)
                    {
                        if (!BlockState.IsStair(chunk.Get(j))) continue;
                        var p = new BlockPosition(x + (j & Mask), y + (j >> (2 * Shift)), z + (j >> Shift & Mask));
                        if (source.blockStates.TryGetValue(p, out int state)) World.blockStates[p] = state;
                    }
                    break;
                }
            }

            // Heights change without a change of block, so these cannot be shared.
            void CopyFlows(Chunk chunk, int x0, int y0, int z0)
            {
                ulong running = 0;
                for (int i = 0; i < chunk.Count; i++)
                    if (FluidBlocks.IsFlow(chunk.Palette[i])) running |= 1UL << Math.Min(i, 63);
                if (running == 0) return;
                for (int local = 0; local < CellsPerChunk; local++)
                {
                    int entry = chunk.Cells == null ? 0 : chunk.Cells[local];
                    if ((running >> Math.Min(entry, 63) & 1) == 0) continue;
                    var cell = new BlockPosition(x0 + (local & Mask), y0 + (local >> (2 * Shift)), z0 + (local >> Shift & Mask));
                    if (source.levels.TryGetValue(cell, out int level)) flows[cell] = level;
                }
            }

            /// <summary>Call after the reader has finished.</summary>
            public void Release()
            {
                if (!Taken) return;
                Taken = false;
                foreach (var chunk in shared) chunk.Readers--;
                foreach (int at in filled) World.chunks[at] = null;
                foreach (long key in loaded)
                {
                    if (!World.frontier.Remove(key, out var column)) continue;
                    Array.Clear(column, 0, column.Length);
                    spare.Push(column);
                }
                shared.Clear();
                filled.Clear();
                loaded.Clear();
                flows.Clear();
                World.blockStates.Clear();
                World.lastKey = long.MinValue;
                World.lastColumn = null;
            }
        }
    }
}
