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
using System.Threading.Tasks;
using Meta.XR.Editor.Id;
using Meta.XR.Editor.UserInterface.RLDS;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using RLDSStyles = Meta.XR.Editor.UserInterface.RLDS.Styles;
using Label = UnityEngine.UIElements.Label;
using Button = UnityEngine.UIElements.Button;

namespace Meta.XR.Editor
{
    /// <summary>
    /// The "skills from GitHub" block of the AI Tools setup wizard's skills step. Owned by
    /// <see cref="MetaXRSkillsProvider"/> (a long-lived singleton), so the downloaded catalog
    /// and the expanded/selection state survive the wizard's full UI rebuilds.
    /// </summary>
    internal sealed class GitHubSkillsSection
    {
        private readonly HashSet<string> _selected = new(StringComparer.Ordinal);

        // Which rows have had their description expanded past the two-line clamp. Kept on the
        // section, not the row, so a wizard rebuild does not collapse what the developer opened.
        private readonly HashSet<string> _expandedDescriptions = new(StringComparer.Ordinal);

        // GetState byte-compares every file of every installed skill, and rebuilds arrive faster than
        // one per frame (the headset setup publishes a state change as each of its steps starts and
        // finishes, and every checkbox tick rebuilds too). Cached against the destination it was
        // computed for, and dropped whenever an install or a refresh could have changed it.
        private readonly Dictionary<string, GitHubSkillInstaller.SkillState> _stateCache =
            new(StringComparer.Ordinal);

        private string _stateCacheDestination;

        private List<GitHubSkillEntry> _catalog;
        private bool _loading;
        private string _loadError;
        private bool _expanded;
        private bool _showAllSkills;
        private bool _installing;
        private string _resultMessage;
        private bool _resultSuccess;

        // The destination the result message names. Switching assistant re-resolves the destination,
        // and the old message would otherwise keep pointing at the folder it no longer wrote to.
        private string _resultDestination;

        /// <summary>
        /// Builds the block. <paramref name="onStateChanged"/> is the wizard's rebuild callback,
        /// invoked when an async load or install settles.
        /// </summary>
        public VisualElement Build(string serviceId, string projectRoot, Action onStateChanged)
        {
            var container = new VisualElement();

            container.Add(SkillsSupport.BuildSectionHeading(
                AIToolsSetupStrings.GitHubSkills.SectionTitle));

            var description = new Label(AIToolsSetupStrings.GitHubSkills.Description);
            description.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            description.style.whiteSpace = WhiteSpace.Normal;
            description.style.marginBottom = RLDSConstants.Spacing.Size3XS;
            container.Add(description);

            container.Add(BuildRepoLink());

            // The error state stops the retry so a failing network doesn't re-request on every
            // rebuild (the row offers Try again).
            if (_catalog == null && !_loading && _loadError == null)
                _ = LoadAsync(onStateChanged);

            if (_loading)
            {
                container.Add(BuildProcessingRow(AIToolsSetupStrings.GitHubSkills.Loading));
                return container;
            }

            if (_loadError != null)
            {
                container.Add(BuildErrorRow(
                    string.Format(AIToolsSetupStrings.GitHubSkills.LoadFailedFormat, _loadError),
                    AIToolsSetupStrings.Buttons.TryAgain,
                    () =>
                    {
                        _loadError = null;
                        _ = LoadAsync(onStateChanged);
                        onStateChanged?.Invoke();
                    }));
                return container;
            }

            var destination = SkillsSupport.GetDestinationForService(serviceId, projectRoot);

            // Switching assistant re-resolves the destination, which makes the previous install's
            // message wrong rather than merely stale.
            if (_resultMessage != null
                && !string.Equals(_resultDestination, destination, StringComparison.Ordinal))
            {
                _resultMessage = null;
                _resultDestination = null;
            }

            var visible = GetVisibleEntries();

            if (visible.Count == 0)
            {
                container.Add(BuildMetaLabel(AIToolsSetupStrings.GitHubSkills.NoneFound));
                return container;
            }

            var states = GetStates(visible, destination);

            // The action row stays Unity-scoped even when the list is showing every platform, so
            // its labels never count skills the buttons don't touch. Other platforms are installed
            // from the details list instead.
            var unitySkills = new List<GitHubSkillEntry>();
            foreach (var entry in visible)
            {
                if (entry.IsUnitySkill)
                    unitySkills.Add(entry);
            }

            var destLabel = SkillsSupport.BuildDestinationLabel(destination);
            if (destLabel != null)
                container.Add(destLabel);

            container.Add(BuildActionRow(
                unitySkills, visible, states, serviceId, destination, onStateChanged));

            if (_resultMessage != null)
            {
                var result = _resultSuccess
                    ? BuildSuccessRow(_resultMessage)
                    : BuildErrorRow(_resultMessage);
                result.style.marginTop = RLDSConstants.Spacing.Size2XS;
                container.Add(result);
            }

            if (_expanded)
                container.Add(BuildDetailsPanel(
                    visible, states, serviceId, destination, onStateChanged));

            return container;
        }

        // --- State ---

        /// <summary>
        /// The install state of each visible skill, served from the cache when the destination has
        /// not changed. Without the cache this byte-compares every file of every installed skill on
        /// every rebuild, on the main thread.
        /// </summary>
        private IReadOnlyDictionary<string, GitHubSkillInstaller.SkillState> GetStates(
            List<GitHubSkillEntry> visible, string destination)
        {
            if (!string.Equals(_stateCacheDestination, destination, StringComparison.Ordinal))
            {
                _stateCache.Clear();
                _stateCacheDestination = destination;
            }

            foreach (var entry in visible)
            {
                if (!_stateCache.ContainsKey(entry.Id))
                    _stateCache[entry.Id] = GitHubSkillInstaller.GetState(entry, destination);
            }

            return _stateCache;
        }

        private void InvalidateStates()
        {
            _stateCache.Clear();
            _stateCacheDestination = null;
        }

        // --- Action row ---

        private VisualElement BuildActionRow(
            List<GitHubSkillEntry> unitySkills,
            List<GitHubSkillEntry> visible,
            IReadOnlyDictionary<string, GitHubSkillInstaller.SkillState> states,
            string serviceId,
            string destination,
            Action onStateChanged)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;

            if (_installing)
            {
                var processing = BuildProcessingRow(AIToolsSetupStrings.GitHubSkills.Installing);
                processing.style.marginRight = RLDSConstants.Spacing.Size2XS;
                row.Add(processing);
            }
            else if (unitySkills.Count > 0)
            {
                var missing = CollectByState(
                    unitySkills, states, GitHubSkillInstaller.SkillState.NotInstalled);
                var stale = CollectByState(
                    unitySkills, states, GitHubSkillInstaller.SkillState.UpdateAvailable);

                if (missing.Count == 0 && stale.Count == 0)
                {
                    var installed = BuildInstalledButton(unitySkills.Count == 1
                        ? AIToolsSetupStrings.GitHubSkills.InstalledCountOne
                        : string.Format(
                            AIToolsSetupStrings.GitHubSkills.InstalledCountFormat,
                            unitySkills.Count));
                    installed.style.marginRight = RLDSConstants.Spacing.Size2XS;
                    row.Add(installed);
                }

                // Separate actions, and both can be outstanding at once: refreshing a stale skill
                // shouldn't be bundled with installing the ones that are simply missing.
                if (missing.Count > 0)
                {
                    row.Add(BuildActionButton(
                        missing.Count == 1
                            ? AIToolsSetupStrings.GitHubSkills.ImportOne
                            : string.Format(
                                AIToolsSetupStrings.GitHubSkills.ImportAllFormat, missing.Count),
                        () => _ = InstallAsync(missing, serviceId, destination, onStateChanged)));
                }

                if (stale.Count > 0)
                {
                    row.Add(BuildActionButton(
                        stale.Count == 1
                            ? AIToolsSetupStrings.GitHubSkills.UpdateOne
                            : string.Format(
                                AIToolsSetupStrings.GitHubSkills.UpdateAllFormat, stale.Count),
                        () => _ = InstallAsync(stale, serviceId, destination, onStateChanged)));
                }
            }

            var moreInfoBtn = new Button(() =>
            {
                _expanded = !_expanded;
                if (_expanded)
                    PreselectOutstanding(visible, states);
                onStateChanged?.Invoke();
            })
            {
                text = _expanded
                    ? AIToolsSetupStrings.GitHubSkills.MoreInfoHide
                    : AIToolsSetupStrings.GitHubSkills.MoreInfoShow
            };
            moreInfoBtn.AddToClassList(RLDSConstants.Button.TertiarySmall);
            moreInfoBtn.SetEnabled(!_installing);
            row.Add(moreInfoBtn);

            // Without this the catalog is pinned for the lifetime of the domain, so the byte
            // comparison behind Update is against the snapshot taken on first load — it can only ever
            // detect a local edit, never a newly published skill.
            var refreshBtn = new Button(() => Refresh(onStateChanged))
            {
                text = AIToolsSetupStrings.GitHubSkills.Refresh,
                tooltip = AIToolsSetupStrings.GitHubSkills.RefreshTooltip
            };
            refreshBtn.AddToClassList(RLDSConstants.Button.TertiarySmall);
            refreshBtn.SetEnabled(!_installing && !_loading);
            row.Add(refreshBtn);

            return row;
        }

        private void Refresh(Action onStateChanged)
        {
            _catalog = null;
            _loadError = null;
            _resultMessage = null;
            _resultDestination = null;
            InvalidateStates();
            _ = LoadAsync(onStateChanged);
            onStateChanged?.Invoke();
        }

        private static Button BuildActionButton(string text, Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList(RLDSConstants.Button.SecondarySmall);
            button.style.marginRight = RLDSConstants.Spacing.Size2XS;
            return button;
        }

        // --- Expanded details ---

        private VisualElement BuildDetailsPanel(
            List<GitHubSkillEntry> visible,
            IReadOnlyDictionary<string, GitHubSkillInstaller.SkillState> states,
            string serviceId,
            string destination,
            Action onStateChanged)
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
            panel.style.marginTop = RLDSConstants.Spacing.SizeSM;

            panel.Add(BuildFilterRow(onStateChanged));

            for (var i = 0; i < visible.Count; i++)
            {
                var divider = new VisualElement();
                divider.AddToClassList(RLDSConstants.Divider.Base);
                divider.style.marginTop = RLDSConstants.Spacing.Size2XS;
                divider.style.marginBottom = RLDSConstants.Spacing.Size2XS;
                panel.Add(divider);

                var entry = visible[i];
                panel.Add(BuildSkillRow(entry, states[entry.Id], onStateChanged));
            }

            panel.Add(BuildSelectionFooter(visible, serviceId, destination, onStateChanged));
            return panel;
        }

        // Inline "Browse the skills on GitHub" link, matching the wizard's other docs links.
        private static VisualElement BuildRepoLink()
        {
            var link = new UserInterface.LinkLabel(
                new UserInterface.UrlLinkDescription
                {
                    Content = new GUIContent(AIToolsSetupStrings.GitHubSkills.RepoLinkText),
                    URL = AIToolsSetupStrings.Links.AgenticToolsSkillsUrl,
                    Origin = Origins.GuidedSetup,
                    Color = EditorGUIUtility.isProSkin
                        ? RLDSStyles.Colors.TextLink
                        : RLDSStyles.Colors.LightTextLink
                }).Build();
            link.style.marginBottom = RLDSConstants.Spacing.SizeSM;
            return link;
        }

        private VisualElement BuildFilterRow(Action onStateChanged)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = RLDSConstants.Spacing.SizeXS;

            var toggle = new UnityEngine.UIElements.Toggle(
                AIToolsSetupStrings.GitHubSkills.ShowAllSkills)
            {
                value = _showAllSkills
            };
            toggle.RegisterValueChangedCallback(evt =>
            {
                _showAllSkills = evt.newValue;
                onStateChanged?.Invoke();
            });
            toggle.Q<Label>()?.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            row.Add(toggle);

            return row;
        }

        // Checkbox, state icon, then name — the same left-to-right ordering as the bundled skills
        // list above.
        private VisualElement BuildSkillRow(
            GitHubSkillEntry entry, GitHubSkillInstaller.SkillState state, Action onStateChanged)
        {
            var item = new VisualElement();

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;

            var toggle = new UnityEngine.UIElements.Toggle
            {
                value = _selected.Contains(entry.Id)
            };
            toggle.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue)
                    _selected.Add(entry.Id);
                else
                    _selected.Remove(entry.Id);
                onStateChanged?.Invoke();
            });
            toggle.style.flexShrink = 0;
            toggle.style.marginRight = RLDSConstants.Spacing.Size3XS;
            header.Add(toggle);

            var icon = BuildStateIcon(state);
            icon.style.marginRight = RLDSConstants.Spacing.Size3XS;
            header.Add(icon);

            var name = new Label(entry.Id);
            name.AddToClassList(RLDSConstants.Typography.Body2SmallLabel);
            name.style.flexGrow = 1;
            header.Add(name);
            item.Add(header);

            var description = BuildDescription(entry);
            if (description != null)
                item.Add(description);

            return item;
        }

        /// <summary>
        /// The description under a skill row. Shows at most <see cref="CollapsedLineCount"/>
        /// lines, with a "..." button to reveal the rest when there is more. Null when the skill
        /// has no description.
        /// </summary>
        private VisualElement BuildDescription(GitHubSkillEntry entry)
        {
            var text = Collapse(entry.Description);
            if (string.IsNullOrEmpty(text))
                return null;

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexStart;
            row.style.marginLeft = DescriptionIndent;
            row.style.marginTop = RLDSConstants.Spacing.Size4XS;

            // The label always carries the whole description; collapsing is a height clamp, so
            // the first two lines read the same whether or not the rest is showing.
            var label = BuildMetaLabel(text);
            label.style.flexGrow = 1;
            label.style.flexShrink = 1;
            label.style.overflow = Overflow.Hidden;
            row.Add(label);

            var expand = new Button();
            expand.AddToClassList(RLDSConstants.Button.TertiarySmall);
            expand.style.flexShrink = 0;
            expand.style.marginLeft = RLDSConstants.Spacing.Size3XS;
            expand.style.display = DisplayStyle.None;
            expand.clicked += () =>
            {
                if (!_expandedDescriptions.Remove(entry.Id))
                    _expandedDescriptions.Add(entry.Id);

                // Re-clamped in place rather than through the wizard's rebuild callback, which
                // would re-run the whole step and throw away the developer's scroll position.
                ApplyDescriptionClamp(entry.Id, label, expand);
            };
            row.Add(expand);

            // How many lines the text needs depends on the width the panel ends up giving the
            // label, which is not known until it has been laid out.
            label.RegisterCallback<GeometryChangedEvent>(
                _ => ApplyDescriptionClamp(entry.Id, label, expand));

            return row;
        }

        /// <summary>
        /// Clamps a collapsed description to <see cref="CollapsedLineCount"/> lines, and shows
        /// the "..." button only for the descriptions that do not fit in them.
        /// </summary>
        private void ApplyDescriptionClamp(string id, Label label, Button expand)
        {
            var width = label.resolvedStyle.width;
            if (float.IsNaN(width) || width <= 0f)
                return;

            var lineHeight = label.MeasureTextSize(
                "A",
                0,
                VisualElement.MeasureMode.Undefined,
                0,
                VisualElement.MeasureMode.Undefined).y;
            if (lineHeight <= 0f)
                return;

            var height = label.MeasureTextSize(
                label.text,
                width,
                VisualElement.MeasureMode.Exactly,
                0,
                VisualElement.MeasureMode.Undefined).y;

            // Showing the button narrows the label, which can only ever push the text onto more
            // lines, so this cannot oscillate between fitting and not fitting.
            var overflows = Mathf.RoundToInt(height / lineHeight) > CollapsedLineCount;
            var expanded = overflows && _expandedDescriptions.Contains(id);

            expand.style.display = overflows ? DisplayStyle.Flex : DisplayStyle.None;
            if (overflows)
                ApplyExpandState(expand, expanded);

            if (overflows && !expanded)
            {
                // MeasureTextSize reports the text alone, but max-height bounds the whole box.
                label.style.maxHeight = lineHeight * CollapsedLineCount
                    + label.resolvedStyle.paddingTop + label.resolvedStyle.paddingBottom;
            }
            else
            {
                label.style.maxHeight = StyleKeyword.None;
            }
        }

        private static void ApplyExpandState(Button button, bool expanded)
        {
            button.text = expanded
                ? AIToolsSetupStrings.GitHubSkills.CollapseDescription
                : AIToolsSetupStrings.GitHubSkills.ExpandDescription;
            button.tooltip = expanded
                ? AIToolsSetupStrings.GitHubSkills.CollapseDescriptionTooltip
                : AIToolsSetupStrings.GitHubSkills.ExpandDescriptionTooltip;
        }

        // Aligns the description under the skill name, past the checkbox and the state icon.
        private const int DescriptionIndent = RLDSConstants.Spacing.Size2XL
            + RLDSConstants.Spacing.Size3XS;

        // These descriptions are written as agent trigger prompts and routinely run several hundred
        // characters, which turns the list into a wall of text. Two lines is enough to tell the
        // skills apart, and every description gets them whether or not it needs both.
        private const int CollapsedLineCount = 2;

        /// <summary>
        /// Flattens a description to one paragraph. Front matter wraps it over many lines, which
        /// would otherwise force line breaks that have nothing to do with the list's width.
        /// </summary>
        internal static string Collapse(string text) =>
            string.IsNullOrEmpty(text)
                ? text
                : System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();

        private VisualElement BuildSelectionFooter(
            List<GitHubSkillEntry> visible,
            string serviceId,
            string destination,
            Action onStateChanged)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.flexWrap = Wrap.Wrap;
            row.style.marginTop = RLDSConstants.Spacing.SizeXS;

            var selectAll = new Button(() =>
            {
                foreach (var entry in visible)
                    _selected.Add(entry.Id);
                onStateChanged?.Invoke();
            })
            {
                text = AIToolsSetupStrings.GitHubSkills.SelectAll
            };
            selectAll.AddToClassList(RLDSConstants.Button.TertiarySmall);
            row.Add(selectAll);

            var selectNone = new Button(() =>
            {
                _selected.Clear();
                onStateChanged?.Invoke();
            })
            {
                text = AIToolsSetupStrings.GitHubSkills.SelectNone
            };
            selectNone.AddToClassList(RLDSConstants.Button.TertiarySmall);
            row.Add(selectNone);

            var selectedEntries = new List<GitHubSkillEntry>();
            foreach (var entry in visible)
            {
                if (_selected.Contains(entry.Id))
                    selectedEntries.Add(entry);
            }

            var installBtn = new Button(
                () => _ = InstallAsync(selectedEntries, serviceId, destination, onStateChanged))
            {
                text = string.Format(
                    AIToolsSetupStrings.GitHubSkills.InstallSelectedFormat, selectedEntries.Count)
            };
            installBtn.AddToClassList(RLDSConstants.Button.SecondarySmall);
            installBtn.SetEnabled(!_installing && selectedEntries.Count > 0);
            installBtn.style.marginLeft = RLDSConstants.Spacing.Size2XS;
            row.Add(installBtn);

            return row;
        }

        // --- Work ---

        private async Task LoadAsync(Action onStateChanged)
        {
            // Deliberately no onStateChanged here. On the auto-load path this runs from inside Build,
            // and onStateChanged is the wizard's full BuildUI — invoking it synchronously would clear
            // the visual tree the outer rebuild is still populating. Build re-reads _loading straight
            // after starting the load and renders the spinner itself, so nothing is lost; the paths
            // that are not inside Build (Try again, Refresh) invoke it themselves.
            _loading = true;
            _loadError = null;

            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                _catalog = await GitHubSkillCatalog.FetchAsync();
            }
            catch (Exception e)
            {
                _catalog = null;
                _loadError = e.Message;
            }
            finally
            {
                stopwatch.Stop();
                _loading = false;

                if (_catalog != null)
                    _selected.RemoveWhere(id => !_catalog.Exists(e => e.Id == id));

                // A freshly downloaded catalog invalidates the cached comparison against disk.
                InvalidateStates();

                SkillsSupport.SendCatalogLoadedEvent(
                    AIToolsSetupTelemetryConstants.Subject.GitHubSkills,
                    stopwatch.ElapsedMilliseconds,
                    _catalog?.Count ?? 0,
                    _loadError);

                // Deferred for the same reason: a request that is already done when we subscribe
                // completes synchronously, which would put this invoke back inside Build.
                EditorApplication.delayCall += () => onStateChanged?.Invoke();
            }
        }

        private async Task InstallAsync(
            List<GitHubSkillEntry> entries,
            string serviceId,
            string destination,
            Action onStateChanged)
        {
            if (entries.Count == 0)
                return;

            if (string.IsNullOrEmpty(destination))
            {
                _resultMessage = AIToolsSetupStrings.Errors.ProjectRootNotFound;
                _resultDestination = destination;
                _resultSuccess = false;
                SkillsSupport.SendInstallEvent(
                    AIToolsSetupTelemetryConstants.Subject.GitHubSkills,
                    serviceId, 0, SkillIdsOf(entries), 0, _resultMessage, entries.Count);
                onStateChanged?.Invoke();
                return;
            }

            _installing = true;
            _resultMessage = null;
            _resultDestination = null;
            onStateChanged?.Invoke();

            var installed = 0;

            // Every failure, not just the first: the count in the result message advertises how many
            // failed, so naming only one would leave the rest with no way to be found.
            var failures = new List<string>();
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            // Writing is pure IO over the already-downloaded bytes, so keep it off the main thread.
            await Task.Run(() =>
            {
                foreach (var entry in entries)
                {
                    try
                    {
                        GitHubSkillInstaller.Install(entry, destination);
                        installed++;
                    }
                    catch (Exception e)
                    {
                        failures.Add($"{entry.Id}: {e.Message}");
                    }
                }
            });

            stopwatch.Stop();
            _installing = false;
            InvalidateStates();
            _resultDestination = destination;

            foreach (var failure in failures)
                Debug.LogError($"Could not install skill {failure}");

            if (failures.Count > 0)
            {
                var errorText = string.Join("; ", failures);

                // A partial install still wrote files, so naming the count keeps the developer from
                // re-running the whole set to recover the ones that already landed.
                _resultMessage = installed > 0
                    ? string.Format(
                        AIToolsSetupStrings.GitHubSkills.InstallPartialFormat,
                        installed, entries.Count, destination, errorText)
                    : string.Format(
                        AIToolsSetupStrings.GitHubSkills.InstallFailedFormat, errorText);
                _resultSuccess = false;

                // A partial install is a different outcome from a total failure, so it gets its own
                // error kind rather than being told apart by success == false && skill_count > 0.
                SkillsSupport.SendInstallEvent(
                    AIToolsSetupTelemetryConstants.Subject.GitHubSkills,
                    serviceId, installed, SkillIdsOf(entries), stopwatch.ElapsedMilliseconds,
                    errorText, entries.Count,
                    installed > 0
                        ? AIToolsSetupTelemetryConstants.ErrorKind.SkillsInstallPartial
                        : AIToolsSetupTelemetryConstants.ErrorKind.SkillsInstallFailed);
            }
            else
            {
                _resultMessage = installed == 1
                    ? string.Format(
                        AIToolsSetupStrings.GitHubSkills.InstalledResultOneFormat, destination)
                    : string.Format(
                        AIToolsSetupStrings.GitHubSkills.InstalledResultFormat,
                        installed, destination);
                _resultSuccess = true;

                SkillsSupport.SendInstallEvent(
                    AIToolsSetupTelemetryConstants.Subject.GitHubSkills,
                    serviceId, installed, SkillIdsOf(entries), stopwatch.ElapsedMilliseconds,
                    null, entries.Count);
            }

            onStateChanged?.Invoke();
        }

        private static string SkillIdsOf(List<GitHubSkillEntry> entries)
        {
            var ids = new List<string>(entries.Count);
            foreach (var entry in entries)
                ids.Add(entry.Id);
            return AIToolsSetupTelemetry.FormatSkillIds(ids);
        }

        private List<GitHubSkillEntry> GetVisibleEntries()
        {
            var visible = new List<GitHubSkillEntry>();
            if (_catalog == null)
                return visible;

            foreach (var entry in _catalog)
            {
                if (_showAllSkills || entry.IsUnitySkill)
                    visible.Add(entry);
            }

            return visible;
        }

        private static List<GitHubSkillEntry> CollectByState(
            List<GitHubSkillEntry> entries,
            IReadOnlyDictionary<string, GitHubSkillInstaller.SkillState> states,
            GitHubSkillInstaller.SkillState state)
        {
            var matched = new List<GitHubSkillEntry>();
            foreach (var entry in entries)
            {
                if (states[entry.Id] == state)
                    matched.Add(entry);
            }

            return matched;
        }

        // Pre-ticks everything actionable, so "Install selected" is immediately meaningful the
        // first time the details are opened.
        private void PreselectOutstanding(
            List<GitHubSkillEntry> visible,
            IReadOnlyDictionary<string, GitHubSkillInstaller.SkillState> states)
        {
            if (_selected.Count > 0)
                return;

            foreach (var entry in visible)
            {
                if (states[entry.Id] != GitHubSkillInstaller.SkillState.UpToDate)
                    _selected.Add(entry.Id);
            }
        }

        // --- Rows ---

        private static VisualElement BuildStateIcon(GitHubSkillInstaller.SkillState state)
        {
            var icon = new VisualElement();
            icon.AddToClassList(RLDSConstants.StatusNotice.Icon);
            icon.style.flexShrink = 0;

            switch (state)
            {
                case GitHubSkillInstaller.SkillState.UpToDate:
                    icon.style.backgroundImage =
                        UserInterface.Styles.Contents.CheckMaskIcon.Image as Texture2D;
                    icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.TextPositive;
                    break;
                case GitHubSkillInstaller.SkillState.UpdateAvailable:
                    icon.style.backgroundImage =
                        UserInterface.Styles.Contents.WarningMaskIcon.Image as Texture2D;
                    icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.TextWarning;
                    break;
                default:
                    icon.style.backgroundImage =
                        UserInterface.Styles.Contents.RemoveCircleMaskIcon.Image as Texture2D;
                    icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.IconSecondary;
                    break;
            }

            return icon;
        }

        private static Button BuildInstalledButton(string text)
        {
            var button = new Button();
            button.AddToClassList(RLDSConstants.Button.SecondarySmall);
            button.SetEnabled(false);
            button.style.flexDirection = FlexDirection.Row;
            button.style.alignItems = Align.Center;

            var check = new VisualElement();
            check.style.width = RLDSConstants.IconSize.SizeMD;
            check.style.height = RLDSConstants.IconSize.SizeMD;
            check.style.flexShrink = 0;
            check.style.backgroundImage =
                UserInterface.Styles.Contents.CheckMaskIcon.Image as Texture2D;
            check.style.unityBackgroundImageTintColor = RLDSStyles.Colors.IconSecondary;
            check.style.marginRight = RLDSConstants.Spacing.Size3XS;
            button.Add(check);
            button.Add(new Label(text));

            return button;
        }

        private static VisualElement BuildProcessingRow(string text)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;

            var spinner = new UserInterface.RLDS.Spinner(RingSize.Size16, RingColor.Accent).Build();
            spinner.style.marginRight = RLDSConstants.Spacing.Size2XS;
            row.Add(spinner);

            var label = new Label(text);
            label.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            label.style.whiteSpace = WhiteSpace.Normal;
            row.Add(label);

            return row;
        }

        private static VisualElement BuildSuccessRow(string text)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.FlexStart;

            var icon = new VisualElement();
            icon.AddToClassList(RLDSConstants.StatusNotice.Icon);
            icon.style.backgroundImage =
                UserInterface.Styles.Contents.CheckMaskIcon.Image as Texture2D;
            icon.style.unityBackgroundImageTintColor = RLDSStyles.Colors.TextPositive;
            icon.style.flexShrink = 0;
            icon.style.marginRight = RLDSConstants.Spacing.Size2XS;
            row.Add(icon);

            var label = new Label(text);
            label.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexGrow = 1;
            row.Add(label);

            return row;
        }

        private static VisualElement BuildErrorRow(
            string text, string actionLabel = null, Action onAction = null)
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

            var label = new Label(text);
            label.AddToClassList(RLDSConstants.Typography.Body2SupportingText);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexGrow = 1;
            label.style.flexShrink = 1;
            row.Add(label);

            if (onAction != null)
            {
                var actionBtn = new Button(onAction) { text = actionLabel };
                actionBtn.AddToClassList(RLDSConstants.Button.SecondarySmall);
                actionBtn.style.flexShrink = 0;
                actionBtn.style.marginLeft = RLDSConstants.Spacing.SizeSM;
                actionBtn.style.alignSelf = Align.Center;
                row.Add(actionBtn);
            }

            return row;
        }

        private static Label BuildMetaLabel(string text)
        {
            var label = new Label(text);
            label.AddToClassList(RLDSConstants.Typography.Meta);
            label.style.whiteSpace = WhiteSpace.Normal;
            return label;
        }
    }
}
