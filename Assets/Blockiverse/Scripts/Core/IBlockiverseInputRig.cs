using UnityEngine;
using UnityEngine.Events;

namespace Blockiverse.Core
{
    public interface IPlayerSettingsWriter
    {
        void CommitSettings();
    }

    // One shared interaction surface can allow either ray to hit UI and the world.
    // Exclusive menus take both rays until the router returns control to the world.
    public interface IWorldPanelInput
    {
        void SetWorldPanelAccess(bool left, bool right, Collider surface = null);
    }

    // Both tracked rays may edit their own belt choices only inside Equip.
    public interface IEquipPointers
    {
        BlockiverseControllerRole PointerHand { get; }
        void SetEquipPointers(bool active);
        bool TryReadPanelHit(BlockiverseControllerRole hand, Collider surface, out Vector3 point);
    }

    public interface IControllerContext
    {
        bool CanStartFlight { get; }
        void SetFlight(bool enabled);
        bool PanelOwnsInput { get; set; }
        bool TryReadUiPress(BlockiverseControllerRole hand, out bool held);
        bool BeltAvailable { get; set; }
        bool ScrollOwnsStick { get; set; }
        Vector2 ScrollAxis { get; }
        InteractionCoach Coach { get; }
        void BeginWorld();
    }

    public interface IBlockiverseInputRig
    {
        bool LocomotionSuppressed { get; set; }
        bool InputSuspended { get; }
        bool HasTrackedHead { get; }
        bool CreativeFlightLocomotionActive { get; }
        void RestoreCreativeFlight(bool flying);
        bool IsUiPressHeld { get; }
        UnityEvent MenuPressed { get; }
        // Move-hand face buttons cycle the Belt without opening a screen.
        UnityEvent HotbarNextPressed { get; }
        UnityEvent HotbarPreviousPressed { get; }
        bool TryGetInteractionRayPose(BlockiverseControllerRole hand, out Vector3 rayOrigin, out Vector3 rayDirection);
    }
}
