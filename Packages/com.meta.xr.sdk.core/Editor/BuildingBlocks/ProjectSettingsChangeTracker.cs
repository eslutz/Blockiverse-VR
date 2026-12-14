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

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Meta.XR.BuildingBlocks.Editor
{
    /// <summary>
    /// Snapshots project-level settings around the Project Setup Tool fixes a block install applies, so the
    /// changes can be folded into the install's Undo step.
    /// </summary>
    /// <remarks>
    /// Fixes run across several editor frames, which <see cref="Undo.RecordObject"/> cannot capture reliably.
    /// The tracker therefore diffs serialized state before and after, then replays each changed object as a
    /// single-frame before/after edit under <see cref="Undo.RecordObject"/>.
    /// Only the settings assets listed here are tracked; assets that a fix creates are not deleted on Undo.
    /// </remarks>
    internal sealed class ProjectSettingsChangeTracker
    {
        internal static readonly string[] ProjectSettingsPaths =
        {
            "ProjectSettings/ProjectSettings.asset",
            "ProjectSettings/TagManager.asset",
            "ProjectSettings/GraphicsSettings.asset",
            "ProjectSettings/QualitySettings.asset",
        };

        private const string XRSettingsFolder = "Assets/XR";

        private readonly List<(Object Target, string Before)> _snapshots = new();

        private ProjectSettingsChangeTracker()
        {
            foreach (var target in CollectTargets())
            {
                _snapshots.Add((target, EditorJsonUtility.ToJson(target)));
            }
        }

        internal static ProjectSettingsChangeTracker Begin() => new();

        /// <summary>Registers every changed tracked object with Undo under <paramref name="undoName"/>.</summary>
        internal void CommitToUndo(string undoName)
        {
            foreach (var (target, before) in _snapshots)
            {
                if (target == null)
                {
                    continue;
                }

                var after = EditorJsonUtility.ToJson(target);
                if (after == before)
                {
                    continue;
                }

                try
                {
                    EditorJsonUtility.FromJsonOverwrite(before, target);
                    Undo.RecordObject(target, undoName);
                }
                finally
                {
                    // Always restore the live settings to the "after" state, even if the
                    // revert or Undo.RecordObject throws, so a failed Undo registration can't
                    // leave the target holding the reverted "before" JSON.
                    EditorJsonUtility.FromJsonOverwrite(after, target);
                    EditorUtility.SetDirty(target);
                }
            }
        }

        private static IEnumerable<Object> CollectTargets()
        {
            var seen = new HashSet<Object>();
            foreach (var path in ProjectSettingsPaths.Concat(CollectTrackedAssetPaths()))
            {
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset != null && seen.Add(asset))
                    {
                        yield return asset;
                    }
                }
            }
        }

        private static IEnumerable<string> CollectTrackedAssetPaths()
        {
            var paths = new HashSet<string>();
            foreach (var filter in new[] { "t:OVRProjectConfig", "t:OVRRuntimeSettings" })
            {
                foreach (var guid in AssetDatabase.FindAssets(filter))
                {
                    paths.Add(AssetDatabase.GUIDToAssetPath(guid));
                }
            }

            if (AssetDatabase.IsValidFolder(XRSettingsFolder))
            {
                foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject", new[] { XRSettingsFolder }))
                {
                    paths.Add(AssetDatabase.GUIDToAssetPath(guid));
                }
            }

            return paths;
        }
    }
}
