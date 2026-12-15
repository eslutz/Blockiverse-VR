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
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine.UIElements;

namespace Meta.XR.Editor
{
    /// <summary>
    /// Contributes the Meta Quest skills catalog to the AI Tools setup wizard: skills published to
    /// the public meta-quest/agentic-tools repository, installed into the selected AI assistant's
    /// project skills folder.
    ///
    /// Skills-only. It installs no binaries and registers no MCP server, so every other
    /// <see cref="IAIToolsProvider"/> member is inert.
    /// </summary>
    [InitializeOnLoad]
    internal class MetaXRSkillsProvider : IAIToolsProvider
    {
        internal static readonly MetaXRSkillsProvider Instance = new();

        static MetaXRSkillsProvider()
        {
            AIToolsSetupRegistry.Register(Instance);
        }

        // A field, not a local, so the downloaded catalog and the expanded/selection state survive
        // the wizard's UI rebuilds.
        private readonly GitHubSkillsSection _skills = new();

        public string Id => "meta-xr-skills";

        // Only Order is read (AIToolsSetupRegistry sorts on it). Negative sorts this ahead of the
        // XR Operator provider, so the GitHub catalog renders above its bundled skills list.
        public ToolCardDescriptor ToolCard => new()
        {
            Label = AIToolsSetupStrings.GitHubSkills.SectionTitle,
            Order = -10
        };

        public VisualElement BuildSkillsSection(Action onStateChanged)
        {
            return _skills.Build(
                SkillsSupport.GetSelectedServiceId(),
                AIToolsSetupModel.GetCurrentProjectRoot(),
                onStateChanged);
        }

        public SetupAction[] GetSetupActions() => Array.Empty<SetupAction>();

        // No MCP server to check. Must be true: AIToolsSetupModel.VerifyConnectionAsync ANDs this
        // across every registered provider, so false here would permanently fail the verify step.
        public Task<bool> VerifyAsync(string serviceExecutable, CancellationToken token) =>
            Task.FromResult(true);

        public VisualElement BuildAdvancedSettings(Action onStateChanged) => null;

        public RegistrationInfo? GetRegistrationInfo(string serviceExecutable) => null;

        public VisualElement BuildActivateSection(Action onStateChanged) => null;

        public PrerequisiteInstall GetPrerequisiteInstall() => null;
    }
}
