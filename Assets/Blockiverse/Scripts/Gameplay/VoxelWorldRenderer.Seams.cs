using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    // A column that loads or leaves changes the edges of its neighbours: faces between them, light
    // and water. Rebuilding every neighbour each time meshed a far column up to nine times while the
    // ones around it arrived. A far neighbour now waits until everything that reaches it is there.
    // A near one is rebuilt at once, as before.
    public sealed partial class VoxelWorldRenderer
    {
        // Light from a lamp can cross a whole column.
        const int SeamReach = 2;
        // Two more than where the far picture starts, so a column is finished before it is seen up close.
        const int NearSeamChunks = DistantChunks + 2;

        // Columns whose edges are out of date, with the layers that are.
        readonly Dictionary<(int x, int z), ulong> staleSeams = new();
        readonly Dictionary<(int x, int z), ulong> seamScratch = new();
        readonly List<(int x, int z)> seamKeys = new();
        // Neighbours of a column that left, now open on that side. Nobody sees the missing faces from
        // the neighbour's own side.
        readonly HashSet<(int x, int z, int goneX, int goneZ)> openSides = new();

        /// <summary>Columns that wait for their surroundings before their edges are rebuilt.</summary>
        public int WaitingSeamCount => staleSeams.Count;

        void ResetSeams()
        {
            staleSeams.Clear();
            openSides.Clear();
        }

        bool IsLoaded(int x, int z) => world.Contains(new BlockPosition(x * world.ChunkSize, 0, z * world.ChunkSize));

        // Only face neighbours create open sides. Four keyed removals avoid
        // scanning every seam and allocating a capturing predicate per column.
        void ClearSides(int x, int z, bool returning = false)
        {
            Clear(x - 1, z);
            Clear(x + 1, z);
            Clear(x, z - 1);
            Clear(x, z + 1);

            void Clear(int nx, int nz) => openSides.Remove(returning ? (nx, nz, x, z) : (x, z, nx, nz));
        }

        void ColumnChanged(int chunkX, int chunkZ, bool gone)
        {
            if (ViewerChunk() is not ChunkCoordinate eye)
            {
                rebuildQueue.MarkColumn(chunkX, chunkZ);
                return;
            }
            seamScratch.Clear();
            rebuildQueue.CollectColumn(chunkX, chunkZ, seamScratch);
            if (gone)
            {
                staleSeams.Remove((chunkX, chunkZ));
                ClearSides(chunkX, chunkZ);
            }
            else
            {
                ClearSides(chunkX, chunkZ, returning: true);
                if (seamScratch.Remove((chunkX, chunkZ), out ulong own)) MarkLayers(chunkX, chunkZ, own);
            }
            foreach (var pair in seamScratch)
            {
                staleSeams.TryGetValue(pair.Key, out ulong layers);
                staleSeams[pair.Key] = layers | pair.Value;
                bool beside = Math.Abs(pair.Key.x - chunkX) + Math.Abs(pair.Key.z - chunkZ) == 1;
                if (gone && beside) openSides.Add((pair.Key.x, pair.Key.z, chunkX, chunkZ));
            }
            // Only columns within reach of this one can have become ready.
            for (int z = chunkZ - SeamReach; z <= chunkZ + SeamReach; z++)
            for (int x = chunkX - SeamReach; x <= chunkX + SeamReach; x++)
                CloseSeam(x, z, eye);
        }

        // After the viewer moved into another column.
        void CloseSeams(ChunkCoordinate eye)
        {
            seamKeys.Clear();
            seamKeys.AddRange(staleSeams.Keys);
            foreach (var (x, z) in seamKeys) CloseSeam(x, z, eye);
        }

        void CloseSeam(int x, int z, ChunkCoordinate eye)
        {
            if (!staleSeams.TryGetValue((x, z), out ulong layers)) return;
            if (!Within(new ChunkCoordinate(x, 0, z), eye, NearSeamChunks) && !Surrounded(x, z) && !SeesOpenSide(x, z, eye))
                return;
            staleSeams.Remove((x, z));
            ClearSides(x, z);
            MarkLayers(x, z, layers);
        }

        bool Surrounded(int x, int z)
        {
            for (int dz = -SeamReach; dz <= SeamReach; dz++)
            for (int dx = -SeamReach; dx <= SeamReach; dx++)
                if (!IsLoaded(x + dx, z + dz)) return false;
            return true;
        }

        bool SeesOpenSide(int x, int z, ChunkCoordinate eye) =>
            SeesOpenSide(x, z, 1, 0, eye) || SeesOpenSide(x, z, -1, 0, eye) ||
            SeesOpenSide(x, z, 0, 1, eye) || SeesOpenSide(x, z, 0, -1, eye);

        bool SeesOpenSide(int x, int z, int dx, int dz, ChunkCoordinate eye) =>
            openSides.Contains((x, z, x + dx, z + dz)) && (eye.X - x) * dx + (eye.Z - z) * dz > 0;

        void MarkLayers(int x, int z, ulong layers)
        {
            for (int y = 0; layers != 0; y++, layers >>= 1)
                if ((layers & 1) != 0) rebuildQueue.MarkDirty(new ChunkCoordinate(x, y, z));
        }
    }
}
