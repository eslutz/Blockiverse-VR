using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Blockiverse.Core;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Blockiverse.Editor
{
    // Only the separate, explicitly requested development APK may include a pilot.
    public static class NpcPilotBuild
    {
        internal const string Symbol = "BLOCKIVERSE_PRIVATE_DIALOGUE";
        internal const string Package = BlockiverseProject.AndroidApplicationIdentifier + ".voicepilot";

        public static void BuildSideBySide() =>
            BlockiverseBuildSmoke.BuildDevelopmentApk(AndroidApkTarget.VoicePilot);

        public static void VerifyBuildPolicy(string package, BuildOptions options, AndroidApkTarget target,
            string globalDefines, bool customKeystore)
        {
            if (globalDefines.Split(';').Any(symbol => symbol.Trim() is Symbol or "BLOCKIVERSE_ALPHA_DIALOGUE"))
                throw new BuildFailedException("Remove global dialogue defines. Only the separate development build can enable voice.");
            if (globalDefines.Split(';').Any(symbol => symbol.Trim() is BlockiverseBuildSmoke.ReviewSymbol
                or BlockiverseBuildSmoke.ComparisonSymbol))
                throw new BuildFailedException("Remove the global review define. Use the isolated review build target.");
            if (package != BlockiverseBuildSmoke.PackageFor(target))
                throw new BuildFailedException($"Android package does not match the requested {target} target.");
            if (target != AndroidApkTarget.Ordinary && (options & BuildOptions.Development) == 0)
                throw new BuildFailedException("Only the ordinary APK may be released.");
            if (BlockiverseBuildSmoke.HasReviewRoute(target) && (customKeystore || (options & BuildOptions.AutoRunPlayer) != 0))
                throw new BuildFailedException("Review requires development signing and manual installation.");
        }

        public static void PrepareManifest(string file, bool pilot)
        {
            XNamespace android = "http://schemas.android.com/apk/res/android";
            XNamespace tools = "http://schemas.android.com/tools";
            var xml = XDocument.Load(file);
            var root = xml.Root ?? throw new BuildFailedException("Missing Android manifest.");
            var app = root.Element("application") ?? throw new BuildFailedException("No Android application.");

            void Entry(XElement parent, string tag, string name, Action<XElement> change)
            {
                var nodes = parent.Elements(tag).Where(e => (string)e.Attribute(android + "name") == name).ToList();
                foreach (var node in nodes) node.Remove();
                var entry = new XElement(tag, new XAttribute(android + "name", name));
                change(entry);
                parent.Add(entry);
            }

            Entry(root, "uses-permission", "android.permission.RECORD_AUDIO", e =>
            {
                if (!pilot) e.SetAttributeValue(tools + "node", "remove");
            });
            Entry(root, "uses-feature", "android.hardware.microphone", e =>
            {
                if (pilot) e.SetAttributeValue(android + "required", "false");
                else e.SetAttributeValue(tools + "node", "remove");
            });
            Entry(app, "meta-data", "unityplayer.SkipPermissionsDialog", e =>
                e.SetAttributeValue(android + "value", pilot ? "true" : "false"));
            xml.Save(file);
        }

        // A Gradle export may be reused in either direction. The public review
        // target and ordinary game always use the same manifest and Java policy.
        public static void PrepareGradleLibrary(string main, AndroidApkTarget target)
        {
            bool pilot = target == AndroidApkTarget.VoicePilot;
            PrepareManifest(Path.Combine(main, "AndroidManifest.xml"), pilot);
            foreach (string file in new[] { "ResidentVault.java", "PilotMicrophone.java" })
            {
                string source = Path.Combine(main, "java", "dev", "blockiverse", "pilot", file);
                if (pilot)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(source));
                    File.Copy(Path.Combine("scripts", "npc_dialogue", "android", file), source, true);
                }
                else if (File.Exists(source))
                {
                    File.Delete(source);
                }
            }
        }
    }

#if UNITY_ANDROID
    internal sealed class NpcPilotManifest : UnityEditor.Android.IPostGenerateGradleAndroidProject, IPreprocessBuildWithReport
    {
        public int callbackOrder => 1250;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            NpcPilotBuild.VerifyBuildPolicy(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                report.summary.options, BlockiverseBuildSmoke.ActiveTarget,
                PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android), PlayerSettings.Android.useCustomKeystore);
        }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var module = new DirectoryInfo(path);
            if (module.Name != "unityLibrary") throw new BuildFailedException("Missing Unity Android library.");
            NpcPilotBuild.PrepareGradleLibrary(Path.Combine(module.FullName, "src", "main"),
                BlockiverseBuildSmoke.ActiveTarget);
        }
    }
#endif
}
