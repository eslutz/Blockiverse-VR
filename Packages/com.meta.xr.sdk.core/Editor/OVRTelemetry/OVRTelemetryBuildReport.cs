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

using Meta.XR.Telemetry;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

[InitializeOnLoad]
internal class OVRTelemetryBuildReport : IPreprocessBuildWithReport
{
    private const string PendingBuildKey = "OVRTelemetryBuildReport.PendingBuild";

    private static BuildReport _pendingReport;

    static OVRTelemetryBuildReport()
    {
        Meta.XR.Editor.Callbacks.Shutdown.editorShutdown += SendPendingBuildEvent;
        Meta.XR.Editor.Callbacks.InitializeOnLoad.Register(RestorePendingReport);
    }

    // First, so that a build failed by another preprocessor is still reported.
    public int callbackOrder => int.MinValue;

    public void OnPreprocessBuild(BuildReport report)
    {
        // A script can build several players before the editor updates again; the previous build has finished.
        SendPendingBuildEvent();
        SetPendingReport(report);
    }

    // A domain reload right after a build loses _pendingReport; that build's report is the latest one.
    private static void RestorePendingReport()
    {
        if (_pendingReport == null && SessionState.GetBool(PendingBuildKey, false))
        {
            SetPendingReport(BuildReport.GetLatestReport());
        }
    }

    // summary.result is final only after BuildPipeline.BuildPlayer returns: send on the first editor update after
    // the build, or at shutdown when a batch mode build exits right away.
    private static void SetPendingReport(BuildReport report)
    {
        _pendingReport = report;
        SessionState.SetBool(PendingBuildKey, true);
        EditorApplication.delayCall -= SendAfterBuild;
        EditorApplication.delayCall += SendAfterBuild;
    }

    private static void SendAfterBuild()
    {
        if (BuildPipeline.isBuildingPlayer)
        {
            // Unity empties delayCall before running its callbacks, so this queues one call for the next update.
            EditorApplication.delayCall += SendAfterBuild;
            return;
        }

        SendPendingBuildEvent();
    }

    private static void SendPendingBuildEvent()
    {
        if (!SessionState.GetBool(PendingBuildKey, false))
        {
            return;
        }

        var buildResult = _pendingReport != null ? _pendingReport.summary.result : BuildResult.Unknown;
        _pendingReport = null;
        SessionState.EraseBool(PendingBuildKey);

        // The build is over: a result that is not final now never will be, so nothing is sent.
        UnifiedEventResult? result = buildResult switch
        {
            BuildResult.Succeeded => UnifiedEventResult.SUCCESS,
            BuildResult.Failed => UnifiedEventResult.FAIL,
            BuildResult.Cancelled => UnifiedEventResult.CANCEL,
            _ => null
        };
        if (result == null)
        {
            return;
        }

        var unifiedEvent = new UnifiedEventData(OVRTelemetryConstants.Editor.FalcoEventName.Build)
        {
            isEssential = true,
            productType = TelemetryProductType.Editor,
            result = result
        };
        unifiedEvent.Send();
    }
}
