using Blockiverse.Core;
using Blockiverse.Gameplay;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // Four shortcuts on the two-controller support wrist. Turning it away,
    // losing tracking or selecting one controller must hide the panel and
    // release its collider. The Screens action remains available independently.
    // Pose offsets are relative to grip, in metres. Check reach on hardware.
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/GameplayHud.uxml",
        300, 350, UiToolkitPlacementProfile.Wrist,
        HudLocalX = 0f, HudLocalY = 0.06f, HudLocalZ = -0.10f, HudPitchDegrees = 50f)]
    public sealed class GameplayHudController : UiToolkitScreenController
    {
        Button openInventoryButton;
        Button openCraftingButton;
        Button openCrateButton;
        Button openCatalogButton;

        public override string ScreenId => MenuActions.GameplayHudScreen;

        // Separate thresholds keep small pose changes from flickering the menu.
        public const float ShowFacingDot = 0.60f;
        public const float HideFacingDot = 0.45f;

        // Polled rather than evented: there is no wrist-orientation event to subscribe to, and a
        // dot product is cheaper than the machinery that would deliver one.
        const float GesturePollIntervalSeconds = 0.05f;

        const string CollapsedClass = "gh-actions--collapsed";

        VisualElement actionsBody;
        Transform headAnchor;
        bool facing;
        float nextGesturePollTime;

        public bool IsWristMenuOpen => facing;

        // Consumed by the base class to gate the collider: an invisible panel strapped to a moving
        // hand must not sweep an interaction volume through everything the dominant hand points at.
        protected override bool AcceptsInputNow => facing;

        // Test seam: EditMode has no rig, so the head anchor is injectable.
        public void ConfigureHeadAnchor(Transform head)
        {
            headAnchor = head;
            EvaluateGesture(force: true);
        }

        void Update()
        {
            if (!IsVisible || Time.unscaledTime < nextGesturePollTime)
                return;

            nextGesturePollTime = Time.unscaledTime + GesturePollIntervalSeconds;
            EvaluateGesture(force: false);
        }

        public void EvaluateGesture(bool force)
        {
            if (headAnchor == null)
            {
                Camera main = Camera.main;
                headAnchor = main != null ? main.transform : null;
            }

            bool nextFacing = false;
            if (MenuController == null || MenuController.CanUseSupportWrist)
            {
                // An unbound preview has no player or tracking information.
                nextFacing = headAnchor == null && MenuController == null;
                if (headAnchor != null)
                {
                    Vector3 toHead = headAnchor.position - transform.position;
                    if (toHead.sqrMagnitude > 1e-6f)
                    {
                        // The readable face of a world-space document is -forward.
                        float alignment = Vector3.Dot(-transform.forward, toHead.normalized);
                        nextFacing = alignment > (facing ? HideFacingDot : ShowFacingDot);
                    }
                }
            }

            if (!force && nextFacing == facing)
                return;

            facing = nextFacing;
            actionsBody?.EnableInClassList(CollapsedClass, !facing);
            Root?.EnableInClassList("hs-screen--unpainted", !facing);
            RefreshInputCollider();
        }

        protected override void OnShown()
        {
            EvaluateGesture(force: true);
        }

        // Public click seams: EditMode cannot deliver a ClickEvent without a runtime panel.
        protected override void OnHidden() => facing = false;

        public void OpenInventory()
        {
            BlockiverseMenuController controller = MenuController;
            if (controller == null)
                return;

            controller.OpenInventoryScreen();
        }

        public void OpenCrafting()
        {
            BlockiverseMenuController controller = MenuController;
            if (controller == null)
                return;

            PlayUiFeedback(BlockiverseAudioCue.UiSelect);
            controller.OpenCraftingScreen();
        }

        // No Open verb exists for the crate screen (uGUI wires only CloseStationCrateScreen),
        // so the canonical route is pushed directly, shaped exactly like OpenInventoryScreen.
        public void OpenCrate()
        {
            BlockiverseMenuController controller = MenuController;
            if (controller == null || controller.Router == null)
                return;

            controller.Router.PushScreen(new ScreenRoute(MenuActions.StationCrateScreen));
        }

        public void OpenCatalog()
        {
            BlockiverseMenuController controller = MenuController;
            if (controller == null)
                return;

            controller.OpenCatalogScreen();
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;
            actionsBody = Require<VisualElement>(root, "bv-hud-actions", ref allFound);
            openInventoryButton = Require<Button>(root, "bv-hud-open-inventory", ref allFound);
            openCraftingButton = Require<Button>(root, "bv-hud-open-crafting", ref allFound);
            openCrateButton = Require<Button>(root, "bv-hud-open-crate", ref allFound);
            openCatalogButton = Require<Button>(root, "bv-hud-open-catalog", ref allFound);

            // force: the elements are brand-new and carry NO classes, while `facing` still holds
            // whatever it was before the rebuild. EvaluateGesture early-returns when the value has
            // not changed, so without forcing here a re-attach while the menu happened to be
            // collapsed would leave the fresh tree uncollapsed — the wrist menu rendering open,
            // permanently, regardless of where the player's wrist is.
            EvaluateGesture(force: true);
            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            if (openInventoryButton != null)
                openInventoryButton.clicked += OpenInventory;

            if (openCraftingButton != null)
                openCraftingButton.clicked += OpenCrafting;

            if (openCrateButton != null)
                openCrateButton.clicked += OpenCrate;

            if (openCatalogButton != null)
                openCatalogButton.clicked += OpenCatalog;

            // No locale subscription here any more: every label on this panel is a static UXML
            // binding, which updates natively. Only the stats readout writes dynamic text.
        }

        protected override void OnUnregisterCallbacks()
        {
            if (openInventoryButton != null)
                openInventoryButton.clicked -= OpenInventory;

            if (openCraftingButton != null)
                openCraftingButton.clicked -= OpenCrafting;

            if (openCrateButton != null)
                openCrateButton.clicked -= OpenCrate;

            if (openCatalogButton != null)
                openCatalogButton.clicked -= OpenCatalog;
        }

        protected override void OnDetach()
        {
            actionsBody = null;
            openInventoryButton = null;
            openCraftingButton = null;
            openCrateButton = null;
            openCatalogButton = null;
        }
    }
}
