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
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

internal class OVRProjectSetupBuildValidator : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPreprocessBuild(BuildReport report)
    {
        var outputDirectory = Path.GetDirectoryName(report.summary.outputPath);
        PreprocessBuild(report.summary.platformGroup, outputDirectory);
    }

    public static void PreprocessBuild(BuildTargetGroup buildTargetGroup, string reportOutputPath = null)
    {
        if (!OVRProjectSetup.IsPlatformSupported(buildTargetGroup))
        {
            return;
        }

        OVRProjectSetup.UpdateTasks(buildTargetGroup, onCompleted: OnUpdated(reportOutputPath));

        // Log telemetry for all rules, except tasks hidden from the generic Project Setup Tool.
        foreach (var task in OVRProjectSetup.Registry.GetTasks(buildTargetGroup))
        {
            if (!OVRProjectSetup.IsTaskVisibleInProjectSetupTool(task))
            {
                continue;
            }

            var unifiedEvent = new OVRPlugin.UnifiedEventData(OVRTelemetryConstants.Editor.FalcoEventName.FeaturesInScene)
            {
                isEssential = OVRPlugin.Bool.False,
                productType = OVRPlugin.ProductType.Editor,
                result = task.IsDone(buildTargetGroup) ? OVRPlugin.UnifiedEventResult.SUCCESS : OVRPlugin.UnifiedEventResult.FAIL
            };
            // Feature-adoption rules log a stable, DS-queryable identifier instead of their
            // verbose, reword-prone description. Every other rule keeps logging its description:
            // the alternative, task.Uid, is a hash of that same description, so it forks on a
            // reword exactly like the description does -- only unreadably.
            var featureLabel =
                Meta.XR.Editor.FeatureActiveRules.TryGetFeatureIdentifier(task, out var featureIdentifier)
                    ? featureIdentifier
                    : task.GetLogMessage(buildTargetGroup);
            unifiedEvent.SetMetadata(OVRTelemetryConstants.Editor.FalcoEventName.FeatureActive, featureLabel);
            unifiedEvent.Send();
        }

        // Validate only valid tasks
        foreach (var task in OVRProjectSetup.GetTasks(buildTargetGroup))
        {
            ValidateTask(task, buildTargetGroup);
        }
    }

    private static Action<OVRConfigurationTaskProcessor> OnUpdated(string outputPath)
    {
        return (processor) =>
        {
            if (!OVRProjectSetup.ProduceReportOnBuild.Value) return;

            var updater = processor as OVRConfigurationTaskUpdater;
            try
            {
                updater?.Summary?.GenerateReport(outputPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning(e.Message);
            }
        };
    }

    private static void ValidateTask(OVRConfigurationTask task, BuildTargetGroup buildTargetGroup)
    {
        if (task.IsIgnored(buildTargetGroup)
            || !OVRProjectSetup.IsTaskVisibleInProjectSetupTool(task)
            || task.Level.GetValue(buildTargetGroup) != OVRProjectSetup.TaskLevel.Required
            || task.IsDone(buildTargetGroup))
        {
            return;
        }

        if (OVRProjectSetup.RequiredThrowErrors.Value)
        {
            throw new BuildFailedException(task.GetFullLogMessage(buildTargetGroup));
        }
        else
        {
            Debug.LogWarning(task.GetFullLogMessage(buildTargetGroup));
        }
    }
}
