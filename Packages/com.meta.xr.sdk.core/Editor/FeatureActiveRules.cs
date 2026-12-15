/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Meta.XR.Editor.RemoteContent;
using Meta.XR.Editor.Utils;
using Meta.XR.Telemetry;
using UnityEditor;
using UnityEngine;
#if USING_XR_SDK_OPENXR
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
using UnityEditor.XR.OpenXR.Features;
#endif

namespace Meta.XR.Editor
{
    [InitializeOnLoad]
    internal static class FeatureActiveRules
    {
        private static readonly string MetaXRDirectory = Path.Combine("Assets", "MetaXR");

        // Stable feature identifier per rule (e.g. "faceTrackingSupport"), declared at the
        // registration site below and keyed by the task's identity. Adoption/velocity telemetry
        // (FEATURE_ACTIVE) logs this identifier instead of the verbose human-readable description,
        // so DS tables are queryable by a stable name. The identifier is chosen explicitly at
        // registration — it is NOT derived from the description text, so rewording a message never
        // changes what gets logged.
        //
        // Naming convention: the OVRProjectConfig field the rule reads (e.g. "faceTrackingSupport"),
        // or, for rules that check for a component in the scene rather than a config field, the
        // component/prefab type name (e.g. "OVRCameraRig"). Once logged, an identifier is a
        // DS-facing name — renaming one forks the metric, so treat it as append-only.
        private static readonly Dictionary<Hash128, string> FeatureIdentifiers = new();

        private static readonly List<OVRConfigurationTask> FeatureTasks = new();

        /// <summary>
        /// The feature-adoption rules registered by this class, in registration order. Tests read
        /// the real rules from here: <see cref="OVRProjectSetup.SetupTemporaryRegistry"/> hides
        /// production tasks from the active registry, and re-creating a task from a copy of its
        /// message text would only assert that the copy still matches the original.
        /// </summary>
        internal static IReadOnlyList<OVRConfigurationTask> RegisteredFeatureTasks => FeatureTasks;

        /// <summary>
        /// Registers a feature-adoption rule and records its stable telemetry identifier.
        /// Mirrors the subset of <see cref="OVRProjectSetup.AddTask"/> parameters these rules use.
        /// </summary>
        private static void AddFeatureTask(
            string featureIdentifier,
            OVRProjectSetup.TaskGroup group,
            Func<BuildTargetGroup, bool> isDone,
            string message,
            OVRProjectSetup.TaskLevel level = OVRProjectSetup.TaskLevel.Recommended,
            BuildTargetGroup platform = BuildTargetGroup.Unknown,
            Action<BuildTargetGroup> fix = null,
            string fixMessage = null,
            Func<BuildTargetGroup, bool> conditionalValidity = null)
        {
            var task = OVRProjectSetup.RegisterTask(
                group: group,
                isDone: isDone,
                platform: platform,
                fix: fix,
                level: level,
                message: message,
                fixMessage: fixMessage,
                conditionalValidity: conditionalValidity);
            if (task != null)
            {
                FeatureIdentifiers[task.Uid] = featureIdentifier;
                FeatureTasks.Add(task);
            }
        }

        /// <summary>
        /// Returns the stable telemetry identifier for a feature-adoption rule, so telemetry can log
        /// that identifier rather than the verbose description.
        /// </summary>
        internal static bool TryGetFeatureIdentifier(OVRConfigurationTask task, out string featureIdentifier)
        {
            return FeatureIdentifiers.TryGetValue(task.Uid, out featureIdentifier);
        }

        static FeatureActiveRules()
        {
            RegisterAppSpaceWarpTask();
            RegisterOVRCameraRigTask();
            RegisterOVRManagerTask();
            RegisterHandTrackingPrefabTask();
            RegisterEyeLevelOrFloorLevelTrackingTask();
            RegisterFloorLevelTrackingTask();
            RegisterHandTrackingTask();
            RegisterControllerTrackingTask();
            RegisterEyeTrackingTask();
            RegisterFoveatedRenderingTask();
            RegisterPassthroughTask();
            RegisterSpatialAnchorsTask();
            RegisterSharedSpatialAnchorsTask();
            RegisterSceneUnderstandingTask();
            RegisterTrackedKeyboardTask();
            RegisterBodyTrackingTask();
            RegisterFaceTrackingTask();
            RegisterRenderModelTask();
            RegisterBoundaryVisibilityTask();
            RegisterColocationSessionTask();
        }

        private static void RegisterAppSpaceWarpTask()
        {
            AddFeatureTask(
                "applicationSpaceWarp",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Optional,
                platform: BuildTargetGroup.Android,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: IsAppSpaceWarpEnabled,
                message: "Enable Application SpaceWarp for improved rendering performance",
                fix: FixAppSpaceWarp,
                fixMessage: "Enable the Application SpaceWarp OpenXR feature"
            );
        }

        private static bool IsAppSpaceWarpEnabled(BuildTargetGroup buildTargetGroup)
        {
#if USING_XR_SDK_OPENXR
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(buildTargetGroup);
            if (settings == null) return false;

#if UNITY_OPENXR_PLUGIN_1_15_0_OR_NEWER && UNITY_6000_1_OR_NEWER
            var spaceWarpFeature = settings.GetFeature<SpaceWarpFeature>();
            if (spaceWarpFeature != null && spaceWarpFeature.enabled) return true;
#endif

            var metaSpaceWarpFeature = settings.GetFeature<Meta.XR.MetaXRSpaceWarp>();
            if (metaSpaceWarpFeature != null && metaSpaceWarpFeature.enabled) return true;
#endif
            return false;
        }

        private static void FixAppSpaceWarp(BuildTargetGroup buildTargetGroup)
        {
#if USING_XR_SDK_OPENXR
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(buildTargetGroup);
            if (settings == null) return;

#if UNITY_OPENXR_PLUGIN_1_15_0_OR_NEWER && UNITY_6000_1_OR_NEWER
            var spaceWarpFeature = settings.GetFeature<SpaceWarpFeature>();
            if (spaceWarpFeature != null)
            {
                spaceWarpFeature.enabled = true;
                FeatureHelpers.RefreshFeatures(buildTargetGroup);
                return;
            }
#endif

            var metaSpaceWarpFeature = settings.GetFeature<Meta.XR.MetaXRSpaceWarp>();
            if (metaSpaceWarpFeature != null)
            {
                metaSpaceWarpFeature.enabled = true;
                FeatureHelpers.RefreshFeatures(buildTargetGroup);
            }
#endif
        }

        private static void RegisterOVRCameraRigTask()
        {
            AddFeatureTask(
                "OVRCameraRig",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ => OVRProjectSetupUtils.FindComponentInScene<OVRCameraRig>() != null,
                message: "Use OVRCameraRig for VR camera setup with head tracking and stereo rendering"
            );
        }

        private static void RegisterOVRManagerTask()
        {
            AddFeatureTask(
                "OVRManager",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ => OVRProjectSetupUtils.FindComponentInScene<OVRManager>() != null,
                message: "Use OVRManager for central VR system and device state management"
            );
        }

        private static void RegisterHandTrackingPrefabTask()
        {
            AddFeatureTask(
                "OVRHandPrefab",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ => OVRProjectSetupUtils.FindComponentInScene<OVRHand>() != null,
                message: "Use OVRHandPrefab for hand tracking with physics capsules and gesture support"
            );
        }

        private static void RegisterEyeLevelOrFloorLevelTrackingTask()
        {
            AddFeatureTask(
                "trackingOriginType",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                {
                    var ovrManager = OVRProjectSetupUtils.FindComponentInScene<OVRManager>();
                    return ovrManager != null &&
                           (ovrManager.trackingOriginType == OVRManager.TrackingOrigin.EyeLevel ||
                            ovrManager.trackingOriginType == OVRManager.TrackingOrigin.FloorLevel);
                },
                message: "Use eye-level or floor-level tracking origin"
            );
        }

        private static void RegisterFloorLevelTrackingTask()
        {
            AddFeatureTask(
                "floorLevelTrackingOrigin",
                conditionalValidity: _ =>
                {
                    var ovrManager = OVRProjectSetupUtils.FindComponentInScene<OVRManager>();
                    return ovrManager != null &&
                           ovrManager.trackingOriginType != OVRManager.TrackingOrigin.EyeLevel;
                },
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                {
                    var ovrManager = OVRProjectSetupUtils.FindComponentInScene<OVRManager>();
                    return ovrManager != null &&
                           ovrManager.trackingOriginType == OVRManager.TrackingOrigin.FloorLevel;
                },
                message: "Use floor-level tracking origin"
            );
        }

        private static void RegisterHandTrackingTask()
        {
            AddFeatureTask(
                "handTrackingSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.handTrackingSupport !=
                    OVRProjectConfig.HandTrackingSupport.ControllersOnly,
                message: "Enable hand tracking support"
            );
        }

        private static void RegisterControllerTrackingTask()
        {
            AddFeatureTask(
                "controllerTrackingSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.handTrackingSupport !=
                    OVRProjectConfig.HandTrackingSupport.HandsOnly,
                message: "Enable controller tracking support"
            );
        }

        private static void RegisterEyeTrackingTask()
        {
            AddFeatureTask(
                "eyeTrackingSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.eyeTrackingSupport !=
                    OVRProjectConfig.FeatureSupport.None,
                message: "Enable eye tracking support"
            );
        }

        private static void RegisterFoveatedRenderingTask()
        {
            AddFeatureTask(
                "foveatedRenderingLevel",
                conditionalValidity: _ => OVRProjectSetupUtils.FindComponentInScene<OVRManager>() != null,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRManager.foveatedRenderingLevel != OVRManager.FoveatedRenderingLevel.Off,
                message: "Enable foveated rendering for performance optimization"
            );
        }

        private static void RegisterPassthroughTask()
        {
            AddFeatureTask(
                "insightPassthroughSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.insightPassthroughSupport !=
                    OVRProjectConfig.FeatureSupport.None ||
                    OVRProjectSetupUtils.FindComponentInScene<OVRPassthroughLayer>() != null,
                message: "Enable Passthrough for mixed reality camera access"
            );
        }

        private static void RegisterSpatialAnchorsTask()
        {
            AddFeatureTask(
                "anchorSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.anchorSupport ==
                    OVRProjectConfig.AnchorSupport.Enabled ||
                    OVRProjectSetupUtils.FindComponentInScene<OVRSpatialAnchor>() != null,
                message: "Enable Spatial Anchors for persistent, world-locked content"
            );
        }

        private static void RegisterSharedSpatialAnchorsTask()
        {
            AddFeatureTask(
                "sharedAnchorSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.sharedAnchorSupport !=
                    OVRProjectConfig.FeatureSupport.None,
                message: "Enable Shared Spatial Anchors for multi-user scenarios"
            );
        }

        private static void RegisterSceneUnderstandingTask()
        {
            AddFeatureTask(
                "sceneSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.sceneSupport !=
                    OVRProjectConfig.FeatureSupport.None ||
#pragma warning disable CS0618 // Intentional use of deprecated OVRSceneManager for feature detection
                    OVRProjectSetupUtils.FindComponentInScene<OVRSceneManager>() != null,
#pragma warning restore CS0618
                message:
                    "Enable Scene Understanding for plane detection, room layout, and scene model generation"
            );
        }

        private static void RegisterTrackedKeyboardTask()
        {
            AddFeatureTask(
                "trackedKeyboardSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.trackedKeyboardSupport !=
                    OVRProjectConfig.TrackedKeyboardSupport.None,
                message: "Enable Tracked Keyboard SDK for physical keyboard tracking and integration"
            );
        }

        private static void RegisterBodyTrackingTask()
        {
            AddFeatureTask(
                "bodyTrackingSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.bodyTrackingSupport !=
                    OVRProjectConfig.FeatureSupport.None,
                message: "Enable Body Tracking for full body pose estimation"
            );
        }

        private static void RegisterFaceTrackingTask()
        {
            AddFeatureTask(
                "faceTrackingSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.faceTrackingSupport !=
                    OVRProjectConfig.FeatureSupport.None,
                message: "Enable Face Tracking for facial expression detection"
            );
        }

        private static void RegisterRenderModelTask()
        {
            AddFeatureTask(
                "renderModelSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.renderModelSupport !=
                    OVRProjectConfig.RenderModelSupport.Disabled,
                message: "Enable Render Model support for controller visualization"
            );
        }

        private static void RegisterBoundaryVisibilityTask()
        {
            AddFeatureTask(
                "boundaryVisibilitySupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.boundaryVisibilitySupport !=
                    OVRProjectConfig.FeatureSupport.None,
                message: "Enable Boundary Visibility for guardian boundary control"
            );
        }

        private static void RegisterColocationSessionTask()
        {
            AddFeatureTask(
                "colocationSessionSupport",
                conditionalValidity: _ => true,
                level: OVRProjectSetup.TaskLevel.Hidden,
                group: OVRProjectSetup.TaskGroup.Features,
                isDone: _ =>
                    OVRProjectConfig.CachedProjectConfig.colocationSessionSupport !=
                    OVRProjectConfig.FeatureSupport.None,
                message: "Enable Colocation Session support for co-located multiplayer"
            );
        }

    }
}
