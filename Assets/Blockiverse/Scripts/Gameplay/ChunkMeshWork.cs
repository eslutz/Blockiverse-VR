using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    /// <summary>
    /// Works out one chunk's surface away from the thread that owns the world. Take a frozen copy of
    /// everything the surface depends on, run it anywhere, read the results, then release it. The
    /// result is what <see cref="ChunkMeshBuilder"/> would have made at the moment of the copy.
    /// Reused, so a chunk leaves next to no garbage behind.
    /// </summary>
    public sealed class ChunkMeshWork
    {
        readonly VoxelWorld world;
        readonly VoxelSkyLightMap light;
        readonly VoxelEmitterIndex emitters;
        readonly BlockRegistry registry;
        readonly VoxelWorld.Snapshot blocks;
        readonly VoxelSkyLightMap sky;
        readonly List<BlockPosition> lamps = new();
        readonly ChunkMeshBuilder.Buffers buffers = new();
        readonly ChunkSightlines.Scratch sight = new();
        ChunkMeshData fluid, foliage;

        public ChunkMeshWork(VoxelWorld world, BlockRegistry registry, VoxelSkyLightMap light, VoxelEmitterIndex emitters)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            this.light = light ?? throw new ArgumentNullException(nameof(light));
            this.emitters = emitters ?? throw new ArgumentNullException(nameof(emitters));
            if (world.ChunkSize != 16) throw new ArgumentException("Needs 16-block chunks.", nameof(world));
            blocks = new VoxelWorld.Snapshot(world);
            sky = VoxelSkyLightMap.CreateWindow(light, blocks.World);
        }

        public ChunkCoordinate Chunk { get; private set; }
        /// <summary>The blocks the result was made from. Read only, and gone after the release.</summary>
        public VoxelWorld Blocks => blocks.World;
        public ulong Openings { get; private set; }
        public ChunkMeshData Terrain { get; private set; }
        public ChunkMeshData Fluid => fluid;
        public ChunkMeshData Foliage => foliage;
        internal MeshLightReads Reads;

        /// <summary>Owned by this work item until release, just like Terrain.</summary>
        public DistantChunkMesh Distant { get; private set; }
        public bool DistantReady { get; private set; }
        bool coarse;
        bool grovePlants;
        internal bool PreparedDistant { get; private set; }

        /// <summary>On the thread that owns the world.</summary>
        public void Take(ChunkCoordinate chunk, bool prepareDistant = false, bool coarse = false, bool grovePlants = true)
        {
            const int size = 16, reach = ChunkMeshBuilder.EmitterPadding, probe = ChunkRebuildQueue.ProbePadding;
            const int fluid = ChunkMeshBuilder.FluidPadding, depth = FluidSubmersion.OpticalScanCells;
            int x = chunk.X * size, y = chunk.Y * size, z = chunk.Z * size;
            Chunk = chunk;
            PreparedDistant = prepareDistant;
            this.coarse = coarse;
            this.grovePlants = grovePlants;
            DistantReady = false;
            if (prepareDistant) Distant ??= new DistantChunkMesh();
            blocks.Take(x - reach, z - reach, x + size - 1 + reach, z + size - 1 + reach,
                new BlockPosition(x - fluid, y - fluid, z - fluid),
                // The light in water depends on how high its surface is.
                new BlockPosition(x + size - 1 + fluid, y + size - 1 + fluid + depth, z + size - 1 + fluid));
            sky.CopyWindow(light, x - probe, z - probe, size + 2 * probe);
            lamps.Clear();
            buffers.VisualStakes = ChunkMeshBuilder.CollectEmitters(world, chunk, emitters, lamps);
        }

        /// <summary>On any one thread.</summary>
        public void Run()
        {
            Openings = ChunkSightlines.Openings(blocks.World, registry, Chunk, sight);
            Terrain = ChunkMeshBuilder.Build(buffers, blocks.World, registry, Chunk, out fluid, out foliage, sky, lamps,
                grovePlants: grovePlants, reads: Reads);
            if (PreparedDistant)
                DistantReady = Distant.Build(blocks.World, registry, Chunk, Terrain, Fluid, coarse);
        }

        /// <summary>On the thread that owns the world, once nothing reads the results any more.</summary>
        public void Release()
        {
            blocks.Release();
            Reads = null;
            Terrain = fluid = foliage = null;
        }
    }
}
