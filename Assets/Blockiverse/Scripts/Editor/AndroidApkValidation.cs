using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Blockiverse.Core;
using Blockiverse.Survival;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Compilation;
using UnityEditor.EngineDiagnostics;

namespace Blockiverse.Editor
{
#if UNITY_ANDROID
    // With vector layers Unity 6.7 ignores the legacy textures in PlayerSettings
    // and generates its own logo for consumers that read only the PNG.
    internal sealed class AndroidLauncherIcon : UnityEditor.Android.IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 0;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var module = new DirectoryInfo(path);
            if (module.Name != "unityLibrary" || module.Parent == null)
                throw new BuildFailedException("Unrecognized Unity Android library directory.");
            string icon = Path.Combine(module.Parent.FullName, "launcher", "src", "main", "res",
                "mipmap-mdpi", "app_icon.png");
            if (!File.Exists(icon) || (File.GetAttributes(icon) & FileAttributes.ReparsePoint) != 0)
                throw new BuildFailedException("Expected the generated Android launcher PNG.");
            File.Copy(BlockiverseProject.AppIconPath, icon, overwrite: true);
        }
    }
#endif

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

        // As of 6.7 the old project-wide opt-out no longer sets this flag.
        // Fresh CI workers have their own Android profile under Library.
        internal static void ConfigureQuestDiagnostics()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                throw new BuildFailedException("Switch to Android before configuring Quest diagnostics.");

            if (EngineDiagnosticsSettings.enabled)
                EngineDiagnosticsSettings.enabled = false;
            VerifyDiagnosticsDisabled(EngineDiagnosticsSettings.enabled);
        }

        public static void VerifyDiagnosticsDisabled(bool enabled)
        {
            if (enabled)
                throw new BuildFailedException("Disable Diagnostic Data Collection in the active Android build profile.");
        }

        // Ask the active Unity compiler for the player compilation universe.
        // The Editor targeting Android also defines UNITY_ANDROID, so require
        // UNITY_EDITOR to be absent in the actual player assembly set.
        public static int VerifyCompilerSymbols(IEnumerable<(string name, string[] defines)> assemblies, bool player)
        {
            var required = new HashSet<string>(StringComparer.Ordinal)
            {
                "Blockiverse.Core", "Blockiverse.Networking", "Blockiverse.Gameplay", "Blockiverse.UI", "Blockiverse.VR"
            };
            int checkedCount = 0;
            foreach (var (name, defines) in assemblies)
            {
                if (!name.StartsWith("Blockiverse.", StringComparison.Ordinal)) continue;
                bool editor = defines.Contains("UNITY_EDITOR");
                if (player ? editor || !defines.Contains("UNITY_ANDROID") : !editor)
                    throw new BuildFailedException($"Unexpected compilation symbols in {name}.");
                if (player && (name == "Blockiverse.Editor" || name.StartsWith("Blockiverse.Tests.", StringComparison.Ordinal)))
                    throw new BuildFailedException($"Unexpected player assembly {name}.");
                required.Remove(name);
                checkedCount++;
            }
            if (required.Count > 0)
                throw new BuildFailedException("Missing game assemblies: " + string.Join(", ", required));
            return checkedCount;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;

            int checkedCount = VerifyCompilerSymbols(
                CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies)
                    .Select(assembly => (assembly.name, assembly.defines)), player: true);
            UnityEngine.Debug.Log($"Verified UNITY_ANDROID player symbols in {checkedCount} Blockiverse assemblies.");

            // Check again at the player boundary, including direct Editor builds.
            VerifyDiagnosticsDisabled(EngineDiagnosticsSettings.enabled);
            UnityEngine.Debug.Log("Quest player profile verified with Unity diagnostic data collection disabled.");
            // SDK 210 opts development APKs into its media-projection service at
            // order zero. The project uses the desktop simulator operator only.
            const string plugin = "Packages/com.meta.xr.sdk.core/Plugins/Android/XrApiLayer_METAX_operator_unity_android.aar";
            if (AssetImporter.GetAtPath(plugin) is PluginImporter androidOperator)
                androidOperator.SetIncludeInBuildDelegate(_ => false);
            foreach (string path in StagedPresets)
                if (File.Exists(path) && !AssetDatabase.DeleteAsset(path))
                    throw new BuildFailedException($"Could not remove the SDK's staged copy of {path}.");
        }

        public static void VerifyContents(string apk, string resources)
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
                if (entry.Name.IndexOf("XrApiLayer_METAX_operator", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new BuildFailedException("APK contains the Meta XR Operator device service.");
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
            VerifyLauncher(zip, resources);
        }

        // A cached Gradle export can contain pilot classes even when the final
        // manifest has no microphone declaration. Inspect the actual compiled code.
        public static void VerifyResidentPackage(string apk, string badging, AndroidApkTarget target)
        {
            string package = BlockiverseBuildSmoke.PackageFor(target);
            if (!badging.StartsWith($"package: name='{package}' ", StringComparison.Ordinal))
                throw new BuildFailedException($"Expected Android package {package}.");
            bool route = BlockiverseBuildSmoke.HasReviewRoute(target);
            if (route &&
                !badging.Split('\n').Any(line => line.Trim() == $"application-label:'{BlockiverseBuildSmoke.ReviewLabelFor(target)}'"))
                throw new BuildFailedException("Review APK has the wrong application label.");

            const string metadata = "assets/bin/Data/Managed/Metadata/global-metadata.dat";
            using var zip = ZipFile.OpenRead(apk);
            if (zip.Entries.Count(entry => entry.FullName == metadata) != 1)
                throw new BuildFailedException("Expected one IL2CPP metadata file.");

            foreach (var entry in zip.Entries)
            {
                if (Regex.IsMatch(entry.FullName, @"(?i)(^|/)(\.env(\..*)?|story-invite\.json|\.npc-alpha\.json|[^/]+\.(pem|key|sqlite3?|gguf|onnx|pt))$"))
                    throw new BuildFailedException("Unexpected enrollment, credential, model or ledger in APK.");
                bool managed = entry.FullName == metadata;
                if (!managed && !entry.Name.EndsWith(".dex", StringComparison.OrdinalIgnoreCase)) continue;
                using var file = entry.Open();
                using var reader = new StreamReader(file, Encoding.ASCII, detectEncodingFromByteOrderMarks: false);
                string code = reader.ReadToEnd();
                if (managed && !code.Contains("NpcRelationshipState"))
                    throw new BuildFailedException("Resident simulation missing from APK metadata.");
                if (managed && code.Contains("BlockiverseReviewRoute") != route)
                    throw new BuildFailedException("The unattended route must only be present in the isolated review package.");
                if (target != AndroidApkTarget.VoicePilot && new[] {
                    "NpcStoryInvite", "NpcMemoryBook", "NpcSpeechGate", "NpcDuplexBuffer", "NpcHoldRecording",
                    "dev.blockiverse.pilot.", "dev/blockiverse/pilot/", "story-invite.json",
                    ".npc-alpha.json", "127.0.0.1:874", "api.openai.com", "OpenAI sharing",
                    "BEGIN PRIVATE KEY", "sk-proj-"
                }.Any(code.Contains))
                    throw new BuildFailedException("Ordinary APK contains private resident code or configuration.");
            }
        }

        // Release packaging can shorten res/mipmap-*/app_icon.* to res/XY.*.
        // Resolve only the compiled app_icon variants, never an unrelated file.
        static string LauncherPath(string resources, string density, string format)
        {
            bool inIcon = false;
            string path = null;
            foreach (string row in resources.Split('\n'))
            {
                string line = row.Trim();
                if (line.StartsWith("resource ", StringComparison.Ordinal))
                    inIcon = Regex.IsMatch(line, @"^resource 0x[0-9a-fA-F]+\s+mipmap/app_icon(?:\s|$)");
                if (!inIcon || !line.StartsWith("(", StringComparison.Ordinal)) continue;
                var match = Regex.Match(line, @"^\((\w+)(?:-v\d+)?\)\s+\(file\)\s+(res/\S+)\s+type=(\w+)$");
                if (!match.Success || match.Groups[1].Value != density || match.Groups[3].Value != format)
                    continue;
                if (path != null) throw new BuildFailedException($"Ambiguous launcher resource for {density}.");
                path = match.Groups[2].Value;
            }
            return path ?? throw new BuildFailedException($"Missing mipmap/app_icon {density} {format} resource.");
        }

        // aapt can losslessly recode a PNG. Compare the decoded icon instead of
        // trusting the source settings, file name, compressed bytes or dimensions.
        static void VerifyLauncher(ZipArchive zip, string resources)
        {
            if (!(zip.GetEntry(LauncherPath(resources, "anydpi", "XML"))?.Length > 0))
                throw new BuildFailedException("APK is missing the adaptive launcher icon.");
            var entry = zip.GetEntry(LauncherPath(resources, "mdpi", "PNG"));
            if (entry == null || entry.Length == 0 || entry.Length > 4 * 1024 * 1024)
                throw new BuildFailedException("APK is missing a usable launcher PNG.");
            using var bytes = new MemoryStream();
            using (var input = entry.Open()) input.CopyTo(bytes);
            byte[] source = File.ReadAllBytes(BlockiverseProject.AppIconPath);
            byte[] png = bytes.ToArray();
            if (png.SequenceEqual(source)) return;
            var expected = new UnityEngine.Texture2D(2, 2);
            var actual = new UnityEngine.Texture2D(2, 2);
            try
            {
                if (!UnityEngine.ImageConversion.LoadImage(expected, source) ||
                    !UnityEngine.ImageConversion.LoadImage(actual, png) ||
                    expected.width != actual.width || expected.height != actual.height ||
                    !expected.GetPixels32().SequenceEqual(actual.GetPixels32()))
                    throw new BuildFailedException("APK launcher PNG differs from the Blockiverse app icon.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(expected);
                UnityEngine.Object.DestroyImmediate(actual);
            }
        }

        // Check the merged APK. The source manifest alone misses permissions that
        // Unity and Android libraries add during Gradle export.
        public static void VerifyNetworkPermissions(string dump) => VerifyPermissions(dump, false);

        public static void VerifyPermissions(string dump, bool privatePilot)
        {
            bool internet = false, microphone = false;
            foreach (string line in dump.Split('\n'))
            {
                string text = line.Trim();
                if (!text.StartsWith("uses-permission", StringComparison.Ordinal)) continue;
                Match match = Regex.Match(text, @"\bname='([^']+)'");
                string permission = match.Groups[1].Value;
                if (permission == "android.permission.INTERNET")
                    internet = true;
                else if (privatePilot && !microphone && text == "uses-permission: name='android.permission.RECORD_AUDIO'")
                    microphone = true;
                else if (permission != "android.permission.ACCESS_NETWORK_STATE")
                    throw new BuildFailedException($"Unexpected Android permission declaration {text}.");
            }
            if (!internet) throw new BuildFailedException("APK is missing the Android internet permission.");
            if (privatePilot && !microphone)
                throw new BuildFailedException("The private pilot requires an explicit, unrestricted microphone permission.");
        }

        // Read compiled boolean values on the same manifest element. A Unity
        // library or another SDK can override the source manifest at merge time.
        public static void VerifyPromptPolicy(string tree, bool privatePilot)
        {
            if (tree.Contains("\"oculus.software.eye_tracking\""))
                throw new BuildFailedException("Fixed foveation must not declare an eye tracking feature.");
            int microphones = 0, prompts = 0;
            foreach (string element in Regex.Split(tree, @"(?m)^[ \t]*E: "))
            {
                if (element.StartsWith("uses-feature ", StringComparison.Ordinal) &&
                    element.Contains("\"android.hardware.microphone\""))
                {
                    microphones++;
                    if (!Regex.IsMatch(element, @"(?m)android:required\([^)]*\)=\(type 0x12\)0x0\s*$"))
                        throw new BuildFailedException("A microphone cannot be required for installation.");
                }
                if (element.StartsWith("meta-data ", StringComparison.Ordinal) &&
                    element.Contains("\"unityplayer.SkipPermissionsDialog\""))
                {
                    prompts++;
                    string expected = privatePilot ? "0xffffffff" : "0x0";
                    if (!Regex.IsMatch(element, @"(?m)android:value\([^)]*\)=\(type 0x12\)" + expected + @"\s*$"))
                        throw new BuildFailedException("Unexpected startup permission policy in the merged APK.");
                }
            }
            if (prompts != 1 || microphones != (privatePilot ? 1 : 0))
                throw new BuildFailedException("Wrong microphone feature or startup policy for this build.");
        }

        static string ValidateWithSdk(string executable, string arguments)
        {
            var start = new ProcessStartInfo(executable, arguments)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using var process = Process.Start(start);
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new BuildFailedException($"Android SDK validation failed in {Path.GetFileName(executable)}.");
            return output;
        }

        internal static void Verify(string apk, AndroidApkTarget target = AndroidApkTarget.Ordinary)
        {
#if UNITY_ANDROID
            bool privatePilot = target == AndroidApkTarget.VoicePilot;
            string sdk = UnityEditor.Android.AndroidExternalToolsSettings.sdkRootPath;
            string jdk = UnityEditor.Android.AndroidExternalToolsSettings.jdkRootPath;
            string signer = Directory.GetDirectories(Path.Combine(sdk, "build-tools"))
                .Where(dir => Version.TryParse(Path.GetFileName(dir), out _))
                .OrderByDescending(dir => Version.Parse(Path.GetFileName(dir)))
                .Select(dir => Path.Combine(dir, "lib", "apksigner.jar")).FirstOrDefault(File.Exists);
            if (signer == null) throw new BuildFailedException($"Android APK signer missing under {sdk}.");
            string java = Path.Combine(jdk, "bin", Environment.OSVersion.Platform == PlatformID.Win32NT ? "java.exe" : "java");
            string buildTools = Path.GetDirectoryName(Path.GetDirectoryName(signer));
            string aapt = Path.Combine(buildTools, Environment.OSVersion.Platform == PlatformID.Win32NT ? "aapt.exe" : "aapt");
            string fullPath = Path.GetFullPath(apk);
            string aapt2 = Path.Combine(buildTools, Environment.OSVersion.Platform == PlatformID.Win32NT ? "aapt2.exe" : "aapt2");
            VerifyContents(apk, ValidateWithSdk(aapt2, $"dump resources \"{fullPath}\""));
            VerifyResidentPackage(apk, ValidateWithSdk(aapt, $"dump badging \"{fullPath}\""), target);
            VerifyPermissions(ValidateWithSdk(aapt, $"dump permissions \"{fullPath}\""), privatePilot);
            VerifyPromptPolicy(ValidateWithSdk(aapt, $"dump xmltree \"{fullPath}\" AndroidManifest.xml"), privatePilot);
            string output = ValidateWithSdk(java, $"-jar \"{signer}\" verify --verbose --print-certs \"{fullPath}\"");
            UnityEngine.Debug.Log($"Verified Android APK contents, permissions and signature: {apk}\n{output}");
#else
            throw new BuildFailedException("Select Android as the active build target to verify the APK signature.");
#endif
        }
    }
}
