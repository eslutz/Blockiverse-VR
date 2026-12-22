using System.Collections.Generic;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.UI
{
    // World interactions need a live domain model before the router reveals a screen.
    public interface IWorldStorageFrontend
    {
        bool BindStation(MultiplayerSurvivalSync sync, BlockPosition position, CraftingStation type);
        bool BindContainer(MultiplayerSurvivalSync sync, BlockPosition position, Inventory items);
        bool IsContainerOpenAt(BlockPosition position);
    }

    // The seam between BlockiverseMenuController and the menu presentation layer (ADR 0010:
    // the UI Toolkit host). The controller keeps owning the router, action handling, first-run
    // flows and domain commands; every outward state push goes through this interface and every
    // pending-state read is answered through it.
    //
    // UiToolkitMenuHost is the only production implementer. The interface survives the uGUI
    // deletion because it is what lets EditMode tests stand a lightweight double in front of the
    // controller: the host is a sealed MonoBehaviour, so a concrete-typed reference here would
    // force every such test into scene-object construction.
    //
    // The shape follows the controller's existing pushes rather than a redesign, which is what
    // made the uGUI-to-Toolkit swap a mechanical exercise.
    public interface IBlockiverseMenuFrontend
    {
        // Button-list menus (title / pause / death / settings / world-details / confirm /
        // error). The same screen can be re-pushed with a different action list at any time
        // (availability, permissions, bedroll).
        void SetActionMenu(string screenId, string title, IReadOnlyList<MenuAction> actions);

        // Status line on a specific screen (title / pause / load-world / error message).
        void SetScreenStatus(string screenId, string message);

        void SetSaveList(IEnumerable<WorldSaveSummary> saves);

        void SelectSave(WorldSaveSummary save);

        // Spawn-relative pose every title-state menu is fixed at (never head-derived).
        void SetTitleMenuPose(Pose pose);

        // Rides every pause-menu push of the creative tools screen: the screen object is never
        // torn down, so its OnEnable fires once at scene load and cannot be the refresh point
        // (see the call site in BlockiverseMenuController.HandleAction).
        void RefreshCreativeEnvironmentControls();

        // Cycle Belt from the movement hand's face buttons.
        void CycleHotbarSlot(int delta);

        void ResetNewWorldScreen();
        void ClearNewWorldDraft();

        // Pending-state reads the controller forwards to the session layer. The player types
        // into the frontend's own screens, so this is where the values live.
        NewWorldConfig PendingNewWorldConfig { get; }
        WorldSaveSummary? PendingLoadSave { get; }
        string PendingRenameText { get; }

        // Station screen lifecycle: the controller force-closes the station screen when the
        // block backing it disappears.
        bool IsStationOpenAt(BlockPosition position);
        void CloseStationView();
    }
}
