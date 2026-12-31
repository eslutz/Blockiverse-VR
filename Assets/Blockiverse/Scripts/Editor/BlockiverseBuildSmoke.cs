using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Blockiverse.Core;
using UnityEditor;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using QualitySettings = UnityEngine.QualitySettings;

namespace Blockiverse.Editor
{
    public enum AndroidApkTarget { Ordinary, Review, VoicePilot, Comparison }

    public static class BlockiverseBuildSmoke
    {
        const string BuildOutputArgument = "-blockiverseBuildOutput";
        const string CleanBuildArgument = "-blockiverseCleanBuild";
        const string BuildVersionNameArgument = "-blockiverseBuildVersionName";
        const string BuildVersionCodeArgument = "-blockiverseBuildVersionCode";
        const string SigningConfigPathArgument = "-blockiverseSigningConfigPath";
        const string DefaultBuildOutputPath = "Builds/Android/BlockiverseVR-development.apk";
        const string DefaultReviewBuildOutputPath = "Builds/Android/BlockiverseVR-review.apk";
        const string DefaultComparisonBuildOutputPath = "Builds/Android/BlockiverseVR-comparison.apk";
        internal const string ReviewSymbol = "BLOCKIVERSE_REVIEW_ROUTE";
        internal const string ComparisonSymbol = "BLOCKIVERSE_COMPARISON";
        const string DefaultReleaseBuildOutputPath = "Builds/Android/BlockiverseVR-release.apk";
        const string DefaultLinuxServerOutputPath = "Builds/LinuxServer/BlockiverseServer";
        const string BaseVersionFilePath = "ProjectSettings/BlockiverseVersion.txt";
        const string MetaAvatarSamplePresetDirectory = "Assets/Oculus/Avatar2_SampleAssets/SampleAssets/SampleAssets";
        const string MetaAvatarSamplePresetMarkerFile = ".blockiverse-no-sample-presets";

        [MenuItem("Blockiverse/Build/Build and Install Android APK")]
        public static void BuildAndInstallAndroid()
        {
            string outputPath = GetArgumentValue(BuildOutputArgument) ?? DefaultBuildOutputPath;
            VerifyOutputTarget(outputPath, AndroidApkTarget.Ordinary);
            string outputDirectory = Path.GetDirectoryName(outputPath);

            if (!string.IsNullOrEmpty(outputDirectory))
                Directory.CreateDirectory(outputDirectory);

            BlockiverseProjectBootstrapper.Run();
            using var playerSettings = PreservePlayerBuildSettings(BuildTarget.Android);
            ConfigureAndroidVersion(allowLocalDevelopmentDefaults: true, requireExplicitVersion: false);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { BlockiverseProject.BootScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development | BuildOptions.CompressWithLz4 | BuildOptions.AutoRunPlayer
            };

            BuildAddressablesContentOrThrow();

            using (PrepareOptionalMetaAvatarSamplePresets())
            {
                BuildReport report = AndroidShaderValidation.BuildPlayer(options);
                BuildSummary summary = report.summary;

                if (summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Android development build and install failed with {summary.result}. Errors: {summary.totalErrors}");
                }
                AndroidApkValidation.Verify(outputPath);
            }
        }

        [MenuItem("Blockiverse/Build/Development Android APK")]
        public static void BuildDevelopmentAndroid() => BuildDevelopmentApk(AndroidApkTarget.Ordinary);

        [MenuItem("Blockiverse/Build/Review Android APK")]
        public static void BuildReviewAndroid() => BuildDevelopmentApk(AndroidApkTarget.Review);

        [MenuItem("Blockiverse/Build/Comparison Android APK")]
        public static void BuildComparisonAndroid() => BuildDevelopmentApk(AndroidApkTarget.Comparison);

        internal static bool HasReviewRoute(AndroidApkTarget target) =>
            target is AndroidApkTarget.Review or AndroidApkTarget.Comparison;

        internal static string ReviewLabelFor(AndroidApkTarget target) => target switch
        {
            AndroidApkTarget.Review => "Blockiverse Review",
            AndroidApkTarget.Comparison => "Blockiverse Comparison",
            _ => throw new BuildFailedException("Expected an isolated review target.")
        };

        static AndroidApkTarget? developmentTarget;
        internal static AndroidApkTarget ActiveTarget => developmentTarget ?? AndroidApkTarget.Ordinary;

        internal static string PackageFor(AndroidApkTarget target) => target switch
        {
            AndroidApkTarget.Ordinary => BlockiverseProject.AndroidApplicationIdentifier,
            AndroidApkTarget.Review => BlockiverseProject.ReviewApplicationIdentifier,
            AndroidApkTarget.Comparison => BlockiverseProject.ComparisonApplicationIdentifier,
            AndroidApkTarget.VoicePilot => NpcPilotBuild.Package,
            _ => throw new BuildFailedException("Unknown Android application target.")
        };

        public static void VerifyOutputTarget(string path, AndroidApkTarget target)
        {
            bool review = path.EndsWith("-review.apk", StringComparison.OrdinalIgnoreCase);
            bool comparison = path.EndsWith("-comparison.apk", StringComparison.OrdinalIgnoreCase);
            bool pilot = path.EndsWith("-private.apk", StringComparison.OrdinalIgnoreCase);
            if (review != (target == AndroidApkTarget.Review) || comparison != (target == AndroidApkTarget.Comparison)
                || pilot != (target == AndroidApkTarget.VoicePilot))
                throw new BuildFailedException("Keep comparison, review, private and ordinary APK outputs separate.");
        }

        // The local build scripts own this Editor process. A plain -quit skips the
        // beforeAssemblyReload cleanup registered by packages such as Unity Netcode.
        // Only request the reload after the build, validation and settings restoration
        // have all succeeded. Other callers, including release CI, own their own exit.
        const string ExitAfterReload = "-blockiverseExitAfterReload";
        const string PendingBuildExit = "Blockiverse.Editor.PendingBuildExit";

        static void RunLocalBuild(Action build)
        {
            build();
            if (!UnityEngine.Application.isBatchMode ||
                !Array.Exists(Environment.GetCommandLineArgs(), arg => arg == ExitAfterReload)) return;

            SessionState.SetBool(PendingBuildExit, true);
            double deadline = EditorApplication.timeSinceStartup + 60;
            EditorApplication.update += CheckReload;
            EditorUtility.RequestScriptReload();

            void CheckReload()
            {
                if (EditorApplication.timeSinceStartup < deadline) return;
                EditorApplication.update -= CheckReload;
                SessionState.EraseBool(PendingBuildExit);
                UnityEngine.Debug.LogError("Timed out waiting for the post-build assembly reload.");
                EditorApplication.Exit(1);
            }
        }

        [UnityEditor.Callbacks.DidReloadScripts]
        static void FinishLocalBuild()
        {
            if (!UnityEngine.Application.isBatchMode || !SessionState.GetBool(PendingBuildExit, false)) return;
            SessionState.EraseBool(PendingBuildExit);
            EditorApplication.delayCall += () =>
            {
                UnityEngine.Debug.Log("Post-build assembly reload completed.");
                EditorApplication.Exit(EditorUtility.scriptCompilationFailed ? 1 : 0);
            };
        }

        internal static void BuildDevelopmentApk(AndroidApkTarget target) =>
            RunLocalBuild(() => BuildDevelopmentPlayer(target));

        // The route's runtime resolution switch runs after OpenXR has already prepared frames.
        // Isolate startup in a Review player without changing the generated production settings.
        public static IDisposable ConfigureReviewViewport(AndroidApkTarget target, bool fixedViewport)
        {
            if (!fixedViewport) return DisposableAction.None;
            if (!HasReviewRoute(target))
                throw new BuildFailedException("Fixed startup resolution is only available in the isolated Review player.");

            var settings = UnityEngine.XR.OpenXR.OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            var feature = settings?.GetFeature<UnityEngine.XR.OpenXR.Features.AutomaticDynamicResolutionFeature>();
            if (feature == null || !feature.enabled)
                throw new BuildFailedException("The generated automatic viewport feature is missing or disabled.");

            feature.enabled = false;
            EditorUtility.SetDirty(feature);
            UnityEngine.Debug.Log("Review diagnostic: fixed viewport from OpenXR initialization.");
            return new DisposableAction(() =>
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
                AssetDatabase.SaveAssetIfDirty(feature);
            });
        }

        static void BuildDevelopmentPlayer(AndroidApkTarget target)
        {
            if (developmentTarget.HasValue) throw new BuildFailedException("Nested Android development build.");
            string outputPath = GetArgumentValue(BuildOutputArgument) ?? (target switch
            {
                AndroidApkTarget.Review => DefaultReviewBuildOutputPath,
                AndroidApkTarget.Comparison => DefaultComparisonBuildOutputPath,
                _ => DefaultBuildOutputPath
            });
            VerifyOutputTarget(outputPath, target);
            string outputDirectory = Path.GetDirectoryName(outputPath);

            if (!string.IsNullOrEmpty(outputDirectory))
                Directory.CreateDirectory(outputDirectory);

            BlockiverseProjectBootstrapper.Run();
            using var playerSettings = PreservePlayerBuildSettings(BuildTarget.Android);
            using var resetTarget = new DisposableAction(() => developmentTarget = null);
            developmentTarget = target;
            using var viewport = ConfigureReviewViewport(target, Array.Exists(Environment.GetCommandLineArgs(),
                arg => arg == "-blockiverseReviewFixedViewport"));
            ConfigureAndroidVersion(allowLocalDevelopmentDefaults: true, requireExplicitVersion: false);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, PackageFor(target));
            if (target == AndroidApkTarget.VoicePilot)
                PlayerSettings.productName = "Blockiverse Voice Pilot";
            if (HasReviewRoute(target))
            {
                PlayerSettings.productName = ReviewLabelFor(target);
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.enableFrameTimingStats = true;
            }

            var options = new BuildPlayerOptions
            {
                scenes = new[] { BlockiverseProject.BootScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.Development | BuildOptions.CompressWithLz4,
                extraScriptingDefines = target switch
                {
                    AndroidApkTarget.VoicePilot => new[] { NpcPilotBuild.Symbol },
                    AndroidApkTarget.Review => new[] { ReviewSymbol },
                    AndroidApkTarget.Comparison => new[] { ReviewSymbol, ComparisonSymbol },
                    _ => Array.Empty<string>()
                }
            };
            if (Array.Exists(Environment.GetCommandLineArgs(), value =>
                    string.Equals(value, CleanBuildArgument, StringComparison.OrdinalIgnoreCase)))
                options.options |= BuildOptions.CleanBuildCache;

            BuildAddressablesContentOrThrow();

            using (PrepareOptionalMetaAvatarSamplePresets())
            {
                BuildReport report = AndroidShaderValidation.BuildPlayer(options);
                BuildSummary summary = report.summary;

                if (summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Android development build failed with {summary.result}. Errors: {summary.totalErrors}");
                }
                AndroidApkValidation.Verify(outputPath, target);
                ReportBuildResults(summary);
            }
        }

        // The release version labels the artifact. It never enables a private dialogue route.
        public static void BuildReleaseAndroid()
        {
            string outputPath = GetArgumentValue(BuildOutputArgument) ?? DefaultReleaseBuildOutputPath;
            VerifyOutputTarget(outputPath, AndroidApkTarget.Ordinary);
            string outputDirectory = Path.GetDirectoryName(outputPath);

            if (!string.IsNullOrEmpty(outputDirectory))
                Directory.CreateDirectory(outputDirectory);

            BlockiverseProjectBootstrapper.Run();
            using var playerSettings = PreservePlayerBuildSettings(BuildTarget.Android);
            using var signing = UseAndroidReleaseSigning(GetArgumentValue(SigningConfigPathArgument));
            ConfigureAndroidVersion(allowLocalDevelopmentDefaults: false, requireExplicitVersion: true);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { BlockiverseProject.BootScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };

            BuildAddressablesContentOrThrow();

            using (PrepareOptionalMetaAvatarSamplePresets())
            {
                BuildReport report = AndroidShaderValidation.BuildPlayer(options);
                BuildSummary summary = report.summary;

                if (summary.result != BuildResult.Succeeded)
                {
                    throw new InvalidOperationException(
                        $"Android release build failed with {summary.result}. Errors: {summary.totalErrors}");
                }
                AndroidApkValidation.Verify(outputPath);
                ReportBuildResults(summary);
            }
        }

        // Custom build methods replace GameCI's default reporter. Emit its structured
        // summary after verification so the CLI can enforce the real error count.
        static void ReportBuildResults(BuildSummary summary)
        {
            UnityEngine.Debug.Log($"# Build results #\nWarnings: {summary.totalWarnings}\n" +
                $"Errors: {summary.totalErrors}\nSize: {summary.totalSize} bytes");
        }

        // Builds the Linux x86-64 dedicated server. Distributed as an archive and as the
        // container image, both cut from this one artifact so the two cannot drift.
        //
        // Deliberately calls RunServer(), not Run(): Run() calls ConfigureAndroidPlayer, which
        // switches the active build target to Android and would churn the Library mid-build.
        public static void BuildLinuxServer() => RunLocalBuild(BuildLinuxServerPlayer);

        // Even a headless build serializes the default pipeline and quality overrides.
        // The Android renderer includes WorldUiRenderObjects from the client-only UI assembly.
        public static IDisposable SuspendServerRendering()
        {
            var pipelines = new UnityEngine.Object[QualitySettings.names.Length + 1];
            pipelines[0] = GraphicsSettings.defaultRenderPipeline;
            QualitySettings.ForEach((index, _) => pipelines[index + 1] = QualitySettings.renderPipeline);
            var ids = new GlobalObjectId[pipelines.Length];
            GlobalObjectId.GetGlobalObjectIdsSlow(pipelines, ids);
            var restore = new DisposableAction(() =>
            {
                // Unity can unload unused assets when it switches to the build scene.
                GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, pipelines);
                GraphicsSettings.defaultRenderPipeline = (RenderPipelineAsset)pipelines[0];
                QualitySettings.ForEach((index, _) =>
                    QualitySettings.renderPipeline = (RenderPipelineAsset)pipelines[index + 1]);
            });
            try
            {
                QualitySettings.ForEach(() => QualitySettings.renderPipeline = null);
                GraphicsSettings.defaultRenderPipeline = null;
                return restore;
            }
            catch
            {
                restore.Dispose();
                throw;
            }
        }

        static void BuildLinuxServerPlayer()
        {
            string outputPath = GetArgumentValue(BuildOutputArgument) ?? DefaultLinuxServerOutputPath;
            string outputDirectory = Path.GetDirectoryName(outputPath);

            if (!string.IsNullOrEmpty(outputDirectory))
                Directory.CreateDirectory(outputDirectory);

            BlockiverseProjectBootstrapper.RunServer();
            using var playerSettings = PreservePlayerBuildSettings(BuildTarget.StandaloneLinux64);
            ConfigureServerVersion();
            using var rendering = SuspendServerRendering();

            StandaloneBuildSubtarget previousSubtarget = EditorUserBuildSettings.standaloneBuildSubtarget;
            // The simulator and headless Linux share Standalone settings. Leaving the
            // OpenXR loader active embeds client features and starts XR without a display.
            var settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            XRManagerSettings xr = settings != null ? settings.Manager : null;
            var loaders = xr != null ? new List<XRLoader>(xr.activeLoaders) : null;

            try
            {
                EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Server;
                if (loaders?.Count > 0 && !xr.TrySetLoaders(new List<XRLoader>()))
                    throw new BuildFailedException("Could not suspend Standalone XR for the headless server.");

                var options = new BuildPlayerOptions
                {
                    scenes = new[] { BlockiverseProject.ServerScenePath },
                    locationPathName = outputPath,
                    target = BuildTarget.StandaloneLinux64,
                    targetGroup = BuildTargetGroup.Standalone,
                    subtarget = (int)StandaloneBuildSubtarget.Server,
                    options = BuildOptions.None
                };

                using (PrepareOptionalMetaAvatarSamplePresets())
                {
                    BuildReport report = BuildPipeline.BuildPlayer(options);
                    BuildSummary summary = report.summary;

                    if (summary.result != BuildResult.Succeeded)
                    {
                        throw new InvalidOperationException(
                            $"Linux dedicated server build failed with {summary.result}. Errors: {summary.totalErrors}");
                    }

                    StripServerClientData(outputPath);
                    ReportBuildResults(summary);
                }
            }
            finally
            {
                EditorUserBuildSettings.standaloneBuildSubtarget = previousSubtarget;
                if (loaders?.Count > 0 && !xr.TrySetLoaders(loaders))
                    throw new BuildFailedException("Could not restore Standalone XR loaders after the server build.");
            }
        }

        // The avatars package stages PC presets even on a headless Linux build. The server
        // synchronizes poses and inventory IDs without creating any client avatar entities.
        // Remove only the known generated copies in the successful player output. The source
        // StreamingAssets, client Addressables and server EntityScenes stay untouched.
        static void StripServerClientData(string outputPath)
        {
            string data = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath)),
                Path.GetFileNameWithoutExtension(outputPath) + "_Data");
            // App UI left with Unity Behavior. Fail if a new dependency brings it back,
            // and drop its desktop library if one is staged anyway.
            if (File.Exists(Path.Combine(data, "Managed", "Unity.AppUI.dll")))
                throw new BuildFailedException("The headless server must not initialize Unity App UI.");
            string desktopUi = Path.Combine(data, "Plugins", "x86_64", "libAppUINativePlugin.so");
            if (File.Exists(desktopUi))
                File.Delete(desktopUi);

            string streaming = Path.Combine(data, "StreamingAssets");
            foreach (string path in new[]
            {
                "SampleAssets/PresetAvatars_Rift.zip",
                "SampleAssets/PresetAvatars_Rift_Light.zip",
                "Oculus/OvrAvatar2Assets.zip",
                "BehaviorAssets/avatarAnimation.behavior.zip",
                "BehaviorAssets/blendedAnimation.behavior.zip",
                "BehaviorAssets/blendedTrackingAnchoredAnimation.behavior.zip"
            })
            {
                string copy = Path.Combine(streaming, path);
                if (File.Exists(copy))
                    File.Delete(copy);
            }
        }

        // Phase 7: the "UI" String Table Collection ships through Addressables, and nothing
        // builds its content automatically -- the player-build-time Addressables setting is a
        // global editor preference, not something this project's build methods can rely on.
        // Skipping this call ships an APK with no catalog to load, so every localized string
        // falls back to its raw key (e.g. "ui.title.paused"). Called explicitly, every time,
        // before BuildPipeline.BuildPlayer on any target that carries Blockiverse.UI.
        static void BuildAddressablesContentOrThrow()
        {
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);

            if (!string.IsNullOrEmpty(result.Error))
            {
                throw new InvalidOperationException(
                    $"Addressables content build failed, so the player would ship without the localization catalog: {result.Error}");
            }

            BlockiverseLog.Info(
                BlockiverseLogCategory.Bootstrap,
                $"Addressables content build succeeded: {result.LocationCount} locations in {result.Duration:0.00}s.");
        }

        // A server must advertise exactly the same application version as its clients.
        static void ConfigureServerVersion()
        {
            string versionName = GetArgumentValue(BuildVersionNameArgument) ??
                                 Environment.GetEnvironmentVariable("BLOCKIVERSE_SERVER_VERSION");

            if (string.IsNullOrWhiteSpace(versionName))
                versionName = ReadBaseVersion();

            if (string.IsNullOrWhiteSpace(versionName))
            {
                throw new InvalidOperationException(
                    "The dedicated server needs an explicit version: it must match the clients it serves, " +
                    $"or every join is refused. Pass {BuildVersionNameArgument} or set BLOCKIVERSE_SERVER_VERSION.");
            }

            PlayerSettings.bundleVersion = versionName;
        }

        // Netcode and Localization add temporary preload entries during export. Package
        // callbacks can clear the settings dirty flag after cleanup, leaving the file
        // on disk pointing to a deleted script-order asset. Restore after all callbacks
        // (including failed builds) and reacquire assets by ID across scene reloads.
        public static IDisposable PreservePlayerBuildSettings(BuildTarget target)
        {
            var preloads = PlayerSettings.GetPreloadedAssets();
            var ids = new GlobalObjectId[preloads.Length];
            GlobalObjectId.GetGlobalObjectIdsSlow(preloads, ids);
            string product = PlayerSettings.productName;
            bool timings = PlayerSettings.enableFrameTimingStats;
            string androidId = target == BuildTarget.Android ? PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) : null;
            string version = PlayerSettings.bundleVersion;
            int androidCode = target == BuildTarget.Android ? PlayerSettings.Android.bundleVersionCode : 0;
            bool customKey = target == BuildTarget.Android && PlayerSettings.Android.useCustomKeystore;

            return new DisposableAction(() =>
            {
                if (target == BuildTarget.Android && PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != androidId)
                    PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, androidId);
                if (PlayerSettings.productName != product)
                    PlayerSettings.productName = product;
                if (PlayerSettings.enableFrameTimingStats != timings)
                    PlayerSettings.enableFrameTimingStats = timings;
                if (PlayerSettings.bundleVersion != version)
                    PlayerSettings.bundleVersion = version;
                if (target == BuildTarget.Android && PlayerSettings.Android.bundleVersionCode != androidCode)
                    PlayerSettings.Android.bundleVersionCode = androidCode;
                if (target == BuildTarget.Android && PlayerSettings.Android.useCustomKeystore != customKey)
                    PlayerSettings.Android.useCustomKeystore = customKey;

                var restored = new UnityEngine.Object[ids.Length];
                GlobalObjectId.GlobalObjectIdentifiersToObjectsSlow(ids, restored);
                PlayerSettings.SetPreloadedAssets(restored);
            });
        }

        static IDisposable PrepareOptionalMetaAvatarSamplePresets()
        {
            if (DirectoryHasFiles(MetaAvatarSamplePresetDirectory))
                return DisposableAction.None;

            if (ProjectEnablesMetaAvatarFallbackPresets())
            {
                throw new InvalidOperationException(
                    "Meta Avatar fallback presets are enabled, but packaged sample preset assets are missing. " +
                    "Either disable loadFallbackPreset on Blockiverse avatar prefabs or intentionally add the packaged Quest preset assets.");
            }

            Directory.CreateDirectory(MetaAvatarSamplePresetDirectory);
            string markerPath = Path.Combine(MetaAvatarSamplePresetDirectory, MetaAvatarSamplePresetMarkerFile);
            File.WriteAllText(markerPath,
                "Blockiverse does not ship Meta Avatars sample preset zips. " +
                "This marker only prevents the Meta SDK sample-assets build hook from requiring unused local sample assets.\n");

            return new DisposableAction(() => CleanupOptionalMetaAvatarSamplePresetMarker(markerPath));
        }

        internal static bool ProjectEnablesMetaAvatarFallbackPresets()
        {
            foreach (string assetPath in EnumerateUnityTextAssets("Assets/Blockiverse"))
            {
                foreach (string line in File.ReadLines(assetPath))
                {
                    if (line.Trim() == "loadFallbackPreset: 1")
                        return true;
                }
            }

            return false;
        }

        static IEnumerable<string> EnumerateUnityTextAssets(string directory)
        {
            if (!Directory.Exists(directory))
                yield break;

            foreach (string path in Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories))
            {
                string extension = Path.GetExtension(path);
                if (extension == ".asset" || extension == ".prefab" || extension == ".unity")
                    yield return path;
            }
        }

        static bool DirectoryHasFiles(string directory)
        {
            if (!Directory.Exists(directory))
                return false;

            using (IEnumerator<string> enumerator = Directory.EnumerateFiles(directory).GetEnumerator())
                return enumerator.MoveNext();
        }

        static void CleanupOptionalMetaAvatarSamplePresetMarker(string markerPath)
        {
            DeleteFileIfExists(markerPath);
            DeleteFileIfExists(markerPath + ".meta");
            CleanupEmptyDirectoryTree(MetaAvatarSamplePresetDirectory, "Assets");
        }

        static void CleanupEmptyDirectoryTree(string directory, string stopDirectory)
        {
            string currentDirectory = Path.GetFullPath(directory);
            string fullStopDirectory = Path.GetFullPath(stopDirectory);

            while (!string.Equals(currentDirectory, fullStopDirectory, StringComparison.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(currentDirectory) || !DirectoryIsEmpty(currentDirectory))
                    return;

                Directory.Delete(currentDirectory);
                DeleteFileIfExists(currentDirectory + ".meta");

                string parentDirectory = Path.GetDirectoryName(currentDirectory);
                if (string.IsNullOrEmpty(parentDirectory))
                    return;

                currentDirectory = parentDirectory;
            }
        }

        static bool DirectoryIsEmpty(string directory)
        {
            using (IEnumerator<string> enumerator = Directory.EnumerateFileSystemEntries(directory).GetEnumerator())
                return !enumerator.MoveNext();
        }

        static void DeleteFileIfExists(string path)
        {
            if (File.Exists(path))
                File.Delete(path);
        }

        public static IDisposable UseAndroidReleaseSigning(string configPath)
        {
            Dictionary<string, string> signingConfig = ReadSigningConfig(configPath);
            string keystorePath = RequireValue(signingConfig, "ANDROID_KEYSTORE_PATH");
            string keystorePassword = RequireValue(signingConfig, "ANDROID_KEYSTORE_PASSWORD");
            string keyAlias = RequireValue(signingConfig, "ANDROID_KEY_ALIAS");
            string keyPassword = RequireValue(signingConfig, "ANDROID_KEY_PASSWORD");

            if (!File.Exists(keystorePath))
                throw new FileNotFoundException($"Android keystore was not found: {keystorePath}", keystorePath);

            // Only the release export may use this key. A failed property assignment can
            // already have changed the store, so guard setup as well as the build.
            bool custom = PlayerSettings.Android.useCustomKeystore;
            // keystoreName returns a display path. It loses the distinction between
            // project-relative and dedicated locations and rewrites an empty location.
            const string pathField = "AndroidKeystoreName";
            const string assetPath = "ProjectSettings/ProjectSettings.asset";
            string store;
            using (var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(assetPath)))
            {
                store = settings.FindProperty(pathField)?.stringValue
                    ?? throw new InvalidOperationException("Cannot preserve the current Android keystore location.");
            }
            string storePass = PlayerSettings.Android.keystorePass;
            string alias = PlayerSettings.Android.keyaliasName;
            string aliasPass = PlayerSettings.Android.keyaliasPass;
            var restore = new DisposableAction(() =>
            {
                using var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(assetPath));
                settings.FindProperty(pathField).stringValue = store;
                settings.ApplyModifiedPropertiesWithoutUndo();
                PlayerSettings.Android.keystorePass = storePass;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keyaliasPass = aliasPass;
                PlayerSettings.Android.useCustomKeystore = custom;
            });

            try
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystorePath;
                PlayerSettings.Android.keystorePass = keystorePassword;
                PlayerSettings.Android.keyaliasName = keyAlias;
                PlayerSettings.Android.keyaliasPass = keyPassword;
                return restore;
            }
            catch
            {
                restore.Dispose();
                throw;
            }
        }

        static void ConfigureAndroidVersion(bool allowLocalDevelopmentDefaults, bool requireExplicitVersion)
        {
            // The launcher module generates its own app_name. It takes precedence
            // over the library resources. Restore this with the version on exit.
            PlayerSettings.productName = BlockiverseProject.DisplayName;
            string versionName = GetArgumentValue(BuildVersionNameArgument)
                ?? Environment.GetEnvironmentVariable("UNITY_ANDROID_VERSION_NAME");
            string versionCode = GetArgumentValue(BuildVersionCodeArgument)
                ?? Environment.GetEnvironmentVariable("UNITY_ANDROID_VERSION_CODE");

            // A local development build with no explicit version writes NOTHING. It keeps whatever
            // ProjectSettings already carries (ADR 0005's local-development row).
            //
            // Stamping a timestamp here was wrong twice over. It rewrote ProjectSettings.asset on
            // every build, so a tracked file churned constantly and real churn -- the URP
            // m_RuntimeSettings deletion that must never be committed -- had to be spotted among
            // that noise. And because BlockiverseNetworkSession refuses a join when the peer's
            // Application.version differs, two dev APKs built minutes apart could not connect to
            // each other, which is precisely the local LAN case a dev build exists to test.
            //
            // Releases are unaffected: CI passes explicit values, and requireExplicitVersion still
            // fails a release build that does not.
            if (allowLocalDevelopmentDefaults &&
                string.IsNullOrWhiteSpace(versionName) &&
                string.IsNullOrWhiteSpace(versionCode))
            {
                return;
            }

            if (requireExplicitVersion && (string.IsNullOrWhiteSpace(versionName) || string.IsNullOrWhiteSpace(versionCode)))
            {
                throw new InvalidOperationException(
                    "Android release builds must pass -blockiverseBuildVersionName and -blockiverseBuildVersionCode " +
                    "or set UNITY_ANDROID_VERSION_NAME and UNITY_ANDROID_VERSION_CODE.");
            }

            ApplyAndroidVersion(versionName, versionCode);
        }

        static void ApplyAndroidVersion(string versionName, string versionCode)
        {
            if (!string.IsNullOrWhiteSpace(versionName))
                PlayerSettings.bundleVersion = versionName.Trim();

            if (string.IsNullOrWhiteSpace(versionCode))
                return;

            if (!int.TryParse(versionCode.Trim(), out int parsedVersionCode) || parsedVersionCode < 1)
                throw new InvalidOperationException($"Android versionCode must be a positive integer: {versionCode}");

            PlayerSettings.Android.bundleVersionCode = parsedVersionCode;
        }

        static string ReadBaseVersion()
        {
            if (!File.Exists(BaseVersionFilePath))
                throw new FileNotFoundException($"Blockiverse base version file was not found: {BaseVersionFilePath}", BaseVersionFilePath);

            string baseVersion = File.ReadAllText(BaseVersionFilePath).Trim();
            if (!IsBaseSemVer(baseVersion))
                throw new InvalidOperationException($"{BaseVersionFilePath} must contain MAJOR.MINOR.PATCH without a leading v.");

            return baseVersion;
        }

        static bool IsBaseSemVer(string value)
        {
            string[] parts = value.Split('.');
            if (parts.Length != 3)
                return false;

            foreach (string part in parts)
            {
                if (part.Length == 0 || !int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                    return false;
            }

            return true;
        }

        static Dictionary<string, string> ReadSigningConfig(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath))
                return null;

            if (!File.Exists(configPath))
                throw new FileNotFoundException($"Android signing config was not found: {configPath}", configPath);

            var values = new Dictionary<string, string>(StringComparer.Ordinal);

            int lineNumber = 0;
            foreach (string line in File.ReadLines(configPath))
            {
                lineNumber++;
                if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#", StringComparison.Ordinal))
                    continue;

                int separatorIndex = line.IndexOf('=');
                // Preserve '=' characters in passwords. Never log a malformed key or value.
                if (separatorIndex < 1 ||
                    !values.TryAdd(line.Substring(0, separatorIndex), line.Substring(separatorIndex + 1)))
                    throw new InvalidOperationException($"Invalid or duplicate Android signing setting on line {lineNumber}.");
            }

            return values;
        }

        static string RequireValue(Dictionary<string, string> configValues, string environmentVariableName)
        {
            // An explicit signing file must be complete. Mixing a partial file with a
            // different release environment could select the wrong key.
            string value;
            if (configValues == null)
                value = Environment.GetEnvironmentVariable(environmentVariableName);
            else
                configValues.TryGetValue(environmentVariableName, out value);
            if (!string.IsNullOrWhiteSpace(value))
                return value;

            throw new InvalidOperationException(
                $"{environmentVariableName} must be set for Android release signing.");
        }

        static string GetArgumentValue(string argumentName)
        {
            string[] args = Environment.GetCommandLineArgs();

            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == argumentName)
                    return args[i + 1];
            }

            return null;
        }

        sealed class DisposableAction : IDisposable
        {
            public static readonly IDisposable None = new DisposableAction(null);

            readonly Action action;
            bool disposed;

            public DisposableAction(Action action)
            {
                this.action = action;
            }

            public void Dispose()
            {
                if (disposed)
                    return;

                disposed = true;
                action?.Invoke();
            }
        }
    }
}
