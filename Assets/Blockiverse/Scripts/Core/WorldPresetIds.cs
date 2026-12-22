namespace Blockiverse.Core
{
    public static class WorldPresetIds
    {
        public const string SurvivalTerrain = "survival_terrain";
        public const string StreamedCoreSize = "large";
        public const string FlatBuilder = "flat_builder";

        public static readonly string[] MenuOptions =
        {
            SurvivalTerrain,
            FlatBuilder,
        };

        public static bool Supports(string presetId, string gameMode)
        {
            const System.StringComparison comparison = System.StringComparison.OrdinalIgnoreCase;
            bool creative = string.Equals(gameMode, "creative", comparison);
            if (!creative && !string.Equals(gameMode, "survival", comparison))
                return false;
            string preset = Normalize(presetId);
            return string.Equals(preset, SurvivalTerrain, comparison) || creative && preset == FlatBuilder;
        }

        public static string Normalize(string presetId)
        {
            if (string.IsNullOrWhiteSpace(presetId)) return SurvivalTerrain;
            return string.Equals(presetId, FlatBuilder, System.StringComparison.OrdinalIgnoreCase) ? FlatBuilder : presetId;
        }
    }
}
