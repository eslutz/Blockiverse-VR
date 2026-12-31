using System;
using Blockiverse.Survival;

namespace Blockiverse.Networking
{
    public enum PlayerModeState
    {
        Survival = 0,
        Creative = 1,
    }

    public sealed class SurvivalCreativeModeSwitch
    {
        PlayerModeState mode = PlayerModeState.Survival;
        Inventory survivalSnapshot;

        public PlayerModeState CurrentMode => mode;
        public bool HasSurvivalSnapshot => survivalSnapshot != null;

        // Saving and leaving Creative restore exactly the same stack and hand bindings.
        internal Inventory CopySurvivalSnapshot() => survivalSnapshot?.Copy();

        // The host owns a guest's inventory. Its snapshot may arrive before or after
        // generation. Never clear it or restore a previous local world's stash over it.
        internal void AcceptRemoteMode(PlayerModeState accepted)
        {
            survivalSnapshot = null;
            mode = accepted;
        }

        public bool SwitchToCreative(Inventory activeInventory)
        {
            if (activeInventory == null) throw new ArgumentNullException(nameof(activeInventory));

            if (mode == PlayerModeState.Creative)
                return false;

            survivalSnapshot = activeInventory.Copy();
            activeInventory.Clear();
            mode = PlayerModeState.Creative;
            return true;
        }

        public bool SwitchToSurvival(Inventory activeInventory)
        {
            if (activeInventory == null) throw new ArgumentNullException(nameof(activeInventory));

            if (mode == PlayerModeState.Survival)
                return false;

            if (survivalSnapshot == null) activeInventory.Clear();
            else if (activeInventory.SlotCount >= survivalSnapshot.SlotCount)
                activeInventory.RestoreFrom(survivalSnapshot);
            else
            {
                // A smaller bag may still fit every stack after merging. Stage the entire
                // restore before replacing either inventory so a failed resize loses nothing.
                var trial = activeInventory.Copy();
                trial.Clear();
                for (int i = 0; i < trial.SlotCount; i++) trial.SetSlot(i, survivalSnapshot.GetSlot(i));
                for (int i = trial.SlotCount; i < survivalSnapshot.SlotCount; i++)
                    if (!trial.TryAddAll(survivalSnapshot.GetSlot(i))) return false;
                if (survivalSnapshot.HasHandSelection)
                    trial.RestoreHands(survivalSnapshot.LeftSlot, survivalSnapshot.RightSlot);
                activeInventory.RestoreFrom(trial);
            }

            survivalSnapshot = null;
            mode = PlayerModeState.Survival;
            return true;
        }
    }
}
