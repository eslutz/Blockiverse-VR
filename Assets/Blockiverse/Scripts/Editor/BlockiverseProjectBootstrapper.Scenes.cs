using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaAvatars;
using Blockiverse.MetaPlatform;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using Oculus.Avatar2;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;
using UnityEngine.XR.Interaction.Toolkit.UI;
using Unity.XR.CompositionLayers;
using Unity.XR.CompositionLayers.Extensions;
using Unity.XR.CompositionLayers.UIInteraction;
using Unity.XR.CoreUtils;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        static void EnsureBootScene()
        {
            GameObject rigPrefab = EnsureXrRigPrefab();
            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(BlockiverseProject.BootScenePath) != null;
            Scene scene = sceneExists
                ? EditorSceneManager.OpenScene(BlockiverseProject.BootScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            EnsureBootSceneRig(scene, rigPrefab);
            EnsureBootSceneLight(scene);
            EnsureBootEventSystem(scene);
            EnsureOvrAvatarManager(scene);
            EnsureMetaPlatformCompliance(scene);
            EnsureBootSceneCreativeWorld(scene);
            EnsureBootSceneNetworkStack(scene);
            // ADR 0010 Phases 2–5: the UI Toolkit menu backend. Boot-scene only — the rig
            // prefab (and its uGUI menus, the dev fallback) is untouched. Must run after
            // EnsureBootSceneRig so the host can wire the rig's BlockiverseMenuController.
            EnsureUiToolkitMenus(scene);
            RemoveRootGameObject(scene, InteractionTestBlockName);

            EditorSceneManager.SaveScene(scene, BlockiverseProject.BootScenePath);

            // Unload the Boot scene from Editor memory before modifying its file content on disk.
            // This prevents edit-time package components from re-saving generated meshes to disk
            // when Unity does a domain reload or SaveAssets.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RemoveStaleRootCompositionLayerSceneDocuments(BlockiverseProject.BootScenePath);
            EnsureBuildScenes();
        }

        // The Boot scene carries the full network/survival runtime stack (session, chunk
        // authority, survival sync, vitals, persistence) so single-player survival works and the
        // title menu's LAN entry can host/join without a scene switch.
        static void EnsureBootSceneNetworkStack(Scene scene)
        {
            GameObject playerPrefab = EnsureNetworkPlayerPrefab();
            GameObject networkManagerPrefab = EnsureNetworkManagerPrefab(playerPrefab);
            GameObject managerObject = EnsureSingleRootGameObject(scene, NetworkManagerRootName);

            if (managerObject == null)
                managerObject = (GameObject)PrefabUtility.InstantiatePrefab(networkManagerPrefab, scene);

            ConfigureNetworkManagerObject(managerObject, playerPrefab);
            BindNetworkWorld(scene, managerObject);
        }

        // Bind scene instances, never the shared prefab. Every authority component
        // must resolve the same world, even when a second scene loads additively.
        static void BindNetworkWorld(Scene scene, GameObject managerObject)
        {
            var world = FindRootGameObject(scene, BlockiverseProject.CreativeWorldRootName)
                .GetComponent<CreativeWorldManager>();
            var sync = managerObject.GetComponent<MultiplayerSurvivalSync>();
            var authority = managerObject.GetComponent<MultiplayerChunkAuthoritySync>();
            var vitals = managerObject.GetComponent<SurvivalVitalsRuntime>();
            if (vitals != null)
                SetSerializedReference(vitals, "worldManager", world);
            SetSerializedReference(authority, "worldManagerObject", world);
            SetSerializedReference(sync, "worldManagerObject", world);
            SetSerializedReference(managerObject.GetComponent<MultiplayerWorldPersistence>(), "worldManagerObject", world);
            var dynamics = managerObject.GetComponent<EnvironmentDynamicsController>();
            SetSerializedReference(dynamics, "worldManager", world);
            SetSerializedReference(world, "survivalSyncForLoot", sync);
            var lighting = FindSceneComponent<BlockiverseLightingCycleController>(scene);
            if (lighting != null)
            {
                SetSerializedReference(lighting, "environmentSource", world);
                if (world.TryGetComponent(out BlockiverseWorldPresentation presentation))
                    SetSerializedReference(presentation, "sceneLighting", lighting);
            }

            // An additive scene can have a second pool or a different game mode.
            // The local rig must sample the terrain and permissions of its own world.
            GameObject rig = FindRootGameObject(scene, BlockiverseProject.XrRigRootName);
            if (rig == null)
                return;
            if (vitals != null)
                SetSerializedReference(vitals, "characterController", rig.GetComponent<CharacterController>());
            if (rig.TryGetComponent(out BlockiverseMenuController menu))
                SetSerializedReference(menu, "networkSession", managerObject.GetComponent<BlockiverseNetworkSession>());
            if (rig.TryGetComponent(out BlockiverseWorldSessionController session))
            {
                SetSerializedReference(session, "worldManager", world);
                SetSerializedReference(session, "survivalSync", sync);
                SetSerializedReference(session, "chunkAuthoritySync", authority);
                SetSerializedReference(session, "vitalsRuntime", vitals);
            }
            if (world.TryGetComponent(out BlockiverseWorldPresentation localPresentation) &&
                rig.TryGetComponent(out XROrigin origin))
                SetSerializedReference(localPresentation, "localViewer", origin.Camera);
            BindRigFeedback(rig, world, sync, vitals, dynamics, lighting);
            if (rig.TryGetComponent(out BlockiverseLocomotionFeedback footsteps))
                SetSerializedReference(footsteps, "worldManager", world);
            if (rig.TryGetComponent(out BlockiverseSwimProvider swim))
                SetSerializedReference(swim, "worldManager", world);
            if (rig.TryGetComponent(out BlockiverseCreativeFlightController flight))
            {
                SetSerializedReference(flight, "worldManager", world);
                SetSerializedReference(flight, "survivalSync", sync);
            }
        }

        static void BindRigFeedback(GameObject rig, CreativeWorldManager world, MultiplayerSurvivalSync sync,
            SurvivalVitalsRuntime vitals, EnvironmentDynamicsController dynamics, BlockiverseLightingCycleController lighting)
        {
            if (rig.TryGetComponent(out BlockiverseHandLightDriver handLight))
                SetSerializedReference(handLight, "worldManager", world);
            if (rig.TryGetComponent(out BlockiverseEquippedToolPresenter equipment))
                SetSerializedReference(equipment, "survival", sync);
            if (rig.TryGetComponent(out BlockiverseCreativeInputBridge input))
                SetSerializedReference(input, "survivalSync", sync);
            if (rig.TryGetComponent(out SurvivalFeedbackBridge feedback))
            {
                SetSerializedReference(feedback, "session", sync.GetComponent<BlockiverseNetworkSession>());
                SetSerializedReference(feedback, "survivalSync", sync);
                SetSerializedReference(feedback, "vitalsRuntime", vitals);
            }
            if (rig.TryGetComponent(out BlockiverseInteractionHaptics haptics))
            {
                SetSerializedReference(haptics, "survivalSync", sync);
                SetSerializedReference(haptics, "vitalsRuntime", vitals);
            }
            if (rig.TryGetComponent(out BlockiverseMusicController music))
                SetSerializedReference(music, "worldManager", world);
            if (rig.TryGetComponent(out WeatherFeedbackController weather))
            {
                SetSerializedReference(weather, "worldManager", world);
                SetSerializedReference(weather, "environmentDynamics", dynamics);
                SetSerializedReference(weather, "lightingCycle", lighting);
            }
            if (rig.TryGetComponent(out BlockiverseWaterView water))
            {
                SetSerializedReference(water, "worldManager", world);
                if (lighting != null)
                    SetSerializedReference(lighting, "waterView", water);
            }
            if (rig.TryGetComponent(out BlockiverseVerboseTraceController trace))
            {
                SetSerializedReference(trace, "worldManager", world);
                SetSerializedReference(trace, "survivalSync", sync);
                SetSerializedReference(trace, "chunkAuthoritySync", sync.GetComponent<MultiplayerChunkAuthoritySync>());
                SetSerializedReference(trace, "environmentDynamics", dynamics);
            }
        }

        static GameObject EnsureNetworkPlayerPrefab()
        {
            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.NetworkPlayerPrefabPath);

            if (existingPrefab != null)
            {
                GameObject prefabContents = PrefabUtility.LoadPrefabContents(BlockiverseProject.NetworkPlayerPrefabPath);

                try
                {
                    ConfigureNetworkPlayerObject(prefabContents);
                    PrefabUtility.SaveAsPrefabAsset(prefabContents, BlockiverseProject.NetworkPlayerPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                }

                return AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.NetworkPlayerPrefabPath);
            }

            GameObject player = new(NetworkPlayerPrefabName);
            ConfigureNetworkPlayerObject(player);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(player, BlockiverseProject.NetworkPlayerPrefabPath);
            UnityEngine.Object.DestroyImmediate(player);
            return prefab;
        }

        static void ConfigureNetworkPlayerObject(GameObject playerObject)
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(playerObject);
            playerObject.name = NetworkPlayerPrefabName;
            playerObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            playerObject.transform.localScale = Vector3.one;

            NetworkObject networkObject = EnsureComponent<NetworkObject>(playerObject);
            BlockiverseNetworkAvatarRig avatarRig = EnsureComponent<BlockiverseNetworkAvatarRig>(playerObject);
            MetaHorizonAvatarProvider avatarProvider = EnsureComponent<MetaHorizonAvatarProvider>(playerObject);
            BlockiverseMetaAvatarPresenter avatarPresenter = EnsureComponent<BlockiverseMetaAvatarPresenter>(playerObject);
            MetaAvatarStreamRelay avatarStreamRelay = EnsureComponent<MetaAvatarStreamRelay>(playerObject);

            avatarPresenter.Configure(
                avatarProvider,
                avatarRig,
                null,
                null,
                null,
                MetaAvatarPresentationMode.RemoteThirdPerson);
            avatarRig.ConfigureFirstPersonFallbackVisuals(false);

            EditorUtility.SetDirty(networkObject);
            EditorUtility.SetDirty(avatarRig);
            EditorUtility.SetDirty(avatarProvider);
            EditorUtility.SetDirty(avatarPresenter);
            EditorUtility.SetDirty(avatarStreamRelay);
            EditorUtility.SetDirty(playerObject);
        }

        static GameObject EnsureNetworkManagerPrefab(GameObject playerPrefab)
        {
            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.NetworkManagerPrefabPath);

            if (existingPrefab != null)
            {
                GameObject prefabContents = PrefabUtility.LoadPrefabContents(BlockiverseProject.NetworkManagerPrefabPath);

                try
                {
                    ConfigureNetworkManagerObject(prefabContents, playerPrefab);
                    PrefabUtility.SaveAsPrefabAsset(prefabContents, BlockiverseProject.NetworkManagerPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(prefabContents);
                }

                return AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.NetworkManagerPrefabPath);
            }

            GameObject managerObject = new(NetworkManagerRootName);
            ConfigureNetworkManagerObject(managerObject, playerPrefab);
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(managerObject, BlockiverseProject.NetworkManagerPrefabPath);
            UnityEngine.Object.DestroyImmediate(managerObject);
            return prefab;
        }

        // Unity Transport's defaults are tuned for a wired connection to a dedicated server, not
        // two headsets on household Wi-Fi. Every value here is set explicitly so the tuning is
        // reviewable rather than inherited, and so tests can assert it survived a bootstrap.
        public static void ConfigureUnityTransportLimits(UnityTransport transport)
        {
            // The fragmentation stage is sized from this, so it is the real ceiling on a single
            // reliable message. Late-join snapshots are batched under it (see
            // MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks); the headroom covers
            // inventory and station snapshots for a full 44-slot inventory.
            transport.MaxPayloadSize = TransportMaxPayloadBytes;

            // Late join bursts a header plus every changed-block batch back to back. The stock
            // 128-packet queue overflows on a well-built world and drops snapshot messages.
            transport.MaxPacketQueueSize = TransportMaxPacketQueueSize;

            // Quest Wi-Fi tolerates a roaming stall better than it tolerates a false disconnect
            // mid-session, so the disconnect timeout is generous and heartbeats are frequent
            // enough to keep an idle build session alive.
            transport.HeartbeatTimeoutMS = TransportHeartbeatTimeoutMs;
            transport.ConnectTimeoutMS = TransportConnectTimeoutMs;
            transport.MaxConnectAttempts = TransportMaxConnectAttempts;
            transport.DisconnectTimeoutMS = TransportDisconnectTimeoutMs;
        }

        public const int TransportMaxPayloadBytes = 16 * 1024;
        public const int TransportMaxPacketQueueSize = 256;
        public const int TransportHeartbeatTimeoutMs = 500;
        public const int TransportConnectTimeoutMs = 1000;
        public const int TransportMaxConnectAttempts = 10;
        public const int TransportDisconnectTimeoutMs = 5000;

        static void ConfigureNetworkManagerObject(GameObject managerObject, GameObject playerPrefab)
        {
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(managerObject);
            managerObject.name = NetworkManagerRootName;
            managerObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            managerObject.transform.localScale = Vector3.one;

            UnityTransport transport = EnsureComponent<UnityTransport>(managerObject);
            transport.SetConnectionData(
                BlockiverseNetworkConfig.DefaultAddress,
                BlockiverseNetworkConfig.DefaultPort,
                BlockiverseNetworkConfig.DefaultListenAddress);
            ConfigureUnityTransportLimits(transport);

            NetworkManager networkManager = EnsureComponent<NetworkManager>(managerObject);
            networkManager.NetworkConfig ??= new NetworkConfig();
            networkManager.NetworkConfig.NetworkTransport = transport;
            networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
            RemoveGeneratedNetworkPrefabLists(networkManager.NetworkConfig);
            networkManager.NetworkConfig.EnableSceneManagement = false;
            networkManager.NetworkConfig.ConnectionApproval = true;
            // Load-bearing beyond performance: Netcode hashes TickRate into the connection config
            // hash (NetworkConfig.GetConfig writes it), and a mismatch makes Netcode drop the
            // client BEFORE connection approval -- so no BlockiverseJoinRejectionReason is produced
            // and the refusal is close to undiagnosable from either side.
            //
            // This one line is why server and client agree: the dedicated server scene instantiates
            // this same prefab through this same method. Do NOT make it per-mode configurable, and
            // if the value ever changes it must change here for both, never on one side.
            networkManager.NetworkConfig.TickRate = 30;

            var session = EnsureComponent<BlockiverseNetworkSession>(managerObject);
            var bootstrap = EnsureComponent<BlockiverseNetworkBootstrap>(managerObject);
            SetSerializedReference(session, "networkManager", networkManager);
            SetSerializedReference(session, "unityTransport", transport);
            SetSerializedReference(bootstrap, "session", session);
            // Inert until a secret is configured; must sit on the same object as the session so
            // both syncs can resolve it with GetComponent and defer world state until authorized.
            var auth = EnsureComponent<BlockiverseServerAuthGate>(managerObject);
            var authority = EnsureComponent<MultiplayerChunkAuthoritySync>(managerObject);
            var sync = EnsureComponent<MultiplayerSurvivalSync>(managerObject);
            // Lives on the always-active NetworkManager object, not the LAN panel: the host has
            // to keep beaconing while the panel is closed and the player is out building.
            var discovery = EnsureComponent<BlockiverseLanDiscovery>(managerObject);
            var vitals = EnsureComponent<SurvivalVitalsRuntime>(managerObject);
            var persistence = EnsureComponent<MultiplayerWorldPersistence>(managerObject);
            var relay = EnsureComponent<MultiplayerEnvironmentRelay>(managerObject);
            var dynamics = EnsureComponent<EnvironmentDynamicsController>(managerObject);
            SetSerializedReference(auth, "session", session);
            SetSerializedReference(discovery, "session", session);
            SetSerializedReference(authority, "session", session);
            SetSerializedReference(sync, "session", session);
            SetSerializedReference(sync, "chunkAuthoritySync", authority);
            SetSerializedReference(vitals, "survivalSync", sync);
            SetSerializedReference(persistence, "session", session);
            SetSerializedReference(persistence, "survivalSync", sync);
            SetSerializedReference(persistence, "chunkAuthoritySync", authority);
            SetSerializedReference(dynamics, "chunkAuthoritySync", authority);
            SetSerializedReference(dynamics, "environmentRelay", relay);

            EditorUtility.SetDirty(transport);
            EditorUtility.SetDirty(networkManager);
            EditorUtility.SetDirty(managerObject);
        }

        // The MultiplayerTest scene is a headless network testbed, not a playable surface: a
        // NetworkManager/session, a world, a camera and an EventSystem, and no menu at all.
        // It used to carry a second, screen-space uGUI LAN menu (the only uGUI menu outside the
        // rig prefab), which is what kept BlockiverseMultiplayerSessionMenu alive after the UI
        // Toolkit cutover. The PlayMode tests that drove it now build a LanMultiplayerScreen-
        // backed controller themselves, exactly as they already built the client-side menu, so
        // the scene owes them only the network stack.
        static void EnsureMultiplayerTestScene(GameObject networkManagerPrefab)
        {
            bool sceneExists = AssetDatabase.LoadAssetAtPath<SceneAsset>(BlockiverseProject.MultiplayerTestScenePath) != null;
            Scene scene = sceneExists
                ? EditorSceneManager.OpenScene(BlockiverseProject.MultiplayerTestScenePath, OpenSceneMode.Single)
                : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject managerObject = FindRootGameObject(scene, NetworkManagerRootName);

            if (managerObject == null)
                managerObject = (GameObject)PrefabUtility.InstantiatePrefab(networkManagerPrefab, scene);

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BlockiverseProject.NetworkPlayerPrefabPath);
            ConfigureNetworkManagerObject(managerObject, playerPrefab);
            EnsureBootSceneLight(scene);
            EnsureBootSceneCreativeWorld(scene);
            BindNetworkWorld(scene, managerObject);
            EnsureMultiplayerTestCamera(scene);
            EnsureMultiplayerEventSystem(scene);
            EnsureOvrAvatarManager(scene);
            // Explicit removal, not "stop generating it": the bootstrapper reuses whatever the
            // committed scene already holds, so dropping the builder alone would leave the old
            // menu subtree — and its now-scriptless components — serialized in a scene that ~35
            // PlayMode tests load.
            RemoveRootGameObject(scene, MultiplayerSessionMenuName);

            EditorSceneManager.SaveScene(scene, BlockiverseProject.MultiplayerTestScenePath);
        }

        static void EnsureBuildScenes()
        {
            var requiredScenes = new[]
            {
                BlockiverseProject.BootScenePath
            }
                .Where(path => AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null)
                .Select(path => new EditorBuildSettingsScene(path, true))
                .ToList();

            var editorOnlyScenes = new List<EditorBuildSettingsScene>();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(BlockiverseProject.MultiplayerTestScenePath) != null)
                editorOnlyScenes.Add(new EditorBuildSettingsScene(BlockiverseProject.MultiplayerTestScenePath, false));

            var existingNonRequiredScenes = EditorBuildSettings.scenes
                .Where(scene => !string.IsNullOrWhiteSpace(scene.path))
                .Where(scene => requiredScenes.All(requiredScene => requiredScene.path != scene.path))
                .Where(scene => scene.path != BlockiverseProject.MultiplayerTestScenePath)
                .Where(scene => !scene.path.StartsWith("Assets/Blockiverse/Scenes/Ray", StringComparison.Ordinal))
                .GroupBy(scene => scene.path)
                .Select(group => group.First())
                .ToList();

            EditorBuildSettings.scenes = requiredScenes
                .Concat(editorOnlyScenes)
                .Concat(existingNonRequiredScenes)
                .ToArray();
        }

        static void RemoveGeneratedNetworkPrefabLists(NetworkConfig networkConfig)
        {
            networkConfig.Prefabs.NetworkPrefabsLists.RemoveAll(prefabsList =>
                prefabsList == null || AssetDatabase.GetAssetPath(prefabsList) == DefaultNetworkPrefabsPath);
        }

        static void RemoveGeneratedDefaultNetworkPrefabs()
        {
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(DefaultNetworkPrefabsPath) != null)
                AssetDatabase.DeleteAsset(DefaultNetworkPrefabsPath);
        }

        static void EnsureBootSceneRig(Scene scene, GameObject rigPrefab)
        {
            RemoveStaleRootCompositionLayers(scene);
            EnsureSingleRootGameObject(scene, MenuCompositionCanvasName);
            GameObject rig = EnsureSingleRootGameObject(scene, BlockiverseProject.XrRigRootName);

            // Reuse an existing instance of the current rig prefab. Destroying and re-instantiating
            // unconditionally renumbers the scene's PrefabInstance fileID on every run, so a rerun
            // dirtied Boot.unity by ~230 lines even when nothing had actually changed. A prefab
            // instance already tracks the asset, so only a foreign or unpacked root needs replacing.
            if (rig != null &&
                PrefabUtility.IsPartOfPrefabInstance(rig) &&
                PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(rig) == AssetDatabase.GetAssetPath(rigPrefab))
            {
                rig.name = BlockiverseProject.XrRigRootName;
                RemoveGeneratedCompositionLayerSceneOverrides(rig);
                EditorUtility.SetDirty(rig);
                return;
            }

            if (rig != null)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(rig))
                {
                    PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                UnityEngine.Object.DestroyImmediate(rig);
            }

            GameObject rigInstance = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
            if (rigInstance != null)
            {
                rigInstance.name = BlockiverseProject.XrRigRootName;
                RemoveGeneratedCompositionLayerSceneOverrides(rigInstance);
                EditorUtility.SetDirty(rigInstance);
            }
        }

        static void RemoveStaleRootCompositionLayers(Scene scene)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root == null || root.name == BlockiverseProject.XrRigRootName)
                    continue;

                if (root.name == "Composition Render Scale Surface" ||
                    root.GetComponent<CompositionLayer>() != null)
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
        }

        static void RemoveStaleRootCompositionLayerSceneDocuments(string scenePath)
        {
            if (!File.Exists(scenePath))
                return;

            string sceneYaml = File.ReadAllText(scenePath);
            string[] rawDocuments = sceneYaml.Split(new[] { "--- !u!" }, StringSplitOptions.None);
            List<string> keptDocuments = new List<string>();
            keptDocuments.Add(rawDocuments[0]); // Header segment

            int removedCount = 0;
            for (int i = 1; i < rawDocuments.Length; i++)
            {
                string document = rawDocuments[i];
                if (IsStaleRootCompositionLayerGameObjectDocument(document))
                {
                    removedCount++;
                    continue;
                }
                keptDocuments.Add("--- !u!" + document);
            }

            if (removedCount == 0)
                return;

            string cleanedSceneYaml = string.Concat(keptDocuments);
            File.WriteAllText(scenePath, cleanedSceneYaml);
            AssetDatabase.ImportAsset(scenePath, ImportAssetOptions.ForceUpdate);
        }

        static IReadOnlyList<string> SplitUnityYamlDocuments(string yaml)
        {
            var documents = new List<string>();
            int firstDocumentIndex = yaml.IndexOf("--- !u!", StringComparison.Ordinal);
            if (firstDocumentIndex > 0)
                documents.Add(yaml[..firstDocumentIndex]);

            foreach (Match match in Regex.Matches(yaml, @"(?ms)^--- !u!.*?(?=^--- !u!|\z)"))
                documents.Add(match.Value);

            return documents.Count > 0 ? documents : new[] { yaml };
        }

        static bool TryGetUnityYamlDocumentId(string document, out string documentId)
        {
            Match match = Regex.Match(document, @"^--- !u!\d+ &(-?\d+)", RegexOptions.Multiline);
            documentId = match.Success ? match.Groups[1].Value : string.Empty;
            return match.Success;
        }

        static bool IsStaleRootCompositionLayerGameObjectDocument(string document)
        {
            return document.Contains("m_Name: Composition Render Scale Surface", StringComparison.Ordinal) ||
                   document.Contains("m_Name: Composition Layer Plane", StringComparison.Ordinal);
        }

        static void RemoveGeneratedCompositionLayerSceneOverrides(GameObject rigInstance)
        {
            if (rigInstance == null)
                return;

            Transform cameraOffset = rigInstance.transform.Find("Camera Offset");
            Transform surface = cameraOffset != null ? cameraOffset.Find(MenuCompositionSurfaceName) : null;
            if (surface == null)
                return;

            MeshCollider meshCollider = surface.GetComponent<MeshCollider>();
            RevertPrefabObjectOverride(meshCollider);
            if (meshCollider != null && meshCollider.sharedMesh != null)
            {
                meshCollider.sharedMesh = null;
                EditorUtility.SetDirty(meshCollider);
            }

            TexturesExtension texturesExtension = surface.GetComponent<TexturesExtension>();
            RevertPrefabObjectOverride(texturesExtension);
            if (texturesExtension != null)
            {
                texturesExtension.LeftTexture = null;
                texturesExtension.RightTexture = null;
                EditorUtility.SetDirty(texturesExtension);
            }

            InteractableUIMirror mirror = surface.GetComponent<InteractableUIMirror>();
            RevertPrefabObjectOverride(mirror);

            Camera canvasCamera = surface.Find($"{MenuCompositionCanvasName}/CanvasCamera")?.GetComponent<Camera>();
            RevertPrefabObjectOverride(canvasCamera);
            if (canvasCamera != null)
            {
                canvasCamera.targetTexture = null;
                canvasCamera.enabled = false;
                canvasCamera.nearClipPlane = 0.01f;
                canvasCamera.clearFlags = CameraClearFlags.SolidColor;
                canvasCamera.backgroundColor = Color.clear;
                canvasCamera.cullingMask = 1 << GetCompositionUiLayerIndex();
                EditorUtility.SetDirty(canvasCamera);
            }
        }

        static void RevertPrefabObjectOverride(UnityEngine.Object target)
        {
            if (target == null || !PrefabUtility.IsPartOfPrefabInstance(target))
                return;

            PrefabUtility.RevertObjectOverride(target, InteractionMode.AutomatedAction);
        }

        // A serialized scene keeps the previous inspector values when a C#
        // initializer changes. Author the same fresh-world clock for all roles.
        static WorldTimeClock EnsureWorldClock(GameObject owner)
        {
            var clock = EnsureComponent<WorldTimeClock>(owner);
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, WorldTimeClock.DefaultStartNormalizedTime, 1f);
            EditorUtility.SetDirty(clock);
            return clock;
        }

        static void EnsureBootSceneLight(Scene scene)
        {
            GameObject lightObject = FindRootGameObject(scene, BlockiverseLightingRuntime.SunObjectName) ??
                                     FindRootGameObject(scene, "Bootstrap Directional Light");

            if (lightObject == null)
            {
                lightObject = new GameObject(BlockiverseLightingRuntime.SunObjectName);
                SceneManager.MoveGameObjectToScene(lightObject, scene);
            }

            lightObject.name = BlockiverseLightingRuntime.SunObjectName;
            Light light = EnsureComponent<Light>(lightObject);
            light.type = LightType.Directional;
            light.intensity = 1.0f;
            // The sun/moon is the scene's only shadow-casting directional light.
            // BlockiverseLightingCycleController re-applies style and strength every frame.
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.8f;
            BlockiverseLightingRuntime.ApplySunShadowSettings(light);
            // Deliberately no per-light shadowBias here: UniversalAdditionalLightData defaults
            // usePipelineSettings = true, so URP reads m_ShadowDepthBias / m_ShadowNormalBias off
            // the pipeline asset and per-light values never reach the GPU. They are tuned in
            // ConfigureQuestUrpShadowPolicy instead.
            light.renderMode = LightRenderMode.ForcePixel;
            lightObject.transform.rotation = Quaternion.Euler(50.0f, -30.0f, 0.0f);

            WorldTimeClock clock = EnsureWorldClock(lightObject);
            BlockiverseLightingCycleController controller = EnsureComponent<BlockiverseLightingCycleController>(lightObject);
            controller.Configure(clock, light);

            // Replaces Unity's stock procedural skybox, which had no time-of-day input at all and
            // rendered a noon sky at midnight because it reads the shared sun/moon light's
            // DIRECTION -- and that light is deliberately pointed down from overhead at night.
            Material sky = EnsureSkyMaterial();
            RenderSettings.skybox = sky;
            RenderSettings.sun = light;
            controller.ConfigureSky(sky);
            EditorUtility.SetDirty(lightObject);
            EditorUtility.SetDirty(clock);
            EditorUtility.SetDirty(controller);
        }

        static void EnsureBootEventSystem(Scene scene)
        {
            EnsureEventSystem(scene, BootEventSystemName);
        }

        // Native Meta Avatar SDK initialization is Quest-runtime only. The manager object is
        // authored INACTIVE with its full asset configuration serialized — shader
        // configurations (the URP-capable Style-2-Avatar-Meta path), GPU-skinning shaders,
        // and the LOD manager — so those assets ship in the player build via the scene
        // references. MetaHorizonAvatarProvider activates it on Quest, which runs
        // OvrAvatarManager.Initialize with real configuration; it stays inactive in the
        // editor so macOS/headless PlayMode tests never load avatar native libraries.
        //
        // A bare runtime OvrAvatarManager.Instantiate() must never be the primary path: its
        // fallback shader manager resolves Shader.Find("Standard"), which is stripped from
        // URP Android builds, and its runtime GpuSkinningConfiguration has null compute
        // shaders (the auto-fill is editor-only) — either alone makes every avatar
        // permanently invisible on device.
        static void EnsureOvrAvatarManager(Scene scene)
        {
            const string LegacyAvatarManagerName = "OvrAvatarManager";
            const string ShaderManagerChildName = "Style-2-Avatar-Meta";

            GameObject legacyManagerObject = FindRootGameObject(scene, LegacyAvatarManagerName);
            // Retire only the empty legacy stub. A second inactive manager can win
            // discovery before the configured manager even when both start disabled.
            if (legacyManagerObject != null && legacyManagerObject.transform.childCount == 0 &&
                legacyManagerObject.GetComponents<Component>().Length == 2 &&
                legacyManagerObject.TryGetComponent<OvrAvatarManager>(out var legacy) && legacy.ShaderManager == null)
                UnityEngine.Object.DestroyImmediate(legacyManagerObject);
            else if (legacyManagerObject != null && legacyManagerObject.activeSelf)
            {
                legacyManagerObject.SetActive(false);
                EditorUtility.SetDirty(legacyManagerObject);
            }

            GameObject managerObject = FindRootGameObject(scene, MetaHorizonAvatarProvider.SdkManagerObjectName);
            if (managerObject == null)
            {
                managerObject = new GameObject(MetaHorizonAvatarProvider.SdkManagerObjectName);
                managerObject.SetActive(false);
                SceneManager.MoveGameObjectToScene(managerObject, scene);
            }
            else if (managerObject.activeSelf)
            {
                managerObject.SetActive(false);
                EditorUtility.SetDirty(managerObject);
            }

            // Component order mirrors Meta's AvatarSdkManager sample prefab: the manager's
            // Awake must run first on activation so its Initialize() adopts the LOD and
            // skinning components already present on the object.
            OvrAvatarManager avatarManager = EnsureComponent<OvrAvatarManager>(managerObject);
            EnsureComponent<AvatarLODManager>(managerObject);
            GpuSkinningConfiguration skinningConfiguration = EnsureComponent<GpuSkinningConfiguration>(managerObject);

            Transform shaderChild = managerObject.transform.Find(ShaderManagerChildName);
            GameObject shaderObject = shaderChild != null ? shaderChild.gameObject : null;
            if (shaderObject == null)
            {
                shaderObject = new GameObject(ShaderManagerChildName);
                shaderObject.transform.SetParent(managerObject.transform, false);
            }

            OvrAvatarShaderManagerSingle shaderManager = EnsureComponent<OvrAvatarShaderManagerSingle>(shaderObject);

            // SDK verbose output includes the app-scoped user ID on successful loads.
            using var managerSettings = new SerializedObject(avatarManager);
            SetSerializedInt(managerSettings, "_ovrLogLevel", (int)CAPI.ovrAvatar2LogLevel.Warn);
            bool changed = managerSettings.ApplyModifiedPropertiesWithoutUndo();
            changed |= SetSerializedReference(avatarManager, "ShaderManager", shaderManager);
            changed |= SetSerializedReference(
                shaderManager,
                "DefaultShaderConfigurationInitializer",
                BlockiverseAvatarShaderImporter.Load(
                    BlockiverseAvatarShaderImporter.StylePath, "MetaStyle2ShaderConfiguration"));
            changed |= SetSerializedReference(
                shaderManager,
                "FastLoadConfigurationInitializer",
                BlockiverseAvatarShaderImporter.Load(
                    BlockiverseAvatarShaderImporter.StylePath, "MetaStyle2ShaderConfigurationVertex"));
            changed |= SetSerializedReference(
                shaderManager,
                "CelShaderConfigurationInitializer",
                BlockiverseAvatarShaderImporter.Load(
                    BlockiverseAvatarShaderImporter.OutlinePath, "MetaShaderCelConfiguration"));
            changed |= SetSerializedReference(
                skinningConfiguration,
                "_CombineMorphTargetsShader",
                LoadMetaAvatarsPackageAsset<Shader>("Scripts/Skinning/GpuSkinning/Shaders/combine-morph-targets.shader"));
            changed |= SetSerializedReference(
                skinningConfiguration,
                "_SkinToTextureShader",
                LoadMetaAvatarsPackageAsset<Shader>("Scripts/Skinning/GpuSkinning/Shaders/skin-to-texture.shader"));
            changed |= SetSerializedReference(
                skinningConfiguration,
                "_morphAndSkinningComputeShader",
                LoadMetaAvatarsPackageAsset<ComputeShader>("Scripts/Skinning/GpuSkinning/Shaders/OvrApplyMorphsAndSkinning.compute"));

            if (changed)
                EditorUtility.SetDirty(managerObject);
        }

        static T LoadMetaAvatarsPackageAsset<T>(string packageRelativePath) where T : UnityEngine.Object
        {
            string assetPath = $"Packages/com.meta.xr.sdk.avatars/{packageRelativePath}";
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset == null)
                Debug.LogWarning($"[BlockiverseProjectBootstrapper] Missing Meta Avatars package asset: {assetPath}");
            return asset;
        }

        static bool SetSerializedReference(Component component, string propertyName, UnityEngine.Object value)
        {
            using var serializedComponent = new SerializedObject(component);
            SerializedProperty property = serializedComponent.FindProperty(propertyName);
            if (property == null)
            {
                Debug.LogWarning(
                    $"[BlockiverseProjectBootstrapper] Serialized property '{propertyName}' not found on {component.GetType().Name}; " +
                    "check the serialized component layout.");
                return false;
            }

            if (property.objectReferenceValue == value)
                return false;

            property.objectReferenceValue = value;
            serializedComponent.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(component);
            return true;
        }

        static void EnsureMetaPlatformCompliance(Scene scene)
        {
            const string ComplianceRootName = "Meta Platform Compliance";

            GameObject complianceObject = FindRootGameObject(scene, ComplianceRootName);
            if (complianceObject == null)
            {
                complianceObject = new GameObject(ComplianceRootName);
                SceneManager.MoveGameObjectToScene(complianceObject, scene);
            }

            BlockiverseUserAgeCategoryService service = EnsureComponent<BlockiverseUserAgeCategoryService>(complianceObject);
            BlockiverseUserAgeCategoryService[] services = scene.GetRootGameObjects()
                .SelectMany(sceneRoot => sceneRoot.GetComponentsInChildren<BlockiverseUserAgeCategoryService>(true))
                .Where(existingService => existingService != service)
                .ToArray();

            foreach (BlockiverseUserAgeCategoryService duplicate in services)
                UnityEngine.Object.DestroyImmediate(duplicate);

            EditorUtility.SetDirty(service);
            EditorUtility.SetDirty(complianceObject);
        }

        static void EnsureMultiplayerTestCamera(Scene scene)
        {
            GameObject cameraObject = FindRootGameObject(scene, MultiplayerTestCameraName);

            if (cameraObject == null)
            {
                cameraObject = new GameObject(MultiplayerTestCameraName);
                SceneManager.MoveGameObjectToScene(cameraObject, scene);
            }

            cameraObject.tag = "MainCamera";
            cameraObject.transform.SetPositionAndRotation(
                new Vector3(0.0f, 1.45f, -2.5f),
                Quaternion.identity);

            Camera camera = EnsureComponent<Camera>(cameraObject);
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 100.0f;

            EditorUtility.SetDirty(camera);
            EditorUtility.SetDirty(cameraObject);
        }

        static void EnsureMultiplayerEventSystem(Scene scene)
        {
            EnsureEventSystem(scene, MultiplayerEventSystemName);
        }

        static void EnsureEventSystem(Scene scene, string eventSystemName)
        {
            GameObject eventSystemObject = EnsureSingleRootGameObject(scene, eventSystemName);

            if (eventSystemObject == null)
            {
                eventSystemObject = new GameObject(eventSystemName);
                SceneManager.MoveGameObjectToScene(eventSystemObject, scene);
            }

            eventSystemObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            eventSystemObject.transform.localScale = Vector3.one;

            EventSystem eventSystem = EnsureComponent<EventSystem>(eventSystemObject);
            // Ray-driven world-space UI: pointer events only. Navigation/Submit events
            // would let the UI Press action fire the auto-selected Button a second time.
            eventSystem.sendNavigationEvents = false;

            StandaloneInputModule legacyInputModule = eventSystemObject.GetComponent<StandaloneInputModule>();

            if (legacyInputModule != null)
                UnityEngine.Object.DestroyImmediate(legacyInputModule);

            // VR UI is driven by tracked-device rays, so replace the plain Input System module with
            // XRI's module which understands tracked-device pointer events from XRRayInteractors.
            // XRUIInputModule does not derive from InputSystemUIInputModule, so a legacy module found
            // here is always the screen-space one and is removed before adding the XR module.
            InputSystemUIInputModule legacyUiModule = eventSystemObject.GetComponent<InputSystemUIInputModule>();

            if (legacyUiModule != null)
                UnityEngine.Object.DestroyImmediate(legacyUiModule);

            XRUIInputModule inputModule = EnsureComponent<XRUIInputModule>(eventSystemObject);
            EnsureInputActions();
            BlockiverseXrUiInputConfigurator.Configure(inputModule);

            EnsureXrInteractionManager(scene);

            EditorUtility.SetDirty(eventSystem);
            EditorUtility.SetDirty(inputModule);
            EditorUtility.SetDirty(eventSystemObject);
        }

        static void EnsureXrInteractionManager(Scene scene)
        {
            GameObject managerObject = FindRootGameObject(scene, XrInteractionManagerName);

            if (managerObject == null)
            {
                managerObject = new GameObject(XrInteractionManagerName);
                SceneManager.MoveGameObjectToScene(managerObject, scene);
            }

            managerObject.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            EnsureComponent<XRInteractionManager>(managerObject);
            EditorUtility.SetDirty(managerObject);
        }

        static void EnsureBootSceneCreativeWorld(Scene scene)
        {
            GameObject worldObject = EnsureSingleRootGameObject(scene, BlockiverseProject.CreativeWorldRootName);

            if (worldObject == null)
            {
                worldObject = new GameObject(BlockiverseProject.CreativeWorldRootName);
                SceneManager.MoveGameObjectToScene(worldObject, scene);
            }

            worldObject.transform.position = Vector3.zero;
            worldObject.transform.rotation = Quaternion.identity;
            worldObject.transform.localScale = Vector3.one;

            int interactionLayer = GetInteractionLayerIndex();
            worldObject.layer = interactionLayer;

            Material worldMaterial = AssetDatabase.LoadAssetAtPath<Material>(BlockiverseProject.ChunkAtlasMaterialPath);
            VoxelWorldRenderer renderer = EnsureComponent<VoxelWorldRenderer>(worldObject);
            PerformanceStatsOverlay performanceOverlay = EnsureComponent<PerformanceStatsOverlay>(worldObject);
            CreativeInteractionController controller = EnsureComponent<CreativeInteractionController>(worldObject);
            CreativeWorldManager manager = EnsureComponent<CreativeWorldManager>(worldObject);
            // The presentation half of the world root. CreativeWorldManager finds it by interface,
            // so it must exist on the same object; on a dedicated server this component's whole
            // assembly is excluded and the manager simply resolves null (ADR 0007).
            BlockiverseWorldPresentation presentation = EnsureComponent<BlockiverseWorldPresentation>(worldObject);
            CreativeHotbar hotbar = FindBootSceneHotbar(scene);
            performanceOverlay.Configure(renderer);
            manager.InitializeDefaultWorldOnAwake = true;
            presentation.Configure(worldMaterial, interactionLayer, controller, hotbar);
            presentation.ConfigureBlockTextureAtlases(BlockTextureSetIds.MenuOptions, LoadBlockTextureSetAtlases());

            BlockiverseCreativeInputBridge staleWorldBridge = worldObject.GetComponent<BlockiverseCreativeInputBridge>();

            if (staleWorldBridge != null)
                UnityEngine.Object.DestroyImmediate(staleWorldBridge);

            EnsureCreativeInputBridge(scene, controller);

            EditorUtility.SetDirty(worldObject);
            EditorUtility.SetDirty(renderer);
            EditorUtility.SetDirty(performanceOverlay);
            EditorUtility.SetDirty(controller);
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(presentation);
        }

        static CreativeHotbar FindBootSceneHotbar(Scene scene)
        {
            GameObject rig = FindRootGameObject(scene, BlockiverseProject.XrRigRootName);
            Transform hotbarTransform = rig != null ? rig.transform.Find("Camera Offset/" + BlockMenuName) : null;
            return hotbarTransform != null ? hotbarTransform.GetComponent<CreativeHotbar>() : null;
        }

        static void EnsureCreativeInputBridge(Scene scene, CreativeInteractionController controller)
        {
            GameObject rig = FindRootGameObject(scene, BlockiverseProject.XrRigRootName);

            if (rig == null)
                return;

            BlockiverseInputRig inputRig = rig.GetComponent<BlockiverseInputRig>();

            if (inputRig == null)
                return;

            XRRayInteractor interactionRay = FindInteractionRay(rig);
            BlockiverseCreativeInputBridge bridge = EnsureComponent<BlockiverseCreativeInputBridge>(rig);
            bridge.Configure(inputRig, interactionRay, controller);
            EnsureXrRigFeedback(rig, inputRig, controller);
            EditorUtility.SetDirty(bridge);
        }

        static void RemoveRootGameObject(Scene scene, string name)
        {
            GameObject existing = EnsureSingleRootGameObject(scene, name);

            if (existing != null)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(existing))
                {
                    PrefabUtility.UnpackPrefabInstance(existing, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                UnityEngine.Object.DestroyImmediate(existing);
            }
        }

        static GameObject EnsureSingleRootGameObject(Scene scene, string name)
        {
            GameObject retained = null;

            foreach (GameObject rootObject in scene.GetRootGameObjects())
            {
                if (rootObject.name != name)
                    continue;

                if (retained == null)
                {
                    retained = rootObject;
                    continue;
                }

                if (PrefabUtility.IsPartOfPrefabInstance(rootObject))
                {
                    PrefabUtility.UnpackPrefabInstance(rootObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                UnityEngine.Object.DestroyImmediate(rootObject);
            }

            return retained;
        }

        static GameObject FindRootGameObject(Scene scene, string name)
        {
            foreach (GameObject rootObject in scene.GetRootGameObjects())
            {
                if (rootObject.name == name)
                    return rootObject;
            }

            return null;
        }
    }
}
