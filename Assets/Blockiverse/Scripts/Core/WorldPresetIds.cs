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

        public static string Normalize(string presetId)
        {
            if (string.IsNullOrWhiteSpace(presetId)) return SurvivalTerrain;
            return string.Equals(presetId, FlatBuilder, System.StringComparison.OrdinalIgnoreCase) ? FlatBuilder : presetId;
        }
    }
}
