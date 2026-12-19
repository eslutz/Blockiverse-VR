using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace Blockiverse.Editor
{
    // OpenXRBuildProcessor and AppUIBuildSetup (both order 0) preload client
    // settings whose script types cannot deserialize in a dedicated Linux player.
    internal sealed class BlockiverseServerPreloadedAssets : IPreprocessBuildWithReport
    {
        public int callbackOrder => 100;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.StandaloneLinux64 ||
                report.summary.GetSubtarget<StandaloneBuildSubtarget>() != StandaloneBuildSubtarget.Server)
                return;

            var assets = new List<Object>(PlayerSettings.GetPreloadedAssets());
            // Keep this editor assembly independent of the transitive App UI package.
            if (assets.RemoveAll(asset => asset is OpenXRSettings ||
                    asset != null && asset.GetType().FullName == "Unity.AppUI.Core.AppUISettings") > 0)
                PlayerSettings.SetPreloadedAssets(assets.ToArray());
        }
    }
}
