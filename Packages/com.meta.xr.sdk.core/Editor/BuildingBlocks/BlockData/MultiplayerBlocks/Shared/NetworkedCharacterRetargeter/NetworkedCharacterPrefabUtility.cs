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

#if USING_META_XR_MOVEMENT_SDK
using Meta.XR.BuildingBlocks.Editor;
using Meta.XR.Movement.Editor;
using Meta.XR.Movement.Networking;
using Meta.XR.Movement.Retargeting;
using Meta.XR.Movement.Retargeting.Editor;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Meta.XR.MultiplayerBlocks.Shared.Editor
{
    /// <summary>
    /// Creates the character prefab that the Networked Character Retargeter block spawns for each player.
    /// </summary>
    internal static class NetworkedCharacterPrefabUtility
    {
        private const string CancelledMessage = "Networked character retargeter installation was cancelled: ";

        /// <summary>
        /// Creates a networked character prefab from the selected character model, or from a model file the user
        /// chooses when no usable character model is selected.
        /// </summary>
        /// <param name="selectedGameObject">The GameObject the block is installed on, if any.</param>
        /// <returns>The networked character prefab, or <c>null</c> if the chosen model file couldn't be loaded.</returns>
        /// <exception cref="InstallationCancelledException">The user cancelled a dialog, file picker or save panel.</exception>
        internal static GameObject CreateCharacterPrefab(GameObject selectedGameObject)
        {
            var character = GetSelectedCharacter(selectedGameObject != null
                ? selectedGameObject
                : UnityEditor.Selection.activeGameObject);
            if (character == null)
            {
                return CreateCharacterPrefabFromChosenFile(
                    "No character model is selected. Select a character model in the Hierarchy or Project window " +
                    "before adding the Networked Character Retargeter, or choose a model file (fbx, obj, 3ds, glb or " +
                    "prefab) now. You'll then choose where to save the networked character prefab.");
            }

            if (EditorUtility.IsPersistent(character))
            {
                if (IsInReadOnlyPackage(character))
                {
                    return CreateCharacterPrefabFromChosenFile(
                        $"The selected character model \"{character.name}\" is in a read-only package, so its " +
                        "retargeting configuration can't be saved next to it. Copy the model into your Assets folder " +
                        "and select it, or choose a model file now.");
                }

                return CreateNetworkedPrefab(character, AskNetworkedPrefabPath(character));
            }

            // Ask for both locations before saving anything, so cancelling the second panel doesn't leave a character
            // prefab behind. The scene object is saved as a copy and stays unchanged.
            var characterPrefabPath = AskSavePath(
                "Save Character As Prefab",
                character.name,
                "The selected character isn't a prefab or model asset yet. Choose where to save it as a prefab; " +
                "you'll then choose where to save the networked character prefab.",
                "Assets",
                "the character was not saved as a prefab.");
            var networkedPrefabPath = AskNetworkedPrefabPath(character, characterPrefabPath);
            var characterPrefab = PrefabUtility.SaveAsPrefabAsset(character, characterPrefabPath);
            return CreateNetworkedPrefab(characterPrefab, networkedPrefabPath);
        }

        private static GameObject GetSelectedCharacter(GameObject selection)
        {
            if (selection == null)
            {
                return null;
            }

            GameObject character;
            var prefabStage = PrefabStageUtility.GetPrefabStage(selection);
            if (EditorUtility.IsPersistent(selection))
            {
                character = selection.transform.root.gameObject;
            }
            else if (prefabStage != null)
            {
                character = AssetDatabase.LoadAssetAtPath<GameObject>(prefabStage.assetPath);
            }
            else
            {
                var instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(selection);
                character = instanceRoot != null ? PrefabUtility.GetCorrespondingObjectFromSource(instanceRoot) : selection;
            }

            return character != null && IsCharacter(character) ? character : null;
        }

        private static GameObject GetOriginalSource(GameObject gameObject) =>
            PrefabUtility.GetCorrespondingObjectFromOriginalSource(gameObject) ?? gameObject;

        private static bool IsCharacter(GameObject character)
        {
            var isModelAsset =
                AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(GetOriginalSource(character))) is ModelImporter;
            var hasAnimator = character.GetComponentInChildren<Animator>(true) != null;
            return (isModelAsset || hasAnimator) && HasRigHierarchy(character.transform);
        }

        // Same structural rig check the Character Retargeter block uses (it's private in the Movement SDK): some
        // transform with at least three children that each have two more levels of hierarchy below them.
        private static bool HasRigHierarchy(Transform transform)
        {
            if (transform.childCount >= 3)
            {
                var deepChildren = 0;
                foreach (Transform child in transform)
                {
                    if (HasDepth(child, 2))
                    {
                        deepChildren++;
                    }
                }

                if (deepChildren >= 3)
                {
                    return true;
                }
            }

            foreach (Transform child in transform)
            {
                if (HasRigHierarchy(child))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasDepth(Transform transform, int depth)
        {
            if (depth <= 0)
            {
                return true;
            }

            foreach (Transform child in transform)
            {
                if (HasDepth(child, depth - 1))
                {
                    return true;
                }
            }

            return false;
        }

        // The Movement SDK saves the retargeting metadata and config next to the original source model.
        private static bool IsInReadOnlyPackage(GameObject asset)
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(
                AssetDatabase.GetAssetPath(GetOriginalSource(asset)));
            return package != null && package.source != PackageSource.Embedded && package.source != PackageSource.Local;
        }

        private static GameObject CreateCharacterPrefabFromChosenFile(string message)
        {
            if (!EditorUtility.DisplayDialog("Choose a Character Model", message, "Choose Model", "Cancel"))
            {
                throw new InstallationCancelledException(CancelledMessage + "a model was not selected.");
            }

            var filePath = EditorUtility.OpenFilePanel("Character Model Selection", Application.dataPath,
                "fbx,obj,3ds,glb,prefab");
            if (string.IsNullOrEmpty(filePath))
            {
                throw new InstallationCancelledException(CancelledMessage + "a model was not selected.");
            }

            var assetPath = filePath.Replace(Application.dataPath, "Assets");
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (model == null)
            {
                Debug.LogError($"Could not load a character model from {filePath}. Choose a model inside the project's Assets folder.");
                return null;
            }

            return CreateNetworkedPrefab(model, AskNetworkedPrefabPath(model));
        }

        private static string AskNetworkedPrefabPath(GameObject character, string characterPath = null)
        {
            characterPath ??= AssetDatabase.GetAssetPath(character);
            var folderEnd = characterPath.LastIndexOf('/');
            return AskSavePath(
                "Character Prefab Save Location",
                "Networked" + character.name,
                $"Choose where to save the networked character prefab created from {character.name}.",
                folderEnd > 0 ? characterPath.Substring(0, folderEnd) : "Assets",
                "the networked character prefab was not saved.");
        }

        private static string AskSavePath(string title, string defaultName, string message, string folder, string cancelReason)
        {
            var path = EditorUtility.SaveFilePanelInProject(title, defaultName, "prefab", message, folder);
            if (string.IsNullOrEmpty(path))
            {
                throw new InstallationCancelledException(CancelledMessage + cancelReason);
            }

            return path;
        }

        private static GameObject CreateNetworkedPrefab(GameObject character, string prefabPath)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(character);
            try
            {
                AddNetworkCharacterRetargeter(instance);
                return PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
            }
            finally
            {
                Object.DestroyImmediate(instance);
                AssetDatabase.Refresh();
            }
        }

        private static void AddNetworkCharacterRetargeter(GameObject instance)
        {
            var asset = PrefabUtility.GetCorrespondingObjectFromOriginalSource(instance);
            var metadata = MSDKUtilityEditor.GetOrCreateMetadata(asset, instance);
            var retargeter = MSDKUtilityEditor.GetOrAddComponent<NetworkCharacterRetargeter>(instance);
            retargeter.ConfigAsset = metadata.ConfigJson;
            CharacterRetargeterConfigEditor.LoadConfig(new SerializedObject(retargeter), retargeter);
            MSDKUtilityEditor.GetOrAddComponent<MetaSourceDataProvider>(instance).ProvidedSkeletonType =
                OVRPlugin.BodyJointSet.FullBody;
        }
    }
}
#endif // USING_META_XR_MOVEMENT_SDK
