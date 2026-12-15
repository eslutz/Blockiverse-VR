/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Text.RegularExpressions;
using System.Xml;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Editor.Rules
{
    [InitializeOnLoad]
    internal static class AndroidCompatibility
    {
        static AndroidCompatibility()
        {
            // [Optional] Sync Android Manifest
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Optional,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                isDone: (targetGroup) => !OVRManifestPreprocessor.IsManifestOutdated(out _),
                message: "Your current settings do not match the Android Manifest file",
                fix: _ => OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(false),
                fixMessage: $"Creates or Updates the Android Manifest file to match the current settings",
                tags: OVRProjectSetup.TaskTags.HeavyProcessing
            );

            // [Required] Android minimum level API
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                isDone: _ => PlayerSettings.Android.minSdkVersion >= MinimumAPILevel,
                message: $"Minimum Android API Level must be at least {MinimumAPILevelName}",
                fix: _ => PlayerSettings.Android.minSdkVersion = MinimumAPILevel,
                fixMessage: $"PlayerSettings.Android.minSdkVersion = {MinimumAPILevel}"
            );

            const AndroidSdkVersions targetAPILevel = (AndroidSdkVersions)34;

            // [Recommended] Android target level API
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                conditionalValidity: _ => Enum.IsDefined(typeof(AndroidSdkVersions), "AndroidApiLevel34"),
                isDone: _ => PlayerSettings.Android.targetSdkVersion == targetAPILevel,
                message: $"Target API must be set to {ComputeTargetAPILevelNumericalName(targetAPILevel)} to upload to the Meta Quest Store.",
                fix: _ => PlayerSettings.Android.targetSdkVersion = targetAPILevel,
                fixMessage: $"PlayerSettings.Android.targetSdkVersion = {ComputeTargetAPILevelNumericalName(targetAPILevel)}"
            );

            // [Required] Install Location
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                isDone: _ =>
                    PlayerSettings.Android.preferredInstallLocation == AndroidPreferredInstallLocation.Auto,
                message: "Install Location should be set to \"Automatic\"",
                fix: _ =>
                    PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto,
                fixMessage: "PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto"
            );

            // [Required] : IL2CPP when ARM64, [Recommended] : IL2CPP
            OVRProjectSetup.AddTask(
                conditionalLevel: _ =>
                    IsTargetingARM64 ? OVRProjectSetup.TaskLevel.Required : OVRProjectSetup.TaskLevel.Recommended,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                isDone: buildTargetGroup =>
#pragma warning disable CS0618 // Type or member is obsolete
                    PlayerSettings.GetScriptingBackend(buildTargetGroup) == ScriptingImplementation.IL2CPP,
#pragma warning restore CS0618 // Type or member is obsolete
                conditionalMessage: _ =>
                    IsTargetingARM64
                        ? "Building the ARM64 architecture requires using IL2CPP as the scripting backend"
                        : "Using IL2CPP as the scripting backend is recommended",
                fix: buildTargetGroup =>
#pragma warning disable CS0618 // Type or member is obsolete
                    PlayerSettings.SetScriptingBackend(buildTargetGroup, ScriptingImplementation.IL2CPP),
#pragma warning restore CS0618 // Type or member is obsolete
                fixMessage: "PlayerSettings.SetScriptingBackend(buildTargetGroup, ScriptingImplementation.IL2CPP)"
            );

            // [Required] Use ARM64 target architecture
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                isDone: _ => IsTargetingARM64,
                message: "Use ARM64 as target architecture",
                fix: SetARM64Target,
                fixMessage: "PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64"
            );

            // [Required] Check that Android TV Compatibility is disabled
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                isDone: _ => !PlayerSettings.Android.androidTVCompatibility,
                message: "Apps with Android TV Compatibility enabled are not accepted by the Oculus Store",
                fix: _ => PlayerSettings.Android.androidTVCompatibility = false,
                fixMessage: "PlayerSettings.Android.androidTVCompatibility = false"
            );

#if UNITY_2023_2_OR_NEWER
            // [Required] Force using GameActivity on Unity 2023.2+ (reference: T169740072)
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Required,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                conditionalValidity: _ => !HasAnrProneGameActivity(Application.unityVersion),
                isDone: _ => PlayerSettings.Android.applicationEntry == AndroidApplicationEntry.GameActivity &&
                             ManifestDeclaresGameActivity(),
                message: "Always specify single \"GameActivity\" application entry on Unity 2023.2+",
                fix: _ =>
                    PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity,
                fixMessage: "PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.GameActivity",
                tags: OVRProjectSetup.TaskTags.RegenerateAndroidManifest | OVRProjectSetup.TaskTags.HeavyProcessing
            );

            var gameActivityAnrFixedVersions =
                string.Join(", ", Array.ConvertAll(GameActivityAnrFixedVersions, entry => entry.Version));

            // [Recommended] Move off GameActivity on the Unity versions that regress ANRs (reference: T287340711)
            OVRProjectSetup.AddTask(
                level: OVRProjectSetup.TaskLevel.Recommended,
                group: OVRProjectSetup.TaskGroup.Compatibility,
                platform: BuildTargetGroup.Android,
                conditionalValidity: _ => HasAnrProneGameActivity(Application.unityVersion),
                isDone: _ => (PlayerSettings.Android.applicationEntry & AndroidApplicationEntry.GameActivity) == 0 &&
                             !ManifestDeclaresGameActivity(),
                message: "The \"GameActivity\" application entry causes a significant increase in ANRs on this Unity "
                         + $"version. Either upgrade the Editor to {gameActivityAnrFixedVersions} or a later release "
                         + "of one of those streams, or switch the application entry back to \"Activity\", which may "
                         + "have performance consequences",
                fix: _ =>
                    PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity,
                fixMessage: "PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity",
                tags: OVRProjectSetup.TaskTags.RegenerateAndroidManifest | OVRProjectSetup.TaskTags.HeavyProcessing
            );
#endif
        }

#if UNITY_2023_2_OR_NEWER
        private static bool ManifestDeclaresGameActivity()
        {
            var xmlDoc = OVRManifestPreprocessor.GetAndroidManifestXmlDocument();

            var element = (XmlElement)xmlDoc?.SelectSingleNode("/manifest");
            if (element == null)
            {
                return false;
            }

            // Get android namespace URI from the manifest
            var androidNamespaceUri = element.GetAttribute("xmlns:android");
            if (string.IsNullOrEmpty(androidNamespaceUri))
            {
                return false;
            }

            var activityNode = xmlDoc.SelectSingleNode("/manifest/application/activity") as XmlElement;
            if (activityNode == null)
            {
                return false;
            }

            var activityName = activityNode.GetAttribute("name", androidNamespaceUri);
            return activityName == OVRManifestPreprocessor.GameActivityClassName;
        }
#endif

        // First release of each Unity 6000 stream shipping a GameActivity that no longer regresses ANRs.
        // The retired 6000.1 and 6000.2 streams never received the fix, hence their absence here.
        internal static readonly (int Minor, string Version)[] GameActivityAnrFixedVersions =
        {
            (0, "6000.0.76f1"),
            (3, "6000.3.13f1"),
            (4, "6000.4.2f1"),
            (5, "6000.5.0b2"),
            (6, "6000.6.0a2"),
        };

        private const int GameActivityAnrMajorVersion = 6000;

        // Deliberately not anchored at the end: Application.unityVersion carries trailing suffixes on some
        // builds (Unity China appends "c<n>", as in 6000.0.76f1c1, and custom internal Editors append their
        // own text). Those Editors still ship the ANR-prone GameActivity, so they have to classify like the
        // release they branch from instead of failing to parse, which would report them as unaffected. The
        // greedy digit groups make the leading numeric core unambiguous, so a suffix cannot shift it.
        private static readonly Regex UnityVersionRegex = new Regex(@"^(\d+)\.(\d+)\.(\d+)(?:([abfp])(\d+))?");

        // Release types in ascending order, so that alpha < beta < final < patch for an otherwise equal
        // version. A version without a release type is treated as a final release.
        private const string UnityReleaseTypes = "abfp";
        private static readonly int UnityFinalReleaseType = UnityReleaseTypes.IndexOf('f');

        internal static bool HasAnrProneGameActivity(string unityVersion)
        {
            // Unity 6000 is the only major bundling the ANR-prone GameActivity: earlier majors predate it
            // and later ones branch off a fixed 6000 stream.
            if (!TryParseUnityVersion(unityVersion, out var version) ||
                version[0] != GameActivityAnrMajorVersion)
            {
                return false;
            }

            var minor = version[1];
            var newestFixedMinor = int.MinValue;
            foreach (var entry in GameActivityAnrFixedVersions)
            {
                if (entry.Minor == minor)
                {
                    return TryParseUnityVersion(entry.Version, out var fixedVersion) &&
                           CompareUnityVersions(version, fixedVersion) < 0;
                }

                // Taken as a maximum rather than off the last entry, so that reordering the table or adding a
                // stream in a non-terminal position cannot silently reclassify the unlisted minors.
                if (entry.Minor > newestFixedMinor)
                {
                    newestFixedMinor = entry.Minor;
                }
            }

            // Streams with no fixed release listed above are affected, while streams newer than every listed
            // one are branched off a fixed release.
            return minor < newestFixedMinor;
        }

        // Splits a Unity version such as 6000.0.76f1 into its components in comparison order: major, minor,
        // patch, release type and release build.
        private static bool TryParseUnityVersion(string unityVersion, out int[] components)
        {
            components = null;

            var match = UnityVersionRegex.Match(unityVersion ?? string.Empty);
            if (!match.Success ||
                !int.TryParse(match.Groups[1].Value, out var major) ||
                !int.TryParse(match.Groups[2].Value, out var minor) ||
                !int.TryParse(match.Groups[3].Value, out var patch))
            {
                return false;
            }

            var releaseType = match.Groups[4].Success
                ? UnityReleaseTypes.IndexOf(match.Groups[4].Value[0])
                : UnityFinalReleaseType;
            int.TryParse(match.Groups[5].Value, out var releaseBuild);

            components = new[] { major, minor, patch, releaseType, releaseBuild };
            return true;
        }

        private static int CompareUnityVersions(int[] left, int[] right)
        {
            for (var i = 0; i < left.Length; i++)
            {
                var comparison = left[i].CompareTo(right[i]);
                if (comparison != 0)
                {
                    return comparison;
                }
            }

            return 0;
        }

        private static AndroidSdkVersions MinimumAPILevel
            => Enum.TryParse("AndroidApiLevel32", out AndroidSdkVersions androidSdkVersion)
                ? androidSdkVersion
                : AndroidSdkVersions.AndroidApiLevel29;

        private static string MinimumAPILevelName => ComputeTargetAPILevelNumericalName(MinimumAPILevel);

        private static string ComputeTargetAPILevelNumericalName(AndroidSdkVersions version)
            => version == AndroidSdkVersions.AndroidApiLevelAuto ? "Auto" : $"{(int)version}";

        public static bool IsTargetingARM64 =>
            (PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) != 0;

        public static readonly Action<BuildTargetGroup> SetARM64Target = (_) =>
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
    }
}
