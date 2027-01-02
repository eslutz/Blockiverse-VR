using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using Unity.Profiling;

namespace Blockiverse.Persistence
{
    [Serializable]
    public sealed class SavedBlockDelta
    {
        public int X;
        public int Y;
        public int Z;
        public string CanonicalId;  // canonical string block ID

        // Per-block state bits (schema v1). 0 = BlockState.Default, which is what all but a
        // handful of blocks carry. The region writer sends null instead of a run of zeros when a
        // whole section is default; JsonUtility still emits that as [], a fixed ~17 bytes per
        // section, NOT nothing. What the null buys is avoiding one zero PER DELTA, which is the
        // cost that scales â€” a full section would otherwise carry ~8 KB of zeros.
        public int State;
    }

    [Serializable]
    public sealed class SavedInventorySlot
    {
        public int SlotIndex;
        public string CanonicalId;  // canonical string item ID
        public int Count;
        public int Durability;      // 0 = no tracking
        public string ContentId;    // optional item discriminator, empty in older alpha saves
    }

    [Serializable]
    public sealed class SavedPlayerInventory
    {
        public int SlotCount;
        public int HotbarSlotCount;
        public int SelectedHotbarSlotIndex;
        public bool HasHandSelection;
        public int LeftSlot;
        public int RightSlot;
        public SavedInventorySlot[] Slots;
        public SavedInventorySlot[] SurvivalInventorySnapshot;
    }

    [Serializable]
    public sealed class SavedMultiplayerPlayerInventory
    {
        public string PlayerId;
        public SavedPlayerInventory Inventory;
    }

    public sealed class WorldSavePlayerInventory
    {
        public WorldSavePlayerInventory(string playerId, Inventory inventory, int selectedHotbarSlotIndex = 0)
        {
            PlayerId = NormalizeStoredId(playerId);
            Inventory = inventory;
            SelectedHotbarSlotIndex = selectedHotbarSlotIndex;
        }

        public string PlayerId { get; }
        public Inventory Inventory { get; }
        public int SelectedHotbarSlotIndex { get; }

        // PlayerHello supplies a random 128-bit token. A copied save must not be a
        // reusable login credential. The public guid remains available for moderation.
        public static bool TryCreateReconnectKey(string playerId, string token, out string key)
        {
            key = string.Empty;
            if (playerId?.Length != 32 || token?.Length != 32 ||
                !Guid.TryParseExact(playerId, "N", out Guid player) || player == Guid.Empty ||
                !Guid.TryParseExact(token, "N", out Guid secret) || secret == Guid.Empty)
                return false;

            using var hmac = new HMACSHA256(secret.ToByteArray());
            byte[] proof = hmac.ComputeHash(Encoding.ASCII.GetBytes($"blockiverse-inventory-v1/{player:N}"));
            // The complete key fits the 93-character player-file stem allowance.
            key = $"{player:N}_h1_" + BitConverter.ToString(proof, 0, 28).Replace("-", "").ToLowerInvariant();
            return true;
        }

        internal static string NormalizeStoredId(string id)
        {
            // Schema 1 originally put the raw guid_token in both JSON and the filename.
            // Preserve existing inventories and use the derived key on the next save.
            if (id?.Length == 65 && id[32] == '_' &&
                TryCreateReconnectKey(id.Substring(0, 32), id.Substring(33), out string derived))
                return derived;

            return id;
        }
    }

    public sealed class WorldSaveRequest
    {
        public WorldSaveRequest(string path, string worldName, VoxelWorld world)
        {
            Path = path;
            WorldName = worldName;
            World = world;
        }

        public string Path { get; set; }
        public string WorldName { get; set; }
        public VoxelWorld World { get; set; }
        public Inventory Inventory { get; set; }
        public int SelectedHotbarSlotIndex { get; set; }
        public Inventory SurvivalSnapshot { get; set; }
        public string WeatherState { get; set; }
        public string GameMode { get; set; } = "survival";
        public long WorldTimeTicks { get; set; }
        public IReadOnlyList<SavedContainer> Containers { get; set; }
        public string Difficulty { get; set; }
        public string WorldPreset { get; set; } = WorldPresetIds.SurvivalTerrain;
        public string TextureSet { get; set; } = BlockTextureSetIds.Default;
        public WorldSaveExtras Extras { get; set; }
        public IReadOnlyList<WorldSavePlayerInventory> AdditionalPlayerInventories { get; set; }
    }

    [Serializable]
    public sealed class SavedContainerSlot
    {
        public string CanonicalId;
        public int Count;
        public int Durability;      // 0 = no tracking
        public string ContentId;    // optional item discriminator, empty in older alpha saves
    }

    [Serializable]
    public sealed class SavedContainer
    {
        public int X;
        public int Y;
        public int Z;
        public SavedContainerSlot[] Slots;
    }

    [Serializable]
    public sealed class SavedPlayerState
    {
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

    // Optional world-sim state saved alongside the core world: full weather-machine position,
    // player presence/vitals, vegetation queues, and timed-station contents.
    public sealed class WorldSaveExtras
    {
        public CalendarState Calendar = CalendarState.NewWorld;
        public string ProfileScope;
        public Npc.NpcSave Population;
        public int WeatherTicksInState;
        public uint WeatherRngState = 1u;
        public bool HasSpawnPosition;
        public BlockPosition SpawnPosition;
        public SavedPlayerState PlayerState;            // null = no player presence saved
        public VxlwSaplingProgress[] Saplings;
        public VxlwWildRegrowthMarker[] WildRegrowth;
        public VxlwStation[] Stations;
        public VxlwGroundItem[] GroundItems;
        public Inventory SharedCrateInventory;
    }

    [Serializable]
    public sealed class WorldSaveData
    {
        // The versioned world header encodes these readonly options explicitly.
        [NonSerialized] public WorldCreationOptions CreationOptions;
        public string[] StarterRecipients;
        public CalendarState Calendar;
        public string ProfileScope;
        public Npc.NpcSave Population;
        public int SchemaVersion;
        public string WorldName;
        public int Width;
        public int Height;
        public int Depth;
        public int ChunkSize;
        public int Seed;
        public SavedBlockDelta[] ChangedBlocks;
        public SavedPlayerInventory PlayerInventory;
        public string WeatherState;
        public long WorldTimeTicks;
        public string GameMode;
        public string WorldPreset;
        public TerrainRevision TerrainRevision;
        public string TextureSet;
        public string Difficulty;
        public SavedContainer[] Containers;
        public SavedMultiplayerPlayerInventory[] MultiplayerPlayerInventories;
        public SavedPlayerInventory SharedCrateInventory;
        public bool HasSpawnPosition;
        public int SpawnX;
        public int SpawnY;
        public int SpawnZ;
        public int WeatherTicksInState;
        public uint WeatherRngState;
        public SavedPlayerState PlayerState;            // null when the save carries none
        public VxlwSaplingProgress[] Saplings;
        public VxlwWildRegrowthMarker[] WildRegrowth;
        public VxlwStation[] Stations;
        public VxlwGroundItem[] GroundItems;
    }

    public sealed class WorldLoadResult
    {
        WorldLoadResult(bool success, WorldSaveData data, string error)
        {
            Success = success;
            Data = data;
            Error = error;
        }

        public bool Success { get; }
        public WorldSaveData Data { get; }
        public string Error { get; }

        public static WorldLoadResult Loaded(WorldSaveData data)
        {
            return new WorldLoadResult(true, data, string.Empty);
        }

        public static WorldLoadResult Failed(string error)
        {
            return new WorldLoadResult(false, null, error);
        }

        public void ApplyTo(VoxelWorld world, BlockRegistry blockRegistry = null, bool preserveLoadedBlockChanges = false)
        {
            if (!Success)
                throw new InvalidOperationException("Cannot apply a failed save load result.");
            if (world == null)
                throw new ArgumentNullException(nameof(world));

            if (world.TerrainRevision != Data.TerrainRevision)
                throw new InvalidOperationException("World terrain revision differs from the saved edits.");

            world.CreationOptions = Data.CreationOptions;
            world.RestoreStarterRecipients(Data.StarterRecipients);
            blockRegistry ??= BlockRegistry.Default;
            List<(BlockPosition, BlockId, int)> pendingFrontier = null;

            foreach (SavedBlockDelta delta in Data.ChangedBlocks ?? Array.Empty<SavedBlockDelta>())
            {
                // Deltas whose canonical ID no longer resolves are skipped (the app is unreleased;
                // saves carry no legacy fallbacks).
                if (string.IsNullOrEmpty(delta.CanonicalId) ||
                    !blockRegistry.TryGetByCanonicalId(delta.CanonicalId, out BlockDefinition def))
                {
                    continue;
                }

                var position = new BlockPosition(delta.X, delta.Y, delta.Z);
                if (!world.Contains(position))
                {
                    // ADR 0013: an edit in a frontier column that is not loaded waits in the change
                    // log; the column applies it (and corrects the previous block) when it loads.
                    pendingFrontier ??= new List<(BlockPosition, BlockId, int)>();
                    pendingFrontier.Add((position, def.Id, delta.State));
                    continue;
                }
                if (def.Id == BlockRegistry.Fireplace)
                {
                    // Publish the complete state in one event, including a spent
                    // hearth over an already lit, generated copy.
                    world.SetBlock(position, def.Id, preserveLoadedBlockChanges, delta.State);
                    continue;
                }
                world.SetBlock(position, def.Id, trackChange: preserveLoadedBlockChanges);

                // Order matters: SetBlock clears any state at the position, so restoring before it
                // would silently drop every loaded bit.
                if (delta.State != BlockState.Default)
                    world.SetBlockState(position, delta.State);
            }

            if (!preserveLoadedBlockChanges)
                world.ClearChangedBlocks();

            if (pendingFrontier == null) return;
            foreach (var (position, block, state) in pendingFrontier)
            {
                world.RecordUnloadedChange(position, block);
                if (state != BlockState.Default)
                    world.SetBlockState(position, state);
            }
        }

        public Inventory CreateInventory(ItemRegistry itemRegistry = null)
        {
            if (!Success)
                throw new InvalidOperationException("Cannot create an inventory from a failed save load result.");

            itemRegistry ??= ItemRegistry.Default;
            SavedPlayerInventory savedInventory = Data.PlayerInventory ?? WorldSaveService.CreateEmptyInventoryData();
            return WorldSaveService.CreateInventoryFromData(savedInventory, itemRegistry);
        }
    }

    public sealed partial class WorldSaveService
    {
        readonly ItemRegistry itemRegistry;
        readonly Action<string, string> moveRegionDirectory = Directory.Move;

        // FROZEN AT 2 FOR THE REST OF ALPHA. Do not bump this when the save format changes.
        // The approved Alpha 56 fresh-world reset moved it from 1 to 2, once.
        //
        // The reflex on a format change is to bump, and pre-beta that reflex is wrong: there is
        // nobody whose worlds need preserving, no migration path exists, and Load refuses any
        // mismatch outright (see LoadDirectory). Bumping therefore buys nothing and only makes the
        // number a record of churn â€” this constant reached 5 that way, across a project that has
        // never shipped and has never migrated a save.
        //
        // So during alpha, format changes land INSIDE v2: dev saves that no longer parse are
        // recreated, not migrated. Versioning starts moving at beta, when real players have worlds
        // worth keeping and the first migration becomes a requirement rather than a hypothetical.
        //
        // Note this value also travels in the multiplayer approval payload
        // (BlockiverseNetworkSession.BuildApprovalPayloadFields), so changing it refuses joins
        // across the change. That is the field working as intended, not a side effect to route
        // around.
        public const int CurrentSchemaVersion = 2;
        const int CurrentPathLayout = 2;
        public const string SaveFormatVersion = "2.0.0";
        public const float DefaultAutoSaveIntervalSeconds = 300f;
        public const string IncompatibleMap = "This save uses an earlier world layout. Create a new world. Your original save is unchanged.";

        static bool SupportedTerrain(VxlwManifest manifest) =>
            manifest.TerrainRevision == TerrainRevision.Original ||
            (manifest.TerrainRevision is TerrainRevision.SpacedVegetation or TerrainRevision.GradedSettlements &&
             WorldPresetIds.Normalize(manifest.WorldPreset) != WorldPresetIds.FlatBuilder);

        // Settable so a dedicated server can save more often than an in-headset host: an
        // unattended server that dies should lose seconds, not five minutes. Values below 30s are
        // refused rather than clamped silently.
        public static float AutoSaveIntervalSeconds { get; set; } = DefaultAutoSaveIntervalSeconds;

        const int RegionSizeChunks = 32;
        const int SectionSize = 16;
        const string SharedCrateFileName = "shared_crate.json";

        static readonly ProfilerMarker CaptureSnapshotMarker = new("Blockiverse.WorldSaveService.CaptureSnapshot");
        static readonly ProfilerMarker SaveMarker = new("Blockiverse.WorldSaveService.Save");
        static readonly ProfilerMarker LoadMarker = new("Blockiverse.WorldSaveService.Load");
        static readonly ProfilerMarker LoadDirectoryMarker = new("Blockiverse.WorldSaveService.LoadDirectory");

        public WorldSaveService(ItemRegistry items = null)
        {
            itemRegistry = items ?? ItemRegistry.Default;
        }

#if UNITY_EDITOR
        // Reproduce a denied rename without locking real files or changing other sessions.
        public WorldSaveService(ItemRegistry items, Action<string, string> moveRegionDirectory) : this(items)
        {
            this.moveRegionDirectory = moveRegionDirectory ?? throw new ArgumentNullException(nameof(moveRegionDirectory));
        }
#endif

        // Only values cross the save queue. A busy world can have >10,000 edits
        // and state-only cells. Keep the capture contiguous and let the writer
        // translate IDs when it builds the region palettes.
        internal readonly struct FrozenBlock
        {
            public readonly BlockPosition Position;
            public readonly BlockId Block;
            public readonly int State;

            public FrozenBlock(BlockPosition position, BlockId block, int state)
            {
                if (block == BlockRegistry.Fireplace && !FireplaceFuel.IsValid(state))
                    throw new InvalidOperationException($"Invalid fireplace fuel at {position}.");
                Position = position;
                Block = block;
                State = state;
            }
        }

        public sealed class WorldSaveSnapshot
        {
            readonly string[] canonicalIds;

            internal WorldSaveSnapshot(
                string path,
                string worldName,
                int seed,
                int width,
                int height,
                int depth,
                int chunkSize,
                string weatherState,
                string gameMode,
                long worldTimeTicks,
                string difficulty,
                string worldPreset,
                TerrainRevision terrainRevision,
                string textureSet,
                bool hasSpawnPosition,
                BlockPosition spawnPosition,
                ReadOnlyMemory<FrozenBlock> changedBlocks,
                SavedContainer[] containers,
                WorldSaveExtras extras,
                VxlwPlayerSave playerSave,
                VxlwPlayerSave sharedCrateSave,
                VxlwPlayerSave[] additionalPlayerSaves,
                int occupiedInventorySlots, WorldCreationOptions options, string[] recipients)
            {
                Options = options;
                StarterRecipients = recipients;
                Path = path;
                WorldName = worldName;
                Seed = seed;
                Width = width;
                Height = height;
                Depth = depth;
                ChunkSize = chunkSize;
                WeatherState = weatherState;
                GameMode = gameMode;
                WorldTimeTicks = worldTimeTicks;
                Difficulty = difficulty;
                WorldPreset = worldPreset;
                TerrainRevision = terrainRevision;
                TextureSet = textureSet;
                HasSpawnPosition = hasSpawnPosition;
                SpawnPosition = spawnPosition;
                Blocks = changedBlocks;
                // Snapshot the small registry once. A later registration cannot
                // change an unknown block's fallback while a save is queued.
                if (!changedBlocks.IsEmpty)
                {
                    var definitions = BlockRegistry.Default.All;
                    int maxId = 0;
                    foreach (var definition in definitions)
                        maxId = Math.Max(maxId, definition.Id.Value);
                    canonicalIds = new string[maxId + 1];
                    foreach (var definition in definitions)
                        canonicalIds[definition.Id.Value] = definition.CanonicalId;
                }
                else canonicalIds = Array.Empty<string>();
                Containers = containers;
                Extras = extras;
                PlayerSave = playerSave;
                SharedCrateSave = sharedCrateSave;
                AdditionalPlayerSaves = additionalPlayerSaves ?? Array.Empty<VxlwPlayerSave>();
                OccupiedInventorySlots = occupiedInventorySlots;
            }

            public string Path { get; }
            public string WorldName { get; }
            public int Seed { get; }
            public int Width { get; }
            public int Height { get; }
            public int Depth { get; }
            public int ChunkSize { get; }
            public string WeatherState { get; }
            public string GameMode { get; }
            public long WorldTimeTicks { get; }
            public WorldCreationOptions Options { get; }
            public string[] StarterRecipients { get; }
            public string Difficulty { get; }
            public string WorldPreset { get; }
            public TerrainRevision TerrainRevision { get; }
            public string TextureSet { get; }
            public bool HasSpawnPosition { get; }
            public BlockPosition SpawnPosition { get; }
            internal ReadOnlyMemory<FrozenBlock> Blocks { get; }
            internal string ResolveCanonicalId(BlockId id) =>
                id.Value < canonicalIds.Length ? canonicalIds[id.Value] ?? "air" : "air";

            // A detached inspection copy. The asynchronous writer never shares
            // mutable DTOs with a caller inspecting a queued snapshot.
            public SavedBlockDelta[] ChangedBlocks
            {
                get
                {
                    var copy = new SavedBlockDelta[Blocks.Length];
                    int i = 0;
                    foreach (var block in Blocks.Span)
                    {
                        copy[i++] = new SavedBlockDelta
                        {
                            X = block.Position.X, Y = block.Position.Y, Z = block.Position.Z,
                            CanonicalId = ResolveCanonicalId(block.Block), State = block.State
                        };
                    }
                    return copy;
                }
            }
            internal SavedContainer[] Containers { get; }
            internal WorldSaveExtras Extras { get; }
            internal VxlwPlayerSave PlayerSave { get; }
            internal VxlwPlayerSave SharedCrateSave { get; }
            internal VxlwPlayerSave[] AdditionalPlayerSaves { get; }
            internal int OccupiedInventorySlots { get; }
        }

        public static bool ShouldAutoSave(float elapsedSecondsSinceLastSave)
        {
            return elapsedSecondsSinceLastSave >= AutoSaveIntervalSeconds;
        }

        // â”€â”€ Save â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        public void Save(string path, string worldName, VoxelWorld world, string weatherState = null, string gameMode = "survival", long worldTimeTicks = 0, IReadOnlyList<SavedContainer> containers = null, string difficulty = null, string worldPreset = WorldPresetIds.SurvivalTerrain, WorldSaveExtras extras = null, string textureSet = BlockTextureSetIds.Default)
        {
            Save(new WorldSaveRequest(path, worldName, world)
            {
                WeatherState = weatherState,
                GameMode = gameMode,
                WorldTimeTicks = worldTimeTicks,
                Containers = containers,
                Difficulty = difficulty,
                WorldPreset = worldPreset,
                TextureSet = textureSet,
                Extras = extras,
            });
        }

        public void Save(string path, string worldName, VoxelWorld world, Inventory inventory, int selectedHotbarSlotIndex = 0, Inventory survivalSnapshot = null, string weatherState = null, string gameMode = "survival", long worldTimeTicks = 0, IReadOnlyList<SavedContainer> containers = null, string difficulty = null, string worldPreset = WorldPresetIds.SurvivalTerrain, WorldSaveExtras extras = null, IReadOnlyList<WorldSavePlayerInventory> additionalPlayerInventories = null, string textureSet = BlockTextureSetIds.Default)
        {
            Save(new WorldSaveRequest(path, worldName, world)
            {
                Inventory = inventory,
                SelectedHotbarSlotIndex = selectedHotbarSlotIndex,
                SurvivalSnapshot = survivalSnapshot,
                WeatherState = weatherState,
                GameMode = gameMode,
                WorldTimeTicks = worldTimeTicks,
                Containers = containers,
                Difficulty = difficulty,
                WorldPreset = worldPreset,
                TextureSet = textureSet,
                Extras = extras,
                AdditionalPlayerInventories = additionalPlayerInventories,
            });
        }

        public void Save(WorldSaveRequest request)
        {
            Save(CaptureSnapshot(request));
        }

        public WorldSaveSnapshot CaptureSnapshot(string path, string worldName, VoxelWorld world, string weatherState = null, string gameMode = "survival", long worldTimeTicks = 0, IReadOnlyList<SavedContainer> containers = null, string difficulty = null, string worldPreset = WorldPresetIds.SurvivalTerrain, WorldSaveExtras extras = null, string textureSet = BlockTextureSetIds.Default)
        {
            return CaptureSnapshot(new WorldSaveRequest(path, worldName, world)
            {
                WeatherState = weatherState,
                GameMode = gameMode,
                WorldTimeTicks = worldTimeTicks,
                Containers = containers,
                Difficulty = difficulty,
                WorldPreset = worldPreset,
                TextureSet = textureSet,
                Extras = extras,
            });
        }

        public WorldSaveSnapshot CaptureSnapshot(string path, string worldName, VoxelWorld world, Inventory inventory, int selectedHotbarSlotIndex = 0, Inventory survivalSnapshot = null, string weatherState = null, string gameMode = "survival", long worldTimeTicks = 0, IReadOnlyList<SavedContainer> containers = null, string difficulty = null, string worldPreset = WorldPresetIds.SurvivalTerrain, WorldSaveExtras extras = null, IReadOnlyList<WorldSavePlayerInventory> additionalPlayerInventories = null, string textureSet = BlockTextureSetIds.Default)
        {
            return CaptureSnapshot(new WorldSaveRequest(path, worldName, world)
            {
                Inventory = inventory,
                SelectedHotbarSlotIndex = selectedHotbarSlotIndex,
                SurvivalSnapshot = survivalSnapshot,
                WeatherState = weatherState,
                GameMode = gameMode,
                WorldTimeTicks = worldTimeTicks,
                Containers = containers,
                Difficulty = difficulty,
                WorldPreset = worldPreset,
                TextureSet = textureSet,
                Extras = extras,
                AdditionalPlayerInventories = additionalPlayerInventories,
            });
        }

        public WorldSaveSnapshot CaptureSnapshot(WorldSaveRequest request)
        {
            using ProfilerMarker.AutoScope scope = CaptureSnapshotMarker.Auto();

            if (request == null)
                throw new ArgumentNullException(nameof(request));
            string path = request.Path;
            string worldName = request.WorldName;
            VoxelWorld world = request.World;
            Inventory inventory = request.Inventory ?? new Inventory(itemRegistry);
            int selectedHotbarSlotIndex = request.SelectedHotbarSlotIndex;
            Inventory survivalSnapshot = request.SurvivalSnapshot;
            string weatherState = request.WeatherState;
            string gameMode = request.GameMode;
            long worldTimeTicks = request.WorldTimeTicks;
            IReadOnlyList<SavedContainer> containers = request.Containers;
            string difficulty = request.Difficulty;
            string worldPreset = request.WorldPreset;
            if (!WorldPresetIds.Supports(worldPreset, gameMode))
                throw new ArgumentException("Unsupported world mode and terrain preset.", nameof(request));
            string textureSet = request.TextureSet;
            WorldSaveExtras extras = request.Extras;
            if (extras != null && !extras.Calendar.IsValid)
                throw new ArgumentException("Unsupported world calendar.", nameof(request));
            IReadOnlyList<WorldSavePlayerInventory> additionalPlayerInventories = request.AdditionalPlayerInventories;

            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (world.TerrainRevision == TerrainRevision.StructurePilot)
                throw new InvalidOperationException("Structure pilot worlds are local previews.");
            if (inventory == null)
                throw new ArgumentNullException(nameof(inventory));
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("Save path must be non-empty.", nameof(path));
            // Section cell packing strides by SectionSize; a chunk wider than a section would
            // collide local coordinates and silently corrupt the region files.
            if (!WorldBounds.FitsRuntimeBudget(world.Bounds.Width, world.Bounds.Height, world.Bounds.Depth))
                throw new ArgumentException("World dimensions exceed the runtime cell budget.", nameof(world));
            if (world.ChunkSize > SectionSize)
                throw new ArgumentException($"World chunk size {world.ChunkSize} exceeds the region section size {SectionSize}.", nameof(world));

            worldName = string.IsNullOrWhiteSpace(worldName) ? "Creative World" : worldName;
            bool hasSpawnPosition = extras != null && extras.HasSpawnPosition;
            BlockPosition spawnPosition = hasSpawnPosition ? extras.SpawnPosition : default;
            if (hasSpawnPosition && !world.Contains(spawnPosition))
                throw new ArgumentException("Spawn position must be inside the world bounds.", nameof(extras));

            if (extras?.Population != null && !extras.Population.TryValidate(world.Bounds, out string populationError))
                throw new InvalidDataException($"Cannot save invalid population data: {populationError}.");
            ValidateGroundItems(extras?.GroundItems, world.Bounds.Width, world.Bounds.Height, world.Bounds.Depth, worldTimeTicks);
            return new WorldSaveSnapshot(
                path,
                worldName,
                world.Seed,
                world.Bounds.Width,
                world.Bounds.Height,
                world.Bounds.Depth,
                world.ChunkSize,
                !string.IsNullOrEmpty(weatherState) ? weatherState : "CLEAR",
                gameMode,
                worldTimeTicks,
                difficulty ?? string.Empty,
                WorldPresetIds.Normalize(worldPreset),
                world.TerrainRevision,
                BlockiverseTextureSelection.NormalizeToken(textureSet),
                hasSpawnPosition,
                spawnPosition,
                BuildChangedBlockDeltas(world),
                CloneContainers(containers),
                CloneExtras(extras),
                CreatePlayerSave("local_player", gameMode, inventory, selectedHotbarSlotIndex, survivalSnapshot, extras?.PlayerState),
                CreateSharedCrateSave(gameMode, extras?.SharedCrateInventory),
                CreateAdditionalPlayerSaves(gameMode, additionalPlayerInventories),
                CountOccupiedSlots(inventory), world.CreationOptions, new List<string>(world.StarterRecipients).ToArray());
        }

        public void Save(WorldSaveSnapshot snapshot)
        {
            using ProfilerMarker.AutoScope scope = SaveMarker.Auto();

            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            if (string.IsNullOrWhiteSpace(snapshot.Path))
                throw new ArgumentException("Save path must be non-empty.", nameof(snapshot));

            string stage = "recover";
            try
            {
                lock (SlotGate) PublishGeneration(snapshot, ref stage);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Retain the original exception type, error code and stack for the caller.
                error.Data[FailureStageKey] = stage;
                throw;
            }
            string sanitizedPath = SanitizeSavePath(snapshot.Path);
            BlockiverseLog.Info(
                BlockiverseLogCategory.Persistence,
                $"Saved world save file={sanitizedPath} world={snapshot.WorldName} schema={CurrentSchemaVersion} dimensions={snapshot.Width}x{snapshot.Height}x{snapshot.Depth} changedBlocks={snapshot.Blocks.Length} inventorySlots={snapshot.PlayerSave.SlotCount} occupiedInventorySlots={snapshot.OccupiedInventorySlots}");
        }

        void WriteGeneration(WorldSaveSnapshot snapshot, string stage, string createdAt, string oldScope)
        {
            BlockRegistry blockRegistry = BlockRegistry.Default;
            string blockHash = ComputeBlockRegistryHash(blockRegistry);
            string itemHash = ComputeItemRegistryHash(itemRegistry);
            string now = DateTime.UtcNow.ToString("o");
            createdAt ??= now;

            var manifest = new VxlwManifest
            {
                SchemaVersion = CurrentSchemaVersion,
                CreationRules = snapshot.Options.Packed,
                StarterRecipients = snapshot.StarterRecipients,
                SaveFormatVersion = SaveFormatVersion,
                WorldName = snapshot.WorldName,
                ProfileScope = Guid.TryParseExact(snapshot.Extras?.ProfileScope, "N", out Guid scope) && scope != Guid.Empty
                    ? scope.ToString("N") : oldScope ?? Guid.NewGuid().ToString("N"),
                Seed = snapshot.Seed,
                FrontierLimit = WorldBounds.FrontierLimit,
                PathLayoutVersion = CurrentPathLayout,
                Width = snapshot.Width,
                Height = snapshot.Height,
                Depth = snapshot.Depth,
                ChunkSize = snapshot.ChunkSize,
                WorldPreset = snapshot.WorldPreset,
                TerrainRevision = snapshot.TerrainRevision,
                TextureSet = snapshot.TextureSet,
                GameMode = snapshot.GameMode,
                Difficulty = snapshot.Difficulty,
                CreatedAtUtc = createdAt,
                ModifiedAtUtc = now,
                BlockRegistryHash = blockHash,
                ItemRegistryHash = itemHash,
                Population = snapshot.Extras?.Population == null ? "empty" : "active",
                PopulationCatalogHash = snapshot.Extras?.Population == null ? null : Npc.NpcCatalog.Fingerprint,
                HasSpawnPosition = snapshot.HasSpawnPosition,
                SpawnX = snapshot.HasSpawnPosition ? snapshot.SpawnPosition.X : 0,
                SpawnY = snapshot.HasSpawnPosition ? snapshot.SpawnPosition.Y : 0,
                SpawnZ = snapshot.HasSpawnPosition ? snapshot.SpawnPosition.Z : 0
            };

            var dimension = new VxlwDimension
            {
                DimensionId = "main",
                Seed = snapshot.Seed,
                MinY = 0,
                MaxY = snapshot.Height - 1,
                ChunkSize = snapshot.ChunkSize
            };

            var environment = new VxlwEnvironment
            {
                WorldTimeTicks = snapshot.WorldTimeTicks,
                Calendar = snapshot.Extras?.Calendar ?? CalendarState.NewWorld,
                WeatherState = snapshot.WeatherState,
                WeatherTicksInState = snapshot.Extras?.WeatherTicksInState ?? 0,
                WeatherRngState = snapshot.Extras?.WeatherRngState ?? 1u
            };

            var registryManifest = new VxlwRegistryManifest
            {
                BlockRegistryHash = blockHash,
                ItemRegistryHash = itemHash,
                BlockCount = blockRegistry.All.Count,
                ItemCount = itemRegistry.All.Count
            };

            string dimDir = Path.Combine(stage, "dimensions", "main");
            Directory.CreateDirectory(dimDir);
            WriteJsonAtomic(Path.Combine(dimDir, "dimension.json"), dimension);
            WriteJsonAtomic(Path.Combine(dimDir, "environment.json"), environment);
            WriteContainerFile(dimDir, snapshot.Containers);
            WriteSimulationFile(dimDir, snapshot.Extras);
            WriteStationFile(dimDir, snapshot.Extras?.Stations);

            WriteRegionFiles(stage, snapshot);

            string playersDir = Path.Combine(stage, "players");
            Directory.CreateDirectory(playersDir);
            WriteJsonAtomic(Path.Combine(playersDir, "local_player.json"), snapshot.PlayerSave);
            WriteSharedCrateFile(playersDir, snapshot.SharedCrateSave);
            WriteAdditionalPlayerFiles(playersDir, snapshot.AdditionalPlayerSaves);

            string registriesDir = Path.Combine(stage, "registries");
            Directory.CreateDirectory(registriesDir);
            WriteJsonAtomic(Path.Combine(registriesDir, "registry-manifest.json"), registryManifest);

            // The save picker uses the manifest. Publish it only after the initial world is complete.
            WriteJsonAtomic(Path.Combine(stage, "manifest.json"), manifest, prettyPrint: true);
        }

        // â”€â”€ Load â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        public WorldLoadResult Load(string path)
        {
            using ProfilerMarker.AutoScope scope = LoadMarker.Auto();

            try
            {
                if (Directory.Exists(path))
                {
                    lock (SlotGate)
                    {
                        RecoverGeneration(path);
                        return LoadDirectory(path);
                    }
                }

                // Legacy flat-JSON saves are unsupported: the app is unreleased, so old
                // formats fail fast instead of migrating.
                if (File.Exists(path))
                    return FailedLoad(path, "World save format is unsupported: expected a save directory.");

                return FailedLoad(path, $"World save does not exist: {path}", "World save does not exist.");
            }
            catch (Exception exception) when (exception is IOException || exception is ArgumentException || exception is UnauthorizedAccessException)
            {
                return FailedLoad(
                    path,
                    $"World save is corrupt or unreadable: {exception.Message}",
                    $"World save is corrupt or unreadable: {exception.GetType().Name}");
            }
        }

        // â”€â”€ Directory format (schema v1) â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        WorldLoadResult LoadDirectory(string path)
        {
            using ProfilerMarker.AutoScope scope = LoadDirectoryMarker.Auto();

            string manifestPath = Path.Combine(path, "manifest.json");
            if (!File.Exists(manifestPath))
                return FailedLoad(path, "World save is corrupt: missing manifest.json.");

            string manifestJson = ReadSmallJson(manifestPath);
            if (!HasCompleteTopLevelJsonObject(manifestJson))
                return FailedLoad(path, "World save is corrupt or incomplete.");

            VxlwManifest manifest = JsonUtility.FromJson<VxlwManifest>(manifestJson);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.WorldName))
                return FailedLoad(path, "World save is corrupt: manifest is invalid.");

            if (!WorldBounds.FitsRuntimeBudget(manifest.Width, manifest.Height, manifest.Depth) || manifest.ChunkSize <= 0)
                return FailedLoad(path, "World save is corrupt: invalid world dimensions.");

            var bounds = new WorldBounds(manifest.Width, manifest.Height, manifest.Depth);
            var spawnPosition = new BlockPosition(manifest.SpawnX, manifest.SpawnY, manifest.SpawnZ);
            if (manifest.HasSpawnPosition && !bounds.Contains(spawnPosition))
                return FailedLoad(path, "World save is corrupt: spawn position is outside world bounds.");

            // No migrations: the app is unreleased, so any other schema fails fast.
            if (manifest.SchemaVersion != CurrentSchemaVersion)
                return FailedLoad(path, $"World save schema {manifest.SchemaVersion} is unsupported (expected {CurrentSchemaVersion}).");

            if (!WorldCreationOptions.TryDecode(manifest.CreationRules, out var options))
                return FailedLoad(path, "Unsupported world creation options.");
            if (!SupportedTerrain(manifest))
                return FailedLoad(path, $"World terrain revision {(int)manifest.TerrainRevision} is unsupported for this preset.");

            // Alpha 52 changed the settlement baseline without changing schema v1. Applying
            // older edits to the new layout can silently relocate homes and player builds.
            // Flat worlds never stamp settlements. A missing FrontierLimit reads as zero.
            if (RequiresFreshWorld(manifest))
                return FailedLoad(path, IncompatibleMap);

            // Region cell packing strides by SectionSize; wider chunks would have collided at
            // save time, so such a manifest can only come from a corrupt or foreign file.
            if (manifest.ChunkSize > SectionSize)
                return FailedLoad(path, $"World save chunk size {manifest.ChunkSize} is unsupported (expected at most {SectionSize}).");

            BlockRegistry blockRegistry = BlockRegistry.Default;
            string currentBlockHash = ComputeBlockRegistryHash(blockRegistry);
            if (!string.IsNullOrEmpty(manifest.BlockRegistryHash) &&
                manifest.BlockRegistryHash != currentBlockHash)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"World save registry hash mismatch file={SanitizeSavePath(path)} â€” block registry has changed since this save was created.");
            }

            List<SavedBlockDelta> changedBlocks = LoadRegionFiles(path, manifest, out string regionError);
            if (regionError != null)
                return FailedLoad(path, $"World save is corrupt: {regionError}");

            SavedPlayerInventory playerInventory = LoadPlayerInventory(path, out SavedPlayerState playerState) ?? CreateEmptyInventoryData();
            EnsurePlayerInventoryDefaults(ref playerInventory);
            SavedMultiplayerPlayerInventory[] multiplayerPlayerInventories = LoadMultiplayerPlayerInventories(path);
            for (int i = 0; i < multiplayerPlayerInventories.Length; i++)
            {
                SavedPlayerInventory inventory = multiplayerPlayerInventories[i].Inventory ?? CreateEmptyInventoryData();
                EnsurePlayerInventoryDefaults(ref inventory);
                multiplayerPlayerInventories[i].Inventory = inventory;
            }
            SavedPlayerInventory sharedCrateInventory = LoadSharedCrateInventory(path);
            if (sharedCrateInventory != null)
                EnsurePlayerInventoryDefaults(ref sharedCrateInventory);

            VxlwEnvironment environment = LoadEnvironmentState(path);
            if (environment != null && !environment.Calendar.IsValid)
                return FailedLoad(path, "Unsupported world calendar. Create a new world.");
            SavedContainer[] containers = LoadContainerFile(path);
            VxlwSimulationFile simulation = LoadSimulationFile(path);
            if (manifest.Population == "active" && simulation?.Population == null)
                return FailedLoad(path, "World save is corrupt: missing population.");
            if (manifest.Population == "active" && !simulation.Population.TryValidate(bounds, out string populationReason))
                return FailedLoad(path, $"World save is corrupt: invalid population ({populationReason}).");
            VxlwStation[] stations = LoadStationFile(path);
            ValidateGroundItems(simulation?.GroundItems, manifest.Width, manifest.Height, manifest.Depth, environment?.WorldTimeTicks ?? 0);

            var data = new WorldSaveData
            {
                SchemaVersion = CurrentSchemaVersion,
                WorldName = manifest.WorldName,
                ProfileScope = ProfileScope(manifest, path),
                Width = manifest.Width,
                Height = manifest.Height,
                Depth = manifest.Depth,
                ChunkSize = manifest.ChunkSize,
                Seed = manifest.Seed,
                CreationOptions = options,
                StarterRecipients = manifest.StarterRecipients,
                ChangedBlocks = changedBlocks.ToArray(),
                PlayerInventory = playerInventory,
                WeatherState = environment?.WeatherState,
                WorldTimeTicks = environment?.WorldTimeTicks ?? 0L,
                Calendar = environment?.Calendar ?? default,
                WeatherTicksInState = environment?.WeatherTicksInState ?? 0,
                WeatherRngState = environment?.WeatherRngState ?? 1u,
                GameMode = !string.IsNullOrEmpty(manifest.GameMode) ? manifest.GameMode : "survival",
                WorldPreset = WorldPresetIds.Normalize(manifest.WorldPreset),
                TerrainRevision = manifest.TerrainRevision,
                // NormalizeToken, not BlockTextureSetIds.Normalize: a `pack:` token must survive
                // a load even when that pack is not installed. Coercing it here would render the
                // default AND write the default back on the next autosave, permanently destroying
                // the player's selection for a pack they had merely moved or not yet reinstalled.
                TextureSet = BlockiverseTextureSelection.NormalizeToken(manifest.TextureSet),
                Difficulty = manifest.Difficulty ?? string.Empty,
                Containers = containers,
                MultiplayerPlayerInventories = multiplayerPlayerInventories,
                SharedCrateInventory = sharedCrateInventory,
                HasSpawnPosition = manifest.HasSpawnPosition,
                SpawnX = manifest.HasSpawnPosition ? manifest.SpawnX : 0,
                SpawnY = manifest.HasSpawnPosition ? manifest.SpawnY : 0,
                SpawnZ = manifest.HasSpawnPosition ? manifest.SpawnZ : 0,
                PlayerState = playerState,
                Saplings = simulation?.Saplings,
                WildRegrowth = simulation?.WildRegrowth,
                Stations = stations,
                Population = manifest.Population == "active" ? simulation.Population : null,
                GroundItems = simulation?.GroundItems
            };

            if (!IsValidInventory(data.PlayerInventory, out string inventoryError))
                return FailedLoad(path, $"World save is corrupt: {inventoryError}");

            foreach (SavedMultiplayerPlayerInventory multiplayerInventory in data.MultiplayerPlayerInventories ?? Array.Empty<SavedMultiplayerPlayerInventory>())
            {
                if (string.IsNullOrWhiteSpace(multiplayerInventory.PlayerId))
                    return FailedLoad(path, "World save is corrupt: multiplayer player inventory is missing a player id");

                if (!IsValidInventory(multiplayerInventory.Inventory, out string multiplayerInventoryError))
                    return FailedLoad(path, $"World save is corrupt: multiplayer player inventory: {multiplayerInventoryError}");
            }

            if (data.SharedCrateInventory != null &&
                !IsValidInventory(data.SharedCrateInventory, out string sharedCrateError, Inventory.SharedCrateSlotCount))
            {
                return FailedLoad(path, $"World save is corrupt: shared crate inventory: {sharedCrateError}");
            }

            BlockiverseLog.Info(
                BlockiverseLogCategory.Persistence,
                $"Loaded world save file={SanitizeSavePath(path)} world={data.WorldName} schema={data.SchemaVersion} dimensions={data.Width}x{data.Height}x{data.Depth} changedBlocks={data.ChangedBlocks.Length} inventorySlots={data.PlayerInventory.SlotCount} occupiedInventorySlots={data.PlayerInventory.Slots?.Length ?? 0}");

            return WorldLoadResult.Loaded(data);
        }

        static int FloorDiv(int value, int size) => value >= 0 ? value / size : -((-value + size - 1) / size);

        void WriteRegionFiles(string savePath, WorldSaveSnapshot snapshot)
        {
            var regionMap = new Dictionary<(int rx, int rz), Dictionary<(int cx, int cz), Dictionary<int, List<(int pos, string canonicalId, int state)>>>>();

            foreach (FrozenBlock block in snapshot.Blocks.Span)
            {
                BlockPosition delta = block.Position;
                // Floor division: frontier edits (ADR 0013) can sit at negative coordinates.
                int chunkX = FloorDiv(delta.X, snapshot.ChunkSize);
                int chunkZ = FloorDiv(delta.Z, snapshot.ChunkSize);
                int regionX = FloorDiv(chunkX, RegionSizeChunks);
                int regionZ = FloorDiv(chunkZ, RegionSizeChunks);
                int sectionY = delta.Y / SectionSize;

                int localX = delta.X - chunkX * snapshot.ChunkSize;
                int localZ = delta.Z - chunkZ * snapshot.ChunkSize;
                int localSectionY = delta.Y - sectionY * SectionSize;
                int pos = localX + localZ * SectionSize + localSectionY * SectionSize * SectionSize;

                var rKey = (regionX, regionZ);
                if (!regionMap.TryGetValue(rKey, out var chunkMap))
                    regionMap[rKey] = chunkMap = new Dictionary<(int, int), Dictionary<int, List<(int, string, int)>>>();

                var cKey = (chunkX, chunkZ);
                if (!chunkMap.TryGetValue(cKey, out var sectionMap))
                    chunkMap[cKey] = sectionMap = new Dictionary<int, List<(int, string, int)>>();

                if (!sectionMap.TryGetValue(sectionY, out var changes))
                    sectionMap[sectionY] = changes = new List<(int, string, int)>();

                changes.Add((pos, snapshot.ResolveCanonicalId(block.Block), block.State));
            }

            string regionsDir = Path.Combine(savePath, "dimensions", "main", "regions");
            // Replace the entire regions directory atomically so stale region files from a
            // previous save with more/different edits are never resurrected on load.
            string regionsDirTmp = regionsDir + ".tmp";
            string regionsDirBak = regionsDir + ".bak";
            // A crashed save can orphan a populated .tmp directory; CreateDirectory alone
            // would reuse it and swap its stale region files into the live directory.
            if (Directory.Exists(regionsDirTmp))
                Directory.Delete(regionsDirTmp, recursive: true);
            Directory.CreateDirectory(regionsDirTmp);

            foreach (var (rKey, chunkMap) in regionMap)
            {
                var chunkDataList = new List<VxlwChunkData>();

                foreach (var (cKey, sectionMap) in chunkMap)
                {
                    var sectionList = new List<VxlwSectionData>();

                    foreach (var (sectionY, changeList) in sectionMap)
                    {
                        var palette = new List<string>();
                        var paletteIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        var positions = new List<int>();
                        var indices = new List<int>();

                        var states = new List<int>();
                        bool anyState = false;

                        foreach (var (pos, canonicalId, state) in changeList)
                        {
                            if (!paletteIndex.TryGetValue(canonicalId, out int idx))
                            {
                                idx = palette.Count;
                                palette.Add(canonicalId);
                                paletteIndex[canonicalId] = idx;
                            }
                            positions.Add(pos);
                            indices.Add(idx);
                            states.Add(state);
                            anyState |= state != BlockState.Default;
                        }

                        sectionList.Add(new VxlwSectionData
                        {
                            SectionY = sectionY,
                            BlockPalette = palette.ToArray(),
                            ChangePositions = positions.ToArray(),
                            PaletteIndices = indices.ToArray(),
                            // Omitted entirely when every block in the section is default, which is
                            // the overwhelming case. A parallel run of zeros on every section would
                            // roughly double region size to record nothing.
                            BlockStates = anyState ? states.ToArray() : null
                        });
                    }

                    chunkDataList.Add(new VxlwChunkData
                    {
                        ChunkX = cKey.Item1,
                        ChunkZ = cKey.Item2,
                        Sections = sectionList.ToArray()
                    });
                }

                var regionFile = new VxlwRegionFile
                {
                    Format = "vxlr",
                    SaveFormatVersion = SaveFormatVersion,
                    RegionX = rKey.rx,
                    RegionZ = rKey.rz,
                    Chunks = chunkDataList.ToArray()
                };

                string regionPath = Path.Combine(regionsDirTmp, $"r.{rKey.rx}.{rKey.rz}.vxlr");
                WriteJsonAtomic(regionPath, regionFile);
            }

            // The backup can be the only intact copy after an interrupted swap.
            if (Directory.Exists(regionsDir))
            {
                if (Directory.Exists(regionsDirBak))
                    Directory.Delete(regionsDirBak, recursive: true);
                MoveRegions(regionsDir, regionsDirBak);
            }

            try
            {
                MoveRegions(regionsDirTmp, regionsDir);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (!Directory.Exists(regionsDir) && Directory.Exists(regionsDirBak))
                    MoveRegions(regionsDirBak, regionsDir);
                throw;
            }

            if (Directory.Exists(regionsDirBak))
                Directory.Delete(regionsDirBak, recursive: true);
        }

        void MoveRegions(string source, string destination) =>
            RenameWithRetry(source, destination, true, moveRegionDirectory);

        static void RenameWithRetry(string source, string destination, bool directory, Action<string, string> rename)
        {
            // A Windows handle may linger just after close. Retry only this rename
            // for up to 31 ms. Never replay a completed move or a whole transaction.
            const int accessDenied = unchecked((int)0x80070005);
            const int sharingViolation = unchecked((int)0x80070020);
            const int lockViolation = unchecked((int)0x80070021);
            bool CanRetry() => (directory ? Directory.Exists(source) : File.Exists(source)) &&
                               !Present(destination) && !IsLink(source);
            for (int delay = 1; ; delay *= 2)
            {
                try
                {
                    rename(source, destination);
                    return;
                }
                catch (IOException error) when (delay <= 16 &&
                    error.HResult is accessDenied or sharingViolation or lockViolation &&
                    CanRetry())
                {
                    System.Threading.Thread.Sleep(delay);
                    if (!CanRetry()) throw;
                }
            }
        }

        List<SavedBlockDelta> LoadRegionFiles(string savePath, VxlwManifest manifest, out string error)
        {
            error = null;
            var deltas = new List<SavedBlockDelta>();
            string regionsDir = Path.Combine(savePath, "dimensions", "main", "regions");
            string regionsDirBak = regionsDir + ".bak";

            // Crash-window recovery: the atomic regions swap moves the live directory to .bak
            // before renaming the fresh one in; dying between the two leaves only the backup.
            if (!Directory.Exists(regionsDir) && Directory.Exists(regionsDirBak))
                MoveRegions(regionsDirBak, regionsDir);

            if (!Directory.Exists(regionsDir))
                return deltas;

            foreach (string regionPath in Directory.GetFiles(regionsDir, "r.*.*.vxlr"))
            {
                string regionJson = BoundedJsonFile.Read(regionPath, RegionFileLimitMiB);
                VxlwRegionFile regionFile = string.IsNullOrWhiteSpace(regionJson)
                    ? null
                    : JsonUtility.FromJson<VxlwRegionFile>(regionJson);

                // A region file that exists but cannot be parsed is silent data loss, not
                // skippable noise â€” surface a controlled failure instead.
                if (regionFile?.Chunks == null)
                {
                    error = $"unreadable region file '{Path.GetFileName(regionPath)}'";
                    return deltas;
                }

                foreach (VxlwChunkData chunk in regionFile.Chunks)
                {
                    var limit = new WorldBounds(manifest.Width, manifest.Height, manifest.Depth);
                    // Range-check before multiplying: a doctored index must not wrap into the world.
                    if (chunk?.Sections == null ||
                        Math.Abs((long)chunk.ChunkX) > 1 << 20 || Math.Abs((long)chunk.ChunkZ) > 1 << 20 ||
                        !limit.WithinLimit(chunk.ChunkX * manifest.ChunkSize, chunk.ChunkZ * manifest.ChunkSize) ||
                        !limit.WithinLimit(chunk.ChunkX * manifest.ChunkSize + manifest.ChunkSize - 1,
                            chunk.ChunkZ * manifest.ChunkSize + manifest.ChunkSize - 1))
                    {
                        error = "invalid chunk or chunk outside world bounds";
                        return deltas;
                    }

                    foreach (VxlwSectionData section in chunk.Sections)
                    {
                        const int cells = SectionSize * SectionSize * SectionSize;
                        if (section?.BlockPalette == null || section.ChangePositions == null ||
                            section.SectionY < 0 || section.SectionY > (manifest.Height - 1) / SectionSize ||
                            section.ChangePositions.Length > cells ||
                            section.ChangePositions.Length != section.PaletteIndices?.Length)
                        {
                            error = "invalid section or unequal change and palette index counts";
                            return deltas;
                        }

                        int count = section.ChangePositions.Length;
                        for (int i = 0; i < count; i++)
                        {
                            int paletteIdx = section.PaletteIndices[i];
                            if (paletteIdx < 0 || paletteIdx >= section.BlockPalette.Length ||
                                string.IsNullOrWhiteSpace(section.BlockPalette[paletteIdx]))
                            {
                                error = "invalid block palette index or canonical id";
                                return deltas;
                            }

                            string canonicalId = section.BlockPalette[paletteIdx];
                            int pos = section.ChangePositions[i];

                            int localSectionY = pos / (SectionSize * SectionSize);
                            int remainder = pos % (SectionSize * SectionSize);
                            int localZ = remainder / SectionSize;
                            int localX = remainder % SectionSize;

                            if (pos < 0 || pos >= cells || localX >= manifest.ChunkSize || localZ >= manifest.ChunkSize)
                            {
                                error = "invalid packed cell outside section bounds";
                                return deltas;
                            }

                            int worldX = chunk.ChunkX * manifest.ChunkSize + localX;
                            int worldY = section.SectionY * SectionSize + localSectionY;
                            int worldZ = chunk.ChunkZ * manifest.ChunkSize + localZ;

                            // A delta outside the manifest's world bounds would later throw an
                            // uncontrolled exception in WorldLoadResult.ApplyTo â€” fail here.
                            if (!limit.WithinLimit(new BlockPosition(worldX, worldY, worldZ)))
                            {
                                error = $"block delta is outside world bounds at ({worldX}, {worldY}, {worldZ})";
                                return deltas;
                            }

                            // A shorter or absent BlockStates array is not corruption â€” it is what
                            // a section with nothing but default state writes.
                            int state = section.BlockStates != null && i < section.BlockStates.Length
                                ? section.BlockStates[i]
                                : BlockState.Default;

                            if (string.Equals(canonicalId, "fireplace", StringComparison.OrdinalIgnoreCase) &&
                                !FireplaceFuel.IsValid(state))
                            {
                                error = $"invalid fireplace fuel at ({worldX}, {worldY}, {worldZ})";
                                return deltas;
                            }

                            deltas.Add(new SavedBlockDelta
                            {
                                X = worldX,
                                Y = worldY,
                                Z = worldZ,
                                CanonicalId = canonicalId,
                                State = state
                            });
                        }
                    }
                }
            }

            return deltas;
        }

        SavedPlayerInventory LoadPlayerInventory(string savePath, out SavedPlayerState playerState)
        {
            playerState = null;

            string playerPath = Path.Combine(savePath, "players", "local_player.json");
            if (!File.Exists(playerPath))
                return null;

            string json = ReadSmallJson(playerPath);
            if (!HasCompleteTopLevelJsonObject(json))
                throw new IOException("Incomplete player inventory.");

            VxlwPlayerSave playerSave = JsonUtility.FromJson<VxlwPlayerSave>(json);
            if (playerSave == null)
                return null;

            if (playerSave.HasPlayerState)
            {
                if (!float.IsFinite(playerSave.PositionX) || !float.IsFinite(playerSave.PositionY) ||
                    !float.IsFinite(playerSave.PositionZ) || !float.IsFinite(playerSave.YawDegrees))
                    throw new IOException("Player pose is not finite.");

                playerState = new SavedPlayerState
                {
                    PositionX = playerSave.PositionX,
                    PositionY = playerSave.PositionY,
                    PositionZ = playerSave.PositionZ,
                    YawDegrees = playerSave.YawDegrees,
                    CreativeFlight = playerSave.CreativeFlight,
                    Health = playerSave.Health,
                    Hunger = playerSave.Hunger,
                    Thirst = playerSave.Thirst,
                    Stamina = playerSave.Stamina,
                    Progress = playerSave.Progress
                };
            }

            return new SavedPlayerInventory
            {
                SlotCount = playerSave.SlotCount,
                HotbarSlotCount = playerSave.HotbarSlotCount,
                SelectedHotbarSlotIndex = playerSave.SelectedHotbarSlotIndex,
                HasHandSelection = playerSave.HasHandSelection,
                LeftSlot = playerSave.LeftSlot,
                RightSlot = playerSave.RightSlot,
                Slots = playerSave.Slots ?? Array.Empty<SavedInventorySlot>(),
                SurvivalInventorySnapshot = playerSave.SurvivalInventorySnapshot
            };
        }

        SavedMultiplayerPlayerInventory[] LoadMultiplayerPlayerInventories(string savePath)
        {
            string playersDir = Path.Combine(savePath, "players");
            if (!Directory.Exists(playersDir))
                return Array.Empty<SavedMultiplayerPlayerInventory>();

            var result = new Dictionary<string, SavedMultiplayerPlayerInventory>(StringComparer.Ordinal);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (string playerPath in Directory.GetFiles(playersDir, "mp_*.json").OrderBy(path => path, StringComparer.Ordinal))
            {
                string json = ReadSmallJson(playerPath);
                if (!HasCompleteTopLevelJsonObject(json))
                    throw new IOException("Multiplayer inventory is incomplete.");

                VxlwPlayerSave playerSave = JsonUtility.FromJson<VxlwPlayerSave>(json);
                if (string.IsNullOrWhiteSpace(playerSave?.PlayerId) || !ids.Add(playerSave.PlayerId))
                    throw new IOException("Multiplayer inventory has a missing or repeated identity.");

                string key = WorldSavePlayerInventory.NormalizeStoredId(playerSave.PlayerId);
                // A crash after writing the derived key but before pruning the
                // earlier guid_token file can leave both. Prefer the new record.
                if (key != playerSave.PlayerId && result.ContainsKey(key))
                    continue;

                result[key] = new SavedMultiplayerPlayerInventory
                {
                    PlayerId = key,
                    Inventory = new SavedPlayerInventory
                    {
                        SlotCount = playerSave.SlotCount,
                        HotbarSlotCount = playerSave.HotbarSlotCount,
                        SelectedHotbarSlotIndex = playerSave.SelectedHotbarSlotIndex,
                        HasHandSelection = playerSave.HasHandSelection,
                        LeftSlot = playerSave.LeftSlot,
                        RightSlot = playerSave.RightSlot,
                        Slots = playerSave.Slots ?? Array.Empty<SavedInventorySlot>(),
                        SurvivalInventorySnapshot = playerSave.SurvivalInventorySnapshot
                    }
                };
            }

            return result.Values.OrderBy(player => player.PlayerId, StringComparer.Ordinal).ToArray();
        }

        SavedPlayerInventory LoadSharedCrateInventory(string savePath)
        {
            string cratePath = Path.Combine(savePath, "players", SharedCrateFileName);
            if (!File.Exists(cratePath))
                return null;

            string json = ReadSmallJson(cratePath);
            if (!HasCompleteTopLevelJsonObject(json))
                throw new IOException("Incomplete crate inventory.");

            VxlwPlayerSave crateSave = JsonUtility.FromJson<VxlwPlayerSave>(json);
            if (crateSave == null)
                return null;

            return new SavedPlayerInventory
            {
                SlotCount = crateSave.SlotCount,
                HotbarSlotCount = crateSave.HotbarSlotCount,
                SelectedHotbarSlotIndex = crateSave.SelectedHotbarSlotIndex,
                Slots = crateSave.Slots ?? Array.Empty<SavedInventorySlot>(),
                SurvivalInventorySnapshot = null
            };
        }

        static VxlwEnvironment LoadEnvironmentState(string savePath)
        {
            string envPath = Path.Combine(savePath, "dimensions", "main", "environment.json");
            if (!File.Exists(envPath))
                return null;

            string json = ReadSmallJson(envPath);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            return JsonUtility.FromJson<VxlwEnvironment>(json);
        }

        // Writes the vegetation queues, or deletes the file when there is
        // nothing pending â€” a stale file from a previous save must not resurrect dead queues.
        static void WriteSimulationFile(string dimDir, WorldSaveExtras extras)
        {
            string path = Path.Combine(dimDir, "simulation.json");
            bool hasContent =
                (extras?.Saplings?.Length ?? 0) > 0 ||
                (extras?.WildRegrowth?.Length ?? 0) > 0 ||
                (extras?.GroundItems?.Length ?? 0) > 0 || extras?.Population != null;

            if (!hasContent)
            {
                File.Delete(path);
                return;
            }

            WriteJsonAtomic(path, new VxlwSimulationFile
            {
                Format = "blockiverse-simulation",
                SaveFormatVersion = SaveFormatVersion,
                Saplings = extras.Saplings ?? Array.Empty<VxlwSaplingProgress>(),
                WildRegrowth = extras.WildRegrowth ?? Array.Empty<VxlwWildRegrowthMarker>(),
                Population = extras.Population,
                GroundItems = extras.GroundItems ?? Array.Empty<VxlwGroundItem>()
            });
        }

        static VxlwSimulationFile LoadSimulationFile(string savePath)
        {
            string path = Path.Combine(savePath, "dimensions", "main", "simulation.json");
            if (!File.Exists(path))
                return null;

            string json = ReadWorldJson(path);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            return JsonUtility.FromJson<VxlwSimulationFile>(json);
        }

        // Writes the timed-station runtime contents, or deletes the file when no stations exist.
        static void WriteStationFile(string dimDir, VxlwStation[] stations)
        {
            string path = Path.Combine(dimDir, "stations.json");
            if (stations == null || stations.Length == 0)
            {
                File.Delete(path);
                return;
            }

            WriteJsonAtomic(path, new VxlwStationFile
            {
                Format = "blockiverse-stations",
                SaveFormatVersion = SaveFormatVersion,
                Stations = stations
            });
        }

        static VxlwStation[] LoadStationFile(string savePath)
        {
            string path = Path.Combine(savePath, "dimensions", "main", "stations.json");
            if (!File.Exists(path))
                return null;

            string json = ReadWorldJson(path);
            if (string.IsNullOrWhiteSpace(json))
                return null;

            VxlwStationFile file = JsonUtility.FromJson<VxlwStationFile>(json);
            return file?.Stations != null && file.Stations.Length > 0 ? file.Stations : null;
        }

        static void WriteContainerFile(string dimDir, SavedContainer[] containers)
        {
            string path = Path.Combine(dimDir, "containers.json");
            if (containers == null || containers.Length == 0)
            {
                // This snapshot replaces prior world state. A surviving file would
                // restore the contents of the last removed container on the next load.
                File.Delete(path);
                return;
            }

            WriteJsonAtomic(path, new VxlwContainerFile
            {
                Format = "blockiverse-containers",
                SaveFormatVersion = SaveFormatVersion,
                Containers = containers
            });
        }

        void WriteSharedCrateFile(string playersDir, VxlwPlayerSave sharedCrateSave)
        {
            string path = Path.Combine(playersDir, SharedCrateFileName);
            if (sharedCrateSave == null)
            {
                File.Delete(path);
                return;
            }

            WriteJsonAtomic(path, sharedCrateSave);
        }

        static void WriteAdditionalPlayerFiles(
            string playersDir,
            IReadOnlyList<VxlwPlayerSave> additionalPlayerSaves)
        {
            // Commit every replacement before removing stale files. A failed write
            // must leave all other players' last successful inventories recoverable.
            var keep = new HashSet<string>(Path.DirectorySeparatorChar == '\\'
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (VxlwPlayerSave player in additionalPlayerSaves)
            {
                string fileName = BuildMultiplayerPlayerFileName(player.PlayerId);
                keep.Add(fileName);
                WriteJsonAtomic(Path.Combine(playersDir, fileName), player);
            }

            foreach (string existing in Directory.GetFiles(playersDir, "mp_*.json"))
            {
                if (!keep.Contains(Path.GetFileName(existing)))
                    File.Delete(existing);
            }
        }

        VxlwPlayerSave CreatePlayerSave(
            string playerId,
            string gameMode,
            Inventory inventory,
            int selectedHotbarSlotIndex,
            Inventory survivalSnapshot,
            SavedPlayerState playerState,
            int capacity = Inventory.DefaultSlotCount)
        {
            return new VxlwPlayerSave
            {
                PlayerId = playerId,
                GameMode = gameMode,
                SlotCount = inventory.SlotCount,
                HotbarSlotCount = inventory.HotbarSlotCount,
                SelectedHotbarSlotIndex = selectedHotbarSlotIndex,
                HasHandSelection = inventory.HasHandSelection,
                LeftSlot = inventory.LeftSlot,
                RightSlot = inventory.RightSlot,
                Slots = BuildInventorySlots(inventory, selectedHotbarSlotIndex, capacity),
                SurvivalInventorySnapshot = survivalSnapshot != null
                    ? BuildInventorySlots(survivalSnapshot, 0, Math.Min(capacity, inventory.SlotCount))
                    : null,
                HasPlayerState = playerState != null,
                PositionX = playerState?.PositionX ?? 0f,
                PositionY = playerState?.PositionY ?? 0f,
                PositionZ = playerState?.PositionZ ?? 0f,
                YawDegrees = playerState?.YawDegrees ?? 0f,
                CreativeFlight = playerState?.CreativeFlight ?? false,
                Health = playerState?.Health ?? 0,
                Hunger = playerState?.Hunger ?? 0,
                Thirst = playerState?.Thirst ?? 0,
                Stamina = playerState?.Stamina ?? 0,
                Progress = playerState?.Progress ?? default
            };
        }

        static string BuildMultiplayerPlayerFileName(string playerId)
        {
            var builder = new StringBuilder("mp_");
            foreach (char ch in playerId)
            {
                builder.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');

                if (builder.Length >= 96)
                    break;
            }

            if (builder.Length == 3)
                builder.Append("player");

            builder.Append(".json");
            return builder.ToString();
        }

        static SavedContainer[] LoadContainerFile(string savePath)
        {
            string containerPath = Path.Combine(savePath, "dimensions", "main", "containers.json");
            if (!File.Exists(containerPath))
                return null;

            string json = ReadWorldJson(containerPath);
            var file = JsonUtility.FromJson<VxlwContainerFile>(json);
            if (file?.Containers == null)
                throw new IOException("Invalid container file.");

            SavedContainer[] result = file.Containers;
            foreach (SavedContainer container in result)
            {
                if (container == null || container.Slots?.Length > Inventory.MaxSlotCount)
                    throw new IOException("Invalid container entry.");
            }

            return result;
        }

        // â”€â”€ Registry hashes â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        public static string ComputeBlockRegistryHash(BlockRegistry registry)
        {
            string content = string.Join("|", registry.All.Select(d => d.CanonicalId).OrderBy(id => id, StringComparer.Ordinal));
            return ComputeMd5Hex(content);
        }

        public static string ComputeItemRegistryHash(ItemRegistry registry)
        {
            string content = string.Join("|", registry.All.Select(d => d.Id.Value).OrderBy(id => id, StringComparer.Ordinal));
            return ComputeMd5Hex(content);
        }

        static string ComputeMd5Hex(string content)
        {
            using var md5 = MD5.Create();
            byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(content));
            return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        }

        // â”€â”€ Shared helpers â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€

        // Installed charge belongs exclusively to block state. Inventory and
        // ground drops may only represent empty masonry.
        static bool ValidMasonry(ItemId item, int durability, string content) =>
            item != ItemId.Fireplace && item != ItemId.Chimney ||
            durability == 0 && string.IsNullOrEmpty(content);

        static ReadOnlyMemory<FrozenBlock> BuildChangedBlockDeltas(VoxelWorld world)
        {
            // SnapshotChanges also includes state-only cells (e.g. restored
            // leaves). The sum bounds the union, so no growth or trimming copy
            // is needed. Never pool a buffer still owned by a pending write.
            int stateCount = world.BlockStates.Count;
            int capacity = checked(world.GetChangedBlocks().Count + stateCount);
            if (capacity == 0)
                return ReadOnlyMemory<FrozenBlock>.Empty;
            var deltas = new FrozenBlock[capacity];
            int count = 0;
            foreach (BlockChange change in world.GetChangedBlocks())
            {
                int state = stateCount == 0 ? BlockState.Default : world.GetBlockState(change.Position);
                deltas[count++] = new FrozenBlock(change.Position, change.NewBlock, state);
            }
            if (stateCount > 0)
                foreach (var cell in world.SnapshotStateOnlyCells())
                    deltas[count++] = new FrozenBlock(cell.Position, cell.Block, cell.State);
            return new ReadOnlyMemory<FrozenBlock>(deltas, 0, count);
        }

        static SavedContainer[] CloneContainers(IReadOnlyList<SavedContainer> containers)
        {
            if (containers == null || containers.Count == 0)
                return null;

            var clone = new List<SavedContainer>(containers.Count);
            for (int i = 0; i < containers.Count; i++)
            {
                SavedContainer container = containers[i];
                if (container == null)
                    continue;

                clone.Add(new SavedContainer
                {
                    X = container.X,
                    Y = container.Y,
                    Z = container.Z,
                    Slots = CloneContainerSlots(container.Slots)
                });
            }

            return clone.Count > 0 ? clone.ToArray() : null;
        }

        static WorldSaveExtras CloneExtras(WorldSaveExtras extras)
        {
            if (extras == null)
                return null;

            return new WorldSaveExtras
            {
                Calendar = extras.Calendar,
                ProfileScope = extras.ProfileScope,
                WeatherTicksInState = extras.WeatherTicksInState,
                WeatherRngState = extras.WeatherRngState,
                HasSpawnPosition = extras.HasSpawnPosition,
                SpawnPosition = extras.SpawnPosition,
                PlayerState = ClonePlayerState(extras.PlayerState),
                Saplings = CloneSaplings(extras.Saplings),
                WildRegrowth = CloneWildRegrowth(extras.WildRegrowth),
                Stations = CloneStations(extras.Stations),
                Population = extras.Population?.Copy(),
                GroundItems = CloneGroundItems(extras.GroundItems),
                SharedCrateInventory = null
            };
        }

        static SavedContainerSlot[] CloneContainerSlots(SavedContainerSlot[] slots)
        {
            if (slots == null || slots.Length == 0)
                return Array.Empty<SavedContainerSlot>();

            var clone = new SavedContainerSlot[slots.Length];
            for (int i = 0; i < slots.Length; i++)
            {
                SavedContainerSlot slot = slots[i];
                clone[i] = slot == null
                    ? new SavedContainerSlot { CanonicalId = string.Empty, Count = 0, Durability = 0 }
                    : CloneContainerSlot(slot);
            }

            return clone;
        }

        static VxlwSaplingProgress[] CloneSaplings(VxlwSaplingProgress[] saplings)
        {
            if (saplings == null)
                return null;

            var clone = new VxlwSaplingProgress[saplings.Length];
            for (int i = 0; i < saplings.Length; i++)
            {
                VxlwSaplingProgress sapling = saplings[i];
                if (sapling == null)
                    continue;

                clone[i] = new VxlwSaplingProgress
                {
                    X = sapling.X,
                    Y = sapling.Y,
                    Z = sapling.Z,
                    AccumulatedTicks = sapling.AccumulatedTicks
                };
            }

            return clone;
        }

        static VxlwWildRegrowthMarker[] CloneWildRegrowth(VxlwWildRegrowthMarker[] markers)
        {
            if (markers == null)
                return null;

            var clone = new VxlwWildRegrowthMarker[markers.Length];
            for (int i = 0; i < markers.Length; i++)
            {
                VxlwWildRegrowthMarker marker = markers[i];
                if (marker == null)
                    continue;

                clone[i] = new VxlwWildRegrowthMarker
                {
                    CanonicalId = marker.CanonicalId,
                    X = marker.X,
                    Y = marker.Y,
                    Z = marker.Z,
                    RegrowAfterTick = marker.RegrowAfterTick,
                    AttemptsLeft = marker.AttemptsLeft
                };
            }

            return clone;
        }

        void ValidateGroundItems(VxlwGroundItem[] items, int width, int height, int depth, long worldTick)
        {
            if (worldTick < 0 || worldTick > long.MaxValue - GroundItemStore.DespawnTicks)
                throw new IOException("Invalid elapsed world time.");
            if (items == null)
                return;
            if (items.Length > GroundItemStore.MaxSavedItems)
                throw new IOException("Too many dropped items.");
            foreach (VxlwGroundItem item in items)
            {
                // Converting NaN to int gives 0 on ARM, which would pass the bounds check.
                if (item == null || !float.IsFinite(item.X) || !float.IsFinite(item.Z) || !(item.Y >= 0 && item.Y < height &&
                    new WorldBounds(width, height, depth).WithinLimit((int)Math.Floor(item.X), (int)Math.Floor(item.Z))) ||
                    item.RemainingTicks <= 0 ||
                    item.RemainingTicks > GroundItemStore.DespawnTicks || item.ProtectionTicks < 0 ||
                    item.ProtectionTicks > GroundItemStore.RecentDropProtectionTicks ||
                    item.ProtectionTicks > item.RemainingTicks)
                    throw new IOException("Invalid dropped item position or lifetime.");
                SavedContainerSlot stack = item.Stack;
                if (stack == null || string.IsNullOrWhiteSpace(stack.CanonicalId) ||
                    !itemRegistry.TryGet(new ItemId(stack.CanonicalId), out ItemDefinition definition) ||
                    stack.Count <= 0 || stack.Count > definition.MaxStackSize || stack.Durability < 0 ||
                    !ItemId.IsValidContentId(stack.ContentId) ||
                    !ValidMasonry(definition.Id, stack.Durability, stack.ContentId))
                    throw new IOException("Invalid dropped item stack.");
            }
        }

        static VxlwGroundItem[] CloneGroundItems(VxlwGroundItem[] items)
        {
            if (items == null || items.Length == 0)
                return null;
            var copy = new VxlwGroundItem[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                VxlwGroundItem item = items[i];
                copy[i] = new VxlwGroundItem
                {
                    X = item.X, Y = item.Y, Z = item.Z,
                    Stack = CloneContainerSlot(item.Stack),
                    RemainingTicks = item.RemainingTicks,
                    ProtectionTicks = item.ProtectionTicks,
                    LocalOwner = item.LocalOwner
                };
            }
            return copy;
        }

        static VxlwStation[] CloneStations(VxlwStation[] stations)
        {
            if (stations == null)
                return null;

            var clone = new VxlwStation[stations.Length];
            for (int i = 0; i < stations.Length; i++)
            {
                VxlwStation station = stations[i];
                if (station == null)
                    continue;

                clone[i] = new VxlwStation
                {
                    X = station.X,
                    Y = station.Y,
                    Z = station.Z,
                    StationType = station.StationType,
                    Inputs = CloneContainerSlots(station.Inputs),
                    Fuel = CloneContainerSlot(station.Fuel),
                    Output = CloneContainerSlot(station.Output),
                    ActiveRecipeOutputId = station.ActiveRecipeOutputId,
                    ProgressTicks = station.ProgressTicks
                };
            }

            return clone;
        }

        static SavedContainerSlot CloneContainerSlot(SavedContainerSlot slot)
        {
            return slot == null
                ? null
                : new SavedContainerSlot
                {
                    CanonicalId = slot.CanonicalId,
                    ContentId = slot.ContentId,
                    Count = slot.Count,
                    Durability = slot.Durability
                };
        }

        static SavedPlayerState ClonePlayerState(SavedPlayerState playerState)
        {
            if (playerState == null)
                return null;

            return new SavedPlayerState
            {
                PositionX = playerState.PositionX,
                PositionY = playerState.PositionY,
                PositionZ = playerState.PositionZ,
                YawDegrees = playerState.YawDegrees,
                CreativeFlight = playerState.CreativeFlight,
                Health = playerState.Health,
                Hunger = playerState.Hunger,
                Thirst = playerState.Thirst,
                Stamina = playerState.Stamina,
                Progress = playerState.Progress
            };
        }

        VxlwPlayerSave CreateSharedCrateSave(string gameMode, Inventory sharedCrateInventory)
        {
            if (sharedCrateInventory == null || CountOccupiedSlots(sharedCrateInventory) == 0)
                return null;

            return CreatePlayerSave(
                "shared_crate",
                gameMode,
                sharedCrateInventory,
                selectedHotbarSlotIndex: 0,
                survivalSnapshot: null,
                playerState: null,
                capacity: Inventory.SharedCrateSlotCount);
        }

        VxlwPlayerSave[] CreateAdditionalPlayerSaves(
            string gameMode,
            IReadOnlyList<WorldSavePlayerInventory> additionalPlayerInventories)
        {
            if (additionalPlayerInventories == null || additionalPlayerInventories.Count == 0)
                return Array.Empty<VxlwPlayerSave>();

            var saves = new List<VxlwPlayerSave>(additionalPlayerInventories.Count);
            // Enforce portability across case-sensitive and case-insensitive volumes
            // before any writes, including names that collide after sanitization.
            var fileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (WorldSavePlayerInventory playerInventory in additionalPlayerInventories)
            {
                if (playerInventory == null ||
                    string.IsNullOrWhiteSpace(playerInventory.PlayerId) ||
                    playerInventory.Inventory == null)
                {
                    continue;
                }

                if (!fileNames.Add(BuildMultiplayerPlayerFileName(playerInventory.PlayerId)))
                    throw new ArgumentException("Multiplayer inventories have conflicting file names.", nameof(additionalPlayerInventories));

                saves.Add(CreatePlayerSave(
                    playerInventory.PlayerId,
                    gameMode,
                    playerInventory.Inventory,
                    playerInventory.SelectedHotbarSlotIndex,
                    survivalSnapshot: null,
                    playerState: null));
            }

            return saves.ToArray();
        }

        SavedInventorySlot[] BuildInventorySlots(Inventory inventory, int selectedHotbarSlotIndex, int capacity)
        {
            if (!IsValidSelectedHotbarSlotIndex(selectedHotbarSlotIndex, inventory.HotbarSlotCount))
                throw new ArgumentOutOfRangeException(nameof(selectedHotbarSlotIndex), "Selected hotbar slot must fit inside the inventory hotbar.");

            var slots = new List<SavedInventorySlot>();
            for (int i = 0; i < inventory.SlotCount; i++)
            {
                ItemStack stack = inventory.GetSlot(i);
                if (stack.IsEmpty)
                    continue;

                if (i >= capacity)
                    throw new InvalidOperationException("Inventory item is outside the available slots.");
                if (!itemRegistry.TryGet(stack.ItemId, out ItemDefinition definition))
                    throw new InvalidOperationException($"Inventory item is not registered: {stack.ItemId}.");

                if (!ItemId.IsValidContentId(stack.ContentId.Value) || stack.Durability < 0 ||
                    !ValidMasonry(stack.ItemId, stack.Durability, stack.ContentId.Value))
                    throw new InvalidOperationException("Inventory item metadata is invalid.");
                if (stack.Count > definition.MaxStackSize)
                    throw new InvalidOperationException($"Inventory stack count {stack.Count} exceeds max stack size {definition.MaxStackSize} for {stack.ItemId}.");

                slots.Add(new SavedInventorySlot
                {
                    SlotIndex = i,
                    CanonicalId = stack.ItemId.Value,
                    ContentId = stack.ContentId.Value,
                    Count = stack.Count,
                    Durability = stack.Durability
                });
            }
            return slots.ToArray();
        }

        static bool HasCompleteTopLevelJsonObject(string json)
        {
            int index = 0;
            while (index < json.Length && char.IsWhiteSpace(json[index]))
                index++;

            if (index >= json.Length || json[index] != '{')
                return false;

            bool inString = false;
            bool escaped = false;
            bool completedTopLevelObject = false;
            int objectDepth = 0;
            int arrayDepth = 0;

            for (; index < json.Length; index++)
            {
                char character = json[index];

                if (inString)
                {
                    if (escaped)
                        escaped = false;
                    else if (character == '\\')
                        escaped = true;
                    else if (character == '"')
                        inString = false;
                    continue;
                }

                if (character == '"')
                {
                    if (completedTopLevelObject) return false;
                    inString = true;
                    continue;
                }

                switch (character)
                {
                    case '{':
                        if (completedTopLevelObject) return false;
                        objectDepth++;
                        break;
                    case '}':
                        objectDepth--;
                        if (objectDepth < 0) return false;
                        if (objectDepth == 0 && arrayDepth == 0) completedTopLevelObject = true;
                        break;
                    case '[':
                        if (completedTopLevelObject) return false;
                        arrayDepth++;
                        break;
                    case ']':
                        arrayDepth--;
                        if (arrayDepth < 0) return false;
                        break;
                    default:
                        if (completedTopLevelObject && !char.IsWhiteSpace(character)) return false;
                        break;
                }
            }

            return completedTopLevelObject && objectDepth == 0 && arrayDepth == 0 && !inString && !escaped;
        }

        static void EnsurePlayerInventoryDefaults(ref SavedPlayerInventory inventory)
        {
            if (inventory == null || IsMissingInventoryData(inventory))
                inventory = CreateEmptyInventoryData();

            if (inventory.Slots == null)
                inventory.Slots = Array.Empty<SavedInventorySlot>();
        }

        static bool IsMissingInventoryData(SavedPlayerInventory inventory)
        {
            return inventory.SlotCount == 0 &&
                   inventory.HotbarSlotCount == 0 &&
                   inventory.SelectedHotbarSlotIndex == 0 &&
                   (inventory.Slots == null || inventory.Slots.Length == 0);
        }

        internal static SavedPlayerInventory CreateEmptyInventoryData()
        {
            return new SavedPlayerInventory
            {
                SlotCount = Inventory.DefaultSlotCount,
                HotbarSlotCount = Inventory.DefaultHotbarSlotCount,
                SelectedHotbarSlotIndex = 0,
                Slots = Array.Empty<SavedInventorySlot>()
            };
        }

        public static Inventory CreateInventoryFromData(SavedPlayerInventory savedInventory, ItemRegistry itemRegistry = null)
        {
            itemRegistry ??= ItemRegistry.Default;
            savedInventory ??= CreateEmptyInventoryData();

            var inventory = new Inventory(itemRegistry, savedInventory.SlotCount, savedInventory.HotbarSlotCount);

            foreach (SavedInventorySlot slot in savedInventory.Slots ?? Array.Empty<SavedInventorySlot>())
            {
                if (string.IsNullOrEmpty(slot.CanonicalId))
                    continue;

                var itemId = new ItemId(slot.CanonicalId);
                if (!itemRegistry.TryGet(itemId, out _))
                    continue;

                ItemStack stack = new ItemStack(itemId, slot.Count,
                    string.IsNullOrEmpty(slot.ContentId) ? ItemId.None : new ItemId(slot.ContentId));
                if (slot.Durability > 0)
                    stack = stack.WithDurability(slot.Durability);
                inventory.SetSlot(slot.SlotIndex, stack);
            }

            if (savedInventory.HasHandSelection)
                inventory.RestoreHands(savedInventory.LeftSlot, savedInventory.RightSlot);
            return inventory;
        }

        bool IsValidInventory(SavedPlayerInventory inventory, out string error, int capacity = Inventory.DefaultSlotCount)
        {
            if (inventory == null) { error = "missing player inventory"; return false; }

            if (inventory.SlotCount <= 0 || inventory.SlotCount > Inventory.MaxSlotCount)
            { error = "player inventory slot count is invalid"; return false; }

            if (inventory.HotbarSlotCount < 0 || inventory.HotbarSlotCount > inventory.SlotCount)
            { error = "player inventory hotbar count is invalid"; return false; }

            if (!IsValidSelectedHotbarSlotIndex(inventory.SelectedHotbarSlotIndex, inventory.HotbarSlotCount))
            { error = "player inventory selected hotbar slot is invalid"; return false; }

            if (inventory.Slots == null)
                inventory.Slots = Array.Empty<SavedInventorySlot>();

            var occupiedSlots = new HashSet<int>();
            foreach (SavedInventorySlot slot in inventory.Slots)
            {
                if (slot == null) { error = "missing player inventory slot"; return false; }
                if (slot.SlotIndex < 0 || slot.SlotIndex >= inventory.SlotCount || slot.SlotIndex >= capacity) { error = "player inventory slot index is outside inventory bounds"; return false; }
                if (!occupiedSlots.Add(slot.SlotIndex)) { error = "player inventory has duplicate slot indexes"; return false; }
                if (slot.Count <= 0) { error = "player inventory stack count is invalid"; return false; }
                if (slot.Durability < 0) { error = "player inventory durability is invalid"; return false; }
                if (string.IsNullOrWhiteSpace(slot.CanonicalId)) { error = "player inventory slot is missing canonical item id"; return false; }
                if (!ItemId.IsValidContentId(slot.ContentId)) { error = "invalid inventory content id"; return false; }

                var itemId = new ItemId(slot.CanonicalId);
                if (!itemRegistry.TryGet(itemId, out ItemDefinition definition)) { error = $"player inventory item id is not registered: {slot.CanonicalId}"; return false; }
                if (!ValidMasonry(itemId, slot.Durability, slot.ContentId)) { error = "player inventory masonry must be empty"; return false; }
                if (slot.Count > definition.MaxStackSize) { error = "player inventory stack count exceeds item max stack size"; return false; }
            }

            // The survival snapshot (stashed inventory while in creative mode) feeds the mode
            // switch on load â€” it must satisfy the same shape rules as the live slots.
            if (inventory.SurvivalInventorySnapshot != null)
            {
                var snapshotSlots = new HashSet<int>();
                foreach (SavedInventorySlot slot in inventory.SurvivalInventorySnapshot)
                {
                    if (slot == null) { error = "missing survival snapshot slot"; return false; }
                    if (slot.SlotIndex < 0 || slot.SlotIndex >= inventory.SlotCount || slot.SlotIndex >= capacity) { error = "survival snapshot slot index is outside inventory bounds"; return false; }
                    if (!snapshotSlots.Add(slot.SlotIndex)) { error = "survival snapshot has duplicate slot indexes"; return false; }
                    if (slot.Count <= 0) { error = "survival snapshot stack count is invalid"; return false; }
                    if (slot.Durability < 0) { error = "survival snapshot durability is invalid"; return false; }
                    if (string.IsNullOrWhiteSpace(slot.CanonicalId)) { error = "survival snapshot slot is missing canonical item id"; return false; }
                    if (!ItemId.IsValidContentId(slot.ContentId)) { error = "invalid survival snapshot content id"; return false; }

                    var snapshotItemId = new ItemId(slot.CanonicalId);
                    if (!itemRegistry.TryGet(snapshotItemId, out ItemDefinition snapshotDefinition)) { error = $"survival snapshot item id is not registered: {slot.CanonicalId}"; return false; }
                    if (!ValidMasonry(snapshotItemId, slot.Durability, slot.ContentId)) { error = "survival snapshot masonry must be empty"; return false; }
                    if (slot.Count > snapshotDefinition.MaxStackSize) { error = "survival snapshot stack count exceeds item max stack size"; return false; }
                }
            }

            error = string.Empty;
            return true;
        }

        static bool IsValidSelectedHotbarSlotIndex(int selectedHotbarSlotIndex, int hotbarSlotCount)
        {
            if (hotbarSlotCount == 0)
                return selectedHotbarSlotIndex == 0;
            return selectedHotbarSlotIndex >= 0 && selectedHotbarSlotIndex < hotbarSlotCount;
        }

        // Metadata and at most two inventories of 128 slots. Region and container
        // files scale with world size and deliberately use a separate read path.
        static string ReadSmallJson(string path) => BoundedJsonFile.Read(path, 1);

        // Region and simulation files contain arrays for many chunks. Keep their limit
        // distinct from small headers and player files, and enforce it on save too.
        // Up to 32 Mi cells in one densely edited 32x32 region. Allow 16 bytes
        // per cell for the compact positions, palette indexes, states and headers.
        const int RegionFileLimitMiB = 512;
        const int WorldFileLimitMiB = 64;
        static string ReadWorldJson(string path) => BoundedJsonFile.Read(path, WorldFileLimitMiB);

        static void WriteJsonAtomic(string path, object data, bool prettyPrint = false)
        {
            string json = JsonUtility.ToJson(data, prettyPrint);
            int limitMiB = data switch
            {
                VxlwManifest or VxlwPlayerSave or VxlwEnvironment => 1,
                VxlwRegionFile => RegionFileLimitMiB,
                _ => WorldFileLimitMiB
            };
            BoundedJsonFile.Write(path, json, limitMiB);
#if UNITY_EDITOR
            writer?.Boundary("write " + Path.GetFileName(path));
#endif
        }

        static bool RequiresFreshWorld(VxlwManifest manifest) =>
            !WorldCreationOptions.TryDecode(manifest.CreationRules, out _) ||
            (manifest.Population != "active" && manifest.Population != "empty") ||
            !WorldPresetIds.Supports(manifest.WorldPreset, string.IsNullOrEmpty(manifest.GameMode) ? "survival" : manifest.GameMode) ||
            // Regions hold only edits, and the current generation rules no longer
            // reproduce the terrain that revisions 0 and 1 were edited against.
            (WorldPresetIds.Normalize(manifest.WorldPreset) != WorldPresetIds.FlatBuilder &&
             (manifest.TerrainRevision != TerrainRevision.GradedSettlements ||
              manifest.FrontierLimit != WorldBounds.FrontierLimit || manifest.PathLayoutVersion != CurrentPathLayout)) ||
            (manifest.Population == "active" && manifest.PopulationCatalogHash != Npc.NpcCatalog.Fingerprint);

        // Existing worlds have no random scope. Use the stable creation instant
        // and world attributes until the next normal save records this value.
        // Never repair files while listing or loading.
        static string ProfileScope(VxlwManifest manifest, string path)
        {
            if (Guid.TryParseExact(manifest.ProfileScope, "N", out var scope) && scope != Guid.Empty)
                return scope.ToString("N");
            if (!DateTime.TryParse(manifest.CreatedAtUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind,
                    out var created))
                created = Directory.GetCreationTimeUtc(path);
            return new Guid(manifest.Seed, (short)manifest.Width, (short)manifest.Depth,
                BitConverter.GetBytes(created.ToUniversalTime().Ticks)).ToString("N");
        }

        static string GetExistingCreatedAtUtc(string dirPath, TerrainRevision revision, out string oldScope)
        {
            oldScope = null;
            string manifestPath = Path.Combine(dirPath, "manifest.json");
            if (!File.Exists(manifestPath))
                return null;
            RejectLink(manifestPath);
            VxlwManifest existing = JsonUtility.FromJson<VxlwManifest>(ReadSmallJson(manifestPath));
            if (existing == null || existing.SchemaVersion != CurrentSchemaVersion ||
                existing.TerrainRevision != revision || !SupportedTerrain(existing) || RequiresFreshWorld(existing))
                throw new IOException(IncompatibleMap);
            oldScope = ProfileScope(existing, dirPath);
            return string.IsNullOrWhiteSpace(existing.CreatedAtUtc) ? null : existing.CreatedAtUtc;
        }

        WorldLoadResult FailedLoad(string path, string error, string logReason = null)
        {
            BlockiverseLog.Warning(
                BlockiverseLogCategory.Persistence,
                $"Failed to load world save file={SanitizeSavePath(path)} reason={logReason ?? error}");
            return WorldLoadResult.Failed(error);
        }

        static string SanitizeSavePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return "<empty>";

            // For directories, use the directory name; for files, use the file name
            string name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return string.IsNullOrWhiteSpace(name) ? "<unnamed>" : name;
        }

        static int CountOccupiedSlots(Inventory inventory)
        {
            int count = 0;
            for (int i = 0; i < inventory.SlotCount; i++)
                if (!inventory.GetSlot(i).IsEmpty) count++;
            return count;
        }
    }
}
