using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        void UpdateCoaching(bool survival)
        {
            if (inputRig == null || !inputRig.Coach.Active || inputRig.InputSuspended ||
                !BlockiverseRuntimeState.AllowWorldInput && !inputRig.BeltAvailable) return;
            var inventory = survival ? survivalSync.LocalInventory : null;
            int filled = 0;
            if (inventory != null)
            {
                for (int i = 0; i < inventory.HotbarSlotCount && filled < 2; ++i)
                    if (!inventory.GetSlot(i).IsEmpty) ++filled;
            }
            var rig = inputRig.transform;
            var c = new LessonContext
            {
                Panel = inputRig.BeltAvailable,
                Swimming = inputRig.SwimLocomotionActive,
                Vertical = inputRig.UpHeld || inputRig.CrouchHeldRaw,
                Creative = !survival,
                Flying = inputRig.CreativeFlightLocomotionActive,
                Jumped = inputRig.UpPressed && !inputRig.SwimLocomotionActive,
                Moving = inputRig.MoveInputMagnitude > SingleStick.Neutral,
                Turning = inputRig.Turning,
                BeltChoice = !survival || filled >= 2,
                Take = CanTake(right.Aim) ? Role.Right : CanTake(left.Aim) ? Role.Left : null,
                Use = CanUse(right.Aim) ? Role.Right : CanUse(left.Aim) ? Role.Left : null
            };
            if (!inputRig.Coach.Tick(Time.unscaledDeltaTime, rig.position, rig.eulerAngles.y, c)) return;
            if (inputRig.CanUseHand(Role.Left)) inputRig.SignalWrist(Role.Left);
            if (inputRig.CanUseHand(Role.Right)) inputRig.SignalWrist(Role.Right);
        }

        static bool CanTake(in InteractionAim aim) => aim.Visible && !aim.Contact.HasValue &&
            aim.Decision.Grip is TakeVerb.Break or TakeVerb.Mine or TakeVerb.PickUp;

        static bool CanUse(in InteractionAim aim) => aim.Visible && !aim.Contact.HasValue &&
            aim.Decision.Trigger is UseVerb.Place or UseVerb.Eat or UseVerb.Drink or UseVerb.Bandage;
    }
}
