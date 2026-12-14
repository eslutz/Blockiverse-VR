namespace Blockiverse.MetaPlatform
{
    public static class BlockiversePlatformFeaturePolicy
    {
        public static bool ShouldAvoidMetaProfileLookup(BlockiverseUserAgeCategory category) =>
            !CanUseMetaSocialFeature(category);

        public static bool CanUseMetaSocialFeature(BlockiverseUserAgeCategory category) =>
            category is BlockiverseUserAgeCategory.Teen or BlockiverseUserAgeCategory.Adult;

        // PlayerPrefs survives account changes. A cached result can inform local fallback
        // behavior but cannot authorize looking up a different user's profile.
        public static bool CanUseProfile(BlockiverseUserAgeCategoryState state) =>
            state.Source == BlockiverseUserAgeCategorySource.LiveApi && CanUseMetaSocialFeature(state.Category);

        public static bool ShouldKeepBaseGamePlayable(BlockiverseUserAgeCategory category) => true;

        public static string AvatarFallbackReason(BlockiverseUserAgeCategoryState state)
        {
            if (state.Category == BlockiverseUserAgeCategory.Child)
                return "Meta profile avatar is unavailable for child accounts; fallback avatar remains active.";

            if (!CanUseProfile(state))
                return "Meta age category is unavailable; fallback avatar remains active until platform services are ready.";

            return string.Empty;
        }
    }
}
