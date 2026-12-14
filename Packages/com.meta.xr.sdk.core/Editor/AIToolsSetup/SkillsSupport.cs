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

using System.IO;
using Meta.XR.AI.AgentBridge;
using Meta.XR.Editor.UserInterface.RLDS;
using UnityEngine.UIElements;
using AgentBridgeSettings = Meta.XR.AI.AgentBridge.Settings;
using Label = UnityEngine.UIElements.Label;

namespace Meta.XR.Editor
{
    /// <summary>
    /// Shared support for providers that install project-level skills: where a skill goes for the
    /// selected AI assistant, and the telemetry both skill sources report. Lives here rather than
    /// on a provider so no skills provider has to depend on another.
    /// </summary>
    internal static class SkillsSupport
    {
        /// <summary>
        /// The AI assistant currently selected in the wizard. Exposed as a plain string so skills
        /// providers don't need a reference to the settings assembly that backs it.
        /// </summary>
        internal static string GetSelectedServiceId() => AgentBridgeSettings.SelectedServiceId.Value;

        /// <summary>
        /// The folder the selected AI assistant reads project skills from (e.g.
        /// <c>&lt;project&gt;/.claude/skills</c>). Null when the project root is unknown.
        /// </summary>
        internal static string GetDestinationForService(string serviceId, string projectRoot)
        {
            if (string.IsNullOrEmpty(projectRoot))
                return null;

            var service = AIServiceRegistry.GetService(serviceId);
            var subPath = service?.SkillsSubPath ?? Path.Combine(".ai", "skills");
            var combined = Path.Combine(projectRoot, subPath);

            // SkillsSubPath may use forward slashes (e.g. ".claude/skills"); normalize so the
            // whole path uses one consistent separator for the platform.
            return combined
                .Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
        }

        /// <summary>
        /// Heading for a skills section, shared so the bundled and downloaded blocks render alike
        /// where they sit next to each other in the skills step.
        /// </summary>
        internal static Label BuildSectionHeading(string title)
        {
            var heading = new Label(title);
            heading.AddToClassList(RLDSConstants.Typography.Body2SmallLabel);
            heading.style.marginBottom = RLDSConstants.Spacing.Size2XS;
            return heading;
        }

        /// <summary>
        /// The "Destination: &lt;path&gt;" line both skills sections show, or null when there is no
        /// destination to name. Takes the resolved path so a caller that already has one (to scan
        /// install state with) doesn't recompute it.
        /// </summary>
        internal static Label BuildDestinationLabel(string destination)
        {
            if (string.IsNullOrEmpty(destination))
                return null;

            var label = new Label(
                string.Format(AIToolsSetupStrings.Skills.DestinationFormat, destination));
            label.AddToClassList(RLDSConstants.Typography.Meta);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginBottom = RLDSConstants.Spacing.SizeSM;
            return label;
        }

        /// <summary>
        /// Reports the outcome of a skills install. The bundled SDK skills and the downloaded
        /// repository skills differ only by <paramref name="subject"/>, so they stay queryable as
        /// one event.
        /// </summary>
        /// <param name="installedCount">How many skills were actually written.</param>
        /// <param name="attemptedCount">
        /// How many were asked for. Separate from <paramref name="installedCount"/> so a partial
        /// install has a denominator; the two differ only when some skills failed.
        /// </param>
        /// <param name="errorKind">
        /// Which <see cref="AIToolsSetupTelemetryConstants.ErrorKind"/> to report when
        /// <paramref name="error"/> is set, so a partial install is distinguishable from a total one.
        /// </param>
        internal static void SendInstallEvent(
            string subject,
            string serviceId,
            int installedCount,
            string skillIds,
            long durationMs,
            string error,
            int attemptedCount,
            string errorKind = AIToolsSetupTelemetryConstants.ErrorKind.SkillsInstallFailed)
        {
            AIToolsSetupTelemetry.SendEvent(
                AIToolsSetupTelemetryConstants.FalcoEventName.InstallCompleted,
                evt =>
                {
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.Subject, subject);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.ServiceId, serviceId);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.Success, error == null);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.DurationMs, durationMs);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.SkillCount, installedCount);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.AttemptedSkillCount,
                        attemptedCount);
                    if (!string.IsNullOrEmpty(skillIds))
                    {
                        evt.SetMetadata(
                            AIToolsSetupTelemetryConstants.AnnotationType.SkillIds, skillIds);
                    }

                    if (error != null)
                    {
                        evt.SetMetadata(
                            AIToolsSetupTelemetryConstants.AnnotationType.ErrorKind, errorKind);
                        evt.SetMetadata(
                            AIToolsSetupTelemetryConstants.AnnotationType.ErrorMessage, error);
                    }
                },
                isEssential: true);
        }

        /// <summary>Reports the outcome of fetching a remote skills catalog.</summary>
        internal static void SendCatalogLoadedEvent(
            string subject, long durationMs, int skillCount, string error)
        {
            AIToolsSetupTelemetry.SendEvent(
                AIToolsSetupTelemetryConstants.FalcoEventName.SkillsCatalogLoaded,
                evt =>
                {
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.Subject, subject);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.Success, error == null);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.DurationMs, durationMs);
                    evt.SetMetadata(
                        AIToolsSetupTelemetryConstants.AnnotationType.SkillCount, skillCount);
                    if (error != null)
                    {
                        evt.SetMetadata(
                            AIToolsSetupTelemetryConstants.AnnotationType.ErrorKind,
                            AIToolsSetupTelemetryConstants.ErrorKind.SkillsCatalogLoadFailed);
                        evt.SetMetadata(
                            AIToolsSetupTelemetryConstants.AnnotationType.ErrorMessage, error);
                    }
                },
                isEssential: true);
        }
    }
}
