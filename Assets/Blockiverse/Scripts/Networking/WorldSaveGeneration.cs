using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Npc;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

namespace Blockiverse.Networking
{
    public static class WorldSaveGeneration
    {
        public const int BuilderWorldHeight = 64;
        public const int FlatBuilderGroundHeight = 8;
        public const string StructurePilotEnvironment = "BLOCKIVERSE_STRUCTURE_PILOT";
        // Survival worlds always generate at the canonical full height; derived from
        // WorldConstants.WorldMaxY because WorldConstants has no height constant of its own.
        public const int SurvivalWorldHeight = WorldConstants.WorldMaxY + 1;

        public static GeneratedCreativeWorld GenerateDefaultWorld(int seed = 6401)
        {
            BlockRegistry registry = BlockRegistry.Default;
            WorldGenerationSettings settings = WorldGenerationSettings.CreateDefaultSurvivalLite(seed);
            return GenerateSurvival(registry, settings, newWorld: true);
        }

        public static GeneratedCreativeWorld GenerateNewWorld(
            string worldPreset,
            ulong menuSeed,
            string worldSize, WorldCreationOptions options = default)
        {
            int seed = FoldSeed(menuSeed);
            (int width, int depth) = SizeFor(worldSize);
            return GenerateNewWorld(worldPreset, seed, width, depth, options);
        }

        public static GeneratedCreativeWorld GenerateStructurePilot(ulong menuSeed, string worldSize,
            WorldCreationOptions options, IReadOnlyList<StructureTemplate> catalog)
        {
            var registry = BlockRegistry.Default;
            var (width, depth) = SizeFor(worldSize);
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, SurvivalWorldHeight, depth,
                WorldConstants.ChunkSize, FoldSeed(menuSeed), options: options);
            var terrain = new SurvivalTerrainPreset(registry, settings);
            var world = terrain.GenerateStructurePilot(catalog);
            StructurePilotAccess.Validate(world, registry, terrain.Sites);
            return new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.SurvivalStructurePilot,
                terrain.ContainerLoot, terrain.Sites);
        }

        public static GeneratedCreativeWorld GenerateNewWorld(
            string worldPreset,
            int seed,
            int width,
            int depth, WorldCreationOptions options = default)
        {
            BlockRegistry registry = BlockRegistry.Default;

            switch (GenerationPresetForId(worldPreset))
            {
                case CreativeWorldGenerationPreset.FlatCreative:
                    var flatSettings = new WorldGenerationSettings(
                        width, BuilderWorldHeight, depth, WorldConstants.ChunkSize, seed, FlatBuilderGroundHeight, options: options);
                    return GenerateWorld(CreativeWorldGenerationPreset.FlatCreative, registry, flatSettings);
            }

            WorldGenerationSettings settings = WorldGenerationSettings.CreateSurvivalTerrain(
                width, SurvivalWorldHeight, depth, WorldConstants.ChunkSize, seed, options: options);
            return GenerateSurvival(registry, settings, newWorld: true);
        }

        public static CreativeWorldGenerationPreset GenerationPresetForId(string presetId)
        {
            string normalized = WorldPresetIds.Normalize(presetId);
            if (string.Equals(normalized, WorldPresetIds.FlatBuilder, StringComparison.OrdinalIgnoreCase))
                return CreativeWorldGenerationPreset.FlatCreative;
            return CreativeWorldGenerationPreset.SurvivalLite;
        }

        public static GeneratedCreativeWorld GenerateWorld(
            CreativeWorldGenerationPreset preset,
            BlockRegistry registry,
            WorldGenerationSettings settings)
        {
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            switch (preset)
            {
                case CreativeWorldGenerationPreset.FlatCreative:
                    return new GeneratedCreativeWorld(
                        registry,
                        settings,
                        new FlatBuilderPreset(registry, settings).Generate(),
                        CreativeWorldGenerationPreset.FlatCreative);
                case CreativeWorldGenerationPreset.SurvivalLite:
                    return GenerateSurvival(registry, settings, newWorld: false, TerrainRevision.Original);
                case CreativeWorldGenerationPreset.SurvivalSpacedVegetation:
                    return GenerateSurvival(registry, settings, newWorld: false, TerrainRevision.SpacedVegetation);
                case CreativeWorldGenerationPreset.SurvivalGradedSettlements:
                    return GenerateSurvival(registry, settings, newWorld: false, TerrainRevision.GradedSettlements);
                default:
                    throw new ArgumentOutOfRangeException(nameof(preset));
            }
        }

        static GeneratedCreativeWorld GenerateSurvival(
            BlockRegistry registry, WorldGenerationSettings settings, bool newWorld,
            TerrainRevision revision = TerrainRevision.GradedSettlements)
        {
            var terrain = new SurvivalTerrainPreset(registry, settings);
            VoxelWorld world = newWorld ? terrain.GenerateNewWorld() : terrain.Generate(revision);
            var preset = world.TerrainRevision switch
            {
                TerrainRevision.Original => CreativeWorldGenerationPreset.SurvivalLite,
                TerrainRevision.SpacedVegetation => CreativeWorldGenerationPreset.SurvivalSpacedVegetation,
                TerrainRevision.GradedSettlements => CreativeWorldGenerationPreset.SurvivalGradedSettlements,
                _ => throw new ArgumentOutOfRangeException(nameof(revision))
            };
            return new GeneratedCreativeWorld(registry, settings, world, preset, terrain.ContainerLoot, terrain.Sites);
        }

        // The renderer only keeps nearby chunks live; generation and persistence remain full-world.
        public static (int width, int depth) SizeFor(string worldSize)
        {
            if (string.Equals(worldSize, "x_large", StringComparison.OrdinalIgnoreCase))
                return (512, 512);
            if (string.Equals(worldSize, "large", StringComparison.OrdinalIgnoreCase))
                return (384, 384);
            if (string.Equals(worldSize, "medium", StringComparison.OrdinalIgnoreCase))
                return (256, 256);

            return (192, 192);
        }

        // Folds the 64-bit menu seed into the generator's int seed deterministically.
        public static int FoldSeed(ulong seed) => unchecked((int)(seed ^ (seed >> 32)));

        public static GeneratedCreativeWorld Regenerate(WorldSaveData data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));

            if (data.SchemaVersion != WorldSaveService.CurrentSchemaVersion)
            {
                throw new NotSupportedException(
                    $"Cannot regenerate world with schema version {data.SchemaVersion} (expected {WorldSaveService.CurrentSchemaVersion}). Legacy migration is unsupported.");
            }

            BlockRegistry registry = BlockRegistry.Default;
            BlockPosition? spawnPosition = ResolveSavedSpawnPosition(data);

            switch (GenerationPresetForId(data.WorldPreset))
            {
                case CreativeWorldGenerationPreset.FlatCreative:
                    var flatSettings = new WorldGenerationSettings(
                        data.Width, data.Height, data.Depth, data.ChunkSize, data.Seed,
                        groundHeight: Math.Min(FlatBuilderGroundHeight, data.Height - 2),
                        spawnPosition: spawnPosition, options: data.CreationOptions);
                    return GenerateWorld(CreativeWorldGenerationPreset.FlatCreative, registry, flatSettings);
            }

            spawnPosition ??= SurvivalSpawnResolver.ResolveOriginalTerrain(data.Seed, data.Width, data.Height, data.Depth);
            WorldGenerationSettings settings = WorldGenerationSettings.CreateSurvivalTerrain(
                data.Width, data.Height, data.Depth, data.ChunkSize, data.Seed, spawnPosition, data.CreationOptions);
            var generated = GenerateSurvival(registry, settings, newWorld: false, data.TerrainRevision);
            generated.World.RestoreStarterRecipients(data.StarterRecipients);
            return generated;
        }

        // The world spawn anchors terrain generation and respawns. The returning player
        // may be many chunks away. Bake the saved feet and their neighbours after applying
        // edits, before gravity and swimming get their first frame.
        public static BlockPosition ResumeRegion(WorldGenerationSettings settings, SavedPlayerState player)
        {
            if (player == null)
                return settings.SpawnPosition;

            var feet = new BlockPosition(
                (int)Math.Floor(player.PositionX),
                (int)Math.Floor(player.PositionY),
                (int)Math.Floor(player.PositionZ));
            // ADR 0013: the player may have saved out in the frontier; the caller loads it first.
            return settings.Bounds.WithinLimit(feet) ? feet : settings.SpawnPosition;
        }

        static BlockPosition? ResolveSavedSpawnPosition(WorldSaveData data)
        {
            return data.HasSpawnPosition
                ? new BlockPosition(data.SpawnX, data.SpawnY, data.SpawnZ)
                : null;
        }
    }
}
