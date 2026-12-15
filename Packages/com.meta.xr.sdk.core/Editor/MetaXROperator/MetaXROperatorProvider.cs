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
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Meta.XR.AI.AgentBridge;
using Meta.XR.Editor.ToolingSupport;
using Meta.XR.Guides.Editor.Welcome;
using Meta.XR.Editor.UserInterface;
using Meta.XR.Json;
using Meta.XR.Editor.UserInterface.RLDS;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using RLDSStyles = Meta.XR.Editor.UserInterface.RLDS.Styles;
using Label = UnityEngine.UIElements.Label;

namespace Meta.XR.Editor
{
    [InitializeOnLoad]
    internal class MetaXROperatorProvider : IAIToolsProvider
    {
        internal static readonly MetaXROperatorProvider Instance = new();

        static MetaXROperatorProvider()
        {
            AIToolsSetupRegistry.Register(Instance);

            // The Step-1 CTA depends on two things this provider does not own and that both settle
            // asynchronously: whether a Meta VR CLI install is in flight (the Welcome card can
            // start one too) and whether remote content enables direct install at all. Re-render
            // when either lands, rather than leaving a stale button until the next panel focus.
            MetaVrCliInstaller.StateChanged += OnMetaVrCliInstallerStateChanged;
            WelcomeContentManager.OnContentChanged +=
                AIToolsSetupModel.NotifyProviderStateChanged;
        }

        private static void OnMetaVrCliInstallerStateChanged()
        {
            // The CLI may have just appeared on disk, so the cached "not found" lookup is stale.
            MetaVrCliXrOperator.ResetProbe();
            AIToolsSetupModel.NotifyProviderStateChanged();
        }

        internal enum TransportMode
        {
            McpProxy,
            DirectSSE,
        }

        private const string DefaultSSEUrl = "http://localhost:8720/sse";
        private const string SkillsDirectoryName = "Skills";
        private const int VerifyTimeoutMs = 30000;

        // Short budget: removing a legacy entry is best-effort housekeeping and must not stall the
        // registration it precedes.
        private const int LegacyCleanupTimeoutMs = 10000;

        internal TransportMode SelectedTransport { get; set; } = TransportMode.McpProxy;
        internal bool ShowMcpExplainer { get; set; }
        internal bool ShowTransportComparison { get; set; }
        internal string SkillsInstallResultMessage { get; set; }
        internal bool SkillsInstallResultSuccess { get; set; }
        private string _skillsInstallServiceId;

        public string Id => "meta-xr-operator";

        public ToolCardDescriptor ToolCard => new()
        {
            Label = AIToolsSetupStrings.Tools.MetaXROperatorLabel,
            Description = AIToolsSetupStrings.Tools.MetaXROperatorDescription,
            LearnMoreUrl = AIToolsSetupStrings.Links.MetaXROperatorLearnMoreUrl,
            Icon = TextureContent.CreateContent("feature_ai_agent.png",
                TextureContent.Categories.Generic).Image as Texture2D,
            Order = 0
        };

        public SetupAction[] GetSetupActions()
        {
            return new[]
            {
                new SetupAction
                {
                    Label = "Register metavr (XR Operator)",
                    Order = 10,
                    Execute = RegisterAsync
                }
            };
        }

        public async Task<bool> VerifyAsync(string serviceExecutable, CancellationToken token)
        {
            var serviceId = Meta.XR.AI.AgentBridge.Settings.SelectedServiceId.Value;
            var projectRoot = AIToolsSetupModel.GetCurrentProjectRoot();

            // The two transports register DIFFERENT server names: McpProxy federates XR Operator's
            // tools into metavr's own server (registered as "metavr"), while DirectSSE still
            // registers "meta-xr-operator". Matching the wrong one silently fails verification.
            var federated = SelectedTransport == TransportMode.McpProxy
                || MetaVrCliXrOperator.AlwaysRegistersViaProxy(serviceId);
            var serverName = federated ? MetaVrCliXrOperator.MetavrServerName : OperatorMcpName;

            // OpenCode has no `mcp list` CLI, and spawning `opencode` with unknown args launches
            // its interactive TUI, which hangs until VerifyTimeoutMs. On the federated path metavr
            // writes opencode.json itself, so read that back instead. DirectSSE remains
            // manual-only and therefore unverifiable.
            if (serviceId == OpenCodeService.ServiceId)
                return federated && OpenCodeConfigHasServer(projectRoot, serverName);

            // Muse Code: no usable `mcp list` CLI, and spawning `muse` may launch its TUI. metavr
            // writes ~/.config/muse/settings.json itself on the federated path, so read it back.
            if (serviceId == MuseCodeService.ServiceId)
                return federated && (MuseConfigHasServer(serverName) ?? false);

            // Read each agent's config file directly instead of spawning a slow `mcp list`; the
            // paths/keys/scopes mirror what `metavr mcp install <agent>` writes. A null result
            // means no known config file exists, so we fall through to `mcp list`.
            if (serviceId == GeminiCliService.ServiceId)
            {
                var fromConfig = GeminiConfigHasServer(projectRoot, serverName);
                if (fromConfig.HasValue)
                    return fromConfig.Value;
            }

            if (serviceId == ClaudeCodeService.ServiceId)
            {
                var fromConfig = ClaudeConfigHasServer(projectRoot, serverName);
                if (fromConfig.HasValue)
                    return fromConfig.Value;
            }

            if (serviceId == CodexService.ServiceId)
            {
                var fromConfig = CodexConfigHasServer(serverName);
                if (fromConfig.HasValue)
                    return fromConfig.Value;
            }

            var resolved = AIToolsSetupModel.ResolveExecutablePath(serviceExecutable);
            var result = await AIToolsSetupModel.RunProcessAsync(
                resolved, "mcp list", token, VerifyTimeoutMs, projectRoot);
            if (token.IsCancellationRequested) return false;
            if (result.exitCode < 0 || result.timedOut) return false;

            // Match the registered-server table on stdout only. All four agent CLIs print the
            // `mcp list` table to stdout; stderr carries warnings/errors, and folding it into
            // the match let an stderr line that merely mentions the server name (e.g.
            // "metavr: could not reach ...") read as a successful verification.
            var listOutput = result.stdout ?? string.Empty;
            return federated
                ? MetaVrCliXrOperator.MetavrAppearsInMcpList(listOutput)
                : OperatorAppearsInMcpList(listOutput);
        }

        // --- OpenCode config-file check (no `mcp list` CLI to ask) ---

        /// <summary>
        /// True when an opencode.json (project scope, then user scope) registers
        /// <paramref name="serverName"/>. OpenCode nests servers under "mcp"; "mcpServers" is also
        /// accepted so a hand-written config in the more common shape still verifies.
        /// </summary>
        private static bool OpenCodeConfigHasServer(string projectRoot, string serverName)
        {
            var projectContent = string.IsNullOrEmpty(projectRoot)
                ? null
                : ReadFileOrNull(Path.Combine(projectRoot, "opencode.json"));
            var userContent = ReadFileOrNull(Path.Combine(
                AIToolsSetupModel.GetUserHome(), ".config", "opencode", "opencode.json"));

            return OpenCodeSettingsContainServer(projectContent, serverName)
                || OpenCodeSettingsContainServer(userContent, serverName);
        }

        /// <summary>True when an opencode.json registers <paramref name="serverName"/>.</summary>
        internal static bool OpenCodeSettingsContainServer(string settingsJson, string serverName)
        {
            if (string.IsNullOrEmpty(settingsJson))
                return false;
            try
            {
                var root = JsonObject.Parse(settingsJson);
                return root["mcp"]?[serverName] != null
                    || root["mcpServers"]?[serverName] != null;
            }
            catch
            {
                return false;
            }
        }

        // --- Gemini config-file check (Gemini's `mcp list` is too noisy to parse reliably) ---

        private const string OperatorMcpName = "meta-xr-operator";

        // Gemini defaults to project scope; also accept a user-scope registration. Returns null when
        // no settings file exists so the caller falls back to `mcp list`.
        private static bool? GeminiConfigHasServer(string projectRoot, string serverName)
        {
            var projectContent = string.IsNullOrEmpty(projectRoot)
                ? null
                : ReadFileOrNull(Path.Combine(projectRoot, ".gemini", "settings.json"));
            var userContent = ReadFileOrNull(
                Path.Combine(AIToolsSetupModel.GetUserHome(), ".gemini", "settings.json"));

            if (projectContent == null && userContent == null)
                return null;

            return GeminiSettingsContainServer(projectContent, serverName)
                || GeminiSettingsContainServer(userContent, serverName);
        }

        /// <summary>True when a Gemini settings.json registers meta-xr-operator under mcpServers.</summary>
        internal static bool GeminiSettingsContainOperator(string settingsJson) =>
            GeminiSettingsContainServer(settingsJson, OperatorMcpName);

        /// <summary>True when a Gemini settings.json registers <paramref name="serverName"/>.</summary>
        internal static bool GeminiSettingsContainServer(string settingsJson, string serverName) =>
            JsonMcpServersContain(settingsJson, serverName);

        // --- Claude Code config-file check (faster than spawning `claude mcp list`) ---

        // metavr registers Claude at local scope (~/.claude.json projects[cwd].mcpServers); user
        // scope and .mcp.json are also checked. Null when no config file exists.
        private static bool? ClaudeConfigHasServer(string projectRoot, string serverName)
        {
            var claudeJson = ReadFileOrNull(GetClaudeConfigJsonPath());
            var mcpJson = string.IsNullOrEmpty(projectRoot)
                ? null
                : ReadFileOrNull(Path.Combine(projectRoot, ".mcp.json"));

            if (claudeJson == null && mcpJson == null)
                return null;

            return ClaudeJsonHasServer(claudeJson, projectRoot, serverName)
                || JsonMcpServersContain(mcpJson, serverName);
        }

        // $CLAUDE_CONFIG_DIR/.claude.json when set, else ~/.claude.json.
        private static string GetClaudeConfigJsonPath()
        {
            var configDir = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            var baseDir = string.IsNullOrEmpty(configDir)
                ? AIToolsSetupModel.GetUserHome()
                : configDir;
            return Path.Combine(baseDir, ".claude.json");
        }

        /// <summary>
        /// True when a .claude.json registers <paramref name="serverName"/> at user scope
        /// (mcpServers) or local scope (projects[projectRoot].mcpServers). Project keys are
        /// path-normalized: Claude stores them with forward slashes even on Windows.
        /// </summary>
        internal static bool ClaudeJsonHasServer(
            string claudeJson, string projectRoot, string serverName)
        {
            if (string.IsNullOrEmpty(claudeJson))
                return false;
            try
            {
                var root = JsonObject.Parse(claudeJson);
                if (root["mcpServers"]?[serverName] != null)
                    return true;

                var projects = root["projects"] as JsonObject;
                if (string.IsNullOrEmpty(projectRoot) || projects == null)
                    return false;

                foreach (var project in projects)
                {
                    if (PathsEqual(project.Key, projectRoot)
                        && project.Value?["mcpServers"]?[serverName] != null)
                        return true;
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        // --- Codex config-file check (faster than spawning `codex mcp list`) ---

        // metavr writes ~/.codex/config.toml (honors CODEX_HOME); user scope only. Null when absent.
        private static bool? CodexConfigHasServer(string serverName)
        {
            var content = ReadFileOrNull(GetCodexConfigTomlPath());
            if (content == null)
                return null;
            return CodexConfigContainsServer(content, serverName);
        }

        private static string GetCodexConfigTomlPath()
        {
            var codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
            var baseDir = string.IsNullOrEmpty(codexHome)
                ? Path.Combine(AIToolsSetupModel.GetUserHome(), ".codex")
                : codexHome;
            return Path.Combine(baseDir, "config.toml");
        }

        /// <summary>
        /// True when a Codex config.toml declares the [mcp_servers.<paramref name="serverName"/>]
        /// table. Anchored to the table header so a sibling like [mcp_servers.meta-xr-operator]
        /// isn't matched.
        /// </summary>
        internal static bool CodexConfigContainsServer(string configToml, string serverName)
        {
            if (string.IsNullOrEmpty(configToml))
                return false;
            var name = System.Text.RegularExpressions.Regex.Escape(serverName);
            var pattern = $@"(?m)^\s*\[mcp_servers\.(?:{name}|""{name}"")[\].]";
            return System.Text.RegularExpressions.Regex.IsMatch(configToml, pattern);
        }

        // --- Muse Code config-file check (Muse has no usable `mcp list`; read settings.json) ---

        // metavr writes Muse's settings.json (user scope only) with a standard mcpServers map. Null
        // when the file is absent so VerifyAsync can treat "no file" as "not registered" rather than
        // spawning `muse`, whose `mcp` subcommand is OAuth-only and whose bare launch opens the
        // interactive TUI.
        private static bool? MuseConfigHasServer(string serverName)
        {
            var content = ReadFileOrNull(MuseSettingsPathFrom(
                GetMuseHome(), Environment.GetEnvironmentVariable("XDG_CONFIG_HOME")));
            if (content == null)
                return null;
            return MuseSettingsContainServer(content, serverName);
        }

        // Mirrors metavr's muse_config_path_from: an absolute XDG_CONFIG_HOME wins, a relative one
        // is ignored, otherwise <home>/.config. Path is <root>/muse/settings.json.
        internal static string MuseSettingsPathFrom(string home, string xdgConfigHome)
        {
            var root = (!string.IsNullOrEmpty(xdgConfigHome) && Path.IsPathRooted(xdgConfigHome))
                ? xdgConfigHome
                : Path.Combine(home, ".config");
            return Path.Combine(root, "muse", "settings.json");
        }

        // Mirrors metavr's skills::home() (HOME then USERPROFILE) so the Muse skill and MCP entry
        // land under the same root.
        private static string GetMuseHome()
        {
            var home = Environment.GetEnvironmentVariable("HOME");
            if (!string.IsNullOrEmpty(home))
                return home;
            var userProfile = Environment.GetEnvironmentVariable("USERPROFILE");
            if (!string.IsNullOrEmpty(userProfile))
                return userProfile;
            return AIToolsSetupModel.GetUserHome();
        }

        /// <summary>
        /// True when a Muse settings.json registers <paramref name="serverName"/> under mcpServers
        /// WITH a `mode` field. metavr always writes "mode":"optional"; an entry missing `mode` is
        /// Muse's broken `required` default that the installer exists to repair, so it must not
        /// verify green.
        /// </summary>
        internal static bool MuseSettingsContainServer(string settingsJson, string serverName)
        {
            if (string.IsNullOrEmpty(settingsJson))
                return false;
            try
            {
                var entry = JsonObject.Parse(settingsJson)["mcpServers"]?[serverName];
                return entry != null && entry["mode"] != null;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Whether the pre-install legacy-entry cleanup should spawn the agent CLI. False for agents
        /// with no `mcp remove` command (OpenCode, Muse Code), where the spawn is useless and can
        /// stall or launch an interactive TUI.
        /// </summary>
        internal static bool ShouldRunLegacyCleanup(string serviceId) =>
            serviceId != OpenCodeService.ServiceId && serviceId != MuseCodeService.ServiceId;

        /// <summary>True when a JSON document registers mcpServers.<paramref name="serverName"/>.</summary>
        internal static bool JsonMcpServersContain(string json, string serverName)
        {
            if (string.IsNullOrEmpty(json))
                return false;
            try
            {
                return JsonObject.Parse(json)["mcpServers"]?[serverName] != null;
            }
            catch
            {
                return false;
            }
        }

        // Separator- and case-insensitive compare (Claude project keys use forward slashes on Windows).
        private static bool PathsEqual(string a, string b) =>
            string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);

        private static string NormalizePath(string path) =>
            string.IsNullOrEmpty(path) ? string.Empty : path.Replace('\\', '/').TrimEnd('/');

        private static string ReadFileOrNull(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch
            {
                return null;
            }
        }

        // Gemini wraps list output in ANSI color codes; strip them so the line anchor below works.
        private static readonly System.Text.RegularExpressions.Regex AnsiEscapeRegex =
            new System.Text.RegularExpressions.Regex(@"\x1b\[[0-9;]*[A-Za-z]");

        // Matches the name only as a server entry (start of line), not mid-line file-path mentions.
        private static readonly System.Text.RegularExpressions.Regex OperatorListEntryRegex =
            new System.Text.RegularExpressions.Regex(
                @"(?m)^[\s\u2713\u2717\u26a0\u2022\-\*]*meta-xr-operator(?:\s|:|$)");

        /// <summary>
        /// Returns true when the meta-xr-operator MCP server appears as a registered entry in an
        /// `mcp list` output. ANSI color codes are stripped first, then a line-anchored match (not a
        /// bare substring) is applied so file-path mentions of "meta-xr-operator" in noisy CLI
        /// output don't register as false positives.
        /// </summary>
        internal static bool OperatorAppearsInMcpList(string output)
        {
            if (string.IsNullOrEmpty(output)) return false;
            var clean = AnsiEscapeRegex.Replace(output, string.Empty);
            return OperatorListEntryRegex.IsMatch(clean);
        }

        public VisualElement BuildAdvancedSettings(Action onStateChanged)
        {
            var container = new VisualElement();
            BuildMcpExplainer(container, onStateChanged);
            BuildTransportSettings(container, onStateChanged);
            return container;
        }

        public VisualElement BuildActivateSection(Action onStateChanged)
        {
            var container = new VisualElement();
            BuildActivateSection(container, onStateChanged);
            return container;
        }

        public VisualElement BuildSkillsSection(Action onStateChanged)
        {
            var container = new VisualElement();
            BuildSkillsSection(container, onStateChanged);
            return container;
        }

        public PrerequisiteInstall GetPrerequisiteInstall()
        {
            // The wizard re-invokes this on every refresh (focus, service change, bridge toggle),
            // which is the hook we use to notice a CLI or tool installed outside the editor. It is
            // TTL-throttled, so repeated calls within one UI build reuse the cache instead of
            // rescanning. Done here rather than on EditorApplication.focusChanged so it can't race
            // AIToolsSetupWindow.OnFocus (which refreshes step state on the same event) and so no
            // probe runs while the panel is closed.
            MetaVrCliXrOperator.InvalidateIfStale();

            var cliInstalled = MetaVrCliXrOperator.IsMetaVrCliInstalled();

            // Only State A consults the direct-install gate, and resolving it walks the resolved
            // remote content, so don't pay for it once the CLI is present.
            var directInstall = !cliInstalled && MetaVrCliXrOperator.IsDirectCliInstallAvailable();

            return BuildPrerequisiteInstall(cliInstalled, directInstall);
        }

        /// <summary>
        /// Composes the Step-1 descriptor from the two pieces of state that decide it. Split out
        /// from <see cref="GetPrerequisiteInstall"/> — which reads that state from the filesystem
        /// and the remote content — so each state's descriptor can be asserted without putting the
        /// machine into that state.
        /// </summary>
        internal static PrerequisiteInstall BuildPrerequisiteInstall(
            bool metaVrCliInstalled, bool directCliInstallAvailable)
        {
            // State A: no Meta VR CLI. Which CTA to show is the Welcome card's decision, read from
            // the same remote `enableDirectInstall` flag and the same platform check so the two
            // entry points cannot disagree:
            //   - enabled  -> "Install Meta VR CLI", running the Welcome card's own installer and
            //                 then continuing into the XR Operator install (one click, whole step).
            //   - disabled -> a CtaUrl link to the public prerequisites page, so the panel never
            //                 pipes a downloaded script into a shell. CtaUrl keeps the step
            //                 Incomplete: no sticky Error and no false install telemetry.
            if (!metaVrCliInstalled)
            {
                var directInstall = directCliInstallAvailable;
                return new PrerequisiteInstall
                {
                    Label = AIToolsSetupStrings.SubSteps.InstallXROperator,
                    Description = AIToolsSetupStrings.Descriptions.InstallXROperatorViaCli,
                    InstalledStatusText = AIToolsSetupStrings.ConnectionStatus.XROperatorInstalled,
                    NotInstalledStatusText = AIToolsSetupStrings.ConnectionStatus.MetaVrCliNotInstalled,
                    InstallButtonText = directInstall
                        ? AIToolsSetupStrings.Buttons.InstallMetaVrCli
                        : AIToolsSetupStrings.Buttons.DownloadMetaVrCli,
                    InstallingText = AIToolsSetupStrings.Processing.InstallingMetaVrCli,
                    IsInstalled = MetaVrCliXrOperator.IsXrOperatorInstalled,
                    // Exactly one of these is ever set: CtaUrl short-circuits InstallAsync in the
                    // window's Incomplete branch.
                    CtaUrl = directInstall ? null : AIToolsSetupStrings.Links.MetaVrCliDownloadUrl,
                    InstallAsync = directInstall
                        ? MetaVrCliXrOperator.InstallMetaVrCliAsync
                        : null
                };
            }

            // States B and C: the CLI is present. IsInstalled() drives Incomplete (B) vs Complete
            // (C); NeedsUpdate adds the Update button on top of Complete. InstallAsync doubles as
            // the update action, matching how the wizard's onUpdate is wired.
            return new PrerequisiteInstall
            {
                Label = AIToolsSetupStrings.SubSteps.InstallXROperator,
                Description = AIToolsSetupStrings.Descriptions.InstallXROperatorViaCli,
                InstalledStatusText = AIToolsSetupStrings.ConnectionStatus.XROperatorInstalled,
                NotInstalledStatusText = AIToolsSetupStrings.ConnectionStatus.XROperatorNotInstalled,
                InstallButtonText = AIToolsSetupStrings.Buttons.InstallXROperator,
                ReinstallButtonText = AIToolsSetupStrings.Buttons.ReinstallXROperator,
                UpdateButtonText = AIToolsSetupStrings.Buttons.UpdateXROperator,
                InstallingText = AIToolsSetupStrings.Processing.InstallingXROperator,
                IsInstalled = MetaVrCliXrOperator.IsXrOperatorInstalled,
                NeedsUpdate = MetaVrCliXrOperator.XrOperatorNeedsUpdate,
                InstallAsync = MetaVrCliXrOperator.InstallXrOperatorAsync
            };
        }

        // --- Setup actions ---

        private async Task<bool> RegisterAsync(SetupContext ctx, CancellationToken token)
        {
            if (SelectedTransport == TransportMode.McpProxy
                || MetaVrCliXrOperator.AlwaysRegistersViaProxy(ctx.ServiceId))
                return await RegisterProxyAsync(ctx, token);
            return await RegisterSSEAsync(ctx, token);
        }

        private async Task<bool> RegisterProxyAsync(SetupContext ctx, CancellationToken token)
        {
            var metavr = MetaVrCliXrOperator.FindMetaVrCli();
            if (metavr == null)
            {
                UnityEngine.Debug.LogError(
                    "[MetaXROperator] Meta VR CLI is not installed. " +
                    "Complete the XR Operator install step in the AI Tools setup wizard first.");
                return false;
            }

            var projectRoot = AIToolsSetupModel.GetCurrentProjectRoot();

            // Migration cleanup: best-effort removal of a stale meta-xr-operator entry left by the
            // old bundled-proxy flow, so the agent doesn't end up with both it and metavr.
            //
            // Skipped for OpenCode and Muse Code: neither has an `mcp remove` CLI (OpenCode's old
            // flow was manual-only; Muse's `mcp` subcommand is OAuth login/out only), and spawning
            // them with unknown args risks launching an interactive TUI that hangs until the
            // timeout — the same reason VerifyAsync special-cases them. metavr writes their config
            // itself, so there is nothing to clean up here anyway.
            //
            // MUST be try/catch: RunProcessAsync does not return an error code for a missing
            // executable, it throws. Unguarded, an agent CLI that isn't on Unity's PATH would fail
            // the whole registration even though `metavr mcp install <agent>` writes the config file
            // itself and never needs that CLI.
            if (ShouldRunLegacyCleanup(ctx.ServiceId))
            {
                try
                {
                    var cleanup = await AIToolsSetupModel.RunProcessAsync(
                        ctx.ServiceExecutable, MetaVrCliXrOperator.BuildRemoveLegacyEntryArgs(),
                        token, LegacyCleanupTimeoutMs, projectRoot);

                    // Best-effort housekeeping. A non-zero exit is the only genuine failure
                    // signal RunProcessAsync surfaces here (it returns rather than throws), so
                    // leave a breadcrumb — a stale meta-xr-operator entry may persist beside
                    // metavr (locked/corrupt config), or the CLI simply had nothing to remove.
                    // Diagnosable rather than fully silent; never fails registration.
                    if (!cleanup.timedOut && cleanup.exitCode != 0)
                    {
                        var detail = string.IsNullOrWhiteSpace(cleanup.stderr)
                            ? cleanup.stdout : cleanup.stderr;
                        UnityEngine.Debug.Log(
                            "[MetaXROperator] Legacy meta-xr-operator cleanup exited " +
                            $"{cleanup.exitCode} (nothing to remove, or a real failure). {detail}");
                    }
                }
                catch
                {
                    // Expected and benign: no legacy entry, or the agent CLI isn't on Unity's
                    // PATH (metavr writes the config itself and never needs it). Not fatal; not
                    // logged, so an expected condition doesn't read as a problem.
                }

                if (token.IsCancellationRequested) return false;
            }

            var agent = MetaVrCliXrOperator.MetaVrAgentForService(ctx.ServiceId);
            (int exitCode, string stdout, string stderr, bool timedOut) result;
            if (agent != null)
            {
                result = await AIToolsSetupModel.RunProcessAsync(
                    metavr, MetaVrCliXrOperator.BuildMcpInstallArgs(agent), token,
                    workingDirectory: projectRoot);
            }
            else
            {
                // devmate and anything unmapped: register metavr's stdio server through the
                // agent's own `mcp add`.
                result = await AIToolsSetupModel.RunProcessAsync(
                    ctx.ServiceExecutable,
                    MetaVrCliXrOperator.BuildFallbackMcpAddArgs($"\"{metavr}\""), token,
                    workingDirectory: projectRoot);
            }

            if (token.IsCancellationRequested) return false;
            return result.exitCode == 0 || (result.stderr?.Contains("already exists") ?? false);
        }

        /// <summary>
        /// Builds the `mcp add` argument string that registers the meta-xr-operator proxy as a
        /// stdio MCP server. Most CLIs (Claude, Codex, Devmate) use the `-- &lt;command&gt;` form to
        /// separate the launched command from the CLI's own flags. Gemini's parser (yargs) treats
        /// `--` as end-of-options and leaves its required &lt;commandOrUrl&gt; positional empty, so the
        /// proxy path must be passed positionally with no `--`.
        /// The caller supplies <paramref name="proxyPathToken"/> already quoted/expanded as needed
        /// (absolute + quoted for execution; "~"/"$env:" + unquoted for the displayed command so
        /// the shell still expands it).
        /// </summary>
        internal static string BuildProxyAddArgs(string serviceId, string proxyPathToken)
        {
            if (serviceId == GeminiCliService.ServiceId)
                return $"mcp add meta-xr-operator {proxyPathToken}";
            return $"mcp add meta-xr-operator -- {proxyPathToken}";
        }

        private async Task<bool> RegisterSSEAsync(SetupContext ctx, CancellationToken token)
        {
            var result = await AIToolsSetupModel.RunProcessAsync(
                ctx.ServiceExecutable,
                $"mcp add meta-xr-operator -t sse {DefaultSSEUrl}", token,
                workingDirectory: AIToolsSetupModel.GetCurrentProjectRoot());
            if (token.IsCancellationRequested) return false;
            return result.exitCode == 0 || (result.stderr?.Contains("already exists") ?? false);
        }

        private Task<bool> ActivateAsync(SetupContext ctx, CancellationToken token)
        {
            EnsureMetaXROperatorActivated();
            return Task.FromResult(true);
        }

        private Task<bool> InstallSkillsAsync(SetupContext ctx, CancellationToken token)
        {
            var skills = InstallSkills(ctx.ServiceId);
            _skillsInstallServiceId = ctx.ServiceId;
            if (skills.error == null && skills.count > 0)
            {
                SkillsInstallResultMessage = string.Format(
                    AIToolsSetupStrings.Skills.InstalledFormat,
                    skills.count, skills.destination);
                SkillsInstallResultSuccess = true;
            }
            else if (skills.error != null)
            {
                SkillsInstallResultMessage = skills.error;
                SkillsInstallResultSuccess = false;
            }
            return Task.FromResult(true);
        }

        // --- Registration command ---

        public RegistrationInfo? GetRegistrationInfo(string serviceExecutable)
        {
            var serviceId = Meta.XR.AI.AgentBridge.Settings.SelectedServiceId.Value;

            // DirectSSE is unchanged: it still registers the server under its own name, pointing at
            // the OpenXR layer's SSE endpoint rather than at metavr.
            // Services that can't register the SSE server at all (Muse Code) skip this block and
            // fall through to the proxy command below, so the card still offers a working Run.
            if (SelectedTransport == TransportMode.DirectSSE
                && !MetaVrCliXrOperator.AlwaysRegistersViaProxy(serviceId))
            {
                var sseCommand = $"{serviceExecutable} mcp add {OperatorMcpName} -t sse {DefaultSSEUrl}";

                // OpenCode has no `mcp add` CLI and metavr isn't involved on this path, so it stays
                // manual: show the command to copy plus OpenCode's docs, with no Run button.
                if (serviceId == OpenCodeService.ServiceId)
                {
                    return new RegistrationInfo
                    {
                        Label = AIToolsSetupStrings.Registration.RuntimeToolsLabel,
                        Description = AIToolsSetupStrings.Registration.RuntimeToolsDescription,
                        Command = sseCommand,
                        DocsUrl = AIToolsSetupStrings.Links.OpenCodeMcpDocsUrl,
                        DocsLinkText = AIToolsSetupStrings.OpenCode.DocsLinkText,
                        ManualInstructions = AIToolsSetupStrings.OpenCode.ManualInstructions,
                        ManualOnly = true
                    };
                }

                return new RegistrationInfo
                {
                    Label = AIToolsSetupStrings.Registration.RuntimeToolsLabel,
                    Description = AIToolsSetupStrings.Registration.RuntimeToolsDescription,
                    Command = sseCommand
                };
            }

            // McpProxy (federated): register metavr's own MCP server; XR Operator's tools reach the
            // assistant through it.
            //
            // Shown as the bare `metavr`, not the resolved absolute path: this command is for the
            // user to paste into a terminal, where the CLI is on PATH. The absolute path is long
            // enough to wrap badly in the narrow command block, and the panel's own execution
            // resolves the binary independently (RegisterProxyAsync -> FindMetaVrCli) rather than
            // parsing this string.
            var agent = MetaVrCliXrOperator.MetaVrAgentForService(serviceId);
            var command = agent != null
                ? $"{MetaVrCliXrOperator.MetavrCommandName} " +
                  MetaVrCliXrOperator.BuildMcpInstallArgs(agent)
                : $"{serviceExecutable} " + MetaVrCliXrOperator.BuildFallbackMcpAddArgs(
                    MetaVrCliXrOperator.MetavrCommandName);

            // OpenCode auto-registers on this path: `metavr mcp install open-code -y` writes
            // opencode.json directly without ever spawning `opencode`, and VerifyAsync reads that
            // file back — so it no longer needs to be manual-only.
            return new RegistrationInfo
            {
                Label = AIToolsSetupStrings.Registration.RuntimeToolsLabel,
                Description = AIToolsSetupStrings.Registration.RuntimeToolsDescription,
                Command = command,
                // Reached with Direct SSE selected only for services that can't register it. The
                // command then contradicts the selected transport, so explain why.
                HelperText = SelectedTransport == TransportMode.DirectSSE
                    ? AIToolsSetupStrings.Registration.ProxyFallbackHelper
                    : null
            };
        }

        // --- Proxy ---

        internal static string GetInstalledProxyPath()
        {
            var userHome = AIToolsSetupModel.GetUserHome();
            var proxyName = AIToolsSetupModel.IsWindows()
                ? "meta-xr-operator-mcp-proxy.exe"
                : "meta-xr-operator-mcp-proxy";
            return Path.Combine(userHome, "meta-xr-operator", proxyName);
        }

        internal static string GetProxyPathForCommand()
        {
            if (AIToolsSetupModel.IsWindows())
                return @"$env:USERPROFILE\meta-xr-operator\meta-xr-operator-mcp-proxy.exe";
            return "~/meta-xr-operator/meta-xr-operator-mcp-proxy";
        }

        internal static string FindProxyBinary()
        {
            string platformDir;
            string proxyName;

            if (AIToolsSetupModel.IsWindows())
            {
                platformDir = "Windows";
                proxyName = "meta-xr-operator-mcp-proxy.exe";
            }
            else if (AIToolsSetupModel.IsMac())
            {
                platformDir = "Mac";
                proxyName = "meta-xr-operator-mcp-proxy";
            }
            else
            {
                platformDir = "Linux";
                proxyName = "meta-xr-operator-mcp-proxy";
            }

            return MetaXROperatorPaths.GetProxyBinaryPath(platformDir, proxyName);
        }

        internal (string path, string error) InstallProxy(string sourcePath)
        {
            try
            {
                if (sourcePath == null)
                    return (null, AIToolsSetupStrings.Errors.ProxyBinaryNotFound);

                var destPath = GetInstalledProxyPath();
                var destDir = Path.GetDirectoryName(destPath);
                Directory.CreateDirectory(destDir);

                if (File.Exists(destPath))
                {
                    try { File.Delete(destPath); }
                    catch (IOException)
                    {
                        return (null, string.Format(
                            AIToolsSetupStrings.Errors.ProxyOverwriteFormat, destPath));
                    }
                }

                using (var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read))
                using (var dest = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                {
                    source.CopyTo(dest);
                }

                if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                    Process.Start("chmod", $"+x \"{destPath}\"")?.WaitForExit();

                return (destPath, null);
            }
            catch (Exception e)
            {
                return (null, string.Format(
                    AIToolsSetupStrings.Errors.ProxyInstallExceptionFormat, e.Message));
            }
        }

        internal bool IsProxyInstalled()
        {
            var path = GetInstalledProxyPath();
            return path != null && File.Exists(path);
        }

        // Installed but stale? Compare the on-disk copy against the SDK-bundled binary byte-for-byte.
        // Returns false when not installed (that's "install", not "update") or when the source can't be
        // resolved (don't show an Update button we can't satisfy).
        internal bool ProxyNeedsUpdate()
        {
            try
            {
                var installedPath = GetInstalledProxyPath();
                if (installedPath == null || !File.Exists(installedPath))
                    return false;

                var sourcePath = FindProxyBinary(); // main-thread UPM resolution
                if (sourcePath == null || !File.Exists(sourcePath))
                    return false;

                return !FileComparison.ContentsEqual(sourcePath, installedPath);
            }
            catch (Exception)
            {
                // Never let a detection hiccup (transient IO, resolution failure) break the panel refresh
                // or nag with a spurious Update button.
                return false;
            }
        }

        // --- Activation ---

        internal static void EnsureMetaXROperatorActivated()
        {
            if (MetaXROperatorActivator.AreBinariesPresent() && !MetaXROperatorActivator.IsActivated)
                MetaXROperatorActivator.Activate();
        }

        // --- Skills ---

        internal static string FindSkillsDirectory([CallerFilePath] string sourceFilePath = "")
        {
            // 1. Proper UPM resolution: find the package that ships this assembly (the core SDK)
            //    and look up its Editor/MetaXROperator/Skills folder. Robust across install layouts
            //    (embedded, local, or Library/PackageCache) where the physical path varies.
            var packageSkills = ResolvePackageSkillsDirectory();
            if (packageSkills != null)
                return packageSkills;

            // 2. Embedded/source layout: Skills sits next to this source file.
            if (!string.IsNullOrEmpty(sourceFilePath))
            {
                var scriptDir = Path.GetDirectoryName(sourceFilePath);
                if (!string.IsNullOrEmpty(scriptDir))
                {
                    var path = Path.Combine(scriptDir, SkillsDirectoryName);
                    if (Directory.Exists(path))
                        return path;
                }
            }

            // 3. Known relative fallbacks.
            string[] basePaths =
            {
                "Packages/com.meta.xr.sdk.core/Editor/MetaXROperator",
                "Assets/Oculus/VR/Editor/MetaXROperator"
            };
            foreach (var basePath in basePaths)
            {
                var path = Path.Combine(basePath, SkillsDirectoryName);
                if (Directory.Exists(path))
                    return path;
            }

            return null;
        }

        /// <summary>
        /// Resolves the bundled Skills directory via the Unity Package Manager so we use the
        /// package's actual on-disk location rather than assuming a fixed path. Returns null
        /// when this code isn't part of a UPM package (e.g. running from Assets/).
        /// </summary>
        private static string ResolvePackageSkillsDirectory()
        {
            try
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(
                    typeof(MetaXROperatorProvider).Assembly);
                if (package != null && !string.IsNullOrEmpty(package.resolvedPath))
                {
                    var path = Path.Combine(
                        package.resolvedPath, "Editor", "MetaXROperator", SkillsDirectoryName);
                    if (Directory.Exists(path))
                        return path;
                }
            }
            catch
            {
                // PackageManager lookup unavailable — callers fall back to other strategies.
            }

            return null;
        }

        internal static int CountBundledSkills()
        {
            var sourceDir = FindSkillsDirectory();
            if (sourceDir == null) return 0;
            var count = 0;
            foreach (var d in Directory.GetDirectories(sourceDir))
            {
                if (HasSkillEntryFile(d)) count++;
            }
            return count;
        }

        internal static int CountInstalledSkills(string serviceId, string projectRoot)
        {
            var sourceDir = FindSkillsDirectory();
            var destDir = SkillsSupport.GetDestinationForService(serviceId, projectRoot);
            if (sourceDir == null || destDir == null || !Directory.Exists(destDir))
                return 0;

            var count = 0;
            foreach (var skillDir in Directory.GetDirectories(sourceDir))
            {
                if (!HasSkillEntryFile(skillDir)) continue;
                var skillName = Path.GetFileName(skillDir);
                if (File.Exists(Path.Combine(destDir, skillName, "SKILL.md")))
                    count++;
            }
            return count;
        }

        /// <summary>
        /// Names of the skills bundled in the SDK package (folders under Skills/ that contain a
        /// SKILL.md), sorted for stable display.
        /// </summary>
        internal static List<string> GetBundledSkillNames()
        {
            var names = new List<string>();
            var sourceDir = FindSkillsDirectory();
            if (sourceDir == null)
                return names;

            foreach (var skillDir in Directory.GetDirectories(sourceDir))
            {
                if (HasSkillEntryFile(skillDir))
                    names.Add(Path.GetFileName(skillDir));
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

        internal static bool IsSkillInstalled(string skillName, string serviceId, string projectRoot)
        {
            var destDir = SkillsSupport.GetDestinationForService(serviceId, projectRoot);
            if (string.IsNullOrEmpty(destDir))
                return false;
            return File.Exists(Path.Combine(destDir, skillName, "SKILL.md"));
        }

        /// <summary>
        /// True when a skill is installed for the service but its on-disk copy differs from the
        /// SDK-bundled source, so an update is available. False when the skill isn't installed (that
        /// is "install", not "update") or when the bundled source can't be resolved — never surface
        /// an Update we can't satisfy.
        /// </summary>
        internal static bool SkillNeedsUpdate(string skillName, string serviceId, string projectRoot)
        {
            try
            {
                if (!IsSkillInstalled(skillName, serviceId, projectRoot))
                    return false;

                var sourceDir = FindSkillsDirectory();
                if (sourceDir == null)
                    return false;

                var sourceSkillDir = Path.Combine(sourceDir, skillName);
                if (!Directory.Exists(sourceSkillDir) || !HasSkillEntryFile(sourceSkillDir))
                    return false;

                var destDir = SkillsSupport.GetDestinationForService(serviceId, projectRoot);
                if (string.IsNullOrEmpty(destDir))
                    return false;

                return !SkillDirectoryMatches(sourceSkillDir, Path.Combine(destDir, skillName));
            }
            catch (Exception e)
            {
                // A detection hiccup (transient IO, resolution failure) must never nag with a
                // spurious Update button or break the panel refresh. Log it (verbose-gated) so a
                // persistent failure — e.g. restricted read permissions that keep an available
                // Update hidden forever — is still diagnosable.
                MetaXROperatorLog.Warning($"SkillNeedsUpdate('{skillName}') failed: {e}");
                return false;
            }
        }

        internal (int count, string destination, string error) InstallSkills(
            string serviceId, string projectRoot = null)
        {
            try
            {
                projectRoot ??= AIToolsSetupModel.GetCurrentProjectRoot();
                if (string.IsNullOrEmpty(projectRoot) || !Directory.Exists(projectRoot))
                    return (0, null, AIToolsSetupStrings.Errors.ProjectRootNotFound);

                var sourceDir = FindSkillsDirectory();
                if (sourceDir == null)
                    return (0, null, AIToolsSetupStrings.Errors.SkillsDirectoryNotFound);

                var destDir = SkillsSupport.GetDestinationForService(serviceId, projectRoot);
                Directory.CreateDirectory(destDir);

                var count = 0;
                foreach (var skillDir in Directory.GetDirectories(sourceDir))
                {
                    if (!HasSkillEntryFile(skillDir)) continue;
                    var skillName = Path.GetFileName(skillDir);
                    var target = Path.Combine(destDir, skillName);

                    InstallSingleSkill(skillDir, target);
                    RemovePreRenameCopy(destDir, skillName);
                    count++;
                }

                return count > 0
                    ? (count, destDir, null)
                    : (0, destDir, AIToolsSetupStrings.Errors.NoSkillsFound);
            }
            catch (Exception e)
            {
                return (0, null,
                    string.Format(AIToolsSetupStrings.Errors.SkillsInstallExceptionFormat, e.Message));
            }
        }

        internal async Task InstallSkillsManualAsync(
            string serviceId, Action onStateChanged)
        {
            var projectRoot = AIToolsSetupModel.GetCurrentProjectRoot();
            var stopwatch = Stopwatch.StartNew();
            var result = await Task.Run(() => InstallSkills(serviceId, projectRoot));
            stopwatch.Stop();

            _skillsInstallServiceId = serviceId;
            if (result.error == null)
            {
                SkillsInstallResultMessage = string.Format(
                    AIToolsSetupStrings.Skills.InstalledFormat,
                    result.count, result.destination);
                SkillsInstallResultSuccess = true;
            }
            else
            {
                SkillsInstallResultMessage = result.error;
                SkillsInstallResultSuccess = false;
            }

            // InstallSkills walks the same bundled folders this lists, so it is both the id list and
            // the attempted total.
            var bundledSkillNames = GetBundledSkillNames();

            SkillsSupport.SendInstallEvent(
                AIToolsSetupTelemetryConstants.Subject.Skills,
                serviceId,
                result.count,
                AIToolsSetupTelemetry.FormatSkillIds(bundledSkillNames),
                stopwatch.ElapsedMilliseconds,
                result.error,
                bundledSkillNames.Count);

            onStateChanged?.Invoke();
        }

        private static bool HasSkillEntryFile(string skillDir)
        {
            return File.Exists(Path.Combine(skillDir, "SKILL.md"))
                || File.Exists(Path.Combine(skillDir, "skill.md"));
        }

        // The pre-rename directory names migrated to the `hz-` prefix in this change. Only these
        // are cleaned up, so the installer never removes a folder that was not a renamed SDK skill.
        private static readonly HashSet<string> PreRenameSkillDirs = new(StringComparer.OrdinalIgnoreCase)
        {
            "meta-xr-operator",
            "meta-xr-operator-coordinates",
            "meta-xr-operator-grabbed-objects",
            "meta-xr-operator-hand-tracking",
            "meta-xr-operator-interaction-grab",
            "meta-xr-operator-interaction-poke",
            "meta-xr-operator-unity-cli-workflow",
            "meta-xr-operator-unity-meta-quest",
            "meta-xr-operator-unity-test-mechanics",
        };

        // After installing hz-<base>, remove the pre-rename copy at <base> for the skills this
        // change renamed. Best-effort so a leftover can never fail the install.
        internal static void RemovePreRenameCopy(string destDir, string skillName)
        {
            if (!skillName.StartsWith("hz-", StringComparison.OrdinalIgnoreCase))
                return;
            var legacyName = skillName.Substring(3);
            if (!PreRenameSkillDirs.Contains(legacyName))
                return;
            TryDeleteDirectory(Path.Combine(destDir, legacyName));
        }

        // Best-effort recursive delete; swallows IO errors so cleanup of a stale or legacy skill
        // copy never fails the install itself.
        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch
            {
                // Leave the stale copy rather than aborting the install.
            }
        }

        private static void CopySkillDirectory(string sourceDir, string destDir)
        {
            Directory.CreateDirectory(destDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileName = Path.GetFileName(file);
                if (string.Equals(fileName, "skill.md", StringComparison.OrdinalIgnoreCase))
                    fileName = "SKILL.md";

                File.Copy(file, Path.Combine(destDir, fileName), overwrite: true);
            }

            foreach (var childDir in Directory.GetDirectories(sourceDir))
            {
                CopySkillDirectory(childDir,
                    Path.Combine(destDir, Path.GetFileName(childDir)));
            }
        }

        // Overlay SDK content onto any existing install; files the user added are left in place.
        internal static void InstallSingleSkill(string sourceSkillDir, string target)
        {
            CopySkillDirectory(sourceSkillDir, target);
        }

        // True when every current-source file is present and byte-equal in destDir, under the rules
        // CopySkillDirectory applies (.meta ignored, skill.md -> SKILL.md). Files and subdirs the
        // user added themselves are not stale.
        internal static bool SkillDirectoryMatches(string sourceDir, string destDir)
        {
            if (!Directory.Exists(destDir))
                return false;

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                if (file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fileName = Path.GetFileName(file);
                if (string.Equals(fileName, "skill.md", StringComparison.OrdinalIgnoreCase))
                    fileName = "SKILL.md";

                if (!FileComparison.ContentsEqual(file, Path.Combine(destDir, fileName)))
                    return false;
            }

            foreach (var childDir in Directory.GetDirectories(sourceDir))
            {
                if (!SkillDirectoryMatches(
                        childDir, Path.Combine(destDir, Path.GetFileName(childDir))))
                    return false;
            }

            return true;
        }

        // --- Advanced settings UI ---

        private void BuildMcpExplainer(VisualElement container, Action onStateChanged)
        {
            var toggleBtn = new UnityEngine.UIElements.Button(() =>
            {
                ShowMcpExplainer = !ShowMcpExplainer;
                onStateChanged?.Invoke();
            })
            {
                text = ShowMcpExplainer
                    ? AIToolsSetupStrings.Explainer.ToggleHide
                    : AIToolsSetupStrings.Explainer.ToggleShow
            };
            toggleBtn.AddToClassList(RLDSConstants.Button.TertiarySmall);
            toggleBtn.style.unityTextAlign = TextAnchor.MiddleLeft;
            toggleBtn.style.marginBottom = RLDSConstants.Spacing.SizeXS;
            container.Add(toggleBtn);

            if (!ShowMcpExplainer)
                return;

            var panel = new VisualElement();
            panel.AddToClassList(RLDSConstants.Surface.Secondary);
            panel.style.borderTopLeftRadius = RLDSConstants.Radius.SizeSM;
            panel.style.borderTopRightRadius = RLDSConstants.Radius.SizeSM;
            panel.style.borderBottomLeftRadius = RLDSConstants.Radius.SizeSM;
            panel.style.borderBottomRightRadius = RLDSConstants.Radius.SizeSM;
            panel.style.paddingTop = RLDSConstants.Spacing.SizeSM;
            panel.style.paddingBottom = RLDSConstants.Spacing.SizeSM;
            panel.style.paddingLeft = RLDSConstants.Spacing.SizeSM;
            panel.style.paddingRight = RLDSConstants.Spacing.SizeSM;
            panel.style.marginBottom = RLDSConstants.Spacing.SizeSM;

            AddExplainerBlock(panel, AIToolsSetupStrings.Explainer.WhatIsMcpTitle,
                AIToolsSetupStrings.Explainer.WhatIsMcpBody);
            AddExplainerBlock(panel, AIToolsSetupStrings.Explainer.WhatDoesMetaXROperatorAddTitle,
                AIToolsSetupStrings.Explainer.WhatDoesMetaXROperatorAddBody);
            AddExplainerBlock(panel, AIToolsSetupStrings.Explainer.ScopeTitle,
                AIToolsSetupStrings.Explainer.ScopeBody, lastBlock: true);

            container.Add(panel);
        }

        private static void AddExplainerBlock(VisualElement panel, string title, string body,
            bool lastBlock = false)
        {
            var titleLabel = new Label(title);
            titleLabel.AddToClassList(RLDSConstants.Typography.Body1Label);
            titleLabel.style.marginBottom = RLDSConstants.Spacing.SizeXS;
            panel.Add(titleLabel);

            var bodyLabel = new Label(body);
            bodyLabel.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            bodyLabel.style.whiteSpace = WhiteSpace.Normal;
            if (!lastBlock)
                bodyLabel.style.marginBottom = RLDSConstants.Spacing.SizeSM;
            panel.Add(bodyLabel);
        }

        private void BuildTransportSettings(VisualElement container, Action onStateChanged)
        {
            var transportLabel = new Label(AIToolsSetupStrings.Transport.Label);
            transportLabel.AddToClassList(RLDSConstants.Typography.Body1Label);
            transportLabel.style.marginBottom = RLDSConstants.Spacing.Size2XS;
            container.Add(transportLabel);

            var values = (TransportMode[])Enum.GetValues(typeof(TransportMode));
            var tabs = new SliderTab[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                var label = values[i] == TransportMode.McpProxy
                    ? AIToolsSetupStrings.Transport.ProxyLabel
                    : AIToolsSetupStrings.Transport.SSELabel;
                tabs[i] = new SliderTab(values[i].ToString(), label);
                if (values[i] == SelectedTransport)
                    tabs[i].SetSelected(true);
            }

            var group = new SliderTabGroup(tabs, id =>
            {
                SelectedTransport = (TransportMode)Enum.Parse(typeof(TransportMode), id);
                onStateChanged?.Invoke();
            });

            var element = group.Build();
            element.style.marginBottom = RLDSConstants.Spacing.SizeXS;
            container.Add(element);

            var compareBtn = new UnityEngine.UIElements.Button(() =>
            {
                ShowTransportComparison = !ShowTransportComparison;
                onStateChanged?.Invoke();
            })
            {
                text = ShowTransportComparison
                    ? AIToolsSetupStrings.Transport.CompareHide
                    : AIToolsSetupStrings.Transport.CompareShow
            };
            compareBtn.AddToClassList(RLDSConstants.Button.TertiarySmall);
            compareBtn.style.marginBottom = RLDSConstants.Spacing.SizeXS;
            container.Add(compareBtn);

            if (ShowTransportComparison)
                container.Add(BuildTransportComparisonPanel());
        }

        private static VisualElement BuildTransportComparisonPanel()
        {
            var panel = new VisualElement();
            panel.AddToClassList(RLDSConstants.Surface.Secondary);
            panel.style.borderTopLeftRadius = RLDSConstants.Radius.SizeSM;
            panel.style.borderTopRightRadius = RLDSConstants.Radius.SizeSM;
            panel.style.borderBottomLeftRadius = RLDSConstants.Radius.SizeSM;
            panel.style.borderBottomRightRadius = RLDSConstants.Radius.SizeSM;
            panel.style.paddingTop = RLDSConstants.Spacing.SizeSM;
            panel.style.paddingBottom = RLDSConstants.Spacing.SizeSM;
            panel.style.paddingLeft = RLDSConstants.Spacing.SizeSM;
            panel.style.paddingRight = RLDSConstants.Spacing.SizeSM;
            panel.style.marginBottom = RLDSConstants.Spacing.SizeSM;

            var panelTitle = new Label(AIToolsSetupStrings.TransportComparison.PanelTitle);
            panelTitle.AddToClassList(RLDSConstants.Typography.Body1Label);
            panelTitle.style.marginBottom = RLDSConstants.Spacing.SizeXS;
            panel.Add(panelTitle);

            var table = new ComparisonTable(
                AIToolsSetupStrings.TransportComparison.Headers,
                AIToolsSetupStrings.TransportComparison.Rows,
                AIToolsSetupStrings.TransportComparison.ColumnWidths,
                AIToolsSetupStrings.TransportComparison.RowStyles);
            panel.Add(table.Build());

            var recommendation = new Label(AIToolsSetupStrings.TransportComparison.Recommendation);
            recommendation.AddToClassList(RLDSConstants.Typography.Meta);
            recommendation.style.whiteSpace = WhiteSpace.Normal;
            recommendation.style.marginTop = RLDSConstants.Spacing.SizeXS;
            recommendation.style.unityFontStyleAndWeight = FontStyle.Italic;
            panel.Add(recommendation);

            return panel;
        }

        private void BuildSkillsSection(VisualElement container, Action onStateChanged)
        {
            var serviceId = Meta.XR.AI.AgentBridge.Settings.SelectedServiceId.Value;

            var projectRoot = AIToolsSetupModel.GetCurrentProjectRoot();
            var skillNames = GetBundledSkillNames();

            // Compute each skill's install/update status once per render. Both the button state
            // (the updatable count) and the per-skill list icons derive from this snapshot, so the
            // recursive byte comparison in SkillNeedsUpdate runs at most once per skill per render
            // instead of once for the count and again for the list.
            var installedByName = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var needsUpdateByName = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var installedCount = 0;
            foreach (var name in skillNames)
            {
                var isInstalled = IsSkillInstalled(name, serviceId, projectRoot);
                installedByName[name] = isInstalled;
                needsUpdateByName[name] =
                    isInstalled && SkillNeedsUpdate(name, serviceId, projectRoot);
                if (isInstalled)
                    installedCount++;
            }

            // Clear a stale success message right after the scan so it operates on the
            // same snapshot as the rest of the section.
            if (SkillsInstallResultMessage != null
                && _skillsInstallServiceId == serviceId
                && SkillsInstallResultSuccess
                && installedCount == 0)
            {
                SkillsInstallResultMessage = null;
                _skillsInstallServiceId = null;
            }

            var allInstalled = skillNames.Count > 0 && installedCount == skillNames.Count;

            // Only meaningful once everything is present: while any skill is still missing the CTA
            // is "Install" (which also refreshes stale ones), so an update count would go unused.
            var updatableCount = 0;
            if (allInstalled)
            {
                foreach (var name in skillNames)
                {
                    if (needsUpdateByName[name])
                        updatableCount++;
                }
            }

            container.Add(SkillsSupport.BuildSectionHeading(AIToolsSetupStrings.Skills.SectionTitle));

            var description = new Label(AIToolsSetupStrings.Descriptions.SkillsSection);
            description.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            description.style.whiteSpace = WhiteSpace.Normal;
            description.style.marginBottom = RLDSConstants.Spacing.SizeSM;
            container.Add(description);

            var destLabel = SkillsSupport.BuildDestinationLabel(
                SkillsSupport.GetDestinationForService(serviceId, projectRoot));
            if (destLabel != null)
                container.Add(destLabel);

            if (skillNames.Count > 0)
            {
                container.Add(BuildSkillsList(skillNames, installedByName, needsUpdateByName));
                AddSpacer(container, RLDSConstants.Spacing.SizeSM);
            }

            if (allInstalled && updatableCount == 0)
            {
                // Always confirm the installed state, including across sessions when there was no
                // install action this session. Rendered as a disabled "Installed" button with a
                // plain checkmark (built from child elements so the icon and label don't overlap).
                var installedBtn = new UnityEngine.UIElements.Button();
                installedBtn.AddToClassList(RLDSConstants.Button.SecondarySmall);
                installedBtn.SetEnabled(false);
                installedBtn.style.flexDirection = FlexDirection.Row;
                installedBtn.style.alignItems = Align.Center;
                installedBtn.style.alignSelf = Align.FlexStart;

                var check = new VisualElement();
                check.style.width = RLDSConstants.IconSize.SizeMD;
                check.style.height = RLDSConstants.IconSize.SizeMD;
                check.style.flexShrink = 0;
                check.style.backgroundImage = TextureContent.CreateContent(
                    "check.png", TextureContent.Categories.Generic).Image as Texture2D;
                check.style.unityBackgroundImageTintColor = RLDSStyles.Colors.IconSecondary;
                check.style.marginRight = RLDSConstants.Spacing.Size3XS;
                installedBtn.Add(check);

                var installedLabel = new Label(AIToolsSetupStrings.Buttons.Installed);
                installedBtn.Add(installedLabel);

                container.Add(installedBtn);
            }
            else
            {
                // All present but at least one stale -> Update; otherwise Install (which also
                // refreshes any already-installed skill, since the copy overwrites).
                var isUpdate = allInstalled;
                var actionBtn = new UnityEngine.UIElements.Button(() =>
                    _ = InstallSkillsManualAsync(serviceId, onStateChanged))
                {
                    text = string.Format(
                        isUpdate
                            ? AIToolsSetupStrings.Buttons.UpdateSkillsFormat
                            : AIToolsSetupStrings.Buttons.InstallSkillsFormat,
                        AIServiceRegistry.GetService(serviceId)?.DisplayName ?? serviceId)
                };
                actionBtn.AddToClassList(RLDSConstants.Button.SecondarySmall);
                actionBtn.style.alignSelf = Align.FlexStart;
                actionBtn.style.marginBottom = RLDSConstants.Spacing.SizeXS;
                container.Add(actionBtn);

                // Surface a failed/partial result from the last install/update attempt.
                if (SkillsInstallResultMessage != null
                    && _skillsInstallServiceId == serviceId
                    && !SkillsInstallResultSuccess)
                {
                    container.Add(BuildInlineErrorRow(SkillsInstallResultMessage));
                }
            }
        }

        /// <summary>
        /// Two-column list of the bundled skills, each with a status icon: a muted remove icon when
        /// the skill isn't installed for the selected service, a green check when it is installed and
        /// current, and an amber warning when it is installed but an update is available.
        /// </summary>
        private static VisualElement BuildSkillsList(
            List<string> skillNames,
            IReadOnlyDictionary<string, bool> installedByName,
            IReadOnlyDictionary<string, bool> needsUpdateByName)
        {
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;

            foreach (var name in skillNames)
            {
                var installed = installedByName[name];
                var needsUpdate = needsUpdateByName[name];

                var item = new VisualElement();
                item.style.flexDirection = FlexDirection.Row;
                item.style.alignItems = Align.Center;
                item.style.width = Length.Percent(50);
                item.style.marginBottom = RLDSConstants.Spacing.Size2XS;

                var icon = new VisualElement();
                icon.AddToClassList(RLDSConstants.StatusNotice.Icon);
                if (!installed)
                {
                    icon.style.backgroundImage =
                        UserInterface.Styles.Contents.RemoveCircleMaskIcon.Image as Texture2D;
                    icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.IconSecondary;
                }
                else if (needsUpdate)
                {
                    icon.style.backgroundImage =
                        UserInterface.Styles.Contents.WarningMaskIcon.Image as Texture2D;
                    icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.TextWarning;
                }
                else
                {
                    icon.style.backgroundImage =
                        UserInterface.Styles.Contents.CheckMaskIcon.Image as Texture2D;
                    icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.TextPositive;
                }
                icon.style.marginRight = RLDSConstants.Spacing.Size2XS;
                item.Add(icon);

                var label = new Label(name);
                label.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
                item.Add(label);

                grid.Add(item);
            }

            return grid;
        }

        private void BuildActivateSection(VisualElement container, Action onStateChanged)
        {
            var sectionTitle = new Label(AIToolsSetupStrings.Activate.SectionTitle);
            sectionTitle.AddToClassList(RLDSConstants.Typography.Body2SmallLabel);
            container.Add(sectionTitle);

            AddSpacer(container, RLDSConstants.Spacing.SizeSM);

            var hasBinaries = MetaXROperatorActivator.AreBinariesPresent();
            var isActivated = MetaXROperatorActivator.IsActivated;

            if (!hasBinaries)
            {
                // Long explanatory message — render as a wrapping warning label rather than a
                // single-line BadgeTag pill, which overflows the narrow column.
                var warning = new Label(AIToolsSetupStrings.Activate.BinariesNotFound);
                warning.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
                warning.style.whiteSpace = WhiteSpace.Normal;
                warning.style.color = RLDSStyles.Colors.TextWarning;
                warning.style.marginBottom = RLDSConstants.Spacing.SizeSM;
                container.Add(warning);
            }
            else
            {
                var statusRow = new VisualElement();
                statusRow.style.flexDirection = FlexDirection.Row;
                statusRow.style.alignItems = Align.Center;
                statusRow.style.marginBottom = RLDSConstants.Spacing.SizeSM;

                var badgeTag = new BadgeTag(
                    isActivated
                        ? AIToolsSetupStrings.Activate.Activated
                        : AIToolsSetupStrings.Activate.NotActivated,
                    isActivated ? BadgeTagType.Positive : BadgeTagType.Warning,
                    BadgeTagSize.Normal).Build();
                statusRow.Add(badgeTag);
                container.Add(statusRow);
            }

            var description = new Label(AIToolsSetupStrings.Descriptions.ActivateSection);
            description.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            description.style.whiteSpace = WhiteSpace.Normal;
            description.style.marginBottom = RLDSConstants.Spacing.SizeSM;
            container.Add(description);

            if (isActivated)
            {
                var deactivateButton = new UnityEngine.UIElements.Button(() =>
                {
                    MetaXROperatorActivator.Deactivate(MetaXROperatorTelemetryConstants.Source.AiToolsSetup);
                    onStateChanged?.Invoke();
                })
                {
                    text = AIToolsSetupStrings.Buttons.Deactivate
                };
                deactivateButton.AddToClassList(RLDSConstants.Button.SecondarySmall);
                deactivateButton.SetEnabled(hasBinaries);
                deactivateButton.style.alignSelf = Align.FlexStart;
                container.Add(deactivateButton);
            }
            else
            {
                var activateButton = new UnityEngine.UIElements.Button(() =>
                {
                    MetaXROperatorActivator.Activate(MetaXROperatorTelemetryConstants.Source.AiToolsSetup);
                    onStateChanged?.Invoke();
                })
                {
                    text = AIToolsSetupStrings.Buttons.ActivateMetaXROperator
                };
                activateButton.AddToClassList(RLDSConstants.Button.SecondarySmall);
                activateButton.SetEnabled(hasBinaries);
                activateButton.style.alignSelf = Align.FlexStart;
                container.Add(activateButton);
            }
        }

        // --- UI helpers ---

        // Borderless inline error row (icon + wrapping label). The message is sanitized first
        // because Win32/exception messages can contain stray carriage returns or other line-break
        // characters that Unity renders as blank lines, inflating the wrapping label's height.
        private static VisualElement BuildInlineErrorRow(string text)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexStart;

            var icon = new VisualElement();
            icon.AddToClassList(RLDSConstants.StatusNotice.Icon);
            icon.style.backgroundImage =
                UserInterface.Styles.Contents.ErrorMaskIcon.Image as Texture2D;
            icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.IconNegative;
            icon.style.flexShrink = 0;
            icon.style.marginRight = RLDSConstants.Spacing.Size2XS;
            row.Add(icon);

            var label = new Label(SanitizeMessage(text));
            label.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexGrow = 1;
            label.style.flexShrink = 1;
            row.Add(label);

            return row;
        }

        // Native error buffers can leave NUL padding (and other control characters) after the
        // actual text; Unity renders these as blank lines that inflate a wrapping label's height.
        // Strip control characters (except standard whitespace), then collapse whitespace runs into
        // single spaces and trim.
        private static string SanitizeMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
                return message;
            var stripped = System.Text.RegularExpressions.Regex.Replace(
                message, @"[\x00-\x08\x0E-\x1F\x7F]", "");
            return System.Text.RegularExpressions.Regex.Replace(stripped, @"\s+", " ").Trim();
        }

        private static void AddDivider(VisualElement container)
        {
            var divider = new VisualElement();
            divider.AddToClassList(RLDSConstants.Divider.Base);
            divider.style.marginTop = RLDSConstants.Spacing.SizeMD;
            divider.style.marginBottom = RLDSConstants.Spacing.SizeMD;
            container.Add(divider);
        }

        private static void AddSpacer(VisualElement container, float height)
        {
            var spacer = new VisualElement();
            spacer.style.height = height;
            container.Add(spacer);
        }
    }
}
