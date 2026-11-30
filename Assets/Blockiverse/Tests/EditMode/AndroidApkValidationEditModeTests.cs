using System.IO;
using System.IO.Compression;
using System.Linq;
using Blockiverse.Editor;
using Blockiverse.Survival;
using NUnit.Framework;
using UnityEditor.Build;

namespace Blockiverse.Tests.EditMode
{
    public sealed class AndroidApkValidationEditModeTests
    {
        [TestCase("complete", null)]
        [TestCase("missing", "flint_pickaxe")]
        [TestCase("substitution", "Unexpected")]
        [TestCase("sample", "sample archive")]
        public void ChecksCanonicalToolIdentitiesAndSampleExclusion(string mutation, string expectedError)
        {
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
                    foreach (var tool in ItemRegistry.Default.All.Where(item => item.Kind == ItemKind.Tool))
                    {
                        string id = tool.CanonicalId;
                        if (id == "flint_pickaxe" && mutation == "missing") continue;
                        if (id == "flint_pickaxe" && mutation == "substitution") id = "unregistered_pickaxe";
                        Add($"assets/aa/Android/equippedtools_assets_equipped_{id}_00000000000000000000000000000000.bundle");
                    }
                    if (mutation == "sample") Add("assets/SampleAssets/PresetAvatars_Quest_Light.zip");
                }
                if (expectedError == null)
                    Assert.DoesNotThrow(() => AndroidApkValidation.VerifyContents(path));
                else
                    Assert.That(Assert.Throws<BuildFailedException>(() => AndroidApkValidation.VerifyContents(path)).Message,
                        Does.Contain(expectedError));
            }
            finally { File.Delete(path); }
        }
    }
}
