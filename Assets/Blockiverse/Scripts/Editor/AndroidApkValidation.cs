using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Blockiverse.Survival;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Blockiverse.Editor
{
    // The Meta SDK's order-zero callback stages its examples in StreamingAssets. Leave
    // imported SDK sources alone and remove only the two copies made during this build.
    internal sealed class AndroidSamplePresetPreflight : IPreprocessBuildWithReport
    {
        public int callbackOrder => -1;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            if (BlockiverseBuildSmoke.ProjectEnablesMetaAvatarFallbackPresets())
                throw new BuildFailedException("The Android package excludes sample avatars, but a project asset enables loadFallbackPreset.");
            foreach (string path in AndroidApkValidation.StagedPresets)
                if (File.Exists(path) || File.Exists(path + ".meta"))
                    throw new BuildFailedException($"Found a pre-existing SDK staging file at {path}. Move it out of StreamingAssets before building.");
        }
    }

    public sealed class AndroidApkValidation : IPreprocessBuildWithReport
    {
        internal static readonly string[] StagedPresets = {
            "Assets/StreamingAssets/SampleAssets/PresetAvatars_Quest.zip",
            "Assets/StreamingAssets/SampleAssets/PresetAvatars_Quest_Light.zip"
        };
        public int callbackOrder => 1;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            foreach (string path in StagedPresets)
                if (File.Exists(path) && !AssetDatabase.DeleteAsset(path))
                    throw new BuildFailedException($"Could not remove the SDK's staged copy of {path}.");
        }

        public static void VerifyContents(string apk)
        {
            const string prefix = "assets/aa/Android/equippedtools_assets_equipped_";
            var missing = new HashSet<string>(ItemRegistry.Default.All.Where(i => i.Kind == ItemKind.Tool)
                .Select(i => i.CanonicalId), StringComparer.Ordinal);
            using var zip = ZipFile.OpenRead(apk);
            foreach (string required in new[] { "AndroidManifest.xml", "classes.dex", "lib/arm64-v8a/libunity.so", "assets/aa/catalog.bin" })
                if (!(zip.GetEntry(required)?.Length > 0))
                    throw new BuildFailedException($"APK is missing {required}.");
            foreach (var entry in zip.Entries)
            {
                if (entry.Name.StartsWith("PresetAvatars_", StringComparison.OrdinalIgnoreCase) &&
                    entry.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    throw new BuildFailedException($"APK includes SDK sample archive {entry.FullName}.");
                if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal)) continue;
                var match = Regex.Match(entry.FullName.Substring(prefix.Length), @"^([a-z0-9_]+)_[0-9a-f]{32}\.bundle$");
                if (!match.Success || entry.Length == 0 || !missing.Remove(match.Groups[1].Value))
                    throw new BuildFailedException($"Unexpected, empty or duplicate equipped bundle: {entry.FullName}");
            }
            if (missing.Count > 0)
                throw new BuildFailedException("APK missing equipped tools: " + string.Join(", ", missing.OrderBy(id => id)));
        }

        internal static void Verify(string apk)
        {
            VerifyContents(apk);
#if UNITY_ANDROID
            string sdk = UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath;
            string jdk = UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath;
            string signer = Directory.GetDirectories(Path.Combine(sdk, "build-tools"))
                .Where(dir => Version.TryParse(Path.GetFileName(dir), out _))
                .OrderByDescending(dir => Version.Parse(Path.GetFileName(dir)))
                .Select(dir => Path.Combine(dir, "lib", "apksigner.jar")).FirstOrDefault(File.Exists);
            if (signer == null) throw new BuildFailedException($"Android APK signer missing under {sdk}.");
            string java = Path.Combine(jdk, "bin", Environment.OSVersion.Platform == PlatformID.Win32NT ? "java.exe" : "java");
            var start = new ProcessStartInfo(java, $"-jar \"{signer}\" verify --verbose \"{Path.GetFullPath(apk)}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var process = Process.Start(start);
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0) throw new BuildFailedException($"Android SDK signature verification failed for {apk}.");
            UnityEngine.Debug.Log($"Verified Android APK contents and signature: {apk}\n{output}");
#else
            throw new BuildFailedException("Select Android as the active build target to verify the APK signature.");
#endif
        }
    }
}
