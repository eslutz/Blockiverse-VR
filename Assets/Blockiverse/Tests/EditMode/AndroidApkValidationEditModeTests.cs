using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Editor;
using Blockiverse.Survival;
using NUnit.Framework;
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
        public void PilotRequiresDedicatedDevelopmentIdentityAndNeverGlobalDefines()
        {
            const string ordinary = BlockiverseProject.AndroidApplicationIdentifier;
            const string pilot = ordinary + ".voicepilot";
            NpcPilotBuild.VerifyBuildPolicy(ordinary, false, false, "");
            NpcPilotBuild.VerifyBuildPolicy(ordinary, true, false, "ANOTHER_DEFINE");
            NpcPilotBuild.VerifyBuildPolicy(pilot, true, true, "");
            Assert.Throws<BuildFailedException>(() => NpcPilotBuild.VerifyBuildPolicy(pilot, false, true, ""));
            Assert.Throws<BuildFailedException>(() => NpcPilotBuild.VerifyBuildPolicy(pilot, true, false, ""));
            Assert.Throws<BuildFailedException>(() => NpcPilotBuild.VerifyBuildPolicy(ordinary, true, true, ""));
            foreach (var flag in new[] { "BLOCKIVERSE_ALPHA_DIALOGUE", "BLOCKIVERSE_PRIVATE_DIALOGUE" })
                Assert.Throws<BuildFailedException>(() =>
                    NpcPilotBuild.VerifyBuildPolicy(ordinary, false, false, "GAME; " + flag + ";XR"));
        }

        [TestCase("clean", true)]
        [TestCase("package", false)]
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
                                _ => ""
                            }));
                    Add("classes.dex", "normal");
                    if (mutation == "microphone") Add("classes2.dex", "Ldev/blockiverse/pilot/PilotMicrophone;");
                    if (mutation == "key") Add("assets/.env.npc-voice.local", "test-only");
                }
                string id = BlockiverseProject.AndroidApplicationIdentifier + (mutation == "package" ? ".voicepilot" : "");
                string badging = $"package: name='{id}' versionName='0.1.0-alpha.run43.1.123abcd'";
                if (valid) AndroidApkValidation.VerifyResidentPackage(path, badging, false);
                else Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyResidentPackage(path, badging, false));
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
