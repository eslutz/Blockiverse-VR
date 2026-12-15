using System;
using Oculus.Platform;
using Oculus.Platform.Models;

namespace Blockiverse.MetaPlatform
{
    public sealed class OculusUserAgeCategoryClient : IUserAgeCategoryClient
    {
        public void Get(Action<BlockiverseUserAgeCategoryState> completed)
        {
            if (completed == null)
                throw new ArgumentNullException(nameof(completed));

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                Request<UserAccountAgeCategory> request =
                    BlockiverseMetaPlatformRuntime.CanRequestAge ? UserAgeCategory.Get() : null;
                if (request == null)
                {
                    completed(BlockiverseUserAgeCategoryState.Unknown(
                        BlockiverseUserAgeCategorySource.Error,
                        "Meta Platform returned no age category request."));
                    return;
                }

                request.OnComplete(message => HandleCompleted(message, completed));
            }
            catch (Exception exception)
            {
                completed(BlockiverseUserAgeCategoryState.Unknown(
                    BlockiverseUserAgeCategorySource.Error,
                    $"Age category unavailable ({exception.GetType().Name})."));
            }
#else
            completed(BlockiverseUserAgeCategoryState.Unknown(
                BlockiverseUserAgeCategorySource.UnsupportedRuntime,
                "Meta user age category is only available in Quest Android runtime."));
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static void HandleCompleted(
            Message<UserAccountAgeCategory> message,
            Action<BlockiverseUserAgeCategoryState> completed)
        {
            if (message == null || message.IsError || message.Data == null)
            {
                completed(BlockiverseUserAgeCategoryState.Unknown(
                    BlockiverseUserAgeCategorySource.Error,
                    "Meta user age category request failed."));
                return;
            }

            completed(new BlockiverseUserAgeCategoryState(
                ResolveCategory(message.Data.AgeCategory, message.Data.DetailedAgeCategory),
                BlockiverseUserAgeCategorySource.LiveApi,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                "Meta user age category resolved."));
        }
#endif

        // Pre-v210 runtimes have only the original category. Never persist the detailed
        // band or let it promote an unknown or contradictory result into an eligible one.
        public static BlockiverseUserAgeCategory ResolveCategory(AccountAgeCategory category, DetailedAgeCategory detail) =>
            (category, detail) switch
            {
                (AccountAgeCategory.Ch, DetailedAgeCategory.Unknown or DetailedAgeCategory.Child) =>
                    BlockiverseUserAgeCategory.Child,
                (AccountAgeCategory.Tn, DetailedAgeCategory.Unknown or DetailedAgeCategory.EarlyTeen or DetailedAgeCategory.LateTeen) =>
                    BlockiverseUserAgeCategory.Teen,
                (AccountAgeCategory.Ad, DetailedAgeCategory.Unknown or DetailedAgeCategory.Adult) =>
                    BlockiverseUserAgeCategory.Adult,
                _ => BlockiverseUserAgeCategory.Unknown
            };
    }
}
