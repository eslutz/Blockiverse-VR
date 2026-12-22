using System;

namespace Blockiverse.UI
{
    // How the host places a screen's panel in the world. Values mirror the headset-validated
    // uGUI presenter behaviour (menu-migration-matrix §4, items 11–13).
    public enum UiToolkitPlacementProfile
    {
        // Routed anchored menu: WorldFixed at the spawn-relative title pose outside a
        // session, LazyFollow (30° / 1.5 m thresholds, 0.35 s glide) inside one. Navigating
        // between anchored menus inherits the visible menu's pose rather than recentering.
        Menu = 0,

        // Optional development readout. Player-facing surfaces use the profiles below or Menu.
        Hud = 1,

        // World-loading overlay: placed like Menu but never accepts input.
        Overlay = 2,

        // A fixed pose captured by either wrist or by a turn-stick click.
        Wrist = 3,

        // A short-lived line below the central field of view. It never intercepts a ray.
        Caption = 4,

        // One head-facing, non-pickable readout per world ray.
        Target = 5,
    }

    // Declares a UI Toolkit screen controller to the generation and hosting layers. The
    // bootstrapper enumerates these attributes (TypeCache) to generate one world-space
    // UIDocument panel per screen in the Boot scene; UiToolkitMenuHost indexes the
    // instantiated controllers by ScreenId. Adding a screen therefore never edits the
    // bootstrapper or the host — the attribute is the whole registration.
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    public sealed class UiToolkitScreenAttribute : Attribute
    {
        public UiToolkitScreenAttribute(
            string screenId,
            string documentAssetPath,
            int widthPixels,
            int heightPixels,
            UiToolkitPlacementProfile placementProfile)
        {
            ScreenId = screenId;
            DocumentAssetPath = documentAssetPath;
            WidthPixels = widthPixels;
            HeightPixels = heightPixels;
            PlacementProfile = placementProfile;
        }

        // A MenuActions screen-id constant, verbatim (ADR 0010 §4).
        public string ScreenId { get; }

        // Project-relative UXML path, e.g. "Assets/Blockiverse/UI/Documents/TitleScreen.uxml".
        public string DocumentAssetPath { get; }
        public string InstanceName { get; set; }
        public string PanelName => (InstanceName ?? System.IO.Path.GetFileNameWithoutExtension(DocumentAssetPath)) + " Panel";

        // Panel size in document pixels. Physical size follows the world-space formula:
        // metres = pixels / PanelSettings.pixelsPerUnit × transform.localScale
        // (project-wide: 100 ppu, 0.1 scale, so 1000 px = 1.00 m).
        public int WidthPixels { get; }
        public int HeightPixels { get; }

        // Top strip reserved for read-only content on a mixed panel. All of the
        // remaining area is a single input surface, independent of placement.
        public int PassiveTopPixels { get; set; }
        public int InputHeightPixels => NonInteractive ? 0 : HeightPixels - PassiveTopPixels;

        public UiToolkitPlacementProfile PlacementProfile { get; }

        // The optional development readout uses the legacy head-relative profile.
        // Runtime wrist, target and caption positions come from their own pose data.
        public Core.HudPanel Panel { get; set; }
        public float HudLocalX { get; set; } = 0f;
        public float HudLocalY { get; set; } = 0f;   // eye level: HudLocal* are HEAD-relative
        public float HudLocalZ { get; set; } = 1.15f;
        public float HudPitchDegrees { get; set; } = 12f;

        public float HudYawDegrees { get; set; }
        public float HudRollDegrees { get; set; }

        // Passive documents must have no collider, including while they are visible.
        public bool NonInteractive { get; set; }
    }
}
