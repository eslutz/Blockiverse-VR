using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Blockiverse.Survival;
using Blockiverse.Persistence;

namespace Blockiverse.Networking
{
    public enum WorldGameMode
    {
        Creative,
        Survival,
    }

    public enum CreativeWorldGenerationPreset
    {
        // Serialized in the late join header. Existing IDs always reconstruct their original baseline.
        SurvivalLite = 0,
        FlatCreative = 1,
        SurvivalSpacedVegetation = 2,
        SurvivalGradedSettlements = 3,
        // Local development worlds have no save or join protocol yet.
        SurvivalStructurePilot = 4
    }

    public readonly struct WeatherSyncState
    {
        public readonly WeatherState State;
        public readonly int Ticks;
        public readonly uint RngState;

        public WeatherSyncState(WeatherState state, int ticks, uint rngState)
        {
            State = state;
            Ticks = ticks;
            RngState = rngState;
        }
    }

    public readonly struct GeneratedCreativeWorld
    {
        public GeneratedCreativeWorld(
            BlockRegistry registry,
            WorldGenerationSettings settings,
            VoxelWorld world,
            CreativeWorldGenerationPreset generationPreset,
            IReadOnlyList<StructureContainerLoot> containerLoot = null, WorldSites sites = null)
        {
            Registry = registry;
            Settings = settings;
            World = world;
            GenerationPreset = generationPreset;
            ContainerLoot = containerLoot;
            Sites = sites;
        }

        public BlockRegistry Registry { get; }
        public WorldGenerationSettings Settings { get; }
        public VoxelWorld World { get; }
        public CreativeWorldGenerationPreset GenerationPreset { get; }
        // Container loot rolled during generation (null when the preset places none).
        public IReadOnlyList<StructureContainerLoot> ContainerLoot { get; }
        public WorldSites Sites { get; }
    }

    public interface ISurvivalVitalsContext
    {
        void RestorePlayerSaveState(SavedPlayerState playerState);
        void ConfigureDifficulty(string difficulty);
        void ResetVitalsToFull();
        SavedPlayerState BuildPlayerSaveState();
    }

    public interface IVoxelWorldRenderer
    {
        bool InitialViewReady { get; }
        void RebuildDirty();
        void RebuildAll();
        void RebuildSpawnRegion(BlockPosition spawn, int radiusChunks = 1);
    }

    public interface IMultiplayerWorldContext : Npc.INpcEnvironment
    {
        VoxelWorld World { get; }
        WorldSites Sites { get; }
        int LanternDaylight(BlockPosition cell);
        BlockRegistry Registry { get; }
        WorldGenerationSettings Settings { get; }
        WorldTimeClock WorldTimeClock { get; }
        WorldGameMode GameMode { get; }
        string GameModeString { get; }
        void SetGameMode(WorldGameMode mode);
        ContainerInventoryStore ContainerStore { get; }
        bool SuppressContainerAutoLoot { get; set; }
        bool ReplayingRecordedChanges { get; set; }
        string CurrentWeatherState { get; }
        CreativeWorldGenerationPreset GenerationPreset { get; }
        void ConfigureAuthoritySync(MultiplayerChunkAuthoritySync sync);
        MultiplayerSurvivalSync SurvivalSession { get; }
        void BindLootRecipient(MultiplayerSurvivalSync sync);
        void ReleaseLootRecipient(MultiplayerSurvivalSync sync);
        void InitializeGeneratedWorld(BlockRegistry registry, WorldGenerationSettings settings, VoxelWorld world,
            CreativeWorldGenerationPreset generationPreset, IReadOnlyList<StructureContainerLoot> containerLoot = null,
            WorldSites sites = null, bool deferInitialRendererRebuild = false);
        void InitializeDefaultWorld();
        void RestoreWeatherSyncState(WeatherSyncState sync, bool preserveForNextWorldInitialization = false);
        WeatherSyncState GetWeatherSyncState();
        IVoxelWorldRenderer Renderer { get; }
        /// <summary>Loads streamed frontier columns around a landing point now (ADR 0013), so a
        /// save resumed out in the frontier has ground before the spawn bake.</summary>
        void LoadFrontierAround(BlockPosition landing);
        ContainerInventoryStore GetOrCreateContainerStore();
        void NotifyContainerLooted(BlockPosition position);
        void FillSaveExtras(WorldSaveExtras extras);
        void RestoreContainerStore(IEnumerable<(BlockPosition position, IEnumerable<ItemStack> items)> savedContainers);
        void RestoreSimulationState(WorldSaveData data);
        void RestoreWorldTimeTicks(long totalElapsedTicks);
        // Takes a texture TOKEN: a built-in set id, or `pack:<id>` for a user-supplied pack.
        //
        // LOCAL ONLY. This value must never be added to a connection-approval payload, a world
        // snapshot header, an RPC, or a NetworkVariable, and pack files must never be transmitted.
        // Every peer resolves textures against its own installed packs, so a host and a client
        // legitimately render differently -- that is the design, not a desync.
        //
        // Two reasons, and both matter. Technically, a client cannot use a token for a pack it
        // does not have, so sending one buys nothing and inviting the fix ("just send the pack
        // too") turns a local render into a redistribution of somebody else's art. Practically,
        // rendering is not simulation: nothing about which texture a peer draws can affect world
        // state, so there is nothing here that needs to agree.
        void SetTextureSet(string textureSetId);
        string RequestedTextureSet { get; }
    }
}
