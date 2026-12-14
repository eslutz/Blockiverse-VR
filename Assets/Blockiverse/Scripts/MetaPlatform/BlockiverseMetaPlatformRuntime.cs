using System;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using Oculus.Platform;
using PlatformCore = Oculus.Platform.Core;
#endif

namespace Blockiverse.MetaPlatform
{
    public static class BlockiverseMetaPlatformRuntime
    {
        // A generic service failure is safe to show on the menu. It neither
        // identifies a player nor infers a purchase or age from an SDK error.
        public static bool HasAccessError { get; private set; }
        public static event Action AccessErrorChanged;

        static void SetAccessError(bool unavailable)
        {
            if (HasAccessError == unavailable)
                return;
            HasAccessError = unavailable;
            AccessErrorChanged?.Invoke();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static BlockiversePlatformStartup startup;
        static bool reportedEntitlement;
        public static bool IsEntitled => startup?.IsEntitled == true;
        internal static bool CanRequestAge => startup?.IsReady == true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeginSession()
        {
            reportedEntitlement = false;
            SetAccessError(false);
            startup = new BlockiversePlatformStartup(PlatformCore.IsInitialized,
                InitializeAsync, CheckEntitlement, warning => Debug.LogWarning("[MetaPlatform] " + warning));
            TickEntitlement();
        }

        static void InitializeAsync(Action<bool> completed)
        {
            Debug.Log($"[MetaPlatform] Initializing Core at {Time.realtimeSinceStartupAsDouble:0.00}s.");
            var request = PlatformCore.AsyncInitialize();
            if (request == null)
            {
                completed(false);
                return;
            }

            request.OnComplete(message =>
                completed(message != null && !message.IsError && PlatformCore.IsInitialized()));
        }

        static void CheckEntitlement(Action<bool> completed)
        {
            Debug.Log($"[MetaPlatform] Core ready. Checking application entitlement at {Time.realtimeSinceStartupAsDouble:0.00}s.");
            Request request = Entitlements.GetIsViewerEntitled();
            if (request == null)
            {
                completed(false);
                return;
            }

            request.OnComplete(message =>
            {
                if (message?.IsError == true)
                {
                    // Do not print the SDK's free-form message or infer a denial from a timeout.
                    var error = message.GetError();
                    string outcome = error?.HttpCode == 403 ? "Access denied" : "Entitlement check failed";
                    Debug.LogWarning($"[MetaPlatform] {outcome} at {Time.realtimeSinceStartupAsDouble:0.00}s " +
                        $"(code {error?.Code ?? 0}, HTTP {error?.HttpCode ?? 0}).");
                }
                completed(message != null && !message.IsError);
            });
        }

        internal static void TickEntitlement()
        {
            startup?.Tick(Time.realtimeSinceStartupAsDouble);
            SetAccessError(startup?.HasAccessError == true);
            if (IsEntitled && !reportedEntitlement)
            {
                reportedEntitlement = true;
                Debug.Log($"[MetaPlatform] Application entitlement verified at {Time.realtimeSinceStartupAsDouble:0.00}s.");
            }
        }
#else
        public static bool IsEntitled => false;
        // Editor and server clients resolve to UnsupportedRuntime without starting the SDK.
        internal static bool CanRequestAge => true;
#endif

        public static bool CanUseProfile => IsEntitled &&
            BlockiversePlatformFeaturePolicy.CanUseProfile(BlockiverseUserAgeCategoryService.Current);
    }
}
