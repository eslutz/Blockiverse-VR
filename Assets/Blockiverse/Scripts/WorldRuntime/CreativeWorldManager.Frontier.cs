using System.Collections.Generic;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using ProfilerMarker = Unity.Profiling.ProfilerMarker;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // ADR 0013 step 3: the world past the generated core streams in around the
    // local viewer, generated from the seed. Every peer streams its own frontier;
    // generation is pure, so all of them see the same land.
    public sealed partial class CreativeWorldManager
    {
        FrontierStreamer frontier;
        VoxelWorld frontierWorld;
        static readonly ProfilerMarker FrontierLightMarker = new("Blockiverse.Frontier.Lighting");
        static readonly ProfilerMarker FrontierViewMarker = new("Blockiverse.Frontier.Presentation");
        static readonly ProfilerMarker FrontierWaterMarker = new("Blockiverse.Frontier.Fluids");
        static readonly ProfilerMarker FrontierSimulationMarker = new("Blockiverse.Frontier.Simulation");

        public FrontierStreamer Frontier => frontier;

        // On for every session, including scenes saved before the field existed. The title
        // world behind the menu never streams.
        [SerializeField] bool streamFrontier = true;

        public bool StreamFrontier
        {
            get => streamFrontier;
            set
            {
                streamFrontier = value;
                if (!value) Presentation?.TerrainBudget?.Withdraw(TerrainWorkBudget.Work.Column);
            }
        }

        void ConfigureFrontier(WorldGenerationSettings settings)
        {
            DisposeFrontier();
            if (World == null || GenerationPreset == CreativeWorldGenerationPreset.FlatCreative ||
                World.ChunkSize != WorldConstants.ChunkSize || World.Bounds.Height <= WorldConstants.SeaLevel)
                return;

            // A newly revealed column can wake a full edge of flowing water.
            // Allow a second edge for changes to terrain and vegetation.
            World.ReserveChanges(2 * FrontierStreamer.ViewColumns * World.ChunkSize);
            frontierWorld = World;
            frontier = new FrontierStreamer(World, settings != null ? settings.Seed : World.Seed);
            frontier.ColumnLoaded += OnFrontierColumnLoaded;
            frontier.ColumnUnloaded += OnFrontierColumnUnloaded;
        }

        void DisposeFrontier()
        {
            if (frontier == null) return;
            Presentation?.TerrainBudget?.Withdraw(TerrainWorkBudget.Work.Column);
            frontier.UnloadAll();
            frontier.ColumnLoaded -= OnFrontierColumnLoaded;
            frontier.ColumnUnloaded -= OnFrontierColumnUnloaded;
            frontier = null;
            frontierWorld = null;
        }

        /// <summary>
        /// Loads the frontier around a landing point now, on this thread, so a player resuming a
        /// save out in the frontier has ground and colliders before gravity's first frame. Call it
        /// before baking the spawn region. A no-op inside the core or when the world does not stream.
        /// </summary>
        public void LoadFrontierAround(BlockPosition landing)
        {
            if (frontier == null || !StreamFrontier || frontierWorld != World) return;
            // One ring wider than the bake, so the baked chunks' outer faces cull correctly.
            frontier.LoadAround(landing, 2);
        }

        void OnFrontierColumnLoaded(int chunkX, int chunkZ)
        {
            if (frontierWorld != World) return;
            using (FrontierLightMarker.Auto())
            {
                SkyLight?.LoadColumn(chunkX, chunkZ);
                emitters?.LoadColumn(chunkX, chunkZ);
            }
            using (FrontierViewMarker.Auto())
                Presentation?.FrontierColumnLoaded(chunkX, chunkZ);
            using var simulationScope = FrontierSimulationMarker.Auto();
            // Restored edits land without change events, so growth would never see them.
            farmingService?.TrackFrontierColumn(World, chunkX, chunkZ);
            vegetationService?.TrackFrontierColumn(World, chunkX, chunkZ);
            using (FrontierWaterMarker.Auto()) fluidFlowService?.TrackFrontierColumn(World, chunkX, chunkZ);
            FrontierColumnReady?.Invoke(chunkX, chunkZ);
        }

        /// <summary>A frontier column has loaded with its saved edits reapplied. Those edits
        /// arrive without BlockChanged, so anything indexing blocks by event rescans it here.</summary>
        public event System.Action<int, int> FrontierColumnReady;

        /// <summary>A frontier column has stopped being readable.</summary>
        public event System.Action<int, int> FrontierColumnReleased;

        void OnFrontierColumnUnloaded(int chunkX, int chunkZ)
        {
            if (frontierWorld != World) return;
            SkyLight?.UnloadColumn(chunkX, chunkZ);
            // The queue still needs the departing emitter positions to invalidate their light.
            Presentation?.FrontierColumnUnloaded(chunkX, chunkZ);
            emitters?.UnloadColumn(chunkX, chunkZ);
            fluidFlowService?.UntrackFrontierColumn(chunkX, chunkZ);
            FrontierColumnReleased?.Invoke(chunkX, chunkZ);
        }

        readonly List<Vector3> frontierHeads = new();
        readonly List<BlockPosition> frontierFoci = new();

        void Update()
        {
            if (!StreamFrontier || frontier == null || frontierWorld != World || Core.BlockiverseRuntimeState.InTitleWorld) return;
            frontierHeads.Clear();
            frontierFoci.Clear();
            if (Presentation != null && Presentation.TryGetViewerPosition(out Vector3 viewer)) frontierHeads.Add(viewer);
            // A host or dedicated server also keeps every player's area loaded, to validate edits there.
            SurvivalSession?.CollectPlayerHeads(frontierHeads);
            foreach (var head in frontierHeads)
                frontierFoci.Add(new BlockPosition(Mathf.FloorToInt(head.x), Mathf.FloorToInt(head.y), Mathf.FloorToInt(head.z)));
            var budget = Presentation?.TerrainBudget;
            budget?.BeginFrame(Time.frameCount);
            frontier.Update(frontierFoci, Time.unscaledDeltaTime, budget);
            if (frontierHeads.Count > 0) WatchEdge(frontierFoci[0]);
        }

        /// <summary>Raised when the local viewer comes near the world's edge (ADR 0013), at most
        /// once a minute.</summary>
        public event System.Action EdgeApproached;
        public const int EdgeWarningBlocks = 48;
        float nextEdgeWarning;

        void WatchEdge(BlockPosition viewer)
        {
            if (Time.time < nextEdgeWarning) return;
            var bounds = World.Bounds;
            int r = EdgeWarningBlocks;
            if (bounds.WithinLimit(viewer.X - r, viewer.Z - r) && bounds.WithinLimit(viewer.X + r, viewer.Z + r)) return;
            nextEdgeWarning = Time.time + 60f;
            EdgeApproached?.Invoke();
        }
    }
}
