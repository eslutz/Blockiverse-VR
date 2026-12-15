using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Editor;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEditor.Build;

namespace Blockiverse.Tests.EditMode
{
    public sealed class AndroidApkValidationEditModeTests
    {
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

        [TestCase("RECORD_AUDIO")]
        [TestCase("MODIFY_AUDIO_SETTINGS")]
        [TestCase("FOREGROUND_SERVICE_MEDIA_PROJECTION")]
        [TestCase("BLUETOOTH")]
        [TestCase("CAMERA")]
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
