using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Gameplay
{
    public sealed partial class VoxelWorldRenderer : MonoBehaviour, Blockiverse.Networking.IVoxelWorldRenderer
    {
        const int LargeDirtyRebuildWarningThreshold = 2 * DefaultVisualRebuildBudget;
        double nextRebuildWarning;

        static readonly ProfilerMarker RebuildAllMarker = new("Blockiverse.VoxelWorldRenderer.RebuildAll");
        static readonly ProfilerMarker RebuildDirtyMarker = new("Blockiverse.VoxelWorldRenderer.RebuildDirty");
        static readonly ProfilerMarker RebuildChunkMarker = new("Blockiverse.VoxelWorldRenderer.RebuildChunk");
        static readonly ProfilerMarker UploadMarker = new("Blockiverse.VoxelWorldRenderer.Upload");

        // MeshCollider cooking is the expensive part of a rebuild on Quest; cap how many colliders
        // are rebaked per rendered frame and let the rest catch up over later frames.
        public const int DefaultColliderRebuildBudget = 4;
        public const int DefaultVisualRebuildBudget = 8;

        // Provide a collidable landing area immediately. The rest of the view is built
        // incrementally while the loading screen still owns input.
        public const int DefaultSpawnRegionRadiusChunks = 1;

        readonly Dictionary<ChunkCoordinate, GameObject> chunkObjects = new();
        // Per-chunk fluid child: renders fluid faces and carries a contact-excluded collider so
        // rays can target water (drink/fill/scoop) while players and props pass through it.
        readonly Dictionary<ChunkCoordinate, GameObject> fluidObjects = new();
        readonly Dictionary<ChunkCoordinate, int> chunkTriangleCounts = new();
        readonly ChunkWorkQueue pendingColliderRebuilds = new();
        static readonly ProfilerMarker CookMarker = new("Blockiverse.VoxelWorldRenderer.Cook");
        Transform viewer;
        int budgetFrame = -1, meshesUsed, cooksUsed, serviceOrder, meshOrder;
        bool foregroundEditBuilt;
        public TerrainWorkBudget TerrainBudget { get; private set; }

        void BeginFrame()
        {
            if (Application.isPlaying && Time.frameCount == budgetFrame) return;
            budgetFrame = Time.frameCount;
            TerrainBudget?.BeginFrame(budgetFrame);
            meshesUsed = cooksUsed = 0;
            foregroundEditBuilt = false;
            if (preparation != null && (preparation.Dropped || rebuildQueue?.Preparing == null))
                RetirePreparation();
            ReleaseBakeHandles(wait: false);
            FollowViewer();
        }
        readonly ChunkWorkQueue pendingFluidColliderRebuilds = new();
        // Per-chunk foliage child: cross-quad and decal vegetation. Same shape as the fluid child —
        // rendered, ray-targetable so plants stay harvestable, but excluded from physics contacts
        // so the player walks through grass instead of into it.
        readonly Dictionary<ChunkCoordinate, GameObject> foliageObjects = new();
        readonly Dictionary<ChunkCoordinate, Mesh> foliageTargetMeshes = new();
        readonly ChunkWorkQueue pendingFoliageColliderRebuilds = new();
        // Reused by ApplyChunkMaterials so reading a renderer's material count costs no allocation.
        readonly List<Material> sharedMaterialScratch = new();
        readonly List<Material> wantedMaterialScratch = new();
        static readonly List<int> dryTriangleScratch = new();
        static readonly List<int> wetTriangleScratch = new();

        // Which optional submeshes a filled mesh holds, and which of them touch water.
        internal struct TerrainSlots
        {
            public bool Cutout, Glass, Wet, WetCutout, WetGlass;
            // Foliage meshes only. Weather is snow and flames, which use the atlas.
            public bool Plants, Weather;
        }

        VoxelWorld world;
        BlockRegistry registry;
        ChunkRebuildQueue rebuildQueue;
        VoxelSkyLightMap skyLight;
        VoxelEmitterIndex emitterIndex;
        Material chunkMaterial;
        // Water renders from a second, transparent clone of the same authored atlas material, drawn
        // after a depth-only prime of the same geometry so exactly one water layer blends per pixel.
        Material fluidMaterial;
        Material fluidDepthPrimeMaterial;
        // Alpha-cutout clone of the same authored atlas material, shared by leaf canopies
        // (submesh 1 of the chunk mesh) and the foliage child's cross quads.
        Material cutoutMaterial;
        // Grove plants use one palette. Other packs and the weather layer use the cutout atlas.
        Material plantMaterial;
        Material[] plantSlots, weatherSlots, mixedSlots;
        Material glassMaterial;
        Material submergedMaterial, submergedCutoutMaterial, submergedGlassMaterial;
        Material distantMaterial, distantFluidMaterial;
        internal Material GlassMaterial => glassMaterial;
        internal Material SolidMaterial => chunkMaterial;
        internal Material CutoutMaterial => cutoutMaterial;
        internal Material PlantMaterial => plantMaterial;
        /// <summary>
        /// Repaints every chunk with a different atlas WITHOUT re-meshing.
        ///
        /// All packs share one atlas grid. A change in plant model style is handled
        /// separately by SelectModelProfile, after a successful texture swap.
        ///
        /// The alternative -- the only path that existed before -- is Configure, which destroys
        /// every material, every chunk GameObject and every mesh, then rebuilds the world. That is
        /// seconds of hitching in VR for what should be a texture swap.
        ///
        /// Returns false if the atlas is not bindable, leaving the current one in place; a failed
        /// swap must never leave chunks with no texture.
        /// </summary>
        public bool RebindAtlas(Texture2D atlas, string textureSetId = null)
        {
            if (atlas == null)
                return false;

            bool bound = BlockVisualAtlas.TryRebindAtlas(chunkMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(fluidMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(fluidDepthPrimeMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(cutoutMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(glassMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(submergedMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(submergedCutoutMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(submergedGlassMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(distantMaterial, atlas);
            bound |= BlockVisualAtlas.TryRebindAtlas(distantFluidMaterial, atlas);
            if (bound && textureSetId != null) SelectModelProfile(textureSetId);

            return bound;
        }

        bool grovePlants;
        internal bool GroveModels => grovePlants;

        static bool UsesGroveModels(string token) => string.IsNullOrWhiteSpace(token) ||
            string.Equals(token.Trim(), BlockTextureSetIds.Grove, StringComparison.OrdinalIgnoreCase);

        void SelectModelProfile(string token)
        {
            bool next = UsesGroveModels(token);
            if (next == grovePlants) return;
            if (preparation != null) preparation.Dropped = true;
            // Retire snapshots taken with the old profile, then let the normal
            // frame budget service only chunks with pack-dependent geometry.
            PublishAllBuilds();
            grovePlants = next;
            foreach (var pair in chunkTargets)
                if (pair.Value.HasPackGeometry)
                    rebuildQueue.MarkDirty(pair.Key);
        }

        int interactionLayer = -1;
        // Fluid geometry sits on its own layer so gravity's ground sphere-cast never sees it.
        // Resolved by name at Configure time, falling back to the canonical index.
        int fluidLayer = -1;
        // Passable geometry (vegetation today, any walk-through block later) sits on its own layer
        // for the same reason as fluid: scene queries ignore Collider.excludeLayers, so contact
        // filtering alone would still let gravity's sphere-cast read grass as solid ground.
        int passableLayer = -1;
        int totalTriangleCount;
        VoxelRenderStats stats;

        public VoxelWorld World => world;
        public VoxelRenderStats Stats => stats;

        // The layer fluid chunk children are placed on. Exposed so rig/prefab tests can assert the
        // gravity mask excludes it and the targeting masks include it.
        public int FluidLayer => fluidLayer;

        // Deepest the water shader's wave can pull a surface vertex below its voxel face plane.
        // FillMesh pads the fluid mesh bounds by this much so troughs are not frustum-culled and
        // popped at the edge of vision -- very visible in VR, where head rotation sweeps geometry
        // across the screen edge constantly. Must stay >= 2x the largest _Wave*.x amplitude.
        public const float MaxWaveDipMeters = 0.14f;

        // The per-column sky map kept current by the rebuild queue; also consumable by
        // gameplay systems that need cheap "is this cell under open sky" answers.
        public VoxelSkyLightMap SkyLight => skyLight;
        public VoxelEmitterIndex EmitterIndex => emitterIndex;

        // Colliders awaiting a (throttled) rebake. Visual meshes are always current.
        public int PendingColliderRebuildCount => QueuedColliders + baking.Count;
        public int PendingVisualRebuildCount => (rebuildQueue?.Count ?? 0) + building.Count;

        // Running totals of finished work, for measuring.
        public int RebuiltChunks { get; private set; }
        public int CookedColliders { get; private set; }

        // Zero means unpublished. The solid revision advances only after the
        // corresponding cook (or immediately if the layer needs no collision).
        public (long generation, long visual, long solid) ChunkRevisions(ChunkCoordinate chunk) =>
            rebuildQueue?.Revisions(chunk) ?? default;

        // Maximum MeshCollider rebakes performed per RebuildDirty call and per frame.
        public int ColliderRebuildBudget { get; set; } = DefaultColliderRebuildBudget;
        public int VisualRebuildBudget { get; set; } = DefaultVisualRebuildBudget;

        public bool SpawnRegionReady { get; private set; }

        // Track the finite first pass separately from ordinary dirty work. Fluids and
        // vegetation can invalidate already visible chunks while terrain is still loading.
        public bool InitialViewReady => SpawnRegionReady && !rebuildQueue.HasInitialMeshes && !IsBuildingInitial();

        public void Configure(
            VoxelWorld voxelWorld,
            BlockRegistry blockRegistry,
            Material material,
            int layer,
            Texture2D selectedAtlas = null,
            string textureSetId = BlockTextureSetIds.Default,
            bool deferInitialRebuild = false,
            // Supplied by the world simulation, which owns sky occlusion because crop growth and
            // cave detection read it. Optional so renderer-only tests keep their existing calls;
            // when null the renderer builds its own map as it always did.
            VoxelSkyLightMap sharedSkyLight = null,
            VoxelEmitterIndex sharedEmitters = null, Transform localViewer = null, int viewChunks = 0)
        {
            viewer = localViewer;
            budgetFrame = -1;
            serviceOrder = meshOrder = 0;
            TerrainBudget = Application.isPlaying ? new TerrainWorkBudget() : null;
            // Reconfiguring onto a new world (new/load from the menus) must not leave the old
            // world's chunk meshes, queue subscription, or material behind.
            rebuildQueue?.Detach();
            DestroyGeneratedChunkContent();
            DestroyGeneratedObject(chunkMaterial);
            DestroyGeneratedObject(fluidMaterial);
            DestroyGeneratedObject(fluidDepthPrimeMaterial);
            DestroyGeneratedObject(cutoutMaterial);
            DestroyGeneratedObject(plantMaterial);
            DestroyGeneratedObject(glassMaterial);
            DestroyGeneratedObject(submergedMaterial);
            DestroyGeneratedObject(submergedCutoutMaterial);
            DestroyGeneratedObject(submergedGlassMaterial);
            DestroyGeneratedObject(distantMaterial);
            DestroyGeneratedObject(distantFluidMaterial);

            world = voxelWorld ?? throw new ArgumentNullException(nameof(voxelWorld));
            registry = blockRegistry ?? throw new ArgumentNullException(nameof(blockRegistry));
            // The three indices grow together. Reserve one entry per core chunk
            // before the first frame so they don't all rehash during streaming.
            int chunks = ChunkCount(world.Bounds.Width) * ChunkCount(world.Bounds.Height) * ChunkCount(world.Bounds.Depth);
            chunkObjects.EnsureCapacity(chunks);
            chunkTargets.EnsureCapacity(chunks);
            chunkTriangleCounts.EnsureCapacity(chunks);
            BlockVisualAtlas.ValidateRenderableBlockCoverage(registry);
            grovePlants = UsesGroveModels(textureSetId);
            chunkMaterial = BlockVisualAtlas.CreateMaterial(material, selectedAtlas, textureSetId);
            // All materials are created before any rebuild: CreateFluidObject reads fluidMaterial
            // lazily during the rebuild below, and a null there renders water with no material.
            fluidMaterial = BlockVisualAtlas.CreateFluidMaterial(material, selectedAtlas, textureSetId);
            fluidDepthPrimeMaterial = BlockVisualAtlas.CreateFluidDepthPrimeMaterial(material, selectedAtlas, textureSetId);
            cutoutMaterial = BlockVisualAtlas.CreateCutoutMaterial(material, selectedAtlas, textureSetId);
            PlantModels.EnsureLoaded();
            plantMaterial = BlockVisualAtlas.CreatePlantMaterial(material, selectedAtlas, textureSetId);
            plantSlots = new[] { plantMaterial };
            weatherSlots = new[] { cutoutMaterial };
            mixedSlots = new[] { cutoutMaterial, plantMaterial };
            glassMaterial = BlockVisualAtlas.CreateGlassMaterial(material, selectedAtlas, textureSetId);
            // Configure these first so the wet and distant copies inherit the same fade.
            ConfigureHorizon(viewChunks);
            submergedMaterial = BlockVisualAtlas.CreateSubmergedMaterial(chunkMaterial);
            submergedCutoutMaterial = BlockVisualAtlas.CreateSubmergedMaterial(cutoutMaterial);
            submergedGlassMaterial = BlockVisualAtlas.CreateSubmergedMaterial(glassMaterial);
            distantMaterial = BlockVisualAtlas.CreateDistantMaterial(chunkMaterial);
            distantFluidMaterial = BlockVisualAtlas.CreateDistantMaterial(fluidMaterial);
            interactionLayer = layer;
            fluidLayer = ResolveFluidLayer();
            passableLayer = ResolvePassableLayer();
            skyLight = sharedSkyLight ?? new VoxelSkyLightMap(world, registry);
            emitterIndex = sharedEmitters ?? new VoxelEmitterIndex(world, registry);
            rebuildQueue = new ChunkRebuildQueue(world, skyLight, emitterIndex);
            ResetVisibility();
            ResetCollision();
            ResetSeams();

            // The new world is not walkable until either RebuildAll (synchronous) or
            // RebuildSpawnRegion (deferred) bakes its collision; gate consumers on that.
            SpawnRegionReady = false;

            if (deferInitialRebuild)
                QueueFullRebuild();
            else
                RebuildAll();
        }

        public void RebuildAll()
        {
            EnsureConfigured();

            using ProfilerMarker.AutoScope scope = RebuildAllMarker.Auto();

            chunkTriangleCounts.Clear();
            totalTriangleCount = 0;
            cookEverywhere = true;

            for (int y = 0; y < ChunkCount(world.Bounds.Height); y++)
            {
                for (int z = 0; z < ChunkCount(world.Bounds.Depth); z++)
                {
                    for (int x = 0; x < ChunkCount(world.Bounds.Width); x++)
                    {
                        ChunkCoordinate chunk = new(x, y, z);
                        rebuildQueue.ClearDirty(chunk);
                        RebuildChunk(chunk);
                    }
                }
            }

            // A fresh world needs full collision immediately (spawn, teleport, walking), so flush
            // every queued collider rebuild rather than throttling the initial bake.
            CookPending(int.MaxValue, false);
            cookEverywhere = false;
            WithdrawEmptyQueues();

            SpawnRegionReady = true;
            RefreshStats();

            BlockiverseLog.Info(
                BlockiverseLogCategory.Renderer,
                $"Rebuilt all chunks: chunks={stats.ChunkCount} triangles={stats.TriangleCount} queuedRebuilds={stats.QueuedRebuildCount} bounds={world.Bounds.Width}x{world.Bounds.Height}x{world.Bounds.Depth} chunkSize={world.ChunkSize}",
                this);
        }

        public void QueueFullRebuild()
        {
            EnsureConfigured();

            for (int y = 0; y < ChunkCount(world.Bounds.Height); y++)
            {
                for (int z = 0; z < ChunkCount(world.Bounds.Depth); z++)
                {
                    for (int x = 0; x < ChunkCount(world.Bounds.Width); x++)
                    {
                        var chunk = new ChunkCoordinate(x, y, z);
                        if (!SpawnRegionReady)
                            rebuildQueue.MarkInitial(chunk);
                        else
                            rebuildQueue.MarkDirty(chunk);
                    }
                }
            }

            RefreshStats();
            BlockiverseLog.Info(
                BlockiverseLogCategory.Renderer,
                $"Queued full chunk rebuild: queuedRebuilds={stats.QueuedRebuildCount} bounds={world.Bounds.Width}x{world.Bounds.Height}x{world.Bounds.Depth} chunkSize={world.ChunkSize}",
                this);
        }

        // Eagerly meshes and collider-bakes just the chunks around the spawn so the deferred
        // initial render can place the player safely. The rest of the world keeps draining
        // under the per-frame budgets. This only flushes collision in the spawn area —
        // only the spawn neighbourhood's, which is what PendingColliderRebuildCount counts here.
        public void RebuildSpawnRegion(BlockPosition spawn, int radiusChunks = DefaultSpawnRegionRadiusChunks)
        {
            EnsureConfigured();

            ChunkCoordinate center = ChunkCoordinate.FromBlockPosition(spawn, world.ChunkSize);
            int maxChunkX = ChunkCount(world.Bounds.Width) - 1;
            int maxChunkY = ChunkCount(world.Bounds.Height) - 1;
            int maxChunkZ = ChunkCount(world.Bounds.Depth) - 1;

            // A frontier landing (ADR 0013) has loaded chunks outside the core, so only clamp
            // the core when there is no frontier; otherwise skip whatever is not loaded.
            bool frontier = world.HasFrontier;
            int minX = frontier ? center.X - radiusChunks : Mathf.Clamp(center.X - radiusChunks, 0, maxChunkX);
            int maxX = frontier ? center.X + radiusChunks : Mathf.Clamp(center.X + radiusChunks, 0, maxChunkX);
            int minY = Mathf.Clamp(center.Y - radiusChunks, 0, maxChunkY);
            int maxY = Mathf.Clamp(center.Y + radiusChunks, 0, maxChunkY);
            int minZ = frontier ? center.Z - radiusChunks : Mathf.Clamp(center.Z - radiusChunks, 0, maxChunkZ);
            int maxZ = frontier ? center.Z + radiusChunks : Mathf.Clamp(center.Z + radiusChunks, 0, maxChunkZ);

            int bakedChunks = 0;
            PublishAllBuilds();
            cookEverywhere = true;
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int x = minX; x <= maxX; x++)
                    {
                        var chunk = new ChunkCoordinate(x, y, z);
                        if (!world.Contains(new BlockPosition(x * world.ChunkSize, y * world.ChunkSize, z * world.ChunkSize)))
                            continue;
                        // Include only supports of the landing area. These can
                        // cross the edge of the eager bake under a tree crown.
                        while (rebuildQueue.TakeSupport(chunk, out var support))
                        {
                            RebuildChunk(support);
                            bakedChunks++;
                        }
                        if (!rebuildQueue.ClearDirty(chunk) && rebuildQueue.Revisions(chunk).visual != 0)
                        {
                            Requeue(chunk);
                            continue;
                        }
                        RebuildChunk(chunk);
                        bakedChunks++;
                    }
                }
            }

            // Bake colliders for exactly the spawn chunks just meshed (a bounded budget equal to
            // the currently-pending count): a fresh deferred world has no other pending colliders,
            // and we must never trigger an unbounded world-wide flush on this path.
            CookPending(PendingColliderRebuildCount, false);
            cookEverywhere = false;
            WithdrawEmptyQueues();

            RefreshStats();
            SpawnRegionReady = true;
            BlockiverseLog.Info(
                BlockiverseLogCategory.Renderer,
                $"Baked spawn region: spawnChunks={bakedChunks} radiusChunks={radiusChunks} queuedRemaining={stats.QueuedRebuildCount} center={center.X},{center.Y},{center.Z}",
                this);
        }

        public void RebuildDirty() => PumpTerrain(flushEdit: true);

        void PumpTerrain(bool flushEdit)
        {
            EnsureConfigured();

            using ProfilerMarker.AutoScope scope = RebuildDirtyMarker.Auto();

            BeginFrame();
            int visualBudget = Math.Max(1, VisualRebuildBudget) - meshesUsed;
            if (visualBudget <= 0)
            {
                ProcessPendingColliderRebuilds(ColliderRebuildBudget);
                return;
            }
            int rebuilt = 0;
            if (PendingColliderRebuildCount > 0 && TerrainBudget != null)
                ProcessPendingColliderRebuilds(1);
            var focus = ViewerChunk();
            // Even when there is no secondary light work, a seam facing the
            // viewer must not displace the actual edit in the request FIFO.
            bool immediate = flushEdit && TerrainBudget != null;
            bool editFirst = rebuildQueue.EditWaits(focus, DirectChunks, out var firstEdit,
                includeGeometry: immediate && !rebuildQueue.HasInitialMeshes);
            bool direct = immediate && editFirst;
            if (!editFirst) PublishBuilds();
            if (rebuildQueue.Count == 0) YieldMeshTurn();
            while (!foregroundEditBuilt && rebuilt < visualBudget && rebuildQueue.Count > 0)
            {
                // If the edit has a support dependency, submit the support
                // first. The owner keeps its queue position until next frame.
                if (direct && rebuilt > 0 && !rebuildQueue.IsDirty(firstEdit)) break;
                bool full = BuildingChunkCount >= MaxBuilds;
                var chunk = rebuildQueue.PeekNext(!direct && !full && (meshOrder & 3) == 3 ? null : focus,
                    DirectChunks, includeGeometry: direct);
                bool background = BuildsInBackground(chunk, focus, allowNewTerrain: !flushEdit && !editFirst);
                // A dependent surface stays queued while earlier geometry is on a worker.
                // Never block the frame waiting for a trunk or a floor to finish.
                if (!background && IsBuildingNear(chunk) && rebuildQueue.NeedsSupport(chunk))
                {
                    if (editFirst && rebuilt == 0) PublishBuilds();
                    if (IsBuildingNear(chunk))
                    {
                        YieldMeshTurn();
                        break;
                    }
                }
                if (background && full)
                {
                    // Finished work has to leave the workers, or nothing would ever move on.
                    if (editFirst) PublishBuilds();
                    editFirst = false;
                    if (BuildingChunkCount < MaxBuilds) continue;
                    YieldMeshTurn();
                    break;
                }
                TerrainWorkBudget.Charge charge = default;
                if (TerrainBudget != null && !TerrainBudget.TryBegin(TerrainWorkBudget.Work.Mesh, out charge, directEdit: direct))
                    break;
                using (charge)
                {
                    // Claim only the unit we can finish. A slow mesh must leave the rest queued.
                    if (!direct) ++meshOrder;
                    bool initial = rebuildQueue.HasInitialMeshes;
                    bool lighting = rebuildQueue.IsLightingOnly(chunk);
                    var prepared = background ? null : TakePreparation(chunk);
                    rebuildQueue.ClearDirty(chunk);
                    if (background) StartBuild(chunk, initial, lighting: lighting);
                    else
                    {
                        // The time budget admits an atomic build even when only
                        // a fraction of the slice remains. Two dense layers of
                        // a vertical seam can then cost more than a frame's share.
                        // Bound synchronous edit work across input and Update,
                        // leaving empty layers, cooks and worker publication free.
                        if (TerrainBudget != null && editFirst && !initial && !lighting && !world.IsChunkEmpty(chunk))
                        {
                            foregroundEditBuilt = true;
                            foregroundChunk = chunk;
                        }
                        RebuildChunk(chunk, lighting, trackEdit: editFirst && !initial, prepared: prepared);
                    }
                    ++meshesUsed;
                    ++rebuilt;
                }
                if (TerrainBudget != null && pendingColliderRebuilds.Count > 0 && focus is ChunkCoordinate eye &&
                    Math.Abs(chunk.X - eye.X) <= 1 && Math.Abs(chunk.Y - eye.Y) <= 1 && Math.Abs(chunk.Z - eye.Z) <= 1)
                    ProcessPendingColliderRebuilds(1);
            }

            ProcessPendingColliderRebuilds(ColliderRebuildBudget);

            RefreshStats();

            // A budget-sized batch is routine during world entry. Logging its full
            // stack every frame can itself dominate the cost of streaming a world.
            if (!Application.isBatchMode && rebuilt >= LargeDirtyRebuildWarningThreshold &&
                Time.unscaledTimeAsDouble >= nextRebuildWarning)
            {
                nextRebuildWarning = Time.unscaledTimeAsDouble + 5d;
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Renderer,
                    $"Large dirty chunk rebuild: drainedChunks={rebuilt} chunks={stats.ChunkCount} triangles={stats.TriangleCount} queuedRebuilds={stats.QueuedRebuildCount}",
                    this);
            }
        }

        int RebuildChunk(ChunkCoordinate chunk, bool lightingOnly = false, bool trackEdit = false, ChunkBuild prepared = null)
        {
            using ProfilerMarker.AutoScope scope = RebuildChunkMarker.Auto();
            // A pending geometry build may own a newer layout than the displayed mesh.
            if (lightingOnly)
                foreach (var build in building)
                    if (!build.DistantOnly && build.Work.Chunk.Equals(chunk)) lightingOnly = false;

            DropBuilds(chunk);
            ++RebuiltChunks;
            if (prepared != null)
            {
                using var publish = PublishMarker.Auto();
                var work = prepared.Work;
                spareReads = rebuildQueue.AdoptReads(chunk, prepared.Revision, work.Reads);
                ++PreparedEditCount;
                try
                {
                    if (lightingOnly && TryRelight(chunk, work.Terrain, work.Fluid, work.Foliage, prepared.Revision))
                        return chunkTriangleCounts[chunk];
                    return Publish(chunk, work.Blocks, work.Openings, work.Terrain, work.Fluid, work.Foliage, prepared.Revision, work);
                }
                finally { ReleaseBuild(prepared); }
            }
            long read = rebuildQueue.NextRevision();

            if (world.IsChunkEmpty(chunk))
            {
                RecordOpenings(chunk, sightlines?.Openings(world, registry, chunk) ?? 0);
                ReleaseChunkObject(chunk);
                rebuildQueue.Published(chunk, false, read);
                return 0;
            }

            // meshData aliases ChunkMeshBuilder's pooled lists, which the next Build call clears;
            // the Set* calls below copy everything into the Mesh before that can happen.
            ChunkMeshData meshData = ChunkMeshBuilder.Build(
                world, registry, chunk, out ChunkMeshData fluidData, out ChunkMeshData foliageData, skyLight, emitterIndex,
                grovePlants: grovePlants, reads: lightingOnly || trackEdit ? rebuildQueue.BeginRelight(chunk, read) : null);
            if (lightingOnly && TryRelight(chunk, meshData, fluidData, foliageData, read))
                return chunkTriangleCounts[chunk];
            // Light alone never changes the openings, so a relight does not need them.
            ulong openings = sightlines?.Openings(world, registry, chunk) ?? 0;
            return Publish(chunk, world, openings, meshData, fluidData, foliageData, read);
        }

        // Only light invalidations qualify. Geometry edits (including seams and
        // fluid rims) always promote the request to a full rebuild. Keep baked
        // collision and foliage targets intact when the layout is current.
        bool TryRelight(ChunkCoordinate chunk, ChunkMeshData terrain, ChunkMeshData fluid,
            ChunkMeshData foliage, long read)
        {
            if (!chunkTargets.TryGetValue(chunk, out var target) || target.DistantReady ||
                NeedsDistantMesh(chunk) || !chunkTriangleCounts.ContainsKey(chunk)) return false;
            var state = rebuildQueue.Revisions(chunk);
            if (state.visual == 0 || state.solid != state.visual) return false;
            foreach (var bake in baking)
                if (bake.Chunk.Equals(chunk)) return false;

            fluidObjects.TryGetValue(chunk, out var water);
            foliageObjects.TryGetValue(chunk, out var plants);
            if (!Matches(target.gameObject, terrain, out var groundMesh) ||
                !Matches(water, fluid, out var waterMesh) ||
                !Matches(plants, foliage, out var plantMesh)) return false;

            // Colors are the sole output of the light probes. Do not upload
            // triangles or schedule PhysX jobs for unaffected mesh streams.
            using (UploadMarker.Auto())
            {
                if (terrain.Colors.Count != 0) groundMesh.SetColors(terrain.Colors);
                if (fluid.Colors.Count != 0) waterMesh.SetColors(fluid.Colors);
                if (foliage.Colors.Count != 0) plantMesh.SetColors(foliage.Colors);
            }
            rebuildQueue.Published(chunk, false, read);
            return true;

            static bool Matches(GameObject obj, ChunkMeshData data, out Mesh mesh)
            {
                mesh = obj == null ? null : obj.GetComponent<MeshFilter>().sharedMesh;
                return (mesh == null ? 0 : mesh.vertexCount) == data.Colors.Count;
            }
        }

        // Shows a finished build. Source holds the blocks it was made from.
        int Publish(ChunkCoordinate chunk, VoxelWorld source, ulong openings, ChunkMeshData meshData,
            ChunkMeshData fluidData, ChunkMeshData foliageData, long read, ChunkMeshWork prepared = null)
        {
            var dropped = DropBakes(chunk);
            RecordOpenings(chunk, openings);

            // R1: a chunk with no rendered faces is either all-air or fully buried — it has no
            // visible mesh and no reachable collision surface, so it needs no GameObject. Don't
            // spawn one (saves memory, culling, scene-graph cost, and a MeshCollider cook), and
            // release any object a prior state had created (e.g. a chunk just mined out to air),
            // deregistering its individual teleport surfaces before destroying the object.
            // Foliage counts here too: a chunk holding only grass has no terrain and no fluid, and
            // releasing it would delete the vegetation the builder just produced.
            if (meshData.FaceCount == 0 && fluidData.FaceCount == 0 && foliageData.FaceCount == 0)
            {
                ReleaseChunkObject(chunk);
                rebuildQueue.Published(chunk, false, read);
                return 0;
            }

            GameObject chunkObject = GetOrCreateChunkObject(chunk);

            // One pooled Mesh per chunk, cleared and refilled on every rebuild: no per-rebuild
            // Mesh allocation/destroy churn. The throttled MeshCollider keeps serving its cooked
            // snapshot of the old geometry until its rebake reassigns this same instance.
            MeshFilter filter = chunkObject.GetComponent<MeshFilter>();
            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = $"Chunk {chunk}" };
                filter.sharedMesh = mesh;
            }

            var slots = FillMesh(mesh, meshData);

            // Material slots follow the submesh order chosen by FillMesh. Any
            // missing optional stream leaves no empty material slot behind.
            ApplyChunkMaterials(chunkObject, slots);

            // The chunk's MeshCollider is fed only by the solid mesh. A fluid-only chunk has an
            // empty solid mesh, so queuing its solid collider would schedule a no-op recook that
            // needlessly inflates the throttled backlog (and the pending count tests observe).
            // Still queue when the collider holds stale geometry that must be cleared (e.g. the
            // last solid block in the chunk was mined out, leaving only fluid behind).
            MeshCollider solidCollider = chunkObject.GetComponent<MeshCollider>();
            bool needsCook = meshData.FaceCount > 0 || (solidCollider != null && solidCollider.sharedMesh != null);
            if (needsCook)
                RequestCook(chunk, CollisionLayers.Solid);
            else
                ForgetCook(chunk, CollisionLayers.Solid);

            UpdateFluidChunkMesh(chunk, chunkObject, fluidData, dropped);
            UpdateFoliageChunkMesh(chunk, chunkObject, foliageData, dropped);
            var target = chunkObject.GetComponent<VoxelChunkTarget>();
            target.HasPackGeometry = foliageData.HasPackGeometry;
            target.HasFoliageLod = foliageData.PlantTriangleCount > 0;
            UpdateDistantMesh(chunk, target, source, meshData, fluidData, prepared);
            ShowOrHide(chunk, target, force: true);

            int previousTriangleCount = chunkTriangleCounts.TryGetValue(chunk, out int existingTriangleCount)
                ? existingTriangleCount
                : 0;

            int triangleCount =
                meshData.TriangleCount + meshData.CutoutTriangleCount + meshData.GlassTriangleCount +
                fluidData.TriangleCount + foliageData.TriangleCount + foliageData.PlantTriangleCount;
            chunkTriangleCounts[chunk] = triangleCount;
            totalTriangleCount += triangleCount - previousTriangleCount;
            rebuildQueue.Published(chunk, needsCook, read);

            return triangleCount;
        }

        internal static TerrainSlots FillMesh(Mesh mesh, ChunkMeshData data, float boundsPaddingDownY = 0.0f)
        {
            using var scope = UploadMarker.Auto();
            var medium = data.FluidVertexData ?? data.WaterContact;
            // A reused terrain mesh can go from wet to dry. Drop its old UV1
            // layout on that transition instead of retaining stale optical data.
            mesh.Clear(keepVertexLayout: medium != null ||
                !mesh.HasVertexAttribute(VertexAttribute.TexCoord1));
            // A chunk whose last plant is gone goes back to a single level.
            if (mesh.lodCount > 1) mesh.lodCount = 1;
            // A field of plants can pass what 16-bit indices reach.
            mesh.indexFormat = data.Vertices.Count >= ushort.MaxValue
                ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.SetVertices(data.Vertices);

            // Keep one solid collider. A chunk only pays for the extra
            // material slots when it actually contains leaves, glass or wet faces.
            var slots = new TerrainSlots { Cutout = data.CutoutTriangleCount > 0, Glass = data.GlassTriangleCount > 0 };
            var solid = data.Triangles;
            if (data.WaterContact != null)
            {
                SplitWetTriangles(data.Triangles, data.WaterContact);
                slots.Wet = wetTriangleScratch.Count > 0;
                if (slots.Wet) solid = dryTriangleScratch;
                slots.WetCutout = slots.Cutout && AnyWet(data.CutoutTriangles, data.WaterContact);
                slots.WetGlass = slots.Glass && AnyWet(data.GlassTriangles, data.WaterContact);
            }
            if (data.PlantTriangleCount > 0)
            {
                SetPlantTriangles(mesh, data);
                slots.Plants = true;
                slots.Weather = solid.Count > 0;
            }
            else
            {
                int slot = 1;
                mesh.subMeshCount = 1 + (slots.Cutout ? 1 : 0) + (slots.Glass ? 1 : 0) + (slots.Wet ? 1 : 0);
                // RecalculateBounds below covers every submesh and the fluid padding in one pass.
                mesh.SetTriangles(solid, 0, calculateBounds: false);
                if (slots.Cutout) mesh.SetTriangles(data.CutoutTriangles, slot++, calculateBounds: false);
                if (slots.Glass) mesh.SetTriangles(data.GlassTriangles, slot++, calculateBounds: false);
                if (slots.Wet) mesh.SetTriangles(wetTriangleScratch, slot, calculateBounds: false);
            }

            mesh.SetUVs(0, data.Uvs);
            if (medium != null && medium.Count > 0)
                mesh.SetUVs(1, medium);
            mesh.SetColors(data.Colors);

            // Use the stream's own normals when it supplies them. RecalculateNormals on the foliage
            // mesh would derive sideways normals from intersecting vertical quads, lighting
            // grass as walls that read near-black from above; the builder writes explicit
            // up-normals instead. Cube geometry is still happy to be recalculated.
            if (data.Normals != null && data.Normals.Count == data.Vertices.Count)
                mesh.SetNormals(data.Normals);
            else
                mesh.RecalculateNormals();

            mesh.RecalculateBounds();

            if (boundsPaddingDownY <= 0.0f)
                return slots;

            // RecalculateBounds measured the undisplaced vertices; the wave only ever moves the
            // surface DOWN, so the bounds only need to grow downward.
            Bounds bounds = mesh.bounds;
            Vector3 min = bounds.min;
            Vector3 max = bounds.max;
            min.y -= boundsPaddingDownY;
            bounds.SetMinMax(min, max);
            mesh.bounds = bounds;
            return slots;
        }

        // Snow and flames first, if there are any, then the plants. A second Mesh LOD leaves out the
        // plants' fine parts. It repeats the indices it keeps, so no level refers into another.
        internal const int FullPlants = 0, SparePlants = 1;
        static void SetPlantTriangles(Mesh mesh, ChunkMeshData data)
        {
            int weather = data.Triangles.Count, core = data.PlantTriangles.Count, full = core + data.PlantDetail.Count;
            plantTriangleScratch.Clear();
            for (int copy = 0; copy < 2 && weather > 0; copy++) plantTriangleScratch.AddRange(data.Triangles);
            plantTriangleScratch.AddRange(data.PlantTriangles);
            plantTriangleScratch.AddRange(data.PlantDetail);
            plantTriangleScratch.AddRange(data.PlantTriangles);
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontRecalculateBounds;
            mesh.SetIndexBufferParams(plantTriangleScratch.Count, mesh.indexFormat);
            if (mesh.indexFormat == IndexFormat.UInt32)
                mesh.SetIndexBufferData(plantTriangleScratch, 0, 0, plantTriangleScratch.Count, quiet);
            else
            {
                shortTriangleScratch.Clear();
                foreach (int index in plantTriangleScratch) shortTriangleScratch.Add((ushort)index);
                mesh.SetIndexBufferData(shortTriangleScratch, 0, 0, shortTriangleScratch.Count, quiet);
            }
            int part = 0;
            mesh.subMeshCount = weather > 0 ? 2 : 1;
            if (weather > 0) mesh.SetSubMesh(part++, new SubMeshDescriptor(0, 2 * weather) { vertexCount = data.Vertices.Count }, quiet);
            mesh.SetSubMesh(part, new SubMeshDescriptor(2 * weather, full + core) { vertexCount = data.Vertices.Count }, quiet);
            mesh.lodCount = 2;
            if (weather > 0)
            {
                mesh.SetLod(0, FullPlants, new MeshLodRange(0, (uint)weather), quiet);
                mesh.SetLod(0, SparePlants, new MeshLodRange((uint)weather, (uint)weather), quiet);
            }
            mesh.SetLod(part, FullPlants, new MeshLodRange(0, (uint)full), quiet);
            mesh.SetLod(part, SparePlants, new MeshLodRange((uint)full, (uint)core), quiet);
        }

        static readonly List<int> plantTriangleScratch = new();
        static readonly List<ushort> shortTriangleScratch = new();

        // Every vertex of a face carries the same water contact, so its first corner decides.
        static void SplitWetTriangles(List<int> triangles, List<Vector2> contact)
        {
            dryTriangleScratch.Clear();
            wetTriangleScratch.Clear();
            for (int i = 0; i < triangles.Count; i += 3)
            {
                var target = contact[triangles[i]].y > 0f ? wetTriangleScratch : dryTriangleScratch;
                target.Add(triangles[i]);
                target.Add(triangles[i + 1]);
                target.Add(triangles[i + 2]);
            }
        }

        static bool AnyWet(List<int> triangles, List<Vector2> contact)
        {
            for (int i = 0; i < triangles.Count; i += 3)
                if (contact[triangles[i]].y > 0f) return true;
            return false;
        }

        // Refills the chunk's pooled fluid mesh in place. Fluid colliders are queued through the
        // same throttle as solid colliders so flowing water cannot force synchronous PhysX recooks
        // on every fluid simulation step.
        void UpdateFluidChunkMesh(ChunkCoordinate chunk, GameObject chunkObject, ChunkMeshData fluidData,
            CollisionLayers dropped)
        {
            fluidObjects.TryGetValue(chunk, out GameObject fluidObject);

            if (fluidData.FaceCount == 0)
            {
                // Most chunks hold no fluid; never create the child for them, and empty the
                // pooled mesh when the last fluid block in the chunk goes away.
                if (fluidObject == null)
                    return;

                ForgetCook(chunk, CollisionLayers.Fluid);
                var surface = fluidObject.GetComponent<MeshCollider>();
                if (surface.sharedMesh != null)
                    SetTeleportSurface(chunk, CollisionLayers.Fluid, surface, false);
                fluidObject.GetComponent<MeshFilter>().sharedMesh?.Clear();
                surface.sharedMesh = null;
                return;
            }

            if (fluidObject == null)
                fluidObject = CreateFluidObject(chunk, chunkObject);

            MeshFilter filter = fluidObject.GetComponent<MeshFilter>();
            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = $"Chunk {chunk} Fluid" };
                filter.sharedMesh = mesh;
            }

            // Fluid normals and wave-padded bounds derive from the shape.
            // The material, wave data and baked light can change independently.
            if (HasCurrentShape(chunk, CollisionLayers.Fluid, dropped, mesh, fluidData.Vertices, fluidData.Triangles))
            {
                using var scope = UploadMarker.Auto();
                mesh.SetUVs(0, fluidData.Uvs);
                mesh.SetUVs(1, fluidData.FluidVertexData);
                mesh.SetColors(fluidData.Colors);
                return;
            }

            FillMesh(mesh, fluidData, MaxWaveDipMeters);
            RequestCook(chunk, CollisionLayers.Fluid);
        }

        // Resolves the dedicated fluid layer by name, falling back to the canonical index when the
        // project's TagManager has not been regenerated yet (fresh clone before a bootstrapper run).
        static int ResolveFluidLayer()
        {
            int layer = LayerMask.NameToLayer(BlockiverseProject.FluidLayerName);
            return layer >= 0 ? layer : BlockiverseProject.FluidLayerIndex;
        }

        // Same fallback as ResolveFluidLayer: a fresh clone that has not run the bootstrapper yet
        // has no named layer, and the canonical index keeps foliage off the ground mask regardless.
        static int ResolvePassableLayer()
        {
            int layer = LayerMask.NameToLayer(BlockiverseProject.PassableLayerName);
            return layer >= 0 ? layer : BlockiverseProject.PassableLayerIndex;
        }

        // Refills the chunk's pooled foliage mesh in place. Mirrors UpdateFluidChunkMesh, including
        // the "most chunks have none, so never create the child" rule — without that, every chunk
        // in the world would gain a GameObject and the MeshFilter-count tests would rightly fail.
        void UpdateFoliageChunkMesh(ChunkCoordinate chunk, GameObject chunkObject, ChunkMeshData foliageData,
            CollisionLayers dropped)
        {
            foliageObjects.TryGetValue(chunk, out GameObject foliageObject);

            if (foliageData.FaceCount == 0)
            {
                if (foliageObject == null)
                    return;

                ForgetCook(chunk, CollisionLayers.Foliage);
                foliageObject.GetComponent<MeshFilter>().sharedMesh?.Clear();
                foliageObject.GetComponent<MeshCollider>().sharedMesh = null;
                foliageTargetMeshes[chunk].Clear();
                return;
            }

            if (foliageObject == null)
                foliageObject = CreateFoliageObject(chunk, chunkObject);

            MeshFilter filter = foliageObject.GetComponent<MeshFilter>();
            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                mesh = new Mesh { name = $"Chunk {chunk} Foliage" };
                filter.sharedMesh = mesh;
            }

            var slots = FillMesh(mesh, foliageData);
            foliageObject.GetComponent<MeshRenderer>().sharedMaterials =
                !slots.Plants ? weatherSlots : slots.Weather ? mixedSlots : plantSlots;
            // Copy pooled targeting data before the next Build. The existing per-frame
            // collider budget still controls when PhysX cooks the updated mesh.
            var shape = foliageData.FoliageTargets;
            var targetMesh = foliageTargetMeshes[chunk];
            if (HasCurrentShape(chunk, CollisionLayers.Foliage, dropped, targetMesh, shape.Vertices, shape.Indices))
                return;
            shape.Fill(targetMesh);
            RequestCook(chunk, CollisionLayers.Foliage);
        }

        GameObject CreateFoliageObject(ChunkCoordinate chunk, GameObject chunkObject)
        {
            var foliageObject = new GameObject("Foliage");
            foliageObject.transform.SetParent(chunkObject.transform, false);

            if (passableLayer >= 0)
                foliageObject.layer = passableLayer;

            foliageObject.AddComponent<MeshFilter>();
            MeshRenderer renderer = foliageObject.AddComponent<MeshRenderer>();
            // The canopy casts shadows in the solid chunk. Ground cover never casts.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;

            // Distance picks the level (ShowOrHide), never the renderer's own screen-size guess.
            renderer.forceMeshLod = FullPlants;

            // Contact-excluded, exactly like fluid: rays still hit it, so plants stay targetable
            // and harvestable, but nothing ever stands on or is stopped by it. The passable LAYER
            // is what actually keeps the player walking through — excludeLayers is defence in
            // depth, because scene queries ignore it.
            MeshCollider collider = foliageObject.AddComponent<MeshCollider>();
            collider.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            collider.excludeLayers = ~0;

            // The teleport ray ignores this layer and lands on the ground beneath (§4a.4).
            foliageTargetMeshes[chunk] = new Mesh { name = $"Chunk {chunk} Plant Targets" };
            foliageObjects[chunk] = foliageObject;
            chunkObject.GetComponent<VoxelChunkTarget>().FoliageRenderer = renderer;
            return foliageObject;
        }

        GameObject CreateFluidObject(ChunkCoordinate chunk, GameObject chunkObject)
        {
            var fluidObject = new GameObject("Fluid");
            fluidObject.transform.SetParent(chunkObject.transform, false);

            if (fluidLayer >= 0)
                fluidObject.layer = fluidLayer;

            fluidObject.AddComponent<MeshFilter>();
            MeshRenderer renderer = fluidObject.AddComponent<MeshRenderer>();
            // Fluid never casts: a translucent sheet throwing a solid shadow reads as a bug, and
            // skipping the cast keeps the shadow pass cheaper. (receiveShadows is set for intent
            // only — URP gates shadow receipt on the _RECEIVE_SHADOWS_OFF material keyword, which
            // the voxel shader never declares, so everything using it receives regardless.)
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;

            // Two materials over a single-submesh mesh: Unity draws the mesh once per material, and
            // the materials' render queues put the depth prime first. Array order here is
            // documentation -- the queues are what actually sequence the draws.
            if (fluidMaterial != null && fluidDepthPrimeMaterial != null)
                renderer.sharedMaterials = new[] { fluidDepthPrimeMaterial, fluidMaterial };
            else if (fluidMaterial != null)
                renderer.sharedMaterial = fluidMaterial;

            // The fluid layer is what actually keeps players out of water: it is absent from
            // GravityProvider's ground sphere-cast mask (scene queries ignore excludeLayers, so the
            // old contact-only approach still read water as ground) and its physics collision-matrix
            // row is cleared by the bootstrapper. excludeLayers is retained as defence in depth.
            // Ray queries still hit the surface, so block targeting, drink/fill, and teleport
            // landing all work. Block targeting resolves through the parent's VoxelChunkTarget.
            MeshCollider collider = fluidObject.AddComponent<MeshCollider>();
            collider.cookingOptions = MeshColliderCookingOptions.UseFastMidphase;
            collider.excludeLayers = ~0;

            fluidObjects.Add(chunk, fluidObject);
            chunkObject.GetComponent<VoxelChunkTarget>().FluidRenderer = renderer;
            return fluidObject;
        }

        /// <summary>ADR 0013: a frontier column was loaded; mesh it and refresh its borders.</summary>
        public void FrontierColumnLoaded(int chunkX, int chunkZ)
        {
            EnsureConfigured();
            ColumnChanged(chunkX, chunkZ, gone: false);
            RefreshStats();
        }

        /// <summary>ADR 0013: a frontier column was dropped; release its chunk objects.</summary>
        public void FrontierColumnUnloaded(int chunkX, int chunkZ)
        {
            if (world == null) return;
            int layers = ChunkCount(world.Bounds.Height);
            for (int y = 0; y < layers; y++)
            {
                var chunk = new ChunkCoordinate(chunkX, y, chunkZ);
                rebuildQueue?.ClearDirty(chunk);
                DropBuilds(chunk);
                ReleaseChunkObject(chunk);
            }
            rebuildQueue?.ForgetColumn(chunkX, chunkZ);
            ForgetOpenings(chunkX, chunkZ);
            // Neighbours still loaded were meshed with their shared faces culled against this
            // column, and may carry light from its emitters.
            if (rebuildQueue != null) ColumnChanged(chunkX, chunkZ, gone: true);
            WithdrawEmptyQueues();
            RefreshStats();
        }

        // Synchronous bakes and retirement can remove work outside the two
        // budgeted pumps, after the next frame's reservation was requested.
        void WithdrawEmptyQueues()
        {
            if (TerrainBudget == null) return;
            if (PendingVisualRebuildCount == 0 && pendingDistant.Count == 0) TerrainBudget.Withdraw(TerrainWorkBudget.Work.Mesh);
            if (PendingColliderRebuildCount == 0) TerrainBudget.Withdraw(TerrainWorkBudget.Work.Collider);
        }

        void ReleaseChunkObject(ChunkCoordinate chunk)
        {
            DropBakes(chunk);
            if (chunkTriangleCounts.TryGetValue(chunk, out int previousTriangleCount))
            {
                totalTriangleCount -= previousTriangleCount;
                chunkTriangleCounts.Remove(chunk);
            }

            if (fluidObjects.TryGetValue(chunk, out GameObject fluidObject))
            {
                // The fluid child object itself goes down with its parent below; destroy its
                // pooled mesh here so it is not leaked.
                if (fluidObject != null)
                {
                    SetTeleportSurface(chunk, CollisionLayers.Fluid, fluidObject.GetComponent<MeshCollider>(), false);
                    DestroyGeneratedObject(fluidObject.GetComponent<MeshFilter>()?.sharedMesh);
                }

                fluidObjects.Remove(chunk);
            }

            if (foliageObjects.TryGetValue(chunk, out GameObject foliageObject))
            {
                // Same as fluid: the child goes down with its parent, but its pooled mesh is ours
                // to destroy or it leaks.
                if (foliageObject != null)
                    DestroyGeneratedObject(foliageObject.GetComponent<MeshFilter>()?.sharedMesh);

                DestroyGeneratedObject(foliageTargetMeshes[chunk]);
                foliageTargetMeshes.Remove(chunk);
                foliageObjects.Remove(chunk);
            }

            if (chunkObjects.TryGetValue(chunk, out GameObject chunkObject))
            {
                if (chunkObject != null)
                {
                    // One pooled mesh per chunk, shared by the filter and collider — destroy it
                    // once, then the object and its children.
                    SetTeleportSurface(chunk, CollisionLayers.Solid, chunkObject.GetComponent<MeshCollider>(), false);
                    DestroyGeneratedObject(chunkObject.GetComponent<MeshFilter>()?.sharedMesh);
                    ReleaseDistantMesh(chunkObject.GetComponent<VoxelChunkTarget>());
                    DestroyGeneratedObject(chunkObject);
                }

                chunkObjects.Remove(chunk);
                chunkTargets.Remove(chunk);
            }

            pendingColliderRebuilds.Remove(chunk);
            pendingFluidColliderRebuilds.Remove(chunk);
            pendingFoliageColliderRebuilds.Remove(chunk);
        }

        ChunkCoordinate? ViewerChunk()
        {
            if (viewer == null) return null;
            var head = viewer.position;
            return ChunkCoordinate.FromBlockPosition(new BlockPosition(Mathf.FloorToInt(head.x),
                Mathf.FloorToInt(head.y), Mathf.FloorToInt(head.z)), world.ChunkSize);
        }

        // Rebakes up to budget pending colliders against the chunk's pooled mesh (the reassign
        // forces PhysX to recook from the refilled geometry).
        public void ProcessPendingColliderRebuilds(int budget)
        {
            BeginFrame();
            int available = Application.isPlaying ? Math.Min(budget, ColliderRebuildBudget - cooksUsed) : budget;
            if (available > 0) CookPending(available, true);
            else if (ColliderRebuildBudget <= 0) TerrainBudget?.Withdraw(TerrainWorkBudget.Work.Collider);
        }

        void CookPending(int budget, bool chargeFrame)
        {
            using var scope = CookMarker.Auto();
            var focus = chargeFrame ? ViewerChunk() : null;
            // Work that has to be finished on return stays on this thread.
            bool background = chargeFrame && Application.isPlaying;
            if (background) PublishBakes();
            else PublishAllBakes();
            // Account for every dequeue, including a target destroyed during teardown.
            for (int i = 0; i < budget && QueuedColliders > 0; ++i)
            {
                if (background && baking.Count >= MaxBakes) break;
                TerrainWorkBudget.Charge charge = default;
                if (chargeFrame && TerrainBudget != null &&
                    !TerrainBudget.TryBegin(TerrainWorkBudget.Work.Collider, out charge)) break;
                using var sample = charge;
                if (chargeFrame) ++cooksUsed;
                // Reserve periodic turns for distant solids and non-blocking targets.
                int turn = serviceOrder++ & 7;
                if (turn == 6 && pendingFluidColliderRebuilds.Count > 0)
                    CookNext(CollisionLayers.Fluid, background);
                else if (turn == 7 && pendingFoliageColliderRebuilds.Count > 0)
                    CookNext(CollisionLayers.Foliage, background);
                else if (pendingColliderRebuilds.Count > 0)
                    CookNext(CollisionLayers.Solid, background, turn == 5 ? null : focus);
                else if (pendingFluidColliderRebuilds.Count > 0)
                    CookNext(CollisionLayers.Fluid, background);
                else
                    CookNext(CollisionLayers.Foliage, background);
            }
        }

        void CookNext(CollisionLayers layer, bool background, ChunkCoordinate? focus = null)
        {
            var chunk = QueueOf(layer).Dequeue(focus);
            if (NoLongerNeeded(chunk, layer) || background && TryStartBake(chunk, layer)) return;
            Cook(chunk, layer);
        }

        bool TryGetCollision(ChunkCoordinate chunk, CollisionLayers layer, out MeshCollider collider, out Mesh mesh)
        {
            collider = null;
            mesh = null;
            var targets = layer switch
            {
                CollisionLayers.Fluid => fluidObjects,
                CollisionLayers.Foliage => foliageObjects,
                _ => chunkObjects
            };
            if (!targets.TryGetValue(chunk, out var target) || target == null) return false;
            mesh = layer == CollisionLayers.Foliage ? foliageTargetMeshes[chunk] : target.GetComponent<MeshFilter>().sharedMesh;
            collider = target.GetComponent<MeshCollider>();
            return true;
        }

        void Cook(ChunkCoordinate chunk, CollisionLayers layer)
        {
            if (!TryGetCollision(chunk, layer, out var collider, out var mesh)) return;
            // A distant visual has no landing surface until its collider is ready.
            // Register solid ground and water with XRI at that same boundary.
            bool hadSurface = collider.sharedMesh != null;
            AssignColliderMesh(collider, mesh);
            bool hasSurface = collider.sharedMesh != null;
            if (hasSurface != hadSurface)
                SetTeleportSurface(chunk, layer, collider, hasSurface);
            ++CookedColliders;
            if (layer == CollisionLayers.Solid) rebuildQueue.Cooked(chunk);
        }

        // A chunk renderer carries one material normally, plus one each for leaves, glass and solid
        // faces that touch water, in submesh order. Kept in one place because the array length is an
        // observable invariant: the water tests assert it, and silently growing it for every chunk
        // would cost a draw call per chunk for geometry most chunks do not have.
        void ApplyChunkMaterials(GameObject chunkObject, TerrainSlots slots)
        {
            var target = chunkObject.GetComponent<VoxelChunkTarget>();
            var renderer = target.SurfaceRenderer;
            if (renderer == null || chunkMaterial == null)
                return;

            // The interaction layer draws transparent surfaces after the scene
            // with ZTest Always for legible menus. Glass must instead be hidden
            // by nearer terrain and actors. Keep the collider, teleport area and
            // target on the interaction layer, and pool a single world renderer
            // on the first glass edit. Both filters reference the same mesh.
            if (slots.Glass && renderer.gameObject.layer == BlockiverseProject.InteractionLayerIndex)
            {
                var surfaces = new GameObject("World surfaces");
                surfaces.transform.SetParent(chunkObject.transform, false);
                surfaces.AddComponent<MeshFilter>().sharedMesh = chunkObject.GetComponent<MeshFilter>().sharedMesh;
                renderer.enabled = false;
                var worldRenderer = surfaces.AddComponent<MeshRenderer>();
                worldRenderer.shadowCastingMode = renderer.shadowCastingMode;
                worldRenderer.receiveShadows = renderer.receiveShadows;
                target.SurfaceRenderer = renderer = worldRenderer;
            }

            // GetSharedMaterials fills a reusable list; the `sharedMaterials` PROPERTY allocates a
            // fresh Material[] on every read, which on this path would be one allocation per chunk
            // per rebuild — a GC hitch source on Quest for a value we only want the length of.
            renderer.GetSharedMaterials(sharedMaterialScratch);
            wantedMaterialScratch.Clear();
            wantedMaterialScratch.Add(chunkMaterial);
            if (slots.Cutout) wantedMaterialScratch.Add(slots.WetCutout ? submergedCutoutMaterial : cutoutMaterial);
            if (slots.Glass) wantedMaterialScratch.Add(slots.WetGlass ? submergedGlassMaterial : glassMaterial);
            if (slots.Wet) wantedMaterialScratch.Add(submergedMaterial);
            // The same number of slots can mean different surfaces after a player edit.
            bool current = sharedMaterialScratch.Count == wantedMaterialScratch.Count;
            for (int i = 0; current && i < wantedMaterialScratch.Count; i++)
                current = ReferenceEquals(sharedMaterialScratch[i], wantedMaterialScratch[i]);
            if (current) return;
            renderer.SetSharedMaterials(wantedMaterialScratch);
        }

        static void AssignColliderMesh(MeshCollider collider, Mesh currentMesh)
        {
            // An empty chunk's pooled mesh has no vertices; assigning it to a MeshCollider logs a
            // PhysX error and cooks nothing, so detach instead. The reassign forces a recook from
            // the refilled geometry for non-empty chunks.
            collider.sharedMesh = null;
            if (currentMesh != null && currentMesh.vertexCount > 0)
                collider.sharedMesh = currentMesh;
        }

        // Per-frame pump so a throttled collider backlog drains even without further edits.
        void Update()
        {
            if (rebuildQueue != null) BeginFrame();
            if (rebuildQueue != null && PendingVisualRebuildCount > 0)
            {
                bool distant = MakingDistant;
                PumpTerrain(flushEdit: false);
                if (distant && PendingVisualRebuildCount == 0 && PendingColliderRebuildCount == 0 &&
                    meshesUsed < VisualRebuildBudget && pendingDistant.Count > 0)
                    ProcessPendingDistant(1);
                return;
            }

            if (PendingColliderRebuildCount > 0)
                ProcessPendingColliderRebuilds(ColliderRebuildBudget);
            else if (pendingDistant.Count > 0)
                ProcessPendingDistant(1);
        }

        GameObject GetOrCreateChunkObject(ChunkCoordinate chunk)
        {
            if (chunkObjects.TryGetValue(chunk, out GameObject existing))
                return existing;

            var chunkObject = new GameObject($"Chunk {chunk.X},{chunk.Y},{chunk.Z}");
            chunkObject.transform.SetParent(transform, false);

            if (interactionLayer >= 0)
                chunkObject.layer = interactionLayer;

            chunkObject.AddComponent<MeshFilter>();
            MeshRenderer renderer = chunkObject.AddComponent<MeshRenderer>();
            // Vertex colours bake only static sky exposure, so terrain still needs real shadow
            // maps for the sun/moon and for placed emitters to read as light sources. The cost is
            // bounded by the short shadow distance in the Quest URP asset rather than by disabling
            // the passes outright.
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;

            if (chunkMaterial != null)
                renderer.sharedMaterial = chunkMaterial;

            MeshCollider chunkCollider = chunkObject.AddComponent<MeshCollider>();
            chunkCollider.cookingOptions = MeshColliderCookingOptions.UseFastMidphase | MeshColliderCookingOptions.WeldColocatedVertices | MeshColliderCookingOptions.CookForFasterSimulation;
            VoxelChunkTarget target = chunkObject.AddComponent<VoxelChunkTarget>();
            target.SurfaceRenderer = renderer;
            target.Configure(world);

            chunkObjects.Add(chunk, chunkObject);
            chunkTargets.Add(chunk, target);
            return chunkObject;
        }

        void RefreshStats()
        {
            stats = new VoxelRenderStats(chunkObjects.Count, totalTriangleCount, PendingVisualRebuildCount);
        }

        int ChunkCount(int axisLength)
        {
            return Mathf.CeilToInt(axisLength / (float)world.ChunkSize);
        }

        void EnsureConfigured()
        {
            if (world == null || registry == null)
                throw new InvalidOperationException("Voxel world renderer has not been configured.");
        }

        void OnEnable() => Application.onBeforeRender += UpdateVisibility;

        void OnDisable()
        {
            Application.onBeforeRender -= UpdateVisibility;
            // No further Update is guaranteed. Finish the two bounded jobs without
            // installing new colliders while this component is disabled.
            ReleaseBakeHandles(wait: true);
        }

        void OnDestroy()
        {
            if (collisionAnchor != null) collisionAnchor.Relocated -= SolidifyLanding;
            rebuildQueue?.Detach();
            DestroyGeneratedChunkContent();
            DestroyGeneratedObject(chunkMaterial);
            DestroyGeneratedObject(fluidMaterial);
            DestroyGeneratedObject(fluidDepthPrimeMaterial);
            DestroyGeneratedObject(cutoutMaterial);
            DestroyGeneratedObject(plantMaterial);
            DestroyGeneratedObject(glassMaterial);
            DestroyGeneratedObject(submergedMaterial);
            DestroyGeneratedObject(submergedCutoutMaterial);
            DestroyGeneratedObject(submergedGlassMaterial);
            DestroyGeneratedObject(distantMaterial);
            DestroyGeneratedObject(distantFluidMaterial);
        }

        // Destroys every generated chunk object and mesh and resets the bookkeeping — used on
        // teardown and when Configure swaps the renderer onto a different world.
        void DestroyGeneratedChunkContent()
        {
            DropAllBuilds();
            DropAllBakes();
            ClearTeleportAreas();
            // Pooled fluid meshes first: the child objects themselves go down with their parents.
            foreach (GameObject fluidObject in fluidObjects.Values)
            {
                if (fluidObject == null)
                    continue;

                DestroyGeneratedObject(fluidObject.GetComponent<MeshFilter>()?.sharedMesh);
            }

            foreach (Mesh targets in foliageTargetMeshes.Values)
                DestroyGeneratedObject(targets);

            foliageTargetMeshes.Clear();

            foreach (GameObject foliageObject in foliageObjects.Values)
            {
                if (foliageObject == null)
                    continue;

                DestroyGeneratedObject(foliageObject.GetComponent<MeshFilter>()?.sharedMesh);
            }

            foreach (GameObject chunkObject in chunkObjects.Values)
            {
                if (chunkObject == null)
                    continue;

                // One pooled mesh per chunk, shared by the filter and collider — destroy it once.
                DestroyGeneratedObject(chunkObject.GetComponent<MeshFilter>()?.sharedMesh);
                ReleaseDistantMesh(chunkObject.GetComponent<VoxelChunkTarget>());
                DestroyGeneratedObject(chunkObject);
            }

            chunkObjects.Clear();
            chunkTargets.Clear();
            fluidObjects.Clear();
            foliageObjects.Clear();
            chunkTriangleCounts.Clear();
            pendingColliderRebuilds.Clear();
            pendingFluidColliderRebuilds.Clear();
            pendingFoliageColliderRebuilds.Clear();
            totalTriangleCount = 0;
        }

        static void DestroyGeneratedObject(UnityEngine.Object target)
        {
            if (target == null)
                return;

            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }
    }

    public sealed class VoxelChunkTarget : MonoBehaviour
    {
        VoxelWorld world;
        internal VoxelWorld World => world;
        internal MeshRenderer SurfaceRenderer { get; set; }
        internal MeshRenderer FluidRenderer { get; set; }
        internal MeshRenderer FoliageRenderer { get; set; }
        internal MeshRenderer DistantRenderer { get; set; }
        internal bool DistantReady { get; set; }
        // Rebuilt while the chunk was close, without a far picture.
        internal bool DistantStale { get; set; }
        internal bool Distant { get; set; }
        internal bool HasCoarse { get; set; }
        internal bool Coarse { get; set; }
        internal bool SurfaceHidden { get; set; }
        internal bool FoliageHidden { get; set; }
        internal bool HasPackGeometry, HasFoliageLod, ReducedPlants;
        // Rebuilt while nobody was near enough to touch it.
        internal VoxelWorldRenderer.CollisionLayers DeferredCollision { get; set; }

        public void Configure(VoxelWorld voxelWorld)
        {
            world = voxelWorld;
        }

        public bool TryGetHitBlock(RaycastHit hit, out BlockPosition position)
        {
            position = CreativeInteractionController.ComputeHitBlockPosition(hit.point, hit.normal);
            return world != null && world.Contains(position);
        }
    }
}
