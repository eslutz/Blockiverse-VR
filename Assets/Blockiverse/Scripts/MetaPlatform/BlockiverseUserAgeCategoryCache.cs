using Blockiverse.Core;
using System;
using System.Globalization;
using UnityEngine;

namespace Blockiverse.MetaPlatform
{
    public static class BlockiverseUserAgeCategoryCache
    {
        const string CategoryKey = "Blockiverse.MetaPlatform.UserAgeCategory";
        const string TimestampKey = "Blockiverse.MetaPlatform.UserAgeCategoryTimestamp";

        public static bool TryLoad(out BlockiverseUserAgeCategoryState state)
        {
            if (!BlockiversePlayerStorage.HasKey(CategoryKey))
            {
                state = default;
                return false;
            }

            string rawCategory = BlockiversePlayerStorage.GetString(CategoryKey, string.Empty);
            if (!Enum.TryParse(rawCategory, out BlockiverseUserAgeCategory category) ||
                category == BlockiverseUserAgeCategory.Unknown ||
                !Enum.IsDefined(typeof(BlockiverseUserAgeCategory), category) ||
                rawCategory != category.ToString())
            {
                state = default;
                return false;
            }

            string rawTimestamp = BlockiversePlayerStorage.GetString(TimestampKey, "0");
            if (!long.TryParse(rawTimestamp, NumberStyles.None, CultureInfo.InvariantCulture, out long unixSeconds) ||
                unixSeconds <= 0 || unixSeconds > DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            {
                state = default;
                return false;
            }

            state = new BlockiverseUserAgeCategoryState(
                category,
                BlockiverseUserAgeCategorySource.Cached,
                unixSeconds,
                "Using cached Meta user age category because live category is unavailable.");
            return true;
        }

        public static void Save(BlockiverseUserAgeCategoryState state)
        {
            if (!state.HasKnownCategory || state.Source != BlockiverseUserAgeCategorySource.LiveApi)
                return;

            BlockiversePlayerStorage.SetString(CategoryKey, state.Category.ToString());
            BlockiversePlayerStorage.SetString(TimestampKey, state.UnixSeconds.ToString(CultureInfo.InvariantCulture));
            BlockiversePlayerStorage.Save();
        }

#if UNITY_INCLUDE_TESTS
        public static void ClearForTests()
        {
            BlockiversePlayerStorage.DeleteKey(CategoryKey);
            BlockiversePlayerStorage.DeleteKey(TimestampKey);
        }
#endif
    }
}
