using System;
using Blockiverse.Core;
using UnityEngine;

namespace Blockiverse.MetaPlatform
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseUserAgeCategoryService : MonoBehaviour
    {
        static BlockiverseUserAgeCategoryState current =
            BlockiverseUserAgeCategoryState.Unknown(BlockiverseUserAgeCategorySource.None, "Not requested.");

        // Bridges the Meta age policy into the dependency-free Blockiverse.Core seam so UI can
        // consult CanUseMetaSocialFeature without referencing the MetaPlatform assembly. Wired from
        // the static constructor so it is registered the first time this type is touched: scene
        // load in play mode, or SetCurrentForTests/ResetForTests in edit-mode tests.
        static BlockiverseUserAgeCategoryService()
        {
            BlockiverseMetaSocialPolicy.CanUseMetaSocialFeatureCallback = () =>
                BlockiverseMetaPlatformRuntime.CanUseProfile;
            BlockiverseMetaSocialPolicy.IsEntitledAdultCallback = () =>
                BlockiverseMetaPlatformRuntime.IsEntitled &&
                Current.Source == BlockiverseUserAgeCategorySource.LiveApi &&
                Current.Category == BlockiverseUserAgeCategory.Adult;
        }

        static BlockiverseUserAgeCategoryService sessionOwner;
        IUserAgeCategoryClient client;
        bool ownsSession;
        bool requestedThisSession;
        bool waitingForNetwork;
        int requestGeneration;
        double callbackDeadline;

        public static BlockiverseUserAgeCategoryState Current => current;
        public static event Action<BlockiverseUserAgeCategoryState> Changed;

        public bool RequestedThisSession => requestedThisSession;

#if UNITY_INCLUDE_TESTS
        Func<bool> readyForTests;

        public void ConfigureForTests(IUserAgeCategoryClient testClient, Func<bool> ready = null)
        {
            client = testClient;
            readyForTests = ready;
        }
#endif

        public void RefreshOncePerSession()
        {
            if (requestedThisSession || (ownsSession && sessionOwner != this))
                return;

            // A second Boot can start before the outgoing scene and its pending
            // callbacks are gone. Only the current owner can update profile eligibility.
            if (sessionOwner != this)
            {
                ownsSession = true;
                sessionOwner = this;
                current = BlockiverseUserAgeCategoryState.Unknown(BlockiverseUserAgeCategorySource.None, "Waiting for Meta.");
            }

            if (client == null && UnityEngine.Application.internetReachability == NetworkReachability.NotReachable)
            {
                requestedThisSession = true;
                waitingForNetwork = true;
                ApplyOfflineFallback();
                return;
            }

            // Platform 210 returns no request before initialization. Wait for
            // readiness without spending this session's live lookup or blocking Boot.
            bool ready = BlockiverseMetaPlatformRuntime.CanRequestAge;
#if UNITY_INCLUDE_TESTS
            ready = readyForTests?.Invoke() ?? ready;
#endif
            if (!ready)
                return;

            requestedThisSession = true;
            client ??= new OculusUserAgeCategoryClient();
            int generation = ++requestGeneration;
            callbackDeadline = Time.realtimeSinceStartupAsDouble + 20.0;
            client.Get(state =>
            {
                if (this == null || sessionOwner != this || generation != requestGeneration)
                    return;

                requestGeneration++;
                callbackDeadline = 0;
                ApplyResult(state);
            });
        }

        void Awake()
        {
            RefreshOncePerSession();
        }

        void OnDestroy()
        {
            if (sessionOwner != this)
                return;

            sessionOwner = null;
            current = BlockiverseUserAgeCategoryState.Unknown(BlockiverseUserAgeCategorySource.None, "Session ended.");
        }

        void Update()
        {
            if (sessionOwner != this)
                return;

#if UNITY_ANDROID && !UNITY_EDITOR
            BlockiverseMetaPlatformRuntime.TickEntitlement();
#endif
            if (waitingForNetwork && UnityEngine.Application.internetReachability != NetworkReachability.NotReachable)
            {
                waitingForNetwork = false;
                requestedThisSession = false;
            }
            if (!requestedThisSession)
                RefreshOncePerSession();

            if (callbackDeadline > 0 && Time.realtimeSinceStartupAsDouble >= callbackDeadline)
            {
                callbackDeadline = 0;
                // Still accept a late live result. Neither cached nor unknown can authorize
                // profile calls while the platform is recovering.
                ApplyResult(BlockiverseUserAgeCategoryState.Unknown(
                    BlockiverseUserAgeCategorySource.Error, "Meta age category request timed out."));
            }
        }

        void ApplyOfflineFallback()
        {
            if (BlockiverseUserAgeCategoryCache.TryLoad(out var cached))
                ApplyResult(cached);
            else
                ApplyResult(BlockiverseUserAgeCategoryState.Unknown(
                    BlockiverseUserAgeCategorySource.Offline,
                    "Meta user age category is unavailable while offline."));
        }

        void ApplyResult(BlockiverseUserAgeCategoryState state)
        {
            if (!state.HasKnownCategory &&
                BlockiverseUserAgeCategoryCache.TryLoad(out var cached))
            {
                current = cached;
            }
            else
            {
                current = state;
                BlockiverseUserAgeCategoryCache.Save(state);
            }

            Debug.Log(
                $"[MetaPlatform] Policy source {current.Source} at {Time.realtimeSinceStartupAsDouble:0.00}s.",
                this);
            Changed?.Invoke(current);
        }

#if UNITY_INCLUDE_TESTS
        public static void ResetForTests()
        {
            sessionOwner = null;
            current = BlockiverseUserAgeCategoryState.Unknown(
                BlockiverseUserAgeCategorySource.None,
                "Not requested.");
            Changed = null;
        }

        public static void SetCurrentForTests(BlockiverseUserAgeCategoryState state)
        {
            current = state;
            Changed?.Invoke(current);
        }
#endif
    }
}
