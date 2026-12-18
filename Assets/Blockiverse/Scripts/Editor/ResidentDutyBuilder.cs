using System;
using Blockiverse.Networking;
using Unity.Behavior;
using UnityEditor;
using UnityEngine;

namespace Blockiverse.Editor
{
    // Unity Behavior 1.0 exposes graph execution publicly but keeps the module
    // container internal. Bind that one serialized reference here in the editor.
    // No reflection or dynamic construction in the Android or headless player.
    public static class ResidentDutyBuilder
    {
        const string Path = "Assets/Blockiverse/Art/Resources/ResidentDuties.asset";

        [MenuItem("Blockiverse/Rebuild resident duties")]
        public static void Rebuild()
        {
            var graph = ScriptableObject.CreateInstance<NpcDutyGraph>();
            graph.selector = new DutySelector();
            graph.selector.Children.Add(new ResidentDuty { useFurniture = true });
            graph.selector.Children.Add(new ResidentDuty());
            using var serialized = new SerializedObject(graph);
            var modules = serialized.FindProperty("Graphs");
            modules.arraySize = 1;
            var module = modules.GetArrayElementAtIndex(0);
            var type = typeof(BehaviorGraph).Assembly.GetType("Unity.Behavior.BehaviorGraphModule", throwOnError: true);
            module.managedReferenceValue = Activator.CreateInstance(type, nonPublic: true);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            serialized.Update();
            var data = serialized.FindProperty("Graphs").GetArrayElementAtIndex(0);
            data.FindPropertyRelative("Root").managedReferenceValue = graph.selector;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            serialized.Update();
            var root = serialized.FindProperty("selector");
            var link = serialized.FindProperty("Graphs").GetArrayElementAtIndex(0).managedReferenceValue;
            root.FindPropertyRelative("Graph").managedReferenceValue = link;
            var children = root.FindPropertyRelative("m_Children");
            for (int i = 0; i < children.arraySize; i++)
                children.GetArrayElementAtIndex(i).FindPropertyRelative("Graph").managedReferenceValue = link;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(graph, Path);
            AssetDatabase.SaveAssets();
            var test = NpcDutyGraph.CreateForHost();
            if (!test || !test.IsRunning || test.selector.Children.Count != 2)
                throw new InvalidOperationException("Resident graph is missing a duty or failed to start.");
            test.End();
            UnityEngine.Object.DestroyImmediate(test);
        }
    }
}
