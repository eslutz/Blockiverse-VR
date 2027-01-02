using System;
using System.IO;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    public static class StructurePilotValidation
    {
        const string PreviewMenu = "Blockiverse/Structure Pilot/Use for New Survival Worlds";

        [MenuItem(PreviewMenu)]
        static void TogglePreview()
        {
            bool enabled = Environment.GetEnvironmentVariable(WorldSaveGeneration.StructurePilotEnvironment) != "1";
            Environment.SetEnvironmentVariable(WorldSaveGeneration.StructurePilotEnvironment, enabled ? "1" : null);
            Debug.Log(enabled ? "Create a new Survival world in Boot to enter the local structure pilot." :
                "Structure pilot disabled for the next new world.");
        }

        [MenuItem(PreviewMenu, true)]
        static bool PreviewMenuStatus()
        {
            Menu.SetChecked(PreviewMenu, Environment.GetEnvironmentVariable(WorldSaveGeneration.StructurePilotEnvironment) == "1");
            return true;
        }

        [MenuItem("Blockiverse/Validate Structure Pilot")]
        public static void Run()
        {
            string directory = Path.Combine(Application.dataPath, "Blockiverse", "Content", "Structures");
            var catalog = StructurePilotCatalog.Load(directory, BlockRegistry.Default);
            foreach (var template in catalog)
            foreach (var rotation in template.Rotations)
                Debug.Log($"{template.TemplateId} r{template.TemplateRevision} {rotation.Degrees}°: " +
                    $"{rotation.Cells.Count} operations, {rotation.Markers.Count} markers.");
        }
    }
}
