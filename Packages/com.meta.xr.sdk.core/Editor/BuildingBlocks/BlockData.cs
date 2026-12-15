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
using System.Linq;
using System.Text;
using System.Reflection;
using System.Threading.Tasks;
using Meta.XR.Editor.Id;
using Meta.XR.Editor.UPST.Notifications;
using Meta.XR.Editor.Utils;
using Meta.XR.Guides.Editor;
using Meta.XR.Telemetry;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;
using Meta.XR.Compat;

namespace Meta.XR.BuildingBlocks.Editor
{
    /// <summary>
    /// Represents the data and installation logic for a single building block.
    /// </summary>
    public class BlockData : BlockBaseData
    {
        /// <summary>
        /// Gets the prefab GameObject that is instantiated when this block is installed.
        /// </summary>
        [SerializeField] internal GameObject prefab;
        public GameObject Prefab => prefab;
        protected virtual bool UsesPrefab => true;
        internal bool GetUsesPrefab => UsesPrefab;

        internal string GuidedSetupName
        {
            get => guidedSetupName;
            set => guidedSetupName = value;
        }

        // Indicates whether the current block can be added over selected GameObject(s).
        // Override this value in custom BlockData class to show "Add to Selected" button
        // in Block's detail page.
        internal virtual bool CanBeAddedOverGameObject => false;

        [SerializeField] internal int selectedGuidedSetupIndex;
        [SerializeField] internal List<string> externalBlockDependencies;
        [SerializeField] internal List<string> dependencies;
        [SerializeField] internal string guidedSetupName;

        internal virtual IReadOnlyCollection<InstallationStepInfo> InstallationSteps
        {
            get
            {
                if (!UsesPrefab) return Array.Empty<InstallationStepInfo>();

                return new List<InstallationStepInfo>
                {
                    new(Prefab, "Instantiates a {0} prefab."),
                    new(null, $"Renames the instantiated prefab to <b>{Utils.BlockPublicTag} {BlockName}</b>.")
                };
            }
        }

        /// <summary>
        /// Gets the other blocks that must be installed before this block.
        /// </summary>
        public IEnumerable<BlockData> Dependencies =>
            (dependencies ?? Enumerable.Empty<string>())
            .Concat(externalBlockDependencies ?? Enumerable.Empty<string>())
            .Select(Utils.GetBlockData);

        [SerializeField] internal List<string> packageDependencies;
        /// <summary>
        /// Gets the collection of package dependency identifiers required by this block.
        /// </summary>
        public virtual IEnumerable<string> PackageDependencies => packageDependencies ?? Enumerable.Empty<string>();

        [Tooltip("Indicates whether only one instance of this block can be installed per scene.")]
        [SerializeField]
        internal bool isSingleton;

        [Tooltip("(Optional) Briefly write how this block should be used.")]
        [TextArea(5, 40)]
        [SerializeField]
        internal string usageInstructions;

        [Tooltip("(Optional) Name of the feature documentation")]
        [SerializeField]
        internal string featureDocumentationName;

        [Tooltip("(Optional) Link to the feature documentation")]
        [SerializeField]
        internal string featureDocumentationUrl;
        /// <summary>
        /// Gets the optional instructions describing how to use this block.
        /// </summary>
        public string UsageInstructions => usageInstructions;
        /// <summary>
        /// Gets the optional name of the associated feature documentation page.
        /// </summary>
        public string FeatureDocumentationName => featureDocumentationName;
        /// <summary>
        /// Gets the optional URL to the feature documentation page.
        /// </summary>
        public string FeatureDocumentationUrl => featureDocumentationUrl;
        /// <summary>
        /// Gets whether only one instance of this block can exist per scene.
        /// </summary>
        public bool IsSingleton => isSingleton;


        internal override async Task AddToProject(GameObject selectedGameObject = null, Action onInstall = null)
        {
            NotificationsScheduler.PauseForSeconds(30);

            Utils.ToolDescriptor.Usage.RecordUsage();

            using (new OVREditorUtils.UndoScope($"Install {Utils.BlockPublicTag} {BlockName}"))
            {
                await InstallWithDependenciesAndCommit(selectedGameObject);
                onInstall?.Invoke();

                // Update local block usage data
                Utils.UpdateBlockUsageFrequency(this);
            }
        }

        internal override async Task AddToObjects(List<GameObject> selectedGameObjects)
        {
            using (new OVREditorUtils.UndoScope($"Install {Utils.BlockPublicTag} {BlockName}"))
            {
                await InstallWithDependenciesAndCommit(selectedGameObjects);
            }
        }

        [ContextMenu("Install")]
        private async void ContextMenuInstall()
        {
            await AddToProject();
        }

        private async Task InstallWithDependenciesAndCommit(List<GameObject> selectedGameObjects)
        {
            Exception installException = null;
            try
            {
                List<GameObject> installedObjects;
                // use different signatures for multiple selected objects vs. single/null selected object
                if (selectedGameObjects.Count <= 1)
                {
                    installedObjects = await InstallWithDependencies(selectedGameObjects.FirstOrDefault());
                }
                else
                {
                    installedObjects = await InstallWithDependencies(selectedGameObjects);
                }

                SaveScene();
                var createdBlocks =
                    installedObjects
                        .Where(gameObject => gameObject != null)
                        .SelectMany(gameObject => gameObject.GetComponents<BuildingBlock>());
                await FixSetupRules(createdBlocks);

                await Task.Yield();
                Utils.SelectBlocksInScene(installedObjects.Where(obj => obj != null));
            }
            catch (Exception e)
            {
                if (e is not InstallationCancelledException)
                {
                    IssueTracker.TrackError(IssueTracker.SDK.BuildingBlocks, $"block-install-error-{BlockName}", e);
                }

                installException = e;
                throw;
            }
            finally
            {
                var unifiedEvent = new UnifiedEventData(OVRTelemetryConstants.BB.FalcoEventName.InstallBlockData)
                {
                    isEssential = true,
                    productType = TelemetryProductType.BuildingBlocks,
                    result = installException switch
                    {
                        null => UnifiedEventResult.SUCCESS,
                        InstallationCancelledException => UnifiedEventResult.CANCEL,
                        _ => UnifiedEventResult.FAIL
                    }
                };
                unifiedEvent.SetMetadata(OVRTelemetryConstants.BB.AnnotationType.BlockId, Id);
                if (installException != null)
                {
                    unifiedEvent.SetMetadata(OVRTelemetryConstants.BB.AnnotationType.Error,
                        installException.Message + "\n" + installException.StackTrace);
                }
                unifiedEvent.Send();
            }
        }

        private async Task InstallWithDependenciesAndCommit(GameObject selectedGameObject = null)
        {
            await InstallWithDependenciesAndCommit(new List<GameObject> { selectedGameObject });
        }

        /// <summary>Project Setup Tool fixes applied by the most recent <see cref="FixSetupRules"/> call.</summary>
        internal static IReadOnlyList<string> LastProjectSetupFixes { get; private set; } = Array.Empty<string>();

        private static bool IsFixedOnInstall(OVRConfigurationTask task, BuildTargetGroup buildTargetGroup,
            ICollection<OVRConfigurationTask> additionalRules) =>
            (task.FixAction != null || task.AsyncFixAction != null)
            && !task.IsDone(buildTargetGroup)
            && !task.IsIgnored(buildTargetGroup)
            && OVRProjectSetup.IsTaskVisibleInProjectSetupTool(task)
            && (task.Level.GetValue(buildTargetGroup) == OVRProjectSetup.TaskLevel.Required
                || additionalRules.Contains(task));

        /// <summary>
        /// Outstanding Project Setup Tool fixes that installing a block applies to the project, as of the last
        /// Project Setup Tool update. Rules that only fail once a block is in the scene are not included.
        /// </summary>
        internal static IReadOnlyList<string> GetPendingProjectSetupFixes()
        {
            var buildTargetGroup = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
            var noRules = Array.Empty<OVRConfigurationTask>();
            return OVRProjectSetup.GetTasks(buildTargetGroup)
                .Where(task => IsFixedOnInstall(task, buildTargetGroup, noRules))
                .Select(task => task.Message.GetValue(buildTargetGroup))
                .ToList();
        }

        internal static async Task FixSetupRules(IEnumerable<BuildingBlock> blocks)
        {
            var buildTargetGroup = BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);

            await OVRProjectSetup.UpdateTasksAsync(buildTargetGroup, logMessages: OVRProjectSetup.LogMessages.Disabled);

            var blockList = blocks.ToList();
            var additionalRules = blockList
                .SelectMany(block => block.GetAssociatedRules()).ToList();

            bool IsRequired(OVRConfigurationTask task) => IsFixedOnInstall(task, buildTargetGroup, additionalRules);

            var pendingTasks = OVRProjectSetup.GetTasks(buildTargetGroup).Where(IsRequired).ToList();
            var settingsTracker = ProjectSettingsChangeTracker.Begin();

            await OVRProjectSetup.FixTasksAsync(buildTargetGroup, tasks => tasks
                .Where(IsRequired)
                .ToList());

            AssetDatabase.SaveAssets();

            await OVRProjectSetup.UpdateTasksAsync(buildTargetGroup, logMessages: OVRProjectSetup.LogMessages.Disabled);

            settingsTracker.CommitToUndo("Project Setup Tool fixes");
            AssetDatabase.SaveAssets();
            LastProjectSetupFixes = pendingTasks
                .Where(task => task.IsDone(buildTargetGroup))
                .Select(task => task.Message.GetValue(buildTargetGroup))
                .ToList();
            LogProjectSetupFixes(blockList, LastProjectSetupFixes);
        }

        private static void LogProjectSetupFixes(IReadOnlyCollection<BuildingBlock> blocks,
            IReadOnlyCollection<string> fixes)
        {
            if (fixes.Count == 0)
            {
                return;
            }

            var blockNames = string.Join(", ", blocks
                .Select(block => block.GetBlockData())
                .Where(data => data != null)
                .Select(data => $"{data.BlockName}")
                .Distinct());
            var report = new StringBuilder();
            report.AppendLine(string.IsNullOrEmpty(blockNames)
                ? $"[{Utils.BlocksPublicName}] Project Setup Tool fixes applied ({fixes.Count}):"
                : $"[{Utils.BlocksPublicName}] Installing {blockNames} applied Project Setup Tool fixes ({fixes.Count}):");
            foreach (var fix in fixes)
            {
                report.AppendLine($"  \u2022 {fix}");
            }

            report.Append("Edit > Undo reverts the block and these fixes' edits to existing Player, Tags, " +
                          "Graphics, Quality, XR and OVR settings assets. Settings assets a fix creates, and " +
                          "changes outside them, stay.");
            Debug.Log(report.ToString());
        }

        internal override bool IsInstallable =>
            base.IsInstallable
            && !HasMissingDependencies
            && !IsSingletonAndAlreadyPresent
            && !HasMissingPackageDependencies;

        internal bool HasMissingPackageDependencies => GetMissingPackageDependencies.Any();

        internal IEnumerable<string> GetMissingPackageDependencies =>
            this.CollectPackageDependencies(new HashSet<string>())
                .Where(packageId => !Utils.IsPackageInstalled(packageId));

        internal bool HasMissingDependencies => GetMissingDependencies.Any();

        private IEnumerable<string> GetMissingDependencies =>
            (dependencies ?? Enumerable.Empty<string>())
            .Concat(
                PackageDependencies.All(Utils.IsPackageInstalled)
                    ? externalBlockDependencies ?? Enumerable.Empty<string>()
                    : Enumerable.Empty<string>())
            .Where(dependencyId => Utils.GetBlockData(dependencyId) == null);

        internal bool IsSingletonAndAlreadyPresent => IsSingleton && IsBlockPresentInScene();

        internal virtual async Task<List<GameObject>> InstallWithDependencies(List<GameObject> selectedGameObjects)
        {
            var createdObjects = new List<GameObject>();
            foreach (var obj in selectedGameObjects.DefaultIfEmpty())
            {
                createdObjects.AddRange(await InstallWithDependencies(obj));
            }

            return createdObjects;
        }

        internal virtual async Task<List<GameObject>> InstallWithDependencies(GameObject selectedGameObject = null)
        {
            if (IsSingletonAndAlreadyPresent)
            {
                throw new InstallationCancelledException(
                    $"Block {BlockName} is a singleton and already present in the scene so it cannot be installed.");
            }

            if (HasMissingDependencies)
            {
                throw new InstallationCancelledException(
                    $"A dependency of block {BlockName} is not present in the project: {string.Join(", ", GetMissingDependencies)}");
            }

            using (new OVREditorUtils.UndoScope($"Install {Utils.BlockPublicTag} {BlockName}"))
            {
                await InstallDependenciesAsync(Dependencies, selectedGameObject);
                return await InstallAsync(selectedGameObject);
            }
        }

        protected virtual Type ComponentType => typeof(BuildingBlock);

        internal async Task<List<GameObject>> InstallAsync(GameObject selectedGameObject = null)
        {
            return await InstallBlockAsync(selectedGameObject);
        }

        protected async Task<List<GameObject>> InstallBlockAsync(GameObject selectedGameObject)
        {
            var spawnedObjects = await InstallRoutineAsync(selectedGameObject);

            foreach (var spawnedObject in spawnedObjects)
            {
                if (spawnedObject.GetComponent(ComponentType) != null)
                {
                    continue;
                }

                var block = Undo.AddComponent(spawnedObject, ComponentType) as BuildingBlock;
                SetupBlockComponent(block);
                while (ComponentUtility.MoveComponentUp(block))
                {
                }

                Undo.RegisterCompleteObjectUndo(block, $"Setup {nameof(ComponentType)}");

                // Show guided setup window if available
                ShowGuidedSetup();

                var unifiedEvent = new UnifiedEventData(OVRTelemetryConstants.BB.FalcoEventName.AddBlock)
                {
                    isEssential = true,
                    productType = TelemetryProductType.BuildingBlocks,
                    result = UnifiedEventResult.SUCCESS
                };
                unifiedEvent.AddBlockInfo(block);
                unifiedEvent.AddSceneInfo(spawnedObject.scene);
                unifiedEvent.Send();
            }

            return spawnedObjects;
        }

        protected virtual void SetupBlockComponent(BuildingBlock block)
        {
            block.blockId = Id;
            block.version = Version;
        }

        protected virtual List<GameObject> InstallRoutine(GameObject selectedGameObject)
        {
            if (!UsesPrefab)
            {
                return new List<GameObject>();
            }

            var instance = Instantiate(Prefab, Vector3.zero, Quaternion.identity);
            instance.SetActive(true);
            instance.name = $"{Utils.BlockPublicTag} {BlockName}";
            Undo.RegisterCreatedObjectUndo(instance, "Create " + instance.name);

            // Show guided setup window if any.
            ShowGuidedSetup();

            return new List<GameObject> { instance };
        }

        private void ShowGuidedSetup()
        {
            string guidedSetupName = GuidedSetupName;
            var interfaceBlock = this as InterfaceBlockData;
            if (interfaceBlock != null && !string.IsNullOrEmpty(interfaceBlock.SelectedRoutine.guidedSetupName))
            {
                guidedSetupName = interfaceBlock.SelectedRoutine.guidedSetupName;
            }

            if (string.IsNullOrEmpty(guidedSetupName)) return;

            var guideType = Type.GetType(guidedSetupName);
            if (guideType == null || guideType.BaseType != typeof(GuidedSetup))
                return;

            var instance = Activator.CreateInstance(guideType);
            (instance as GuidedSetup)?.ShowWindow(Origins.Component);
        }

        protected virtual Task<List<GameObject>> InstallRoutineAsync(GameObject selectedGameObject)
        {
            return Task.FromResult(InstallRoutine(selectedGameObject));
        }

        private static async Task InstallDependenciesAsync(IEnumerable<BlockData> dependencies,
            GameObject selectedGameObject = null)
        {
            foreach (var dependency in dependencies)
            {
                if (IsBlockPresentInScene(dependency.Id))
                {
                    continue;
                }

                await dependency.InstallWithDependencies(selectedGameObject);
            }
        }

        private static bool IsBlockPresentInScene(string blockId)
        {
            return OVRUnityObjectCompat.FindObjectsByType<BuildingBlock>().Any(x => x.BlockId == blockId);
        }

        protected virtual bool IsBlockPresentInScene()
        {
            return IsBlockPresentInScene(Id);
        }

        internal bool IsUpdateAvailableForBlock(BuildingBlock block) => Version > block.Version;

        internal async Task UpdateBlockToLatestVersion(BuildingBlock block)
        {
            if (!IsUpdateAvailableForBlock(block))
            {
                throw new InstallationCancelledException(
                    $"Block {BlockName} is already in the latest version.");
            }

            if (IsSingleton)
            {
                foreach (var instance in this.GetBlocks())
                {
                    DestroyImmediate(instance.gameObject);
                }
            }
            else
            {
                DestroyImmediate(block.gameObject);
            }

            await InstallWithDependenciesAndCommit();

            var unifiedEvent = new UnifiedEventData(OVRTelemetryConstants.BB.FalcoEventName.UpdateBlock)
            {
                isEssential = true,
                productType = TelemetryProductType.BuildingBlocks
            };
            unifiedEvent.SetMetadata(OVRTelemetryConstants.BB.AnnotationType.BlockId, Id);
            unifiedEvent.SetMetadata(OVRTelemetryConstants.BB.AnnotationType.Version, Version);
            unifiedEvent.Send();
        }

        private static void SaveScene()
        {
            if (!IsCurrentSceneSaved())
            {
                return;
            }

            var activeScene = SceneManager.GetActiveScene();
            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
        }

        private static bool IsCurrentSceneSaved()
        {
            var scenePath = SceneManager.GetActiveScene().path;
            return !string.IsNullOrEmpty(scenePath);
        }

        internal override bool OverridesInstallRoutine
        {
            get
            {
                var derivedMethodInfo = GetType().GetMethod(nameof(InstallRoutine),
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(GameObject) }, null);
                return derivedMethodInfo != null &&
                       derivedMethodInfo != derivedMethodInfo.GetBaseDefinition();
            }
        }

        internal virtual IEnumerable<OVRConfigurationTask> GetAssociatedRules(BuildingBlock block)
            => Enumerable.Empty<OVRConfigurationTask>();
    }
}
