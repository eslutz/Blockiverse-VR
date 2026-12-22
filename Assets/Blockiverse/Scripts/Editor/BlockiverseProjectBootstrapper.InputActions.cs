using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.VR;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        // Batch entry point for an existing generated project. Reuse the full
        // bootstrap's writers without touching unrelated renderer or XR settings.
        public static void RegenerateInputBindings()
        {
            EnsureInputActions();
            const string path = BlockiverseProject.XrRigPrefabPath;
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var stick = LoadInputActionReference(BlockiverseInputActionNames.RightHandMap, BlockiverseInputActionNames.Move);
            if (rig.GetComponent<SnapTurnProvider>().rightHandTurnInput.inputActionReference != stick ||
                rig.GetComponent<ContinuousTurnProvider>().rightHandTurnInput.inputActionReference != stick)
            {
                using var scope = new PrefabUtility.EditPrefabContentsScope(path);
                var root = scope.prefabContentsRoot;
                ConfigureDefaultLocomotionInputReferences(root.GetComponent<ContinuousMoveProvider>(),
                    root.GetComponent<SnapTurnProvider>(), root.GetComponent<ContinuousTurnProvider>());
            }
            RefreshInputModule(BlockiverseProject.BootScenePath);
            RefreshInputModule(BlockiverseProject.MultiplayerTestScenePath);
        }

        static void RefreshInputModule(string path)
        {
            Scene scene = SceneManager.GetSceneByPath(path);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                if (scene.isDirty)
                    throw new InvalidOperationException("Save pending scene edits before regenerating input: " + path);
                var module = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<XRUIInputModule>(true)).Single();
                var events = module.GetComponent<EventSystem>();
                if (!events.sendNavigationEvents && module.enableXRInput &&
                    !module.enableMouseInput && !module.enableTouchInput &&
                    !module.enableGamepadInput && !module.enableJoystickInput &&
                    module.leftClickAction == null && module.scrollWheelAction == null &&
                    module.navigateAction == null && module.submitAction == null) return;
                events.sendNavigationEvents = false;
                BlockiverseXrUiInputConfigurator.Configure(module);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new IOException("Unable to save generated XR input: " + path);
            }
            finally
            {
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static InputActionAsset EnsureInputActions()
        {
            EnsureFolder(BlockiverseProject.InputActionReferencesFolderPath);

            string json = BuildDeterministicInputActionsJson();

            if (!File.Exists(BlockiverseProject.InputActionsAssetPath) ||
                File.ReadAllText(BlockiverseProject.InputActionsAssetPath) != json)
            {
                File.WriteAllText(BlockiverseProject.InputActionsAssetPath, json);
            }

            AssetDatabase.ImportAsset(
                BlockiverseProject.InputActionsAssetPath,
                ImportAssetOptions.ForceSynchronousImport);

            var importedAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                BlockiverseProject.InputActionsAssetPath);

            if (importedAsset == null)
                throw new InvalidOperationException("Unable to create Blockiverse input actions asset.");

            EnsureInputActionReferences(importedAsset);
            return importedAsset;
        }

        public static string BuildDeterministicInputActionsJson()
        {
            var assetJson = new InputActionAssetJson
            {
                version = 1,
                name = "BlockiverseInputActions",
                maps = new[]
                {
                    CreateHeadMap(),
                    CreateControllerMapJson(BlockiverseInputActionNames.LeftHandMap, "<XRController>{LeftHand}"),
                    CreateControllerMapJson(BlockiverseInputActionNames.RightHandMap, "<XRController>{RightHand}"),
                    CreateGameplayMapJson(),
                },
                controlSchemes = Array.Empty<InputControlSchemeJson>(),
            };

            return JsonUtility.ToJson(assetJson, true) + "\n";
        }

        static InputActionMapJson CreateHeadMap()
        {
            var actions = new[]
            {
                CreateAction(BlockiverseInputActionNames.HeadMap, BlockiverseInputActionNames.Position, InputActionType.PassThrough, "Vector3"),
                CreateAction(BlockiverseInputActionNames.HeadMap, BlockiverseInputActionNames.Rotation, InputActionType.PassThrough, "Quaternion"),
                CreateAction(BlockiverseInputActionNames.HeadMap, BlockiverseInputActionNames.TrackingState, InputActionType.PassThrough, "Integer"),
            };

            var bindings = new[]
            {
                CreateBinding(BlockiverseInputActionNames.HeadMap, BlockiverseInputActionNames.Position, "center-eye-position", "<XRHMD>/centerEyePosition"),
                CreateBinding(BlockiverseInputActionNames.HeadMap, BlockiverseInputActionNames.Rotation, "center-eye-rotation", "<XRHMD>/centerEyeRotation"),
                CreateBinding(BlockiverseInputActionNames.HeadMap, BlockiverseInputActionNames.TrackingState, "tracking-state", "<XRHMD>/trackingState"),
            };

            return CreateMap(BlockiverseInputActionNames.HeadMap, actions, bindings);
        }

        static InputActionMapJson CreateControllerMapJson(string mapName, string controllerPath)
        {
            var actions = new[]
            {
                CreateAction(mapName, BlockiverseInputActionNames.Position, InputActionType.PassThrough, "Vector3"),
                CreateAction(mapName, BlockiverseInputActionNames.Rotation, InputActionType.PassThrough, "Quaternion"),
                CreateAction(mapName, BlockiverseInputActionNames.TrackingState, InputActionType.PassThrough, "Integer"),
                CreateAction(mapName, BlockiverseInputActionNames.Select, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.Activate, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.PrimaryButton, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.SecondaryButton, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.UiPress, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.Move, InputActionType.PassThrough, "Vector2"),
                CreateAction(mapName, BlockiverseInputActionNames.Sprint, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.Crouch, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.TeleportMode, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.TeleportSelect, InputActionType.Button, "Button"),
                CreateAction(mapName, BlockiverseInputActionNames.AimPosition, InputActionType.PassThrough, "Vector3"),
                CreateAction(mapName, BlockiverseInputActionNames.AimRotation, InputActionType.PassThrough, "Quaternion"),
            };

            var bindings = new List<InputBindingJson>
            {
                CreateBinding(mapName, BlockiverseInputActionNames.Position, "device-position", $"{controllerPath}/devicePosition"),
                CreateBinding(mapName, BlockiverseInputActionNames.Rotation, "device-rotation", $"{controllerPath}/deviceRotation"),
                CreateBinding(mapName, BlockiverseInputActionNames.TrackingState, "tracking-state", $"{controllerPath}/trackingState"),
                CreateBinding(mapName, BlockiverseInputActionNames.Select, "trigger-pressed", $"{controllerPath}/{ControllerScheme.Use}"),
                CreateBinding(mapName, BlockiverseInputActionNames.Activate, "grip-pressed", $"{controllerPath}/{ControllerScheme.Take}"),
                CreateBinding(mapName, BlockiverseInputActionNames.PrimaryButton, "primary-button", $"{controllerPath}/{ControllerScheme.Primary}"),
                CreateBinding(mapName, BlockiverseInputActionNames.SecondaryButton, "secondary-button", $"{controllerPath}/{ControllerScheme.Secondary}"),
                CreateBinding(mapName, BlockiverseInputActionNames.UiPress, "ui-trigger-pressed", $"{controllerPath}/{ControllerScheme.Use}"),
                CreateBinding(mapName, BlockiverseInputActionNames.Move, "move-thumbstick", $"{controllerPath}/{ControllerScheme.Axis}", StickDeadzoneProcessor),
                CreateBinding(mapName, BlockiverseInputActionNames.Sprint, "thumbstick-clicked", $"{controllerPath}/{ControllerScheme.Click}"),
                // B/Y handles crouch and descent. A stick click can deflect
                // the turn axis past its deadzone and trigger a snap turn.
                CreateBinding(mapName, BlockiverseInputActionNames.Crouch, "crouch-secondary-button", $"{controllerPath}/{ControllerScheme.Secondary}"),
                CreateBinding(mapName, BlockiverseInputActionNames.AimPosition, "pointer-position", $"{controllerPath}/pointerPosition"),
                CreateBinding(mapName, BlockiverseInputActionNames.AimRotation, "pointer-rotation", $"{controllerPath}/pointerRotation"),
            };

            AddThumbstickYCompositeBindings(bindings, mapName, BlockiverseInputActionNames.TeleportMode, controllerPath);
            AddThumbstickYCompositeBindings(bindings, mapName, BlockiverseInputActionNames.TeleportSelect, controllerPath);

            return CreateMap(mapName, actions, bindings.ToArray());
        }

        static InputActionMapJson CreateGameplayMapJson()
        {
            var actions = new[]
            {
                CreateAction(BlockiverseInputActionNames.GameplayMap, BlockiverseInputActionNames.Menu, InputActionType.Button, "Button"),
            };

            var bindings = new[]
            {
                CreateBinding(BlockiverseInputActionNames.GameplayMap, BlockiverseInputActionNames.Menu, "left-menu-button", "<XRController>{LeftHand}/" + ControllerScheme.Menu),
            };

            return CreateMap(BlockiverseInputActionNames.GameplayMap, actions, bindings);
        }

        static InputActionMapJson CreateMap(string mapName, InputActionJson[] actions, InputBindingJson[] bindings)
        {
            return new InputActionMapJson
            {
                name = mapName,
                id = BlockiverseDeterministicInputIds.ForMap(mapName).ToString(),
                actions = actions,
                bindings = bindings,
            };
        }

        static InputActionJson CreateAction(string mapName, string actionName, InputActionType actionType, string expectedControlType)
        {
            return new InputActionJson
            {
                name = actionName,
                type = actionType.ToString(),
                id = BlockiverseDeterministicInputIds.ForAction(mapName, actionName).ToString(),
                expectedControlType = expectedControlType,
                processors = string.Empty,
                interactions = string.Empty,
                initialStateCheck = actionType == InputActionType.PassThrough,
            };
        }

        static InputBindingJson CreateBinding(
            string mapName,
            string actionName,
            string bindingKey,
            string path,
            string processors = "")
        {
            return new InputBindingJson
            {
                name = string.Empty,
                id = BlockiverseDeterministicInputIds.ForBinding(mapName, actionName, bindingKey).ToString(),
                path = path,
                interactions = string.Empty,
                processors = processors,
                groups = string.Empty,
                action = actionName,
                isComposite = false,
                isPartOfComposite = false,
            };
        }

        static void AddThumbstickYCompositeBindings(
            List<InputBindingJson> bindings,
            string mapName,
            string actionName,
            string controllerPath)
        {
            bindings.Add(new InputBindingJson
            {
                name = "1DAxis",
                id = BlockiverseDeterministicInputIds.ForBinding(mapName, actionName, "thumbstick-y-composite").ToString(),
                path = "1DAxis",
                interactions = string.Empty,
                processors = string.Empty,
                groups = string.Empty,
                action = actionName,
                isComposite = true,
                isPartOfComposite = false,
            });
            bindings.Add(new InputBindingJson
            {
                name = "Positive",
                id = BlockiverseDeterministicInputIds.ForBinding(mapName, actionName, "thumbstick-y-positive").ToString(),
                path = $"{controllerPath}/{ControllerScheme.Axis}/y",
                interactions = string.Empty,
                processors = string.Empty,
                groups = string.Empty,
                action = actionName,
                isComposite = false,
                isPartOfComposite = true,
            });
        }

        static void EnsureInputActionReferences(InputActionAsset asset)
        {
            // Only retire our known generated assets. A user-created reference
            // in the same folder is not part of this migration.
            void Retire(string map, string action)
            {
                var path = BlockiverseInputActionReferencePaths.GetReferencePath(map, action);
                if (AssetDatabase.LoadAssetAtPath<InputActionReference>(path) != null &&
                    !AssetDatabase.DeleteAsset(path))
                    throw new IOException("Could not retire " + path);
            }
            foreach (var eye in new[] { "Left Eye Position", "Left Eye Rotation", "Right Eye Position", "Right Eye Rotation" })
                Retire(BlockiverseInputActionNames.HeadMap, eye);
            foreach (var hand in new[] { BlockiverseInputActionNames.LeftHandMap, BlockiverseInputActionNames.RightHandMap })
            foreach (var old in new[] { "Block Editing Toggle", "UI Scroll", "Haptic Device", "Is Tracked", "Turn" })
                Retire(hand, old);

            foreach (InputActionMap map in asset.actionMaps)
            {
                foreach (InputAction action in map.actions)
                    EnsureInputActionReference(asset, map.name, action.name);
            }

            AssetDatabase.SaveAssets();
        }

        static InputActionReference EnsureInputActionReference(InputActionAsset asset, string mapName, string actionName)
        {
            string path = BlockiverseInputActionReferencePaths.GetReferencePath(mapName, actionName);
            InputActionReference reference = AssetDatabase.LoadAssetAtPath<InputActionReference>(path);

            if (reference == null)
            {
                reference = ScriptableObject.CreateInstance<InputActionReference>();
                AssetDatabase.CreateAsset(reference, path);
            }

            if (reference.action != asset.FindActionMap(mapName).FindAction(actionName))
            {
                reference.Set(asset, mapName, actionName);
                reference.name = $"{mapName}/{actionName}";
                EditorUtility.SetDirty(reference);
            }

            return reference;
        }

        static InputActionReference LoadInputActionReference(string mapName, string actionName)
        {
            return AssetDatabase.LoadAssetAtPath<InputActionReference>(
                BlockiverseInputActionReferencePaths.GetReferencePath(mapName, actionName));
        }

        [Serializable]
        sealed class InputActionAssetJson
        {
            public int version;
            public string name;
            public InputActionMapJson[] maps;
            public InputControlSchemeJson[] controlSchemes;
        }

        [Serializable]
        sealed class InputActionMapJson
        {
            public string name;
            public string id;
            public InputActionJson[] actions;
            public InputBindingJson[] bindings;
        }

        [Serializable]
        sealed class InputActionJson
        {
            public string name;
            public string type;
            public string id;
            public string expectedControlType;
            public string processors;
            public string interactions;
            public bool initialStateCheck;
        }

        [Serializable]
        sealed class InputBindingJson
        {
            public string name;
            public string id;
            public string path;
            public string interactions;
            public string processors;
            public string groups;
            public string action;
            public bool isComposite;
            public bool isPartOfComposite;
        }

        [Serializable]
        sealed class InputControlSchemeJson
        {
            public string name;
            public string bindingGroup;
            public string[] devices;
        }

    }
}
