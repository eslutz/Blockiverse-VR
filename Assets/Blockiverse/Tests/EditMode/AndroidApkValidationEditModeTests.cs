using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Blockiverse.Core;
using Blockiverse.Editor;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;

namespace Blockiverse.Tests.EditMode
{
    public sealed class AndroidApkValidationEditModeTests
    {
        [Test]
        public void EditorCompilerDiscoversOwnedAssembliesAndAndroidPlayerExcludesEditorSymbols()
        {
            var editor = CompilationPipeline.GetAssemblies(AssembliesType.Editor)
                .Select(assembly => (assembly.name, assembly.defines));
            Assert.That(AndroidApkValidation.VerifyCompilerSymbols(editor, player: false), Is.GreaterThan(0));

            var runtime = new[] { "Core", "Networking", "Gameplay", "UI", "VR" }
                .Select(name => ("Blockiverse." + name, new[] { "UNITY_ANDROID" })).ToList();
            Assert.That(AndroidApkValidation.VerifyCompilerSymbols(runtime, player: true), Is.EqualTo(5));
            runtime[0] = ("Blockiverse.Core", new[] { "UNITY_ANDROID", "UNITY_EDITOR" });
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyCompilerSymbols(runtime, player: true));
            runtime[0] = ("Blockiverse.Core", new[] { "UNITY_STANDALONE" });
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyCompilerSymbols(runtime, player: true));
            runtime.RemoveAt(0);
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyCompilerSymbols(runtime, player: true));
        }

        [Test]
        public void ReviewOnlyDrivesTheFocusedTrackedAndExplicitlyUnwornDisplay()
        {
            for (int mask = 0; mask < 64; mask++)
            {
                var sample = new UI.BlockiverseReviewRoute.XRState
                {
                    focused = (mask & 1) != 0, running = (mask & 2) != 0, device = (mask & 4) != 0,
                    tracked = (mask & 8) != 0, presenceKnown = (mask & 16) != 0, worn = (mask & 32) != 0
                };
                Assert.That(sample.Ready, Is.EqualTo(mask == 31), $"XR signal mask {mask}");
                Assert.That(sample.ReadyWhen(true), Is.EqualTo(mask == 63), $"Declared sensor override, mask {mask}");
            }
        }

        [Test]
        public void SensorOverrideStopsTheRouteWhenTheHeadsetIsMoved()
        {
            var rest = new UnityEngine.Pose(new UnityEngine.Vector3(.4f, .8f, -.2f), UnityEngine.Quaternion.Euler(10, 200, 5));
            bool Still(UnityEngine.Vector3 moved, float turned) => UI.BlockiverseReviewRoute.AtRest(rest, new UnityEngine.Pose(
                rest.position + moved, rest.rotation * UnityEngine.Quaternion.Euler(turned, 0, 0)));
            Assert.That(Still(default, 0));
            Assert.That(Still(new UnityEngine.Vector3(.005f, .005f, .005f), 1), "Tracking jitter must not end a run.");
            Assert.That(Still(new UnityEngine.Vector3(0, .15f, 0), 0), Is.False, "Lifted");
            Assert.That(Still(default, 15), Is.False, "Turned");
        }

        [Test]
        public void RoutePreservesRealMissesBeyondTheTimestampQuantum()
        {
            const float budget = 1000f / 72;
            Assert.IsFalse(UI.BlockiverseReviewRoute.BeyondClockPrecision(budget));
            Assert.IsFalse(UI.BlockiverseReviewRoute.BeyondClockPrecision(budget + .0001f));
            Assert.IsTrue(UI.BlockiverseReviewRoute.BeyondClockPrecision(budget + .002f));
            Assert.IsTrue(UI.BlockiverseReviewRoute.BeyondClockPrecision(budget * 2));
        }

        [Test]
        public void IsolatedRoutePrefersDryUphillGroundAndReportsOnlyCollectedSamples()
        {
            var heights = Enumerable.Repeat(65, 384 * 384).ToArray();
            heights[180 + 324 * 384] = 78;
            var sites = new WorldGen.WorldSites(384, heights);
            var end = UI.BlockiverseReviewRoute.Uphill(sites, new UnityEngine.Vector2(180, 216));
            Assert.That(end, Is.EqualTo(new UnityEngine.Vector2(180, 324)));
            float[] samples = { 40, 10, 15, 16, 20, 800 };
            var stats = UI.BlockiverseReviewRoute.Distribution.Read(samples, 5);
            Assert.That(stats.samples, Is.EqualTo(5));
            Assert.That(stats.p50, Is.EqualTo(16));
            Assert.That(stats.p95, Is.EqualTo(40));
            Assert.That(stats.max, Is.EqualTo(40));
            Assert.That(UI.BlockiverseReviewRoute.Distribution.Read(samples, 0).samples, Is.Zero);
        }

        [Test]
        public void AndroidBuildTargetsHaveExclusivePackagesAndSideBuildsRequireDevelopment()
        {
            const string ordinary = BlockiverseProject.AndroidApplicationIdentifier;
            var packages = new Dictionary<AndroidApkTarget, string>
            {
                [AndroidApkTarget.Ordinary] = ordinary,
                [AndroidApkTarget.Review] = ordinary + ".review",
                [AndroidApkTarget.Comparison] = ordinary + ".comparison",
                [AndroidApkTarget.VoicePilot] = ordinary + ".voicepilot"
            };
            const BuildOptions dev = BuildOptions.Development;
            NpcPilotBuild.VerifyBuildPolicy(ordinary, BuildOptions.None, AndroidApkTarget.Ordinary, "", true);
            foreach (var (target, package) in packages)
            {
                NpcPilotBuild.VerifyBuildPolicy(package, dev, target, "ANOTHER_DEFINE", false);
                foreach (var other in packages.Values.Append(ordinary + ".personaplexpilot"))
                    if (other != package)
                        Assert.Throws<BuildFailedException>(() =>
                            NpcPilotBuild.VerifyBuildPolicy(other, dev, target, "", false));
                if (target != AndroidApkTarget.Ordinary)
                    Assert.Throws<BuildFailedException>(() =>
                        NpcPilotBuild.VerifyBuildPolicy(package, BuildOptions.None, target, "", false));
                foreach (var flag in new[] { "BLOCKIVERSE_ALPHA_DIALOGUE", "BLOCKIVERSE_PRIVATE_DIALOGUE", "BLOCKIVERSE_REVIEW_ROUTE", "BLOCKIVERSE_COMPARISON" })
                    Assert.Throws<BuildFailedException>(() =>
                        NpcPilotBuild.VerifyBuildPolicy(package, dev, target, "GAME; " + flag + ";XR", false));
            }
            string review = packages[AndroidApkTarget.Review];
            Assert.Throws<BuildFailedException>(() =>
                NpcPilotBuild.VerifyBuildPolicy(review, dev, AndroidApkTarget.Review, "", true));
            Assert.Throws<BuildFailedException>(() =>
                NpcPilotBuild.VerifyBuildPolicy(review, dev | BuildOptions.AutoRunPlayer, AndroidApkTarget.Review, "", false));
            BlockiverseBuildSmoke.VerifyOutputTarget("game-review.apk", AndroidApkTarget.Review);
            foreach (string suffix in new[] { "-development.apk", "-local-private.apk", "-side-private.apk", "-release.apk" })
                Assert.Throws<BuildFailedException>(() =>
                    BlockiverseBuildSmoke.VerifyOutputTarget("game" + suffix, AndroidApkTarget.Review));
            Assert.Throws<BuildFailedException>(() =>
                BlockiverseBuildSmoke.VerifyOutputTarget("game-REVIEW.apk", AndroidApkTarget.Ordinary));
            const AndroidApkTarget comparison = AndroidApkTarget.Comparison;
            Assert.Throws<BuildFailedException>(() =>
                NpcPilotBuild.VerifyBuildPolicy(packages[comparison], dev, comparison, "", true));
            Assert.Throws<BuildFailedException>(() =>
                NpcPilotBuild.VerifyBuildPolicy(packages[comparison], dev | BuildOptions.AutoRunPlayer, comparison, "", false));
            BlockiverseBuildSmoke.VerifyOutputTarget("game-comparison.apk", comparison);
            foreach (var other in packages.Keys.Where(key => key != comparison))
                Assert.Throws<BuildFailedException>(() =>
                    BlockiverseBuildSmoke.VerifyOutputTarget("game-COMPARISON.apk", other));
            foreach (string suffix in new[] { "-development.apk", "-review.apk", "-side-private.apk", "-release.apk" })
                Assert.Throws<BuildFailedException>(() =>
                    BlockiverseBuildSmoke.VerifyOutputTarget("game" + suffix, comparison));
        }

        [Test]
        public void CachedGradleProjectKeepsOnlyPilotCodeInPilotBuild()
        {
            var root = Directory.CreateDirectory(Path.Combine("Temp", System.Guid.NewGuid().ToString("N")));
            try
            {
                XNamespace android = "http://schemas.android.com/apk/res/android";
                XNamespace tools = "http://schemas.android.com/tools";
                string manifest = Path.Combine(root.FullName, "AndroidManifest.xml");
                File.WriteAllText(manifest, $"<manifest xmlns:android='{android}'><application/></manifest>");
                foreach (var target in new[] { AndroidApkTarget.Ordinary, AndroidApkTarget.Review,
                    AndroidApkTarget.VoicePilot, AndroidApkTarget.Comparison, AndroidApkTarget.Review, AndroidApkTarget.Ordinary,
                    AndroidApkTarget.VoicePilot, AndroidApkTarget.Ordinary })
                {
                    NpcPilotBuild.PrepareGradleLibrary(root.FullName, target);
                    bool voice = target == AndroidApkTarget.VoicePilot;
                    var xml = XDocument.Load(manifest);
                    foreach (string tag in new[] { "uses-permission", "uses-feature" })
                        Assert.That((string)xml.Descendants(tag).Single().Attribute(tools + "node"),
                            Is.EqualTo(voice ? null : "remove"));
                    Assert.That((string)xml.Descendants("meta-data").Single().Attribute(android + "value"),
                        Is.EqualTo(voice ? "true" : "false"));
                    foreach (string name in new[] { "ResidentVault.java", "PilotMicrophone.java" })
                        Assert.That(File.Exists(Path.Combine(root.FullName, "java", "dev", "blockiverse", "pilot", name)),
                            Is.EqualTo(voice));
                }
            }
            finally { root.Delete(true); }
        }

        [TestCase("clean", true)]
        [TestCase("package", false)]
        [TestCase("route", false)]
        [TestCase("missing", false)]
        [TestCase("vault", false)]
        [TestCase("invitation", false)]
        [TestCase("microphone", false)]
        [TestCase("relay", false)]
        [TestCase("provider", false)]
        [TestCase("key", false)]
        public void SignedAlphaRejectsPilotResidueEvenWithOrdinaryPermissions(string mutation, bool valid)
        {
            string path = Path.GetTempFileName();
            try
            {
                using (var stream = File.Create(path))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    void Add(string name, string text)
                    {
                        using var file = new StreamWriter(zip.CreateEntry(name).Open());
                        file.Write(text);
                    }
                    if (mutation != "missing")
                        Add("assets/bin/Data/Managed/Metadata/global-metadata.dat", "NpcRelationshipState\0" +
                            (mutation switch
                            {
                                "vault" => "NpcMemoryBook",
                                "invitation" => "NpcStoryInvite",
                                "relay" => "https://127.0.0.1:8746/v1/talk",
                                "provider" => "api.openai.com",
                                "route" => "BlockiverseReviewRoute",
                                _ => ""
                            }));
                    Add("classes.dex", "normal");
                    if (mutation == "microphone") Add("classes2.dex", "Ldev/blockiverse/pilot/PilotMicrophone;");
                    if (mutation == "key") Add("assets/.env.npc-voice.local", "test-only");
                }
                string id = BlockiverseProject.AndroidApplicationIdentifier + (mutation == "package" ? ".voicepilot" : "");
                string badging = $"package: name='{id}' versionName='0.1.0-alpha.run43.1.123abcd'";
                string review = $"package: name='{id}.review' versionName='0.1.0'\napplication-label:'Blockiverse Review'\n";
                string comparison = $"package: name='{id}.comparison' versionName='0.1.0'\napplication-label:'Blockiverse Comparison'\n";
                if (mutation == "route")
                {
                    AndroidApkValidation.VerifyResidentPackage(path, comparison, AndroidApkTarget.Comparison);
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, comparison, AndroidApkTarget.Review));
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, review, AndroidApkTarget.Comparison));
                    Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyResidentPackage(path,
                        comparison.Replace("Blockiverse Comparison", "Blockiverse Review"), AndroidApkTarget.Comparison));
                }
                else Assert.Throws<BuildFailedException>(() =>
                    AndroidApkValidation.VerifyResidentPackage(path, comparison, AndroidApkTarget.Comparison));
                if (valid)
                {
                    AndroidApkValidation.VerifyResidentPackage(path, badging, AndroidApkTarget.Ordinary);
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, review, AndroidApkTarget.Review));
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, badging, AndroidApkTarget.Review));
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, review.Replace("Blockiverse Review", "Blockiverse"),
                            AndroidApkTarget.Review));
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, review, AndroidApkTarget.Ordinary));
                }
                else
                {
                    Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, badging, AndroidApkTarget.Ordinary));
                    if (mutation == "route")
                    {
                        AndroidApkValidation.VerifyResidentPackage(path, review, AndroidApkTarget.Review);
                        Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyResidentPackage(
                            path, $"package: name='{id}.voicepilot' versionName='0.1.0'", AndroidApkTarget.VoicePilot));
                    }
                    else Assert.Throws<BuildFailedException>(() =>
                        AndroidApkValidation.VerifyResidentPackage(path, review, AndroidApkTarget.Review));
                }
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void QuestPlayerRequiresAnExplicitEngineDiagnosticsOptOut()
        {
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyDiagnosticsDisabled(true));
            Assert.DoesNotThrow(() => AndroidApkValidation.VerifyDiagnosticsDisabled(false));
        }

        [TestCase("Shader error in 'Avatar/Style2Meta': unrecognized identifier 'VertexPositionInputs' (on vulkan)", true)]
        [TestCase("Shader error in 'Blockiverse/Avatar/Outline': invalid pass", true)]
        [TestCase("Compute shader error in 'OvrApplyMorphsAndSkinning': kernel", true)]
        [TestCase("Shader compilation failed", true)]
        [TestCase("Shader warning in 'Avatar/Style2Meta': integer modulus", false)]
        [TestCase("Build Finished, Result: Success.", false)]
        [TestCase(null, false)]
        public void QuestBuildChecksCompilerOutputIndependentlyOfTheExitCode(string message, bool expected)
        {
            Assert.That(AndroidShaderValidation.IsShaderError(message), Is.EqualTo(expected));
        }

        [TestCase("MATERIAL_MODE_TEXTURE")]
        [TestCase("MATERIAL_MODE_VERTEX")]
        public void QuestAvatarMaterialRequiresStereoComputeSkinningAndLightStyleTogether(string material)
        {
            var keys = new HashSet<string>
            {
                "STYLE_2_LIGHT", "EXTERNAL_BUFFERS_ENABLED", "STEREO_MULTIVIEW_ON", material
            };
            Assert.That(AndroidShaderValidation.IsQuestAvatarVariant(keys, material), Is.True);
            foreach (string keyword in keys.ToArray())
            {
                keys.Remove(keyword);
                Assert.That(AndroidShaderValidation.IsQuestAvatarVariant(keys, material), Is.False, keyword);
                keys.Add(keyword);
            }
            keys.Add("DEBUG_MODE_ON");
            Assert.That(AndroidShaderValidation.IsQuestAvatarVariant(keys, material), Is.False);
        }

        [Test]
        public void OnlyExplicitDevelopmentPilotRequestsOptionalMicrophoneAfterDisclosure()
        {
            const string internet = "uses-permission: name='android.permission.INTERNET'\n";
            const string mic = "uses-permission: name='android.permission.RECORD_AUDIO'\n";
            const string feature = "  E: uses-feature (line=33)\n    A: android:name(0x01010003)=\"android.hardware.microphone\"\n" +
                "    A: android:required(0x0101028e)=(type 0x12)0x0\n";
            const string flag = "  E: meta-data (line=48)\n    A: android:name(0x01010003)=\"unityplayer.SkipPermissionsDialog\"\n" +
                "    A: android:value(0x01010024)=(type 0x12)";
            string ordinary = flag + "0x0\n";
            string pilot = feature + flag + "0xffffffff\n";
            AndroidApkValidation.VerifyNetworkPermissions(internet);
            AndroidApkValidation.VerifyPermissions(internet + mic, true);
            AndroidApkValidation.VerifyPromptPolicy(ordinary, false);
            AndroidApkValidation.VerifyPromptPolicy(pilot, true);
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyNetworkPermissions(internet + mic));
            foreach (string invalid in new[] { internet, mic, internet + mic + mic,
                internet + mic.Replace("permission:", "permission-sdk-23:"),
                internet + mic + mic.Replace("RECORD_AUDIO", "CAMERA") })
                Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyPermissions(invalid, true));
            foreach (string invalid in new[] { ordinary, feature + ordinary, feature + pilot, flag + "0xffffffff",
                pilot.Replace("(type 0x12)0x0", "(type 0x12)0xffffffff"),
                pilot.Replace("android:required", "android:unrelated"), "" })
                Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyPromptPolicy(invalid, true));
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyPromptPolicy(pilot, false));
            var gaze = feature.Replace("android.hardware.microphone", "oculus.software.eye_tracking");
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyPromptPolicy(gaze + ordinary, false));
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyPromptPolicy(gaze + pilot, true));
        }

        [TestCase("RECORD_AUDIO")]
        [TestCase("MODIFY_AUDIO_SETTINGS")]
        [TestCase("FOREGROUND_SERVICE_MEDIA_PROJECTION")]
        [TestCase("BLUETOOTH")]
        [TestCase("CAMERA")]
        [TestCase("VIBRATE")]
        public void OnlyNetworkPermissionsArePartOfTheQuestGame(string extra)
        {
            const string network = "uses-permission: name='android.permission.INTERNET'\n" +
                "uses-permission: name='android.permission.ACCESS_NETWORK_STATE'\n";
            Assert.DoesNotThrow(() => AndroidApkValidation.VerifyNetworkPermissions(network));
            Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyNetworkPermissions(string.Empty));
            Assert.Throws<BuildFailedException>(() =>
                AndroidApkValidation.VerifyNetworkPermissions(network + $"uses-permission-sdk-23: name='android.permission.{extra}'"));
        }

        [TestCase("operator", "Operator")]
        [TestCase("complete", null)]
        [TestCase("shortened", null)]
        [TestCase("decoy", "mipmap/app_icon")]
        [TestCase("other resource", "mipmap/app_icon")]
        [TestCase("shortened wrong png", "launcher PNG differs")]
        [TestCase("missing vector", "adaptive launcher")]
        [TestCase("missing png", "launcher PNG")]
        [TestCase("wrong png", "launcher PNG differs")]
        [TestCase("missing", "flint_pickaxe")]
        [TestCase("substitution", "Unexpected")]
        [TestCase("sample", "sample archive")]
        public void ChecksCanonicalToolIdentitiesLauncherAndSampleExclusion(string mutation, string expectedError)
        {
            bool shortened = mutation.StartsWith("shortened");
            string xml = shortened ? "res/Qu.xml" : "res/mipmap-anydpi-v26/app_icon.xml";
            string png = shortened ? "res/W5.png" : "res/mipmap-mdpi-v4/app_icon.png";
            string resources = "resource 0x7f040000 mipmap/app_icon\n" +
                $"  (mdpi) (file) {png} type=PNG\n" +
                $"  (anydpi) (file) {xml} type=XML\n";
            if (mutation == "decoy") resources = resources.Replace("app_icon", "app_icon_other");
            if (mutation == "other resource")
                resources = resources.Replace("  (anydpi)", "resource 0x7f040001 mipmap/other\n  (anydpi)");
            string path = Path.GetTempFileName();
            try
            {
                using (var stream = File.Create(path))
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
                {
                    void Add(string name)
                    {
                        using var data = zip.CreateEntry(name).Open();
                        data.WriteByte(1);
                    }
                    foreach (string name in new[] { "AndroidManifest.xml", "classes.dex", "lib/arm64-v8a/libunity.so", "assets/aa/catalog.bin" })
                        Add(name);
                    if (mutation != "missing vector")
                        Add(xml);
                    if (mutation != "missing png")
                        zip.CreateEntryFromFile(
                            mutation.EndsWith("wrong png") ? BlockiverseProject.LaunchArtworkPath : BlockiverseProject.AppIconPath,
                            png);
                    foreach (var tool in ItemRegistry.Default.All.Where(item => item.Kind == ItemKind.Tool))
                    {
                        string id = tool.CanonicalId;
                        if (id == "flint_pickaxe" && mutation == "missing") continue;
                        if (id == "flint_pickaxe" && mutation == "substitution") id = "unregistered_pickaxe";
                        Add($"assets/aa/Android/equippedtools_assets_equipped_{id}_00000000000000000000000000000000.bundle");
                    }
                    if (mutation == "operator") Add("lib/arm64-v8a/libXrApiLayer_METAX_operator.so");
                    if (mutation == "sample") Add("assets/SampleAssets/PresetAvatars_Quest_Light.zip");
                }
                if (expectedError == null)
                    Assert.DoesNotThrow(() => AndroidApkValidation.VerifyContents(path, resources));
                else
                    Assert.That(Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyContents(path, resources)).Message,
                        Does.Contain(expectedError));
            }
            finally { File.Delete(path); }
        }
    }
}
