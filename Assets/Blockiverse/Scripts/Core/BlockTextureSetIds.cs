using System;

namespace Blockiverse.Core
{
    public static class BlockTextureSetIds
    {
        public const string Original = "original";
        public const string Enhanced = "enhanced";
        public const string AiSimplified = "ai_simplified";
        public const string Ai = "ai";

        public const string Grove = "grove";
        public const string Default = Grove;

        public static readonly string[] MenuOptions =
        {
            Grove,
            Enhanced,
        };

        public static readonly string[] All =
        {
            Grove,
            Original,
            Enhanced,
            AiSimplified,
            Ai,
        };

        public static bool IsArchived(string id) => id is Original or AiSimplified or Ai;

        public static string Normalize(string textureSet)
        {
            if (string.IsNullOrWhiteSpace(textureSet))
                return Default;

            string trimmed = textureSet.Trim();
            foreach (string option in All)
                if (string.Equals(trimmed, option, StringComparison.OrdinalIgnoreCase))
                    return option;

            return Default;
        }
    }
}
