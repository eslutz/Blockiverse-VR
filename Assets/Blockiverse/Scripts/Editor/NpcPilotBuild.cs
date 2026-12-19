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
        internal static bool Active { get; private set; }
        internal const string Symbol = "BLOCKIVERSE_PRIVATE_DIALOGUE";
        internal const string Package = BlockiverseProject.AndroidApplicationIdentifier + ".voicepilot";

        public static void BuildSideBySide()
        {
            if (Active) throw new BuildFailedException("Nested private build.");
            Active = true;
            try { BlockiverseBuildSmoke.BuildDevelopmentAndroid(); }
            finally { Active = false; }
        }

        public static void VerifyBuildPolicy(string package, bool development, bool pilot, string globalDefines)
        {
            if (globalDefines.Split(';').Any(symbol => symbol.Trim() is Symbol or "BLOCKIVERSE_ALPHA_DIALOGUE"))
                throw new BuildFailedException("Remove global dialogue defines. Only the separate development build can enable voice.");
            if (pilot && !development || package != (pilot ? Package : BlockiverseProject.AndroidApplicationIdentifier))
                throw new BuildFailedException("The dialogue pilot requires its own development package.");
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
    }

#if UNITY_ANDROID
    internal sealed class NpcPilotManifest : UnityEditor.Android.IPostGenerateGradleAndroidProject, IPreprocessBuildWithReport
    {
        public int callbackOrder => 1250;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;
            NpcPilotBuild.VerifyBuildPolicy(PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android),
                (report.summary.options & BuildOptions.Development) != 0, NpcPilotBuild.Active,
                PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android));
        }

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            var module = new DirectoryInfo(path);
            if (module.Name != "unityLibrary") throw new BuildFailedException("Missing Unity Android library.");
            string main = Path.Combine(module.FullName, "src", "main");
            NpcPilotBuild.PrepareManifest(Path.Combine(main, "AndroidManifest.xml"), NpcPilotBuild.Active);
            foreach (string file in new[] { "ResidentVault.java", "PilotMicrophone.java" })
            {
                string source = Path.Combine(main, "java", "dev", "blockiverse", "pilot", file);
                if (NpcPilotBuild.Active)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(source));
                    File.Copy(Path.Combine("scripts", "npc_dialogue", "android", file), source, true);
                }
                else if (File.Exists(source))
                {
                    // Remove private code when Gradle output is reused for a non-pilot build.
                    File.Delete(source);
                }
            }
        }
    }
#endif
}
