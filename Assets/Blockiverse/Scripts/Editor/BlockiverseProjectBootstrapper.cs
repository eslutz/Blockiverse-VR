using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaAvatars;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using Oculus.Avatar2;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.GameObjects.Editor.Configuration;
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
using UnityEngine.UI;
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
using Unity.XR.CompositionLayers.Layers;
using Unity.XR.CompositionLayers.UIInteraction;
using Unity.XR.CoreUtils;

namespace Blockiverse.Editor
{
    public static partial class BlockiverseProjectBootstrapper
    {
        static readonly string[] RequiredFolders =
        {
            "Assets/Blockiverse/Art",
            BlockiverseProject.BrandingArtFolderPath,
            "Assets/Blockiverse/Audio",
            "Assets/Blockiverse/Materials",
            "Assets/Blockiverse/Prefabs",
            "Assets/Blockiverse/Prefabs/Networking",
            "Assets/Blockiverse/Scenes",
            "Assets/Blockiverse/Scripts",
            "Assets/Blockiverse/Settings",
            BlockiverseProject.InputActionReferencesFolderPath,
            "Assets/Blockiverse/Tests/EditMode",
            "Assets/Blockiverse/Tests/PlayMode"
        };

        static readonly string[] AndroidOpenXrFeatureIds =
        {
            "com.unity.openxr.feature.metaquest",
            "com.unity.openxr.feature.input.oculustouch",
            "com.unity.openxr.feature.input.metaquestplus",
            "com.unity.openxr.feature.input.metaquestpro",
            "com.unity.openxr.feature.compositionlayers",
            "com.meta.openxr.feature.metaxr",
            "com.meta.openxr.feature.foveation"
        };

        // The editor runs on the Standalone OpenXR settings. The Meta XR Simulator presents Touch
        // Pro/Plus controllers and the runtime binds whichever profile the app suggested bindings
        // for, so with only the legacy Oculus Touch profile enabled here Unity's controller actions
        // stay unbound in Play mode: the runtime tracks the controllers (visible through Meta XR
        // Operator) while the rig never moves. Enable the same controller profiles as Android so
        // simulator sessions exercise real controller input and poses.
        static readonly string[] StandaloneOpenXrControllerProfileIds =
        {
            "com.unity.openxr.feature.input.oculustouch",
            "com.unity.openxr.feature.input.metaquestplus",
            "com.unity.openxr.feature.input.metaquestpro",
        };

        // â”€â”€ Game menu panel names â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€â”€
        const string TitleMenuName = "Title Menu";
        const string PauseMenuName = "Pause Menu";
        const string DeathScreenName = "Death Screen";
        const string ConfirmDialogName = "Confirm Dialog";
        const string ErrorDialogName = "Error Dialog";
        const string NewWorldPanelName = "New World Panel";
        const string LoadWorldPanelName = "Load World Panel";
        const string SettingsPanelName = "Settings Panel";
        const string AudioSettingsPanelName = "Audio Settings Panel";
        const string ControlsPanelName = "Controls Panel";
        const string WorldDetailsPanelName = "World Details Panel";
        const string CreativeToolsPanelName = "Creative Tools Panel";
        const string StationPanelName = "Station Panel";
        const string LanMultiplayerPanelName = "LAN Multiplayer Panel";
        const string InventoryPanelName = "Inventory Panel";
        const string CraftingPanelName = "Crafting Panel";
        const string CatalogPanelName = "Catalog Panel";
        const string CratePanelName = "Crate Panel";
        const float GameMenuScale = 0.0013f;
const float GameMenuDistanceMeters = 0.95f;
        const float GameMenuVerticalOffsetMeters = -0.38f;
        const float GameMenuPitchDegrees = 10.0f;
        // All game menu panels share one world-space position; only one is visible at a time.
        static readonly Vector3 GameMenuLocalPosition = new(0.0f, 1.05f, GameMenuDistanceMeters);
        static readonly Vector2 ActionMenuSize = new(440.0f, 540.0f);
        static readonly Vector2 ConfirmDialogSize = new(440.0f, 320.0f);
        static readonly Vector2 ErrorDialogSize = new(440.0f, 320.0f);
        static readonly Vector2 NewWorldPanelSize = new(620.0f, 720.0f);
        static readonly Vector2 LoadWorldPanelSize = new(620.0f, 600.0f);
        static readonly Vector2 SettingsPanelSize = new(480.0f, 300.0f);
        static readonly Vector2 StationPanelSize = new(540.0f, 620.0f);
        // Taller than the pre-discovery panel: the four discovered-session slots sit under the
        // status text, and the panel must not clip them when every slot is filled.
        static readonly Vector2 LanMultiplayerPanelSize = new(620.0f, 680.0f);

        /// <summary>Discovered-session slots shown in the LAN panel (protocol headroom is 4 players).</summary>
        const int LanDiscoverySlotCount = 4;
        static readonly Vector2 InventoryPanelSize = new(480.0f, 600.0f);
        static readonly Vector2 CraftingPanelSize = new(480.0f, 600.0f);
        static readonly Vector2 CatalogPanelSize = new(560.0f, 600.0f);
        static readonly Vector2 CratePanelSize = new(480.0f, 500.0f);

        const string ComfortMenuName = "Comfort Settings Menu";
        const string BlockMenuName = "Block Menu";
        const string SurvivalHudName = "Survival HUD";
        const string ControllerMappingPopupName = "Controller Mapping Popup";
        const string ItemIconLibraryPath = "Assets/Blockiverse/Settings/BlockiverseItemIconLibrary.asset";
        const string StartupLoadingOverlayName = "Startup Loading Overlay";
const string MultiplayerSessionMenuName = "Multiplayer Session Menu";
        const string MenuCompositionSurfaceName = "Blockiverse Menu Composition Surface";
        const string MenuCompositionCanvasName = "Blockiverse Menu Canvas";
        const string MenuCompositionCursorName = "Composition Menu Cursor";
        const string XrVisualProjectionRigName = "Blockiverse XR Visual Projection Rig";
        const string BootEventSystemName = "Boot Event System";
        const string MultiplayerEventSystemName = "Multiplayer Event System";
        const string XrInteractionManagerName = "XR Interaction Manager";
        const string MultiplayerTestCameraName = "Multiplayer Test Camera";
        const string NetworkManagerRootName = "Blockiverse Network Manager";
        const string NetworkPlayerPrefabName = "Blockiverse Network Player";
        const string DefaultNetworkPrefabsPath = "Assets/DefaultNetworkPrefabs.asset";
        const string PointerLineName = "Ray Pointer Line";
        const string InteractionRayName = "Interaction Ray";
        const string TeleportRayName = "Teleport Ray";
        const string ControllerRayOriginName = "Ray Origin";
        const string LeftAimPoseName = "Left Aim Pose";
        const string RightAimPoseName = "Right Aim Pose";
        const string LeftRayOriginName = "Left Ray Origin";
        const string RightRayOriginName = "Right Ray Origin";
        const string TunnelingVignetteName = "Tunneling Vignette";
        const string TunnelingVignettePrefabPath = "Assets/Blockiverse/VR/TunnelingVignette/TunnelingVignette.prefab";
        const string StickDeadzoneProcessor = "stickDeadzone(min=0.2,max=0.95)";
        const string InteractionTestBlockName = "Interaction Test Block";
        const float JumpHeightMeters = 1.3f;
        const int CompositionLayerOrderHud = 5;
        const int CompositionLayerOrderMenu = 10;
        const int CompositionLayerOrderModal = 20;
        const float CompositionUiRenderScale = 2.0f;
        const float MenuPanelInset = 28.0f;
        static readonly Vector2 MenuCloseButtonSize = new(160.0f, 48.0f);
        // Grown from 860 to fit the sprint/crouch control-style checkboxes.
        static readonly Vector2 ComfortMenuSize = new(1040.0f, 980.0f);
        static readonly Vector2 ComfortMenuCompositionSize = ComfortMenuSize * GameMenuScale;
        // Sized for the catalog browser: category/page controls, search, and a 3Ã—4 pick grid.
        static readonly Vector2 BlockMenuSize = new(560.0f, 470.0f);
        const float SurvivalHudScale = 0.00105f;
        static readonly Vector2 SurvivalHudSize = new(560.0f, 180.0f);
        static readonly Vector2 ControllerMappingPopupSize = new(620.0f, 420.0f);
        static readonly Vector2 StartupLoadingOverlaySize = new(980.0f, 552.0f);
        static readonly Vector2 MultiplayerSessionMenuSize = new(560.0f, 380.0f);
        // --- Dark-glass theme palette -------------------------------------------------------
        // All panels share a deep charcoal-glass base with a single teal accent. Controls use
        // a lighter tinted surface with hover/pressed tints via Button.ColorBlock.
        static readonly Color PanelBaseColor       = new(0.06f, 0.07f, 0.09f, 0.99f);
        static readonly Color PanelHeaderColor     = new(0.09f, 0.11f, 0.14f, 1.00f);
        static readonly Color ControlNormalColor   = new(0.16f, 0.20f, 0.24f, 1.00f);
        static readonly Color ControlHighlightColor= new(0.26f, 0.34f, 0.40f, 1.00f);
        static readonly Color ControlPressedColor  = new(0.10f, 0.14f, 0.18f, 1.00f);
        static readonly Color ControlSelectedColor = new(0.20f, 0.29f, 0.36f, 1.00f);
        static readonly Color AccentColor          = new(0.18f, 0.75f, 0.56f, 1.00f);
        static readonly Color AccentHighlightColor = new(0.24f, 0.88f, 0.66f, 1.00f);
        static readonly Color TextPrimaryColor     = new(0.95f, 0.97f, 1.00f, 1.00f);
        static readonly Color TextDimColor         = new(0.65f, 0.70f, 0.75f, 1.00f);
        static readonly Color DividerColor         = new(0.22f, 0.28f, 0.34f, 0.80f);

        // Legacy per-panel aliases used by a few callers that haven't been refactored yet.
        static readonly Color ComfortMenuPanelColor    = PanelBaseColor;
        static readonly Color ComfortMenuControlColor  = ControlNormalColor;
        static readonly Color ComfortMenuAccentColor   = AccentColor;
        static readonly Color BlockMenuPanelColor      = new(0.05f, 0.09f, 0.13f, 0.96f);
        static readonly Color SurvivalHudPanelColor    = PanelBaseColor;
        static readonly Color SurvivalHudSectionColor  = PanelHeaderColor;
        static readonly Color SurvivalHudAccentColor   = AccentColor;
        static readonly Color StartupOverlayPanelColor = new(0.02f, 0.03f, 0.04f, 0.97f);
        static readonly Color MultiplayerMenuPanelColor= PanelBaseColor;
        static readonly Color MultiplayerMenuInputColor= ControlNormalColor;
        // --- end palette --------------------------------------------------------------------
        static readonly Color PointerLineColor = new(0.36f, 0.82f, 1.0f, 0.92f);
        static readonly Color TestBlockColor = new(0.22f, 0.56f, 0.43f, 1.0f);
        static readonly (BlockiverseAudioCue Cue, string AssetName)[] AudioCueAssets =
        {
            (BlockiverseAudioCue.BlockBreak, "block_break"),
            (BlockiverseAudioCue.BlockPlace, "block_place"),
            (BlockiverseAudioCue.UiSelect, "ui_select"),
            (BlockiverseAudioCue.UiConfirm, "ui_confirm"),
            (BlockiverseAudioCue.UiCancel, "ui_cancel"),
            (BlockiverseAudioCue.UiSetting, "ui_setting"),
            (BlockiverseAudioCue.UiPage, "ui_page"),
            (BlockiverseAudioCue.UiSlot, "ui_slot"),
            (BlockiverseAudioCue.UiSwap, "ui_swap"),
            (BlockiverseAudioCue.UiPin, "ui_pin"),
            (BlockiverseAudioCue.UiUnpin, "ui_unpin"),
            (BlockiverseAudioCue.InventoryOpen, "inventory_open"),
            (BlockiverseAudioCue.InventoryClose, "inventory_close"),
            (BlockiverseAudioCue.CraftSuccess, "craft_success"),
            (BlockiverseAudioCue.CraftFail, "craft_fail"),
            (BlockiverseAudioCue.ToolHitSoft, "tool_hit_soft_01"),
            (BlockiverseAudioCue.ToolHitStone, "tool_hit_stone_01"),
            (BlockiverseAudioCue.ToolWrong, "tool_wrong"),
            (BlockiverseAudioCue.PickupItem, "pickup_item"),
            (BlockiverseAudioCue.PlayerHurt, "player_hurt"),
            (BlockiverseAudioCue.LowHealth, "low_health"),
            (BlockiverseAudioCue.PlayerDeath, "player_death"),
            (BlockiverseAudioCue.ContainerOpen, "container_open"),
            (BlockiverseAudioCue.ContainerClose, "container_close"),
            (BlockiverseAudioCue.TorchIgnite, "torch_ignite"),
            (BlockiverseAudioCue.TorchLoop, "torch_loop"),
            (BlockiverseAudioCue.CampfireLoop, "campfire_loop"),
            (BlockiverseAudioCue.RainLightLoop, "rain_light_loop"),
            (BlockiverseAudioCue.RainHeavyLoop, "rain_heavy_loop"),
            (BlockiverseAudioCue.ThunderNear, "thunder_near"),
            (BlockiverseAudioCue.ThunderFar, "thunder_far"),
            (BlockiverseAudioCue.WindLoop, "wind_loop"),
            (BlockiverseAudioCue.SnowWindLoop, "snow_wind_loop"),
            (BlockiverseAudioCue.CaveAmbienceLoop, "cave_ambience_loop"),
            (BlockiverseAudioCue.DayAmbienceLoop, "day_ambience_loop"),
            (BlockiverseAudioCue.NightAmbienceLoop, "night_ambience_loop"),
            (BlockiverseAudioCue.MultiplayerJoin, "multiplayer_join"),
            (BlockiverseAudioCue.MultiplayerLeave, "multiplayer_leave"),
            (BlockiverseAudioCue.Eat, "eat"),
            (BlockiverseAudioCue.Drink, "drink"),
            (BlockiverseAudioCue.Bandage, "bandage"),
            (BlockiverseAudioCue.WaterScoop, "water_scoop"),
            (BlockiverseAudioCue.WaterSplash, "water_splash"),
            (BlockiverseAudioCue.SubmergedLoop, "submerged_loop"),
            (BlockiverseAudioCue.EmberflowLoop, "emberflow_loop"),
            (BlockiverseAudioCue.MoltenShore, "emberflow_loop"),
            (BlockiverseAudioCue.WaterfallLoop, "waterfall_loop"),
            (BlockiverseAudioCue.EmberfallLoop, "emberfall_loop"),
            (BlockiverseAudioCue.Quench, "quench"),
            (BlockiverseAudioCue.Landing, "landing"),
        };

        // Per-material break/place clips (ruleset Â§13). The generic block_break /
        // block_place cues above remain the fallback for an unmapped block.
        static readonly (BlockiverseMaterialFamily Family, string BreakAsset, string PlaceAsset)[] MaterialAudioAssets =
        {
            (BlockiverseMaterialFamily.Soil,       "block_break_soil",       "block_place_soil"),
            (BlockiverseMaterialFamily.Stone,      "block_break_stone",      "block_place_stone"),
            (BlockiverseMaterialFamily.GravelSand, "block_break_gravelsand", "block_place_gravelsand"),
            (BlockiverseMaterialFamily.Wood,       "block_break_wood",       "block_place_wood"),
            (BlockiverseMaterialFamily.Leaf,       "block_break_leaf",       "block_place_leaf"),
            (BlockiverseMaterialFamily.Glass,      "block_break_glass",      "block_place_glass"),
            (BlockiverseMaterialFamily.Crystal,    "block_break_crystal",    "block_place_crystal"),
            (BlockiverseMaterialFamily.OreMetal,   "block_break_oremetal",   "block_place_oremetal"),
            (BlockiverseMaterialFamily.Snow,       "block_break_snow",       "block_place_snow"),
        };

        // Per-surface footstep variants (ruleset Â§5). Four takes per surface so a
        // walk cycle does not repeat within earshot.
        static readonly (BlockiverseSurfaceFamily Surface, string Prefix)[] FootstepSurfaceAssets =
        {
            (BlockiverseSurfaceFamily.Soil, "footstep_soil"),
            (BlockiverseSurfaceFamily.Stone, "footstep_stone"),
            (BlockiverseSurfaceFamily.GravelSand, "footstep_gravelsand"),
            (BlockiverseSurfaceFamily.Wood, "footstep_wood"),
            (BlockiverseSurfaceFamily.Leaf, "footstep_leaf"),
            (BlockiverseSurfaceFamily.Snow, "footstep_snow"),
            (BlockiverseSurfaceFamily.Water, "footstep_water"),
            (BlockiverseSurfaceFamily.PackedEarth, "footstep_earth"),
            (BlockiverseSurfaceFamily.Sand, "footstep_sand"),
            (BlockiverseSurfaceFamily.Glass, "footstep_glass"),
            (BlockiverseSurfaceFamily.Metal, "footstep_metal"),
        };

        const int FootstepVariantsPerSurface = 4;

        [MenuItem("Blockiverse/Bootstrap Unity Quest Project")]
        public static void Run()
        {
            EnsureFolders();
            EnsureTmpEssentialResources();
            ConfigureEditorSerialization();
            ConfigureAndroidPlayer();
            ConfigureAppBranding();
            ConfigureCompositionLayerSplash();
            ConfigureMetaProjectSettings();
            ConfigureAndroidManifest();
            ConfigureMetaRuntimeSettings();
            ConfigureUniversalRenderPipeline();
            ConfigureOpenXrForAndroid();
            EnsureInteractionLayer();
            EnsureXrVisualProjectionLayer();
            EnsureCompositionUiLayer();
            EnsureFluidLayer();
            EnsureMirrorAvatarLayer();
            // MUST precede the matrix configuration: that call clears this layer's row, and a
            // layer that does not exist yet cannot be verified.
            EnsurePassableLayer();
            ConfigureFluidLayerCollisionMatrix();
            EnsureInteractionMaterials();
            EnsureInputActions();
            EnsureXrRigPrefab();
            EnsureNetworkFoundationAssets();
            EnsureBootScene();
            EnsureXrVisualProjectionLayer();
            EnsureCompositionUiLayer();
            EnsureFluidLayer();
            EnsureMirrorAvatarLayer();
            EnsurePassableLayer();
            ConfigureScriptingDefineSymbols();

            AssetDatabase.SaveAssets();
            
            // Defer Refresh to allow XR subsystems and other async Editor processes to settle.
            // This helps avoid the "StopSubsystems without an initialized manager" warning.
            EditorApplication.delayCall += () =>
            {
                AssetDatabase.Refresh();
                BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap, "Blockiverse Unity/Quest bootstrap complete.");
            };
        }

        [MenuItem("Blockiverse/Bootstrap M5 Network Foundation")]
        public static void EnsureNetworkFoundationAssets()
        {
            EnsureFolders();
            DisableNetcodeDefaultNetworkPrefabs();
            GameObject playerPrefab = EnsureNetworkPlayerPrefab();
            GameObject networkManagerPrefab = EnsureNetworkManagerPrefab(playerPrefab);
            EnsureMultiplayerTestScene(networkManagerPrefab);
            EnsureBuildScenes();
            RemoveGeneratedDefaultNetworkPrefabs();

            AssetDatabase.SaveAssets();
            // AssetDatabase.Refresh(); // Redundant when called from Bootstrap() which has a deferred refresh.
        }

        [MenuItem("Blockiverse/Import TMP Essential Resources")]
        public static void ImportTmpEssentialResources()
        {
            EnsureTmpEssentialResources();
            AssetDatabase.SaveAssets();
            // AssetDatabase.Refresh(); // Redundant when called from Bootstrap() which has a deferred refresh.
        }

        static void DisableNetcodeDefaultNetworkPrefabs()
        {
            NetcodeForGameObjectsProjectSettings settings = NetcodeForGameObjectsProjectSettings.instance;
            settings.GenerateDefaultNetworkPrefabs = false;
            SaveNetcodeProjectSettings(settings);

            if (settings.GenerateDefaultNetworkPrefabs)
                throw new InvalidOperationException("Netcode default network prefab generation remained enabled after saving project settings.");
        }

        static void SaveNetcodeProjectSettings(NetcodeForGameObjectsProjectSettings settings)
        {
            MethodInfo saveSettings = typeof(NetcodeForGameObjectsProjectSettings).GetMethod(
                "SaveSettings",
                BindingFlags.Instance | BindingFlags.NonPublic);

            if (saveSettings == null)
            {
                throw new MissingMethodException(
                    typeof(NetcodeForGameObjectsProjectSettings).FullName,
                    "SaveSettings");
            }

            try
            {
                saveSettings.Invoke(settings, null);
            }
            catch (TargetInvocationException ex)
            {
                throw new InvalidOperationException(
                    "Failed to save Netcode project settings after disabling default network prefab generation.",
                    ex.InnerException ?? ex);
            }
        }

        static void EnsureFolders()
        {
            foreach (string folder in RequiredFolders)
                EnsureFolder(folder);
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;

            string parent = System.IO.Path.GetDirectoryName(folder)?.Replace('\\', '/');
            string name = System.IO.Path.GetFileName(folder);

            if (!string.IsNullOrEmpty(parent))
                EnsureFolder(parent);

            AssetDatabase.CreateFolder(parent, name);
        }

        static void ConfigureEditorSerialization()
        {
            EditorSettings.serializationMode = SerializationMode.ForceText;
            VersionControlSettings.mode = "Visible Meta Files";
        }

        static void ConfigureAndroidPlayer()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            AndroidApkValidation.ConfigureQuestDiagnostics();
            PlayerSettings.companyName = BlockiverseProject.CompanyName;
            PlayerSettings.productName = BlockiverseProject.ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BlockiverseProject.AndroidApplicationIdentifier);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Android, ApiCompatibilityLevel.NET_Standard_2_0);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)34;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.androidTVCompatibility = false;
            PlayerSettings.Android.preferredInstallLocation = AndroidPreferredInstallLocation.Auto;
            // Persist the Quest format in the project, including when the active build
            // profile resets its machine-local texture override on a target switch.
            PlayerSettings.Android.textureCompressionFormats = new[] { TextureCompressionFormat.ASTC };
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
#if UNITY_EDITOR_WIN
            // Explicit D3D11 support for Meta XR Simulator. Keep D3D12 available
            // for development machines that select it on the command line.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });
#endif
            SetActiveInputHandlerToInputSystemOnly();

#if UNITY_2023_2_OR_NEWER
            // Classic Activity rather than GameActivity: Unity 6's soft-keyboard handshake times
            // out on GameActivity ("Timeout while waiting for keyboard to become visible" with the
            // Quest IME opening candidates-only), so the system keyboard never surfaces for text
            // fields. Runtime code reaches the activity through UnityPlayer.currentActivity, which
            // is entry-point agnostic.
            PlayerSettings.Android.applicationEntry = AndroidApplicationEntry.Activity;
#endif
        }

        static void ConfigureAppBranding()
        {
            EnsureAndroidStringResources();

            Texture2D icon = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockiverseProject.AppIconPath);

            if (icon == null)
                throw new BuildFailedException($"App icon asset is missing: {BlockiverseProject.AppIconPath}");

            PlayerSettings.SetIcons(NamedBuildTarget.Android, new[] { icon }, IconKind.Application);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Application);
            // The adaptive icon is masked and can move independently of its background.
            // A flattened square in all three slots clips the mark and breaks themed icons.
            PlayerSettings.Android.iconSourceType = AndroidIconSourceType.VectorDrawable;
            PlayerSettings.Android.adaptiveIconVectorDrawableBackground = LoadLauncherLayer("background");
            PlayerSettings.Android.adaptiveIconVectorDrawableForeground = LoadLauncherLayer("foreground");
            PlayerSettings.Android.adaptiveIconVectorDrawableMonochrome = LoadLauncherLayer("monochrome");
        }

        static TextAsset LoadLauncherLayer(string layer)
        {
            string path = $"{BlockiverseProject.BrandingArtFolderPath}/blockiverse_launcher_{layer}.xml";
            TextAsset asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (asset == null)
                throw new BuildFailedException($"Missing Android adaptive icon layer: {path}");
            return asset;
        }

        static void EnsureAndroidStringResources()
        {
            string libraryManifestPath = BlockiverseProject.AndroidBrandingLibraryPath + "/AndroidManifest.xml";
            string libraryGradlePath = BlockiverseProject.AndroidBrandingLibraryPath + "/build.gradle";
            string valuesDirectory = BlockiverseProject.AndroidBrandingLibraryPath + "/res/values";

            Directory.CreateDirectory(BlockiverseProject.AndroidBrandingLibraryPath);
            Directory.CreateDirectory(valuesDirectory);
            File.WriteAllText(
                libraryManifestPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<manifest>\n" +
                "    <application />\n" +
                "</manifest>\n");
            File.WriteAllText(
                libraryGradlePath,
                "apply plugin: 'com.android.library'\n\n" +
                "dependencies {\n" +
                "    implementation fileTree(dir: 'bin', include: ['*.jar'])\n" +
                "    implementation fileTree(dir: 'libs', include: ['*.jar'])\n" +
                "}\n\n" +
                "android {\n" +
                "    namespace 'dev.ericslutz.blockiversevr.branding'\n" +
                "    compileSdk 34\n" +
                "    buildToolsVersion = '36.0.0'\n\n" +
                "    defaultConfig {\n" +
                "        minSdk 32\n" +
                "        targetSdk 34\n" +
                "    }\n\n" +
                "    lint {\n" +
                "        abortOnError false\n" +
                "    }\n\n" +
                "    sourceSets {\n" +
                "        main {\n" +
                "            manifest.srcFile 'AndroidManifest.xml'\n" +
                "            res.srcDirs = ['res']\n" +
                "            assets.srcDirs = ['assets']\n" +
                "            jniLibs.srcDirs = ['libs']\n" +
                "        }\n" +
                "    }\n" +
                "}\n");
            File.WriteAllText(
                BlockiverseProject.AndroidAppStringsPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<resources>\n" +
                $"    <string name=\"app_name\">{BlockiverseProject.DisplayName}</string>\n" +
                $"    <string name=\"game_view_content_description\">{BlockiverseProject.DisplayName}</string>\n" +
                "</resources>\n");
            AssetDatabase.ImportAsset(libraryManifestPath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(libraryGradlePath, ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(BlockiverseProject.AndroidAppStringsPath, ImportAssetOptions.ForceSynchronousImport);
        }

        static void ConfigureAndroidManifest()
        {
            global::OVRManifestPreprocessor.GenerateOrUpdateAndroidManifest(silentMode: true);
            EnsureAndroidPlayerActivity("Assets/Plugins/Android/AndroidManifest.xml");
        }

        static void EnsureAndroidPlayerActivity(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                throw new FileNotFoundException("Android manifest was not generated.", manifestPath);

            bool gameActivity =
                PlayerSettings.Android.applicationEntry == AndroidApplicationEntry.GameActivity;
            string activityName = gameActivity
                ? "com.unity3d.player.UnityPlayerGameActivity"
                : "com.unity3d.player.UnityPlayerActivity";

            // AppCompat themes only link when the GameActivity entry point pulls androidx.appcompat
            // into the Gradle project. A classic Activity build that keeps an AppCompat theme fails
            // resource linking, so the theme has to track the entry point too.
            string activityTheme = gameActivity
                ? "@style/Theme.AppCompat.DayNight.NoActionBar"
                : "@style/UnityThemeSelector";

            var manifest = new XmlDocument();
            manifest.Load(manifestPath);

            var namespaceManager = new XmlNamespaceManager(manifest.NameTable);
            namespaceManager.AddNamespace("android", "http://schemas.android.com/apk/res/android");

            // Match either entry point so switching applicationEntry does not break this pass.
            XmlNode activityNode =
                manifest.SelectSingleNode(
                    "/manifest/application/activity[@android:name='com.unity3d.player.UnityPlayerActivity']",
                    namespaceManager)
                ?? manifest.SelectSingleNode(
                    "/manifest/application/activity[@android:name='com.unity3d.player.UnityPlayerGameActivity']",
                    namespaceManager);

            if (activityNode == null)
                throw new InvalidOperationException("Android manifest is missing the Unity player activity.");

            SetAndroidAttribute(manifest, activityNode, "name", activityName);
            SetAndroidAttribute(manifest, activityNode, "theme", activityTheme);
            SetAndroidAttribute(manifest, activityNode, "label", "@string/app_name");

            // API references inside optional SDKs make Unity add voice permissions
            // during export. Party chat runs on Quest OS, outside this application.
            // Unity Behavior brings in App UI. Its Gradle hook adds VIBRATE
            // unless this permission already has a manifest entry. Controller
            // feedback uses OpenXR and needs no phone vibration capability.
            foreach (string permission in new[] { "RECORD_AUDIO", "MODIFY_AUDIO_SETTINGS", "BLUETOOTH", "VIBRATE" })
                ExcludeAndroidCapability(manifest, namespaceManager, "uses-permission", "android.permission." + permission);
            ExcludeAndroidCapability(manifest, namespaceManager, "uses-feature", "android.hardware.microphone");

            manifest.Save(manifestPath);
            AssetDatabase.ImportAsset(manifestPath, ImportAssetOptions.ForceSynchronousImport);
        }

        static void ExcludeAndroidCapability(XmlDocument manifest, XmlNamespaceManager namespaces, string tag, string name)
        {
            var node = manifest.SelectSingleNode($"/manifest/{tag}[@android:name='{name}']", namespaces) as XmlElement;
            if (node == null)
            {
                node = manifest.CreateElement(tag);
                SetAndroidAttribute(manifest, node, "name", name);
                manifest.DocumentElement.AppendChild(node);
            }
            node.SetAttribute("node", "http://schemas.android.com/tools", "remove");
        }

        // Defines this project owns, written to both build targets so the two lists cannot drift
        // apart depending on which target happened to be active when the editor last ran.
        //
        // Packages can adjust their own defines when the active target changes.
        // Keep those choices intact. Only the project-owned symbols below are
        // required on both targets.
        static readonly string[] BlockiverseScriptingDefineSymbols =
        {
            "OVR_DISABLE_HAND_PINCH_BUTTON_MAPPING",
            "USE_INPUT_SYSTEM_POSE_CONTROL",
            "USE_STICK_CONTROL_THUMBSTICKS",
        };

        static void ConfigureScriptingDefineSymbols()
        {
            ApplyScriptingDefineSymbols(NamedBuildTarget.Android);
            ApplyScriptingDefineSymbols(NamedBuildTarget.Standalone);
        }

        static void ApplyScriptingDefineSymbols(NamedBuildTarget buildTarget)
        {
            PlayerSettings.GetScriptingDefineSymbols(buildTarget, out string[] existing);
            var symbols = new List<string>(BlockiverseScriptingDefineSymbols);

            // Keep anything a package added that is not ours to own, so this never fights a hook.
            foreach (string symbol in existing)
            {
                if (!string.IsNullOrWhiteSpace(symbol) && !symbols.Contains(symbol))
                    symbols.Add(symbol);
            }

            if (existing.Length == symbols.Count && symbols.SequenceEqual(existing))
                return;

            PlayerSettings.SetScriptingDefineSymbols(buildTarget, symbols.ToArray());
        }

        static void SetAndroidAttribute(
            XmlDocument manifest,
            XmlNode node,
            string attributeName,
            string value)
        {
            const string androidNamespace = "http://schemas.android.com/apk/res/android";
            XmlAttribute attribute = node.Attributes[attributeName, androidNamespace];

            if (attribute == null)
            {
                attribute = manifest.CreateAttribute("android", attributeName, androidNamespace);
                node.Attributes.Append(attribute);
            }

            attribute.Value = value;
        }

        static void ConfigureMetaProjectSettings()
        {
            global::OVRProjectConfig projectConfig = global::OVRProjectConfig.CachedProjectConfig;
            projectConfig.targetDeviceTypes.Clear();
            projectConfig.targetDeviceTypes.Add(global::OVRProjectConfig.DeviceType.Quest3);
            projectConfig.targetDeviceTypes.Add(global::OVRProjectConfig.DeviceType.Quest3S);
            // On unsupported editor platforms the plugin reports its minimum as a
            // fallback. A Linux CI build must retain the target generated on Windows.
            projectConfig.targetHorizonOsSdkVersion = System.Math.Max(
                projectConfig.targetHorizonOsSdkVersion, global::OVRProjectConfig.currentSdkVersion);
            projectConfig.handTrackingSupport = global::OVRProjectConfig.HandTrackingSupport.ControllersOnly;
            projectConfig.anchorSupport = global::OVRProjectConfig.AnchorSupport.Disabled;
            projectConfig.sharedAnchorSupport = global::OVRProjectConfig.FeatureSupport.None;
            projectConfig.bodyTrackingSupport = global::OVRProjectConfig.FeatureSupport.None;
            projectConfig.faceTrackingSupport = global::OVRProjectConfig.FeatureSupport.None;
            projectConfig.eyeTrackingSupport = global::OVRProjectConfig.FeatureSupport.None;
            projectConfig.colocationSessionSupport = global::OVRProjectConfig.FeatureSupport.None;
            projectConfig.sceneSupport = global::OVRProjectConfig.FeatureSupport.None;
            projectConfig.requiresSystemKeyboard = true;
            global::OVRProjectConfig.CommitProjectConfig(projectConfig);
        }

        static void ConfigureMetaRuntimeSettings()
        {
            var runtimeSettings = AssetDatabase.LoadAssetAtPath<ScriptableObject>(
                "Assets/Resources/OculusRuntimeSettings.asset");

            if (runtimeSettings == null)
                return;

            var serializedSettings = new SerializedObject(runtimeSettings);
            SetBoolIfPresent(serializedSettings, "requestsVisualFaceTracking", false);
            SetBoolIfPresent(serializedSettings, "requestsAudioFaceTracking", false);
            SetBoolIfPresent(serializedSettings, "enableFaceTrackingVisemesOutput", false);
            serializedSettings.ApplyModifiedProperties();
            EditorUtility.SetDirty(runtimeSettings);
        }

        static void SetBoolIfPresent(SerializedObject serializedObject, string propertyName, bool value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);

            if (property != null)
                property.boolValue = value;
        }

        static void SetActiveInputHandlerToInputSystemOnly()
        {
            PlayerSettings playerSettings = Resources.FindObjectsOfTypeAll<PlayerSettings>().FirstOrDefault();

            if (playerSettings == null)
                return;

            var serializedSettings = new SerializedObject(playerSettings);
            SerializedProperty activeInputHandler = serializedSettings.FindProperty("activeInputHandler");

            if (activeInputHandler == null)
                return;

            activeInputHandler.intValue = 1;
            serializedSettings.ApplyModifiedProperties();
        }

        static void ConfigureUniversalRenderPipeline()
        {
            var pipelineAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
                BlockiverseProject.AndroidUrpAssetPath);

            if (pipelineAsset == null)
            {
                var rendererData = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(
                    BlockiverseProject.AndroidUrpRendererPath);

                if (rendererData == null)
                {
                    rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                    rendererData.name = "Blockiverse Android Universal Renderer";
                    AssetDatabase.CreateAsset(rendererData, BlockiverseProject.AndroidUrpRendererPath);
                }

                pipelineAsset = UniversalRenderPipelineAsset.Create(rendererData);
                pipelineAsset.name = "Blockiverse Android URP Asset";
                AssetDatabase.CreateAsset(pipelineAsset, BlockiverseProject.AndroidUrpAssetPath);
            }

            ConfigureQuestUrpShadowPolicy(pipelineAsset);
            ConfigureQuestRendererMode();
            GraphicsSettings.defaultRenderPipeline = pipelineAsset;
            QualitySettings.renderPipeline = pipelineAsset;
            EditorUtility.SetDirty(pipelineAsset);
        }

        // Shadow distance in metres. Voxel chunks are 16 blocks, so 30 m is roughly a two-chunk
        // radius â€” enough that shadows read as grounded without dragging distant terrain into the
        // shadow pass. Past ~48 m this shadow-casts most of the world and blows the draw budget.
        public const float QuestShadowDistanceMeters = 30f;

        // URP's per-object additional-light cap (engine maximum is 8). Four lets a player stand in
        // a lit room corner with several emitters visible while bounding per-fragment cost.
        public const int QuestAdditionalLightsPerObject = 4;

        // Pins the renderer to plain Forward. Meta measures the Forward/Forward+ crossover at around
        // five simultaneous lights; this game sits below that (emitters are capped and the player is
        // near a handful at most), and Forward keeps URP 17.7's Quest-only single-light unroll fast
        // path, which the clustered loop forfeits. Left unpinned this silently drifts on regenerate.
        static void ConfigureQuestRendererMode()
        {
            var rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(
                BlockiverseProject.AndroidUrpRendererPath);

            if (rendererData == null)
                return;

            var serializedRenderer = new SerializedObject(rendererData);
            SetSerializedInt(serializedRenderer, "m_RenderingMode", 0);
            SetSerializedInt(serializedRenderer, "m_IntermediateTextureMode", 0);
            serializedRenderer.ApplyModifiedPropertiesWithoutUndo();
            ConfigureWorldSpaceUiPass(rendererData);
            EditorUtility.SetDirty(rendererData);
        }

        // A world-space panel is about a metre from the eye. Primed water depth
        // can cut through the hotbar when the viewer is just above the surface.
        // Route the interaction layer's transparent queue through one native pass
        // on the eye camera. Terrain on this layer is opaque, and all fluids and
        // passable geometry stay on their own layers with normal depth testing.
        static void ConfigureWorldSpaceUiPass(UniversalRendererData renderer)
        {
            const string label = "Blockiverse World UI";
            var feature = renderer.rendererFeatures.OfType<RenderObjects>().FirstOrDefault(x => x != null && x.name == label);
            if (feature == null)
            {
                feature = ScriptableObject.CreateInstance<RenderObjects>();
                feature.name = label;
                AssetDatabase.AddObjectToAsset(feature, renderer);
                renderer.rendererFeatures.Add(feature);
            }

            // Match the URP inspector's subasset map so a later script reload
            // or a feature reorder can recover the correct local identifier.
            var saved = new SerializedObject(renderer);
            var map = saved.FindProperty("m_RendererFeatureMap");
            map.arraySize = renderer.rendererFeatures.Count;
            for (int i = 0; i < renderer.rendererFeatures.Count; i++)
            {
                var entry = renderer.rendererFeatures[i];
                if (entry != null && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(entry, out _, out long id))
                    map.GetArrayElementAtIndex(i).longValue = id;
            }
            saved.ApplyModifiedPropertiesWithoutUndo();
            feature.hideFlags |= HideFlags.HideInHierarchy;

            // Remove this layer from the standard transparent pass. Drawing the
            // same text twice makes thin strokes look heavy and costs extra fills.
            renderer.transparentLayerMask = renderer.transparentLayerMask.value & ~BlockiverseProject.InteractionLayerMask;
            feature.settings = new RenderObjects.RenderObjectsSettings
            {
                passTag = label,
                overrideMode = RenderObjects.RenderObjectsSettings.OverrideMaterialMode.None,
                Event = RenderPassEvent.AfterRenderingTransparents,
                filterSettings = new RenderObjects.FilterSettings
                {
                    LayerMask = BlockiverseProject.InteractionLayerMask,
                    RenderQueueType = RenderQueueType.Transparent
                },
                overrideDepthState = true,
                depthCompareFunction = CompareFunction.Always,
                enableWrite = false
            };
            feature.SetActive(true);
            feature.Create();
            EditorUtility.SetDirty(feature);
            renderer.SetDirty();
        }

        static void ConfigureQuestUrpShadowPolicy(UniversalRenderPipelineAsset pipelineAsset)
        {
            var serializedAsset = new SerializedObject(pipelineAsset);
            SetSerializedBool(serializedAsset, "m_RequireDepthTexture", false);
            SetSerializedBool(serializedAsset, "m_RequireOpaqueTexture", false);
            SetSerializedBool(serializedAsset, "m_SupportsHDR", false);
            // MSAA 4x is the Meta-recommended level for Quest (OVRPlugin.recommendedMSAALevel == 4);
            // MSAA is cheap on the tiled mobile GPU and improves VR edge clarity for the voxel art.
            SetSerializedInt(serializedAsset, "m_MSAA", 4);
            SetSerializedFloat(serializedAsset, "m_RenderScale", 1f);
            // Sun/moon shadows. One cascade over a short distance keeps the shadow pass to a
            // single extra draw of the chunks actually near the player.
            SetSerializedBool(serializedAsset, "m_MainLightShadowsSupported", true);
            SetSerializedInt(serializedAsset, "m_MainLightShadowmapResolution", 1024);
            SetSerializedFloat(serializedAsset, "m_ShadowDistance", QuestShadowDistanceMeters);
            SetSerializedInt(serializedAsset, "m_ShadowCascadeCount", 1);
            SetSerializedInt(serializedAsset, "m_ShadowCascades", 0);

            // Placed emitters (glowwick, lumen lamp, campfire, spark flare) are punctual lights.
            // Per-pixel is required for them to read as point sources on voxel faces; the
            // per-object limit is what actually bounds fragment cost, so it stays small.
            SetSerializedInt(serializedAsset, "m_AdditionalLightsRenderingMode", 1);
            SetSerializedInt(serializedAsset, "m_AdditionalLightsPerObjectLimit", QuestAdditionalLightsPerObject);
            SetSerializedBool(serializedAsset, "m_AdditionalLightShadowsSupported", true);
            SetSerializedInt(serializedAsset, "m_AdditionalLightsShadowmapResolution", 1024);

            // Hard shadows only. Unity warns that soft shadows cost significantly on tile-based
            // mobile/untethered XR GPUs, and Meta's mobile-VR guidance is "Hard Shadows Only or
            // Disable Shadows". Hard edges also suit a hard-edged voxel world.
            SetSerializedBool(serializedAsset, "m_SoftShadowsSupported", false);
            SetSerializedInt(serializedAsset, "m_SoftShadowQuality", 1);

            // Nothing in the project sets Light.cookie or uses reflection probes, so these only
            // reserved atlas memory and extra shader variants.
            SetSerializedBool(serializedAsset, "m_SupportsLightCookies", false);
            SetSerializedBool(serializedAsset, "m_ReflectionProbeAtlas", false);

            // Shadow bias lives on the pipeline asset, not the light: URP only reads a Light's own
            // bias when UniversalAdditionalLightData.usePipelineSettings is false, and it defaults
            // true. Axis-aligned voxel faces are the worst case for acne, and URP hard-codes normal
            // bias to ZERO for point lights, so the depth bias has to carry the emitters too.
            SetSerializedFloat(serializedAsset, "m_ShadowDepthBias", 1.4f);
            SetSerializedFloat(serializedAsset, "m_ShadowNormalBias", 0.6f);

            SetSerializedBool(serializedAsset, "m_UseAdaptivePerformance", true);
            serializedAsset.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetSerializedBool(SerializedObject serializedObject, string propertyName, bool value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                property.boolValue = value;
        }

        static void SetSerializedInt(SerializedObject serializedObject, string propertyName, int value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                property.intValue = value;
        }

        static void SetSerializedFloat(SerializedObject serializedObject, string propertyName, float value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                property.floatValue = value;
        }

        static void ConfigureOpenXrForAndroid()
        {
            XRGeneralSettings androidSettings = EnsureXrGeneralSettings(BuildTargetGroup.Android);

            if (androidSettings?.Manager == null)
                throw new InvalidOperationException("Unable to create Android XR manager settings.");

            bool changed = false;
            if (XRPackageMetadataStore.AssignLoader(
                    androidSettings.Manager,
                    "UnityEngine.XR.OpenXR.OpenXRLoader",
                    BuildTargetGroup.Android))
            {
                changed = true;
            }

            if (androidSettings.Manager.automaticLoading != true)
            {
                androidSettings.Manager.automaticLoading = true;
                changed = true;
            }

            if (androidSettings.Manager.automaticRunning != false)
            {
                androidSettings.Manager.automaticRunning = false;
                changed = true;
            }

            if (changed)
            {
                EditorUtility.SetDirty(androidSettings.Manager);
            }

            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);

            OpenXRSettings openXrSettings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            if (openXrSettings != null)
            {
                if (openXrSettings.renderMode != OpenXRSettings.RenderMode.SinglePassInstanced ||
                    openXrSettings.depthSubmissionMode != OpenXRSettings.DepthSubmissionMode.None ||
                    openXrSettings.latencyOptimization != OpenXRSettings.LatencyOptimization.PrioritizeInputPolling)
                {
                    openXrSettings.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
                    openXrSettings.depthSubmissionMode = OpenXRSettings.DepthSubmissionMode.None;
                    openXrSettings.latencyOptimization = OpenXRSettings.LatencyOptimization.PrioritizeInputPolling;
                    EditorUtility.SetDirty(openXrSettings);
                }
            }

            foreach (string featureId in AndroidOpenXrFeatureIds)
            {
UnityEngine.XR.OpenXR.Features.OpenXRFeature feature =
                    FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android, featureId);

                if (feature == null)
                {
                    BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, $"OpenXR feature was not found for Android: {featureId}");
                    continue;
                }

                feature.enabled = true;
                EditorUtility.SetDirty(feature);
            }

            UnityEngine.XR.OpenXR.Features.OpenXRFeature metaQuestFeature =
                FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Android, "com.unity.openxr.feature.metaquest");
            if (metaQuestFeature != null)
            {
                var serializedFeature = new SerializedObject(metaQuestFeature);
                SerializedProperty keyboardProperty = serializedFeature.FindProperty("enableSystemKeyboard");
                if (keyboardProperty != null)
                    keyboardProperty.boolValue = true;
                else
                    BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, "Meta Quest OpenXR feature does not expose enableSystemKeyboard.");
                serializedFeature.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(metaQuestFeature);
            }
            else
            {
                BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, "Meta Quest OpenXR feature was not found; system keyboard support could not be enabled.");
            }

            EditorUtility.SetDirty(openXrSettings);

            ConfigureStandaloneOpenXrControllerProfiles();
        }

        static void ConfigureStandaloneOpenXrControllerProfiles()
        {
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);

            foreach (string featureId in StandaloneOpenXrControllerProfileIds)
            {
                UnityEngine.XR.OpenXR.Features.OpenXRFeature feature =
                    FeatureHelpers.GetFeatureWithIdForBuildTarget(BuildTargetGroup.Standalone, featureId);

                if (feature == null)
                {
                    BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, $"OpenXR feature was not found for Standalone: {featureId}");
                    continue;
                }

                if (feature.enabled)
                    continue;

                feature.enabled = true;
                EditorUtility.SetDirty(feature);
            }

            OpenXRSettings standaloneSettings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Standalone);
            if (standaloneSettings != null)
                EditorUtility.SetDirty(standaloneSettings);
        }

        static void ConfigureCompositionLayerSplash()
        {
            PlayerSettings.SplashScreen.show = true;
            PlayerSettings.SplashScreen.showUnityLogo = true;
            Texture2D launchArtwork = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockiverseProject.LaunchArtworkPath);
            PlayerSettings.virtualRealitySplashScreen = launchArtwork;

            CompositionLayersRuntimeSettings settings = CompositionLayersRuntimeSettings.Instance;
            var serializedSettings = new SerializedObject(settings);

            SetSerializedBool(serializedSettings, "m_EmulationInStandalone", false);
            SetSerializedBool(serializedSettings, "m_EnableSplashScreen", true);
            SetSerializedObject(serializedSettings, "m_SplashImage", launchArtwork);
            SetSerializedEnum(serializedSettings, "m_BackgroundType", (int)CompositionLayersRuntimeSettings.SplashBackgroundType.SolidColor);
            SetSerializedColor(serializedSettings, "m_BackgroundColor", new Color(0.02f, 0.03f, 0.04f, 1.0f));
            SetSerializedFloat(serializedSettings, "m_SplashDuration", 1.4f);
            SetSerializedFloat(serializedSettings, "m_FadeInDuration", 0.2f);
            SetSerializedFloat(serializedSettings, "m_FadeOutDuration", 0.25f);
            SetSerializedFloat(serializedSettings, "m_FollowSpeed", 2.0f);
            SetSerializedFloat(serializedSettings, "m_FollowDistance", 2.0f);
            SetSerializedBool(serializedSettings, "m_LockToHorizon", true);
            SetSerializedEnum(serializedSettings, "m_LayerType", (int)CompositionLayersRuntimeSettings.Layer.Quad);
            serializedSettings.ApplyModifiedPropertiesWithoutUndo();

            settings.QuadLayerData.Size = new Vector2(1.6f, 0.9f);
            settings.QuadLayerData.ApplyTransformScale = true;
            EditorUtility.SetDirty(settings);
        }

        static void SetSerializedEnum(SerializedObject serializedObject, string propertyName, int value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                property.enumValueIndex = value;
        }

        static void SetSerializedColor(SerializedObject serializedObject, string propertyName, Color value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                property.colorValue = value;
        }

        static void SetSerializedObject(SerializedObject serializedObject, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty property = serializedObject.FindProperty(propertyName);
            if (property != null)
                property.objectReferenceValue = value;
        }

        static void EnsureTmpEssentialResources()
        {
            const string projectSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";

            if (File.Exists(projectSettingsPath))
                return;

            string packageFullPath = Path.GetFullPath("Packages/com.unity.ugui");

            if (!Directory.Exists(packageFullPath))
            {
                // Fall back to the cached package location.
                string[] candidates = Directory.GetDirectories(
                    Path.GetFullPath("Library/PackageCache"),
                    "com.unity.ugui*",
                    SearchOption.TopDirectoryOnly);

                if (candidates.Length > 0)
                    packageFullPath = candidates[0];
            }

            string resourcePackage = Path.Combine(packageFullPath, "Package Resources", "TMP Essential Resources.unitypackage");

            if (!File.Exists(resourcePackage))
            {
                BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, $"TMP Essential Resources package not found at '{resourcePackage}'; TMP labels will use the default fallback font.");
                return;
            }

            // Silent import (false = no dialog). This copies fonts, settings and shaders into
            // Assets/TextMesh Pro/ and makes TMP_Settings.defaultFontAsset available.
            UnityEditor.AssetPackage.Package.Import(resourcePackage, false);
            // AssetDatabase.Refresh();
            BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap, "Imported TMP Essential Resources.");
        }

        // Migration helper: drop a stale binding (e.g. the old A-button Height Reset that is now Jump) so a
        // regenerated asset does not double-bind the control. No-op when the action/binding is already gone.
        static void RemoveActionBinding(InputActionMap map, string actionName, string bindingPath)
        {
            InputAction action = map.FindAction(actionName, throwIfNotFound: false);

            if (action == null)
                return;

            for (int index = action.bindings.Count - 1; index >= 0; index--)
            {
                if (action.bindings[index].path == bindingPath)
                    action.ChangeBinding(index).Erase();
            }
        }

        static void RemoveActionBindingsContaining(InputActionMap map, string actionName, params string[] pathSubstrings)
        {
            InputAction action = map?.FindAction(actionName, throwIfNotFound: false);

            if (action == null)
                return;

            for (int index = action.bindings.Count - 1; index >= 0; index--)
            {
                string path = action.bindings[index].path ?? string.Empty;

                if (pathSubstrings.Any(path.Contains))
                    action.ChangeBinding(index).Erase();
            }
        }

        static void RemoveBindingPath(InputActionAsset asset, string bindingPath)
        {
            foreach (InputActionMap map in asset.actionMaps)
            {
                foreach (InputAction action in map.actions)
                {
                    for (int index = action.bindings.Count - 1; index >= 0; index--)
                    {
                        if (action.bindings[index].path == bindingPath)
                            action.ChangeBinding(index).Erase();
                    }
                }
            }
        }

        static int EnsureInteractionLayer()
        {
            return EnsureUnityLayer(BlockiverseProject.InteractionLayerName);
        }

        static int EnsureCompositionUiLayer()
        {
            return EnsureUnityLayer(BlockiverseProject.CompositionUiLayerName, BlockiverseProject.CompositionUiLayerIndex);
        }

        static int EnsureXrVisualProjectionLayer()
        {
            return EnsureUnityLayer(BlockiverseProject.XrVisualProjectionLayerName, BlockiverseProject.XrVisualProjectionLayerIndex);
        }

        static int EnsureFluidLayer()
        {
            return EnsureUnityLayer(BlockiverseProject.FluidLayerName, BlockiverseProject.FluidLayerIndex);
        }

        static int EnsureMirrorAvatarLayer()
        {
            return EnsureUnityLayer(BlockiverseProject.MirrorAvatarLayerName, BlockiverseProject.MirrorAvatarLayerIndex);
        }

        static int EnsurePassableLayer()
        {
            return EnsureUnityLayer(BlockiverseProject.PassableLayerName, BlockiverseProject.PassableLayerIndex);
        }

        // Clears the fluid layer's row in the physics collision matrix so the player's
        // CharacterController sweeps straight through water. The fluid MeshCollider also sets
        // excludeLayers = ~0, but that is contact-pair filtering on the collider; the matrix is the
        // documented, deterministic mechanism and does not depend on how PhysX treats a character
        // controller sweep against an excluded collider.
        static void ConfigureFluidLayerCollisionMatrix()
        {
            // Generalised to a SET of pass-through layers. Fluid was the first; passable vegetation
            // is the second, and both need identical treatment. Adding a second exempt layer while
            // the verification pass still assumed exactly one would have made every row fail the
            // `(mask | fluidBit) == uint.MaxValue` check and thrown mid-bootstrap.
            ConfigurePassThroughCollisionLayers(new[]
            {
                BlockiverseProject.FluidLayerIndex,
                BlockiverseProject.PassableLayerIndex,
            });
        }

        static void ConfigurePassThroughCollisionLayers(int[] passThroughLayers)
        {
            const string dynamicsManagerPath = "ProjectSettings/DynamicsManager.asset";
            UnityEngine.Object[] dynamicsAssets = AssetDatabase.LoadAllAssetsAtPath(dynamicsManagerPath);
            if (dynamicsAssets == null || dynamicsAssets.Length == 0)
                throw new InvalidOperationException("Unity DynamicsManager settings asset could not be loaded.");

            var dynamicsManager = new SerializedObject(dynamicsAssets[0]);
            dynamicsManager.UpdateIfRequiredOrScript();
            SerializedProperty collisionMatrix = dynamicsManager.FindProperty("m_LayerCollisionMatrix");
            if (collisionMatrix == null)
                throw new InvalidOperationException("DynamicsManager is missing m_LayerCollisionMatrix.");

            uint passThroughBits = 0u;
            foreach (int passThroughLayer in passThroughLayers)
            {
                if (passThroughLayer < 0 || passThroughLayer >= collisionMatrix.arraySize)
                {
                    throw new InvalidOperationException(
                        $"Pass-through layer index {passThroughLayer} is outside the physics collision matrix ({collisionMatrix.arraySize} rows).");
                }

                passThroughBits |= 1u << passThroughLayer;
            }

            // The matrix is symmetric, so the pair is only truly disabled when the fluid bit is
            // cleared from every other row as well as the fluid row itself.
            //
            // Rows MUST be read and written through longValue: the elements serialize as unsigned,
            // and SerializedProperty.intValue clamps negative writes to zero â€” writing 0xFFFFDFFF
            // as a signed int once zeroed the ENTIRE matrix, silently disabling every collision
            // pair in the game (caught in PR review; the landing tests were masked by gravity's
            // own grounding cast). The verification pass below makes any regression of this fail
            // the bootstrap loudly instead of shipping a no-collision world.
            bool changed = false;
            for (int layer = 0; layer < collisionMatrix.arraySize; layer++)
            {
                SerializedProperty row = collisionMatrix.GetArrayElementAtIndex(layer);
                uint mask = unchecked((uint)row.longValue);
                bool isPassThrough = (passThroughBits & (1u << layer)) != 0u;
                uint updated = isPassThrough ? 0u : mask & ~passThroughBits;

                if (mask == updated)
                    continue;

                row.longValue = updated;
                changed = true;
            }

            if (changed)
            {
                dynamicsManager.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(dynamicsManager.targetObject);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(dynamicsManagerPath, ImportAssetOptions.ForceUpdate);
            }

            // Verify what actually landed in the asset: every pass-through row must be empty, the
            // pass-through bits clear everywhere, and every OTHER bit of every other row untouched.
            // The all-ones half of this check is what catches the intValue-clamping regression
            // described above, so it must survive the generalisation.
            var verify = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(dynamicsManagerPath)[0]);
            SerializedProperty verifyMatrix = verify.FindProperty("m_LayerCollisionMatrix");
            for (int layer = 0; layer < verifyMatrix.arraySize; layer++)
            {
                uint mask = unchecked((uint)verifyMatrix.GetArrayElementAtIndex(layer).longValue);
                bool isPassThrough = (passThroughBits & (1u << layer)) != 0u;
                bool ok = isPassThrough
                    ? mask == 0u
                    : (mask & passThroughBits) == 0u && (mask | passThroughBits) == uint.MaxValue;

                if (!ok)
                {
                    throw new InvalidOperationException(
                        $"Pass-through collision-matrix write produced row {layer} = 0x{mask:X8}; expected " +
                        (isPassThrough
                            ? "0x00000000 (a pass-through layer collides with nothing)."
                            : $"0x{~passThroughBits:X8} (all other pairs preserved). Refusing to ship a broken matrix."));
                }
            }
        }

        static LayerMask GetInteractionLayerMask()
        {
            return (LayerMask)BlockiverseProject.InteractionLayerMask;
        }

        static int GetFluidLayerIndex()
        {
            int layer = LayerMask.NameToLayer(BlockiverseProject.FluidLayerName);
            return layer >= 0 ? layer : BlockiverseProject.FluidLayerIndex;
        }

        static LayerMask GetFluidLayerMask()
        {
            return (LayerMask)BlockiverseProject.FluidLayerMask;
        }

        static LayerMask GetVrUiRaycastLayerMask()
        {
            return (LayerMask)BlockiverseProject.VrUiRaycastLayerMask;
        }

        // Interaction ray only â€” adds the passable layer so vegetation can be aimed at and mined.
        // The teleport ray keeps GetVrUiRaycastLayerMask so its arc passes through grass to the
        // ground beneath. Both values are BAKED into the rig prefab, so widening the wrong one here
        // silently changes teleport behaviour on device.
        static LayerMask GetVoxelInteractionRaycastLayerMask()
        {
            return (LayerMask)BlockiverseProject.VoxelInteractionRaycastLayerMask;
        }

        static int GetInteractionLayerIndex()
        {
            int layer = LayerMask.NameToLayer(BlockiverseProject.InteractionLayerName);
            return layer >= 0 ? layer : BlockiverseProject.InteractionLayerIndex;
        }

        static int GetCompositionUiLayerIndex()
        {
            int layer = LayerMask.NameToLayer(BlockiverseProject.CompositionUiLayerName);
            return layer >= 0 ? layer : BlockiverseProject.CompositionUiLayerIndex;
        }

        static int GetXrVisualProjectionLayerIndex()
        {
            int layer = LayerMask.NameToLayer(BlockiverseProject.XrVisualProjectionLayerName);
            return layer >= 0 ? layer : BlockiverseProject.XrVisualProjectionLayerIndex;
        }

        static void AddControllerMap(InputActionAsset asset, string mapName, string controllerPath)
        {
            InputActionMap map = asset.AddActionMap(mapName);
            map.AddAction(BlockiverseInputActionNames.Position, InputActionType.PassThrough, $"{controllerPath}/devicePosition", expectedControlLayout: "Vector3");
            map.AddAction(BlockiverseInputActionNames.Rotation, InputActionType.PassThrough, $"{controllerPath}/deviceRotation", expectedControlLayout: "Quaternion");
            map.AddAction(BlockiverseInputActionNames.IsTracked, InputActionType.Button, $"{controllerPath}/isTracked");
            map.AddAction(BlockiverseInputActionNames.TrackingState, InputActionType.PassThrough, $"{controllerPath}/trackingState", expectedControlLayout: "Integer");
            map.AddAction(BlockiverseInputActionNames.Select, InputActionType.Button, $"{controllerPath}/triggerPressed");
            map.AddAction(BlockiverseInputActionNames.Activate, InputActionType.Button, $"{controllerPath}/gripPressed");
            map.AddAction(BlockiverseInputActionNames.PrimaryButton, InputActionType.Button, $"{controllerPath}/primaryButton");
            map.AddAction(BlockiverseInputActionNames.SecondaryButton, InputActionType.Button, $"{controllerPath}/secondaryButton");

            map.AddAction(BlockiverseInputActionNames.UiPress, InputActionType.Button, $"{controllerPath}/triggerPressed");
            map.AddAction(BlockiverseInputActionNames.UiScroll, InputActionType.PassThrough, $"{controllerPath}/thumbstick", expectedControlLayout: "Vector2");
            map.AddAction(BlockiverseInputActionNames.HapticDevice, InputActionType.PassThrough, $"{controllerPath}/*");
            InputAction move = map.AddAction(BlockiverseInputActionNames.Move, InputActionType.PassThrough, expectedControlLayout: "Vector2");
            move.AddBinding($"{controllerPath}/thumbstick", processors: StickDeadzoneProcessor);
            InputAction turn = map.AddAction(BlockiverseInputActionNames.Turn, InputActionType.PassThrough, expectedControlLayout: "Vector2");
            turn.AddBinding($"{controllerPath}/thumbstick", processors: StickDeadzoneProcessor);
            map.AddAction(BlockiverseInputActionNames.Sprint, InputActionType.Button, $"{controllerPath}/thumbstickClicked");
            map.AddAction(BlockiverseInputActionNames.Crouch, InputActionType.Button, $"{controllerPath}/secondaryButton");
            map.AddAction(BlockiverseInputActionNames.BlockEditingToggle, InputActionType.Button, $"{controllerPath}/thumbstickClicked");
            AddThumbstickYComposite(map.AddAction(BlockiverseInputActionNames.TeleportMode, InputActionType.Button), controllerPath);
            AddThumbstickYComposite(map.AddAction(BlockiverseInputActionNames.TeleportSelect, InputActionType.Button), controllerPath);
        }

        static void AddGameplayMap(InputActionAsset asset)
        {
            InputActionMap map = asset.AddActionMap(BlockiverseInputActionNames.GameplayMap);
            map.AddAction(BlockiverseInputActionNames.Menu, InputActionType.Button, "<XRController>{LeftHand}/menuButton");
        }

        static XRGeneralSettings EnsureXrGeneralSettings(BuildTargetGroup targetGroup)
        {
            Type settingsType = typeof(XRGeneralSettingsPerBuildTarget);
            MethodInfo getOrCreate = settingsType.GetMethod(
                "GetOrCreate",
                BindingFlags.Static | BindingFlags.NonPublic);

            if (getOrCreate?.Invoke(null, null) is not XRGeneralSettingsPerBuildTarget settingsStore)
                throw new InvalidOperationException("Unable to create XR settings store.");

            if (!settingsStore.HasSettingsForBuildTarget(targetGroup))
                settingsStore.CreateDefaultSettingsForBuildTarget(targetGroup);

            if (!settingsStore.HasManagerSettingsForBuildTarget(targetGroup))
                settingsStore.CreateDefaultManagerSettingsForBuildTarget(targetGroup);

            EditorUtility.SetDirty(settingsStore);
            return settingsStore.SettingsForBuildTarget(targetGroup);
        }

    }
}
