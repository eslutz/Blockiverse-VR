using System;
using Blockiverse.Survival;
using Blockiverse.Core;
using Blockiverse.Voxel;

namespace Blockiverse.Persistence
{
    [Serializable]
    public sealed class VxlwManifest
    {
        public int SchemaVersion;
        public string SaveFormatVersion;
        public string WorldName;
        public string ProfileScope; // opaque id only, never private profile contents
        public int Seed;
        public int Width;
        public int Height;
        public int Depth;
        public int ChunkSize;
        // ADR 0013: the world streams past its Width x Depth core to this distance from the
        // core's centre. Edits out there are saved like any other. 0 in saves written before.
        public int FrontierLimit;
        public int PathLayoutVersion;
        public string WorldPreset;
        public TerrainRevision TerrainRevision;
        public string TextureSet;
        public string GameMode;
        public string Difficulty;
        public string CreatedAtUtc;
        public string ModifiedAtUtc;
        public string BlockRegistryHash;
        public string ItemRegistryHash;
        public string Population;
        public string PopulationCatalogHash;
        public bool HasSpawnPosition;
        public int SpawnX;
        public int SpawnY;
        public int SpawnZ;
    }

    [Serializable]
    public sealed class VxlwDimension
    {
        public string DimensionId;
        public int Seed;
        public int MinY;
        public int MaxY;
        public int ChunkSize;
    }

    [Serializable]
    public sealed class VxlwEnvironment
    {
        public long WorldTimeTicks;
        public CalendarState Calendar;
        public string WeatherState;
        // Full weather-machine position: ticks accumulated in the current state plus the RNG
        // position, so a loaded world resumes the exact weather timeline instead of restarting it.
        public int WeatherTicksInState;
        public uint WeatherRngState;
    }

    [Serializable]
    public sealed class VxlwPlayerSave
    {
        public string PlayerId;
        public string GameMode;
        public int SlotCount;
        public int HotbarSlotCount;
        public int SelectedHotbarSlotIndex;
        public bool HasHandSelection;
        public int LeftSlot;
        public int RightSlot;
        public SavedInventorySlot[] Slots;
        public SavedInventorySlot[] SurvivalInventorySnapshot;
        // Player presence: rig position/heading and survival vitals. HasPlayerState guards the
        // floats (a fresh save without it spawns at the world spawn with full vitals).
        public bool HasPlayerState;
        public float PositionX;
        public float PositionY;
        public float PositionZ;
        public float YawDegrees;
        public bool CreativeFlight;
        public int Health;
        public int Hunger;
        public int Thirst;
        public int Stamina;
        public SurvivalVitalsProgress Progress;
    }

    [Serializable]
    public sealed class VxlwContainerFile
    {
        public string Format;
        public string SaveFormatVersion;
        public SavedContainer[] Containers;
    }

    [Serializable]
    public sealed class VxlwSimulationFile
    {
        public string Format;
        public string SaveFormatVersion;
        public VxlwSaplingProgress[] Saplings;
        public VxlwWildRegrowthMarker[] WildRegrowth;
        public VxlwBerrybushRegrowth[] BerrybushRegrowth;
        public VxlwGroundItem[] GroundItems;
        public Npc.NpcSave Population;
    }

    [Serializable]
    public sealed class VxlwGroundItem
    {
        public float X;
        public float Y;
        public float Z;
        public SavedContainerSlot Stack;
        public int RemainingTicks;
        public int ProtectionTicks;
        public bool LocalOwner;
    }

    [Serializable]
    public sealed class VxlwSaplingProgress
    {
        public int X;
        public int Y;
        public int Z;
        public int AccumulatedTicks;
    }

    [Serializable]
    public sealed class VxlwWildRegrowthMarker
    {
        public string CanonicalId;
        public int X;
        public int Y;
        public int Z;
        public long RegrowAfterTick;
        public int AttemptsLeft;
    }

    [Serializable]
    public sealed class VxlwBerrybushRegrowth
    {
        public int X;
        public int Y;
        public int Z;
        public int AccumulatedTicks;
    }

    [Serializable]
    public sealed class VxlwStationFile
    {
        public string Format;
        public string SaveFormatVersion;
        public VxlwStation[] Stations;
    }

    [Serializable]
    public sealed class VxlwStation
    {
        public int X;
        public int Y;
        public int Z;
        public string StationType;             // CraftingStation name (ClayKiln/BellowsForge)
        public SavedContainerSlot[] Inputs;    // slot-ordered; empty slots have empty CanonicalId
        public SavedContainerSlot Fuel;
        public SavedContainerSlot Output;
        public string ActiveRecipeOutputId;    // canonical item id; empty when idle
        public int ProgressTicks;
    }

    [Serializable]
    public sealed class VxlwRegistryManifest
    {
        public string BlockRegistryHash;
        public string ItemRegistryHash;
        public int BlockCount;
        public int ItemCount;
    }

    [Serializable]
    public sealed class VxlwRegionFile
    {
        public string Format;
        public string SaveFormatVersion;
        public int RegionX;
        public int RegionZ;
        public VxlwChunkData[] Chunks;
    }

    [Serializable]
    public sealed class VxlwChunkData
    {
        public int ChunkX;
        public int ChunkZ;
        public VxlwSectionData[] Sections;
    }

    [Serializable]
    public sealed class VxlwSectionData
    {
        public int SectionY;
        public string[] BlockPalette;
        public int[] ChangePositions;
        public int[] PaletteIndices;

        // Schema v5. Index-aligned with ChangePositions, empty when every block in the section
        // carries BlockState.Default.
        //
        // Riding on the delta list is only safe because BuildChangedBlockDeltas guarantees a delta
        // exists for EVERY position that carries state — including positions whose delta the world
        // itself dropped. VoxelWorld.RecordChangedBlock deletes a delta when an edit reverts a
        // position to its original block, so breaking a worldgen leaf and placing one back would
        // otherwise leave state with nothing to ride on: saved cleanly, silently lost, and the leaf
        // rots on the next load.
        //
        // JsonUtility writes a null int[] as [] rather than dropping the key, so the field is
        // always present; what the empty form avoids is one zero per delta, the cost that scales.
        // Readers must treat absent, empty, and short arrays alike as "default from here".
        public int[] BlockStates;
    }
}
