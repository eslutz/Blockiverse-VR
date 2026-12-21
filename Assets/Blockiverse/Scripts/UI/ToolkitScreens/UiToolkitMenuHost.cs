using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.UI
{
    // The UI Toolkit menu backend (ADR 0010: UiToolkitMenuHost). Owns screen lifecycle and
    // nothing else: BlockiverseMenuController keeps the router, action handling, first-run
    // flows and domain commands; this host renders its state through per-screen controllers
    // and answers its pending-state reads. It is now the only menu frontend — with no host
    // registered the controller still routes correctly but nothing draws.
    [DisallowMultipleComponent]
    public sealed class UiToolkitMenuHost : MonoBehaviour, IBlockiverseMenuFrontend, IWorldStorageFrontend
    {
        [SerializeField] BlockiverseMenuController menuController;

        readonly List<(string screenId, UiToolkitScreenController controller)> screens = new();
        readonly Dictionary<string, UiToolkitScreenController> screensById = new(StringComparer.Ordinal);
        readonly Dictionary<UiToolkitScreenController, UiToolkitScreenAttribute> screenAttributes = new();
        bool hudPanelsAttached;

        BlockiverseComfortSettings comfortSettings;
        // No audio fields here any more: the host plays nothing. Route changes are silent by
        // design, and every remaining cue lives with the screen that knows the outcome.
        Pose titleMenuPose;
        bool hasTitleMenuPose;
        bool registered;
        bool awaitingRelease;
        WorldSpaceUiPlacementController activePanel;
        IInteractionAim pointerSource;
        internal IInteractionAim PointerSource => pointerSource ??= menuController == null ? null :
            menuController.GetComponentInParent<IInteractionAim>(true) ??
            menuController.GetComponentInChildren<IInteractionAim>(true);

        internal StatusToastController Captions { get; private set; }
        HotbarStripController wristPanel;
        internal bool PanelInFront => menuController?.Router is { } router &&
            (!router.AllowWorldInput || wristPanel != null && wristPanel.IsWristMenuOpen);
        public BlockiverseMenuController MenuController => menuController;
        public IReadOnlyList<(string screenId, UiToolkitScreenController controller)> Screens => screens;

        public void Configure(BlockiverseMenuController controller) => menuController = controller;

        void Awake()
        {
            DiscoverScreens();
        }

        void Start()
        {
            ResolveMenuController();
            RegisterWithController();
            AttachHudPanels();
            ApplyRouterState();
        }

        // Panels belong to their authored rig even if a preview or second scene
        // temporarily owns the global active player.
        Transform CameraOffset()
        {
            if (menuController != null)
            {
                var owner = menuController.GetComponentInParent<BlockiversePlayerRigAnchor>();
                if (owner != null)
                    return owner.transform.Find("Camera Offset");
            }
            return BlockiversePlayerRigAnchor.TryGetRigTransform(out var rig)
                ? rig.Find("Camera Offset") : null;
        }

        void AttachHudPanels()
        {
            if (hudPanelsAttached)
                return;

            var cameraOffset = CameraOffset();
            if (cameraOffset == null)
                return;

            Transform head = cameraOffset.Find("Main Camera") ?? cameraOffset;
            foreach (var (_, controller) in screens)
            {
                AttachHudPanel(controller, head);
                AttachWristPanel(controller, cameraOffset);
            }

            hudPanelsAttached = true;
        }

        void AttachHudPanel(UiToolkitScreenController controller, Transform head)
        {
            if (!screenAttributes.TryGetValue(controller, out var attribute)) return;
            if (attribute.PlacementProfile == UiToolkitPlacementProfile.Caption &&
                controller.TryGetComponent(out WorldSpaceUiPlacementController caption))
                caption.ConfigureCaption(head);
            if (attribute.PlacementProfile == UiToolkitPlacementProfile.Target &&
                controller.TryGetComponent(out WorldSpaceUiPlacementController target))
                target.ConfigureTarget(head);
            if (attribute.PlacementProfile != UiToolkitPlacementProfile.Hud) return;

            // HudLocal* are now HEAD-relative: Y = 0 is eye level, not floor level. The declared
            // values were rebased when the parent changed — a floor-relative 1.55 would otherwise
            // put a panel a metre and a half above the player's eyes.
            Transform panel = controller.transform;
            panel.SetParent(head, worldPositionStays: false);
            var position = new Vector3(attribute.HudLocalX, attribute.HudLocalY, attribute.HudLocalZ);
            if (controller.TryGetComponent(out WorldSpaceUiPlacementController placement))
                placement.SetHudPosition(position);
            else
                panel.localPosition = position;
            panel.localRotation = Quaternion.Euler(attribute.HudPitchDegrees, attribute.HudYawDegrees, attribute.HudRollDegrees);
        }

        void AttachWristPanel(UiToolkitScreenController controller, Transform cameraOffset)
        {
            if (!screenAttributes.TryGetValue(controller, out var attribute) ||
                attribute.PlacementProfile != UiToolkitPlacementProfile.Wrist)
                return;

            if (controller is HotbarStripController wrist)
                wrist.ConfigureWrist(cameraOffset.Find("Main Camera"), comfortSettings);
        }

        void ReattachWristPanels()
        {
            if (!hudPanelsAttached)
                return;
            var cameraOffset = CameraOffset();
            if (cameraOffset != null)
                foreach (var (_, controller) in screens)
                    AttachWristPanel(controller, cameraOffset);
        }

        public bool IsWristProfile(UiToolkitScreenController controller) =>
            screenAttributes.TryGetValue(controller, out UiToolkitScreenAttribute attribute) &&
            attribute.PlacementProfile == UiToolkitPlacementProfile.Wrist;

        bool IsHudProfile(UiToolkitScreenController controller) =>
            screenAttributes.TryGetValue(controller, out UiToolkitScreenAttribute attribute) &&
            attribute.PlacementProfile is UiToolkitPlacementProfile.Hud or UiToolkitPlacementProfile.Target;

        void ApplyJournalTheme(bool dark)
        {
            foreach (var (_, controller) in screens)
                controller.ApplyJournalTheme(dark);
        }

        void OnEnable()
        {
            if (comfortSettings != null)
            {
                comfortSettings.JournalThemeChanged += ApplyJournalTheme;
                comfortSettings.ControllerLayoutChanged += ReattachWristPanels;
                ReattachWristPanels();
                ApplyJournalTheme(comfortSettings.DarkJournal);
            }
            if (registered)
                return;

            ResolveMenuController();
            RegisterWithController();
            if (hudPanelsAttached)
                ApplyRouterState();
        }

        // The teardown has to be complete, not just a deregistration. Merely unregistering
        // left the router subscription live and the panels on screen: the "disabled" host
        // went on driving Toolkit screens through every later navigation, and a LAN screen
        // left visible kept its discovery socket listening. Unsubscribe, then hide everything.
        void OnDisable()
        {
            if (comfortSettings != null)
            {
                comfortSettings.JournalThemeChanged -= ApplyJournalTheme;
                comfortSettings.ControllerLayoutChanged -= ReattachWristPanels;
            }
            DetachFromController();

            foreach (var (_, controller) in screens)
                controller.SetVisible(false, false);
        }

        void DetachFromController()
        {
            awaitingRelease = false;
            if (menuController == null || !registered)
                return;

            if (menuController.Router != null)
                menuController.Router.Changed -= ApplyRouterState;

            menuController.UnregisterFrontend(this);
            registered = false;
        }

        void DiscoverScreens()
        {
            screens.Clear();
            screensById.Clear();

            screenAttributes.Clear();

            foreach (UiToolkitScreenController controller in GetComponentsInChildren<UiToolkitScreenController>(true))
            {
                controller.ConfigureHost(this);

                var attribute = (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(
                    controller.GetType(), typeof(UiToolkitScreenAttribute));
                if (attribute != null)
                    screenAttributes[controller] = attribute;

                screens.Add((controller.ScreenId, controller));
                if (controller is StatusToastController captions) Captions = captions;
                if (controller is HotbarStripController strip) wristPanel = strip;
                // Several HUD-family panels legitimately share the gameplay_hud id; the
                // by-id index keeps the first, which is only used for targeted pushes
                // (statuses / action menus) that HUD panels do not implement.
                if (!screensById.ContainsKey(controller.ScreenId))
                    screensById[controller.ScreenId] = controller;
            }

            comfortSettings = menuController != null ? menuController.GetComponent<BlockiverseComfortSettings>()
                : BlockiverseSceneLookup.Find<BlockiverseComfortSettings>(FindObjectsInactive.Include);

            foreach (var (_, controller) in screens)
                ConfigureComfortFor(controller);
        }

        void ConfigureComfortFor(UiToolkitScreenController controller)
        {
            WorldSpaceUiPlacementController placement = controller.GetComponent<WorldSpaceUiPlacementController>();

            if (placement != null)
                placement.ConfigureComfortSettings(comfortSettings);
        }

        void ResolveMenuController()
        {
            if (menuController == null)
                menuController = BlockiverseSceneLookup.Find<BlockiverseMenuController>(FindObjectsInactive.Include);
        }

        void RegisterWithController()
        {
            if (menuController == null || registered)
                return;

            menuController.RegisterFrontend(this);
            menuController.Router.Changed += ApplyRouterState;
            registered = true;
        }

        void OnDestroy()
        {
            DetachFromController();
        }

        void LateUpdate()
        {
            if (menuController == null) return;
            if (activePanel != null && menuController.CanDismissPlayerPanel &&
                activePanel.ShouldDismiss(Time.unscaledDeltaTime))
                menuController.DismissPlayerPanel();
            if (!awaitingRelease || menuController.IsUiPressHeld) return;
            // Several documents can share the gameplay route. Re-arm all of them after release.
            awaitingRelease = false;
            foreach (var (id, screen) in screens)
                if (screen.IsVisible && !screen.AcceptsInput &&
                    CanReceiveInput(screen, id, menuController.Router?.InputTarget))
                    screen.SetVisible(true, true);
        }

        bool CanReceiveInput(UiToolkitScreenController screen, string id, string target) =>
            id == target && id != MenuActions.WorldLoadingScreen &&
            (!screenAttributes.TryGetValue(screen, out var declaration) || !declaration.NonInteractive);


        // Screen visibility for the whole menu system. The semantics were copied from the
        // uGUI presenter loop this replaced rather than redesigned, and they still hold:
        // modal screens are visible iff a modal is open and they are the input target;
        // normal screens are visible iff they are the routed screen; only the input target
        // accepts input; the world-loading overlay never does.
        void ApplyRouterState()
        {
            if (menuController == null || menuController.Router == null)
                return;

            UiScreenRouter router = menuController.Router;
            string activeId = router.ActiveScreen.ScreenId;
            string inputTarget = router.InputTarget;

            activePanel = null;
            UiToolkitScreenController anchor = FindVisibleAnchoredScreen();
            awaitingRelease = false;

            foreach (var (screenId, controller) in screens)
            {
                bool isModal = screenId == MenuActions.ConfirmModal || screenId == MenuActions.ErrorModal;
                bool visible = isModal
                    ? router.HasModal && string.Equals(inputTarget, screenId, StringComparison.Ordinal)
                    : string.Equals(screenId, activeId, StringComparison.Ordinal);
                if (controller is StatusToastController or MiningProgressController &&
                    BlockiverseMenuController.PlayerPanel(activeId) &&
                    !router.ActiveScreen.PauseGame)
                    visible = true;
                bool acceptsInput = visible && CanReceiveInput(controller, screenId, inputTarget);

                if (visible && !controller.IsVisible)
                    ApplyPlacementFor(screenId, controller, anchor);

                if (acceptsInput && BlockiverseMenuController.PlayerPanel(screenId) &&
                    controller.TryGetComponent(out WorldSpaceUiPlacementController placement) &&
                    placement.PlacementMode == BlockiversePanelPlacementMode.RecenterOnShow)
                    activePanel = placement;

                if (acceptsInput && !controller.AcceptsInput && menuController.IsUiPressHeld)
                {
                    awaitingRelease = true;
                    acceptsInput = false;
                }
                controller.SetVisible(visible, acceptsInput);
            }

            // NO SOUND ON NAVIGATION. Eric's ruling (2026-08-24): a confirm noise belongs on an
            // actual confirmation, a cancel noise on an actual cancel, and every other button just
            // clicks. Moving between screens is not an outcome and does not need announcing.
            //
            // This used to play UiConfirm whenever a route revealed anything and UiCancel whenever
            // one only closed things — so the heaviest cue in the set fired on every single menu
            // step, layered on top of the button's own click. It is why softening ui_select changed
            // nothing audible: the sound being complained about was this one, 8 dB louder at peak
            // and 20 dB brighter, drowning the click underneath it.
            //
            // The genuine outcome cues are untouched and live where the outcome is known: the LAN
            // screen plays UiConfirm when a session actually starts and UiCancel when it fails, and
            // the crate screen plays UiCancel on a rejected transfer. Those mean something. A
            // screen appearing does not.
        }

        void ApplyPlacementFor(string screenId, UiToolkitScreenController controller, UiToolkitScreenController anchor)
        {
            // The wrist launcher sets its own pose exactly once on summon.
            if (IsHudProfile(controller) || IsWristProfile(controller))
                return;

            WorldSpaceUiPlacementController placement = controller.GetComponent<WorldSpaceUiPlacementController>();
            if (placement == null)
                return;

            if (!IsAnchoredMenuScreen(screenId))
            {
                if (screenId == MenuActions.WorldLoadingScreen)
                    placement.SetPlacementMode(BlockiversePanelPlacementMode.LazyFollow);
                placement.OnShown(recenter: true);
                return;
            }

            bool inSession = SessionActive();
            placement.SetReadingDistance(inSession);
            var mode = !inSession ? BlockiversePanelPlacementMode.WorldFixed
                : BlockiverseMenuController.PlayerPanel(screenId)
                    ? BlockiversePanelPlacementMode.RecenterOnShow
                    : BlockiversePanelPlacementMode.LazyFollow;
            if (placement.PlacementMode != mode)
                placement.SetPlacementMode(mode);

            if (mode == BlockiversePanelPlacementMode.WorldFixed && hasTitleMenuPose && !placement.HasWorldFixedPose)
                placement.SetWorldFixedPose(titleMenuPose);

            // A world-fixed panel with a fixture pose places itself; otherwise keep the
            // stack's shared anchor so navigating within a menu never jumps the panel.
            bool hasFixture = placement.PlacementMode == BlockiversePanelPlacementMode.WorldFixed &&
                placement.HasWorldFixedPose;
            WorldSpaceUiPlacementController anchorPlacement = anchor != null
                ? anchor.GetComponent<WorldSpaceUiPlacementController>()
                : null;
            bool preserveAnchor = !hasFixture && anchorPlacement != null &&
                (anchorPlacement.PlacementMode == mode || menuController.Router.HasModal);

            if (preserveAnchor)
                placement.ApplyPlacementFrom(anchorPlacement);

            placement.OnShown(recenter: !preserveAnchor);
        }

        UiToolkitScreenController FindVisibleAnchoredScreen()
        {
            foreach (var (screenId, controller) in screens)
            {
                if (controller.IsVisible && IsAnchoredMenuScreen(screenId))
                    return controller;
            }

            return null;
        }

        static bool IsAnchoredMenuScreen(string screenId)
        {
            return !string.Equals(screenId, MenuActions.GameplayHudScreen, StringComparison.Ordinal) &&
                !string.Equals(screenId, MenuActions.WorldLoadingScreen, StringComparison.Ordinal);
        }

        bool SessionActive()
        {
            BlockiverseWorldSessionController session = menuController != null
                ? menuController.GetComponent<BlockiverseWorldSessionController>()
                : null;
            return session != null && session.HasActiveSession || menuController != null &&
                (menuController.InMultiplayerGameplay ||
                 menuController.Router.ScreenStack[0].ScreenId == MenuActions.GameplayHudScreen);
        }

        T FindScreen<T>() where T : class
        {
            foreach (var (_, controller) in screens)
            {
                if (controller is T typed)
                    return typed;
            }

            return null;
        }

        // ---- IBlockiverseMenuFrontend ----

        public void SetActionMenu(string screenId, string title, IReadOnlyList<MenuAction> actions)
        {
            if (screensById.TryGetValue(screenId, out UiToolkitScreenController controller) &&
                controller is IUiToolkitActionMenuScreen actionMenu)
            {
                actionMenu.SetActionMenu(title, actions);
            }
        }

        public void SetScreenStatus(string screenId, string message)
        {
            if (screensById.TryGetValue(screenId, out UiToolkitScreenController controller) &&
                controller is IUiToolkitStatusScreen statusScreen)
            {
                statusScreen.SetStatus(message);
            }
        }

        public void SetSaveList(IEnumerable<WorldSaveSummary> saves) =>
            FindScreen<IUiToolkitSaveListScreen>()?.SetSaves(saves);

        public void SelectSave(WorldSaveSummary save) =>
            FindScreen<IUiToolkitSaveListScreen>()?.SelectSave(save);

        public void SetTitleMenuPose(Pose pose)
        {
            titleMenuPose = pose;
            hasTitleMenuPose = true;

            foreach (var (screenId, controller) in screens)
            {
                if (!IsAnchoredMenuScreen(screenId))
                    continue;

                WorldSpaceUiPlacementController placement = controller.GetComponent<WorldSpaceUiPlacementController>();
                if (placement != null)
                    placement.SetWorldFixedPose(pose);
            }
        }

        public void RefreshCreativeEnvironmentControls() =>
            FindScreen<IUiToolkitCreativeToolsScreen>()?.RefreshEnvironmentControls();

        // Cycles the held hotbar slot from the support hand's face buttons. Resolved through
        // FindScreen rather than a cached field for the same reason every other screen verb is:
        // the strip is one of the panels this host instantiates, and a stale reference after a
        // regeneration would silently stop the buttons working with nothing to show for it.
        public void CycleHotbarSlot(int delta)
        {
            HotbarStripController strip = FindScreen<HotbarStripController>();

            if (strip == null)
                return;

            if (delta >= 0)
                strip.SelectNext();
            else
                strip.SelectPrevious();
        }

        public void ResetNewWorldScreen() =>
            FindScreen<IUiToolkitNewWorldScreen>()?.ResetForNewWorld(FindScreen<IUiToolkitSaveListScreen>()?.NextName);

        public void ClearNewWorldDraft() => FindScreen<IUiToolkitNewWorldScreen>()?.ClearDraft();

        public NewWorldConfig PendingNewWorldConfig => FindScreen<IUiToolkitNewWorldScreen>()?.Config;

        public WorldSaveSummary? PendingLoadSave => FindScreen<IUiToolkitSaveListScreen>()?.SelectedSave;

        public string PendingRenameText =>
            FindScreen<IUiToolkitSaveListScreen>()?.PendingRenameText ?? string.Empty;

        public bool BindStation(MultiplayerSurvivalSync sync, BlockPosition position, CraftingStation type)
        {
            if (!SmeltingStationModel.IsTimedStation(type))
            {
                var crafting = FindScreen<CraftingScreenController>();
                if (crafting == null) return false;
                crafting.FocusStationOnOpen(type);
                return true;
            }

            var screen = FindScreen<StationScreenController>();
            if (screen == null)
                return false;
            screen.ConfigureSurvivalSync(sync);
            screen.Open(sync.GetOrCreateStationModel(position, type), position);
            return true;
        }

        public bool BindContainer(MultiplayerSurvivalSync sync, BlockPosition position, Inventory items)
        {
            var screen = FindScreen<CrateScreenController>();
            if (screen == null)
                return false;
            screen.OpenContainer(sync, position, items);
            return true;
        }

        public bool IsContainerOpenAt(BlockPosition position) =>
            FindScreen<CrateScreenController>()?.IsOpenAt(position) == true;

        public bool IsStationOpenAt(BlockPosition position)
        {
            IUiToolkitStationScreen station = FindScreen<IUiToolkitStationScreen>();
            return station != null && station.IsOpenAt(position);
        }

        public void CloseStationView() => FindScreen<IUiToolkitStationScreen>()?.CloseView();
    }
}
