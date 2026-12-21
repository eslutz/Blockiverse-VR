using Blockiverse.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Blockiverse.Editor
{
    // UI Toolkit scene infrastructure (ADR 0010): folders, the PanelSettings asset,
    // XRUIToolkitManager and PanelInputConfiguration, the stylesheet loader and the panel-geometry
    // constants. EnsureUiToolkitMenus (the menus partial) calls into it, and that runs from Run()
    // via EnsureBootScene.
    public static partial class BlockiverseProjectBootstrapper
    {
        public const string UiToolkitFolderPath = "Assets/Blockiverse/UI";
        public const string UiToolkitDocumentsFolderPath = UiToolkitFolderPath + "/Documents";
        public const string UiToolkitStylesFolderPath = UiToolkitFolderPath + "/Styles";
        public const string UiToolkitSettingsFolderPath = UiToolkitFolderPath + "/Settings";

        public const string MenuPanelSettingsPath =
            UiToolkitSettingsFolderPath + "/MenuWorldSpacePanelSettings.asset";
        public const string RuntimeThemePath =
            UiToolkitStylesFolderPath + "/BlockiverseRuntimeTheme.tss";
        public const string TokensStyleSheetPath = UiToolkitStylesFolderPath + "/Tokens.uss";
        public const string BaseStyleSheetPath = UiToolkitStylesFolderPath + "/Base.uss";

        public const string UiToolkitManagerName = "XR UI Toolkit Manager";
        public const string PanelInputConfigurationName = "Panel Input Configuration";

        // Physical size is derived, not authored: metres = worldSpaceSize / pixelsPerUnit * scale.
        // A 1000 px wide screen at 100 ppu and 0.1 scale is 1.00 m wide. Do NOT carry the uGUI
        // Canvas scale constant (0.0013) across; it describes a different unit system and
        // reproducing it here produces a panel of the wrong physical size that looks plausible in
        // the editor.
        public const float UiToolkitPixelsPerUnit = 100f;
        public const float UiToolkitPanelScale = 0.1f;

        // 0.01 local units — one millimetre at the 0.1 panel scale. Every generated menu panel's
        // box collider uses this (EnsureUiToolkitScreenPanel in the menus partial). The XRI sample
        // ships a zero-depth collider, but its collider backs a poke filter rather than a ray, and
        // a degenerate PhysX box is an unnecessary risk — if zero depth works, a millimetre works
        // too.
        const float UiToolkitPanelColliderDepth = 0.01f;

        // Quest is memory-constrained and this project's UI iconography is small. 2048 is a
        // starting point reasoned from Unity's mobile guidance, not measured — the XRI sample ships
        // 4096. Revisit with the UI Toolkit Debugger's atlas view once real screens exist.
        public const int UiToolkitMaxAtlasSize = 2048;

        public static void EnsureUiToolkitFolders()
        {
            EnsureFolder(UiToolkitFolderPath);
            EnsureFolder(UiToolkitDocumentsFolderPath);
            EnsureFolder(UiToolkitStylesFolderPath);
            EnsureFolder(UiToolkitSettingsFolderPath);
        }

        // The PanelSettings asset is generated rather than hand-authored for the same reason the URP
        // assets are: several of its fields decide whether the panel works at all, and an asset
        // edited by hand in the inspector drifts silently.
        public static PanelSettings EnsureMenuWorldSpacePanelSettings()
        {
            PanelSettings settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(MenuPanelSettingsPath);

            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, MenuPanelSettingsPath);
            }

            ConfigureMenuWorldSpacePanelSettings(settings);
            EditorUtility.SetDirty(settings);
            return settings;
        }

        // Split out from the asset-writing path so tests can configure an in-memory PanelSettings
        // and assert the result without creating a committed asset as a side effect.
        public static void ConfigureMenuWorldSpacePanelSettings(PanelSettings settings)
        {
            // Public API where one exists.
            settings.renderMode = PanelRenderMode.WorldSpace;
            settings.referenceSpritePixelsPerUnit = UiToolkitPixelsPerUnit;
            settings.scale = 1f;
            // A null theme is not an error Unity raises usefully — the panel renders with unstyled
            // controls and logs a generic "no theme" warning, which on a headset reads as "UI
            // Toolkit looks broken" rather than "an asset did not import".
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(RuntimeThemePath);

            if (theme == null)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Bootstrap,
                    $"UI Toolkit runtime theme missing at {RuntimeThemePath}. Every control will " +
                    "render unstyled. Check the .tss imported before judging any panel.");
            }

            settings.themeStyleSheet = theme;

            // scaleMode is inert in World Space and set only so the asset does not read as
            // accidentally unconfigured. Verified in the IL of PanelSettings.ApplyScale
            // (6000.5.8f1): when renderMode == WorldSpace it stores m_ResolvedScale = 1 directly
            // and never calls ResolveScale, so scaleMode, referenceDpi, fallbackDpi,
            // referenceResolution, screenMatchMode and match have no effect on a world-space panel.
            // ConstantPixelSize is chosen because it is the mode whose name describes what actually
            // happens; the XRI sample ships ConstantPhysicalSize, which would be DPI-dependent if
            // it were consulted at all.
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;

            DynamicAtlasSettings atlas = settings.dynamicAtlasSettings;
            atlas.maxAtlasSize = UiToolkitMaxAtlasSize;
            settings.dynamicAtlasSettings = atlas;

            // colliderUpdateMode and colliderIsTrigger have `assembly`-internal setters and
            // ColliderUpdateMode is a private enum, so they are unreachable from user code and must
            // go through SerializedObject. Verified against the IL of UnityEngine.UIElementsModule
            // in 6000.5.8f1; if a future Unity makes them public this block can collapse to two
            // property assignments.
            //
            // Keep = 1 ("Keep existing colliders (if any)"): the bootstrapper sizes the collider to
            // the document itself. MatchDocumentRect would generate a second collider alongside it.
            var serialized = new SerializedObject(settings);
            SetSerializedIntOrWarn(serialized, "m_ColliderUpdateMode", 1);

            // Written for explicitness only. It already defaults to true, and under
            // ColliderUpdateMode.Keep it is never consulted — UIDocument reads it only when it
            // creates a collider itself. The trigger flag that actually matters is the one set on
            // the BoxCollider in EnsureUiToolkitScreenPanel.
            SetSerializedBoolOrWarn(serialized, "m_ColliderIsTrigger", true);
            // m_PixelsPerUnit is declared `float32` in PanelSettings, so writing it through
            // SerializedProperty.intValue does not land. Today the constant happens to equal the
            // constructor default of 100, so the panel would be the right physical size by
            // coincidence — and changing the constant would silently move the collider, the
            // document size and both size tests while leaving the panel settings behind.
            SetSerializedFloatOrWarn(serialized, "m_PixelsPerUnit", UiToolkitPixelsPerUnit);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // The two scene-wide requirements from XRI's world-space UI Toolkit documentation. Both are
        // inert without a UIDocument.
        public static void EnsureUiToolkitInfrastructure(GameObject root)
        {
            GameObject managerObject = EnsureChild(root.transform, UiToolkitManagerName);
            EnsureComponent<XRUIToolkitManager>(managerObject);

            GameObject configurationObject = EnsureChild(root.transform, PanelInputConfigurationName);
            PanelInputConfiguration configuration =
                EnsureComponent<PanelInputConfiguration>(configurationObject);

            // Never ("No input redirection"). XRI states the EventSystem otherwise interferes with
            // UI Toolkit input, and the shipped sample scene serializes this same value.
            configuration.panelInputRedirection = PanelInputConfiguration.PanelInputRedirection.Never;
            configuration.processWorldSpaceInput = true;
            // XRI checks the controller ray first. UI Toolkit then raycasts from the wrist
            // again. With its default mask, reaching across the chest hits the player's
            // capsule before a button that the visible XRI ray correctly highlights.
            configuration.interactionLayers = BlockiverseProject.VoxelInteractionRaycastLayerMask;

            EditorUtility.SetDirty(configuration);
        }

        static bool TryLoadStyleSheet(string path, out StyleSheet sheet)
        {
            sheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(path);

            if (sheet != null)
                return true;

            BlockiverseLog.Warning(
                BlockiverseLogCategory.Bootstrap,
                $"UI Toolkit stylesheet missing at {path}; the panel would render unstyled.");
            return false;
        }

        // The `OrWarn` suffix is not decoration: BlockiverseProjectBootstrapper.cs already declares
        // SetSerializedFloat/Int/Bool with these exact signatures in this same partial class, so
        // these cannot share their names. They differ in behaviour too — the originals no-op
        // silently when FindProperty returns null, and every property written here is one whose
        // absence would leave the panel mis-configured in a way nothing else reports.
        static void SetSerializedFloatOrWarn(SerializedObject serialized, string propertyPath, float value)
        {
            SerializedProperty property = serialized.FindProperty(propertyPath);

            if (property == null)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Bootstrap,
                    $"Serialized property '{propertyPath}' not found on {serialized.targetObject.GetType().Name}; " +
                    "the UI Toolkit configuration is incomplete and the configuration test will fail.");
                return;
            }

            property.floatValue = value;
        }

        static void SetSerializedIntOrWarn(SerializedObject serialized, string propertyPath, int value)
        {
            SerializedProperty property = serialized.FindProperty(propertyPath);

            if (property == null)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Bootstrap,
                    $"Serialized property '{propertyPath}' not found on {serialized.targetObject.GetType().Name}; " +
                    "the UI Toolkit configuration is incomplete and the configuration test will fail.");
                return;
            }

            property.intValue = value;
        }

        static void SetSerializedBoolOrWarn(SerializedObject serialized, string propertyPath, bool value)
        {
            SerializedProperty property = serialized.FindProperty(propertyPath);

            if (property == null)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Bootstrap,
                    $"Serialized property '{propertyPath}' not found on {serialized.targetObject.GetType().Name}; " +
                    "the UI Toolkit configuration is incomplete and the configuration test will fail.");
                return;
            }

            property.boolValue = value;
        }
    }
}
