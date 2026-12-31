using System;
using System.Globalization;
using System.Collections.Generic;
using Blockiverse.UI.Toolkit;
using Blockiverse.Core;
using Blockiverse.Voxel;

namespace Blockiverse.UI
{
    static class TextureCatalog
    {
        public static void Populate(List<(string token, string name)> entries)
        {
            entries.Clear();
            foreach (var id in BlockTextureSetIds.MenuOptions)
                entries.Add((id, UiText.Get("ui.value.canonical." + id)));
            BlockiverseTexturePackLibrary.EnsurePackRootExists();
            foreach (var pack in BlockiverseTexturePackLibrary.Installed())
                entries.Add((pack.Token, pack.Manifest.displayName));
        }
    }

    // Pending configuration for the New World menu (voxel_survival_menus §6.3). Selector fields cycle
    // through canonical option lists; the seed accepts text or a number (text is hashed to a numeric
    // seed). This is a pure model so the menu component and tests share the same logic.
    public sealed class NewWorldConfig
    {
        public const string DefaultName = "World 1";

        static readonly string[] GameModeOptions = { "survival", "creative" };
        static readonly string[] DifficultyOptions = { "easy", "normal", "hard" };
        static readonly string[] WorldPresetOptions = WorldPresetIds.MenuOptions;
        readonly List<(string token, string name)> textures = new();

        int gameModeIndex = 0;     // survival
        int difficultyIndex = 1;   // normal
        int worldPresetIndex = 0;  // WorldPresetIds.SurvivalTerrain
        int textureSetIndex;

        public NewWorldConfig(string seedText = null)
        {
            TextureCatalog.Populate(textures);
            string preference = BlockiverseTexturePackPreferences.Token;
            textureSetIndex = Math.Max(0, textures.FindIndex(pair => pair.token == preference));
            SeedText = string.IsNullOrWhiteSpace(seedText) ? "0" : seedText.Trim();
        }

        public string Name { get; private set; } = DefaultName;
        public string SeedText { get; private set; }

        public string GameMode => GameModeOptions[gameModeIndex];
        public string Difficulty => DifficultyOptions[difficultyIndex];
        // ADR 0013: worlds stream past their core, so there is no size to choose. Every new world
        // gets the large core, which holds both towns, and the land beyond it streams in.
        public const string CoreSize = WorldPresetIds.StreamedCoreSize;
        public string WorldSize => CoreSize;
        public StartingBiome Biome { get; private set; }
        public StartingTime Time { get; private set; }
        public bool HungerAndThirstEnabled { get; private set; } = true;
        public bool StoryEnabled { get; private set; } = true;
        public WorldCreationOptions Options => new(WorldPreset == WorldPresetIds.FlatBuilder ? StartingBiome.Automatic : Biome,
            Time, IsCreativeMode || HungerAndThirstEnabled, IsCreativeMode || StoryEnabled);

        public void CycleBiome(bool forward = true) => Biome = (StartingBiome)Step((int)Biome, 8, forward);
        public void CycleTime(bool forward = true) => Time = (StartingTime)Step((int)Time, 5, forward);
        public void ToggleNeeds() => HungerAndThirstEnabled = !HungerAndThirstEnabled;
        public void ToggleStory() => StoryEnabled = !StoryEnabled;

        public string WorldPreset => WorldPresetOptions[worldPresetIndex];
        public string TextureSet => textures[textureSetIndex].token;
        public string TextureName => BlockiverseTextureSelection.IsPackToken(TextureSet)
            ? textures[textureSetIndex].name : UiText.Get("ui.value.canonical." + TextureSet);

        // Numeric seed used by generation. A purely numeric seed is taken as-is; any other text is
        // hashed deterministically so text seeds are reproducible (§6.3 hashSeed).
        public ulong Seed => HashSeed(SeedText);

        public void SetName(string name) => Name = name ?? string.Empty;
        public void SetSeed(string seedText) => SeedText = string.IsNullOrWhiteSpace(seedText) ? "0" : seedText.Trim();

        public void RandomizeSeed(Func<ulong> randomSource = null)
        {
            ulong value = randomSource?.Invoke() ?? unchecked((ulong)Guid.NewGuid().GetHashCode() << 32 | (uint)Environment.TickCount);
            SeedText = value.ToString(CultureInfo.InvariantCulture);
        }

        public void CycleGameMode(bool forward = true) => gameModeIndex = Step(gameModeIndex, GameModeOptions.Length, forward);
        public void CycleDifficulty(bool forward = true) => difficultyIndex = Step(difficultyIndex, DifficultyOptions.Length, forward);
        public void CycleWorldPreset(bool forward = true) => worldPresetIndex = Step(worldPresetIndex, WorldPresetOptions.Length, forward);
        public void CycleTextureSet(bool forward = true) => textureSetIndex = Step(textureSetIndex, textures.Count, forward);

        // Validates settings before world creation (§6.3): the name must be non-empty after trimming.
        public bool IsValid(out string error)
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                error = BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusWorldNameEmpty);
                return false;
            }

            if (!WorldPresetIds.Supports(WorldPreset, GameMode))
            {
                error = BlockiverseLocalization.Text(BlockiverseLocalization.Keys.NewWorldSurvivalPresetUnsupported);
                return false;
            }

            error = string.Empty;
            return true;
        }

        public bool IsCreativeMode => string.Equals(GameMode, "creative", StringComparison.OrdinalIgnoreCase);

        static int Step(int index, int length, bool forward) =>
            forward ? (index + 1) % length : (index - 1 + length) % length;

        public static ulong HashSeed(string seedText)
        {
            if (string.IsNullOrWhiteSpace(seedText))
                return 0;

            string trimmed = seedText.Trim();
            if (ulong.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out ulong numeric))
                return numeric;

            // FNV-1a 64-bit over the text so text seeds are stable across runs.
            const ulong offsetBasis = 14695981039346656037;
            const ulong prime = 1099511628211;
            ulong hash = offsetBasis;
            foreach (char c in trimmed)
            {
                hash ^= c;
                hash *= prime;
            }

            return hash;
        }
    }
}
