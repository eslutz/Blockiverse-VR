using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace Blockiverse.Editor
{
    // OpenXRBuildProcessor (order 0) preloads its settings even without an active loader.
    // Their Quest-only script types cannot deserialize in a dedicated Linux player.
    internal sealed class BlockiverseServerPreloadedAssets : IPreprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneLinux64 ||
                report.summary.GetSubtarget<StandaloneBuildSubtarget>() != StandaloneBuildSubtarget.Server)
                return;

            var assets = new List<Object>(PlayerSettings.GetPreloadedAssets());
            if (assets.RemoveAll(asset => asset is OpenXRSettings) > 0)
                PlayerSettings.SetPreloadedAssets(assets.ToArray());
        }
    }
}
