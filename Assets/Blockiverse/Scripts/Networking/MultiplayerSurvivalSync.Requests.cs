using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Netcode;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        // These commands can bind a different stack, remap existing belt slots or replace
        // the item in a selected slot. Their result and the accepted hands travel together.
        static bool CarriesHandSelection(SurvivalCommandKind kind) => kind is
            SurvivalCommandKind.PickupItem or SurvivalCommandKind.CollectItem or SurvivalCommandKind.SwapSlots or
            SurvivalCommandKind.DropItem or SurvivalCommandKind.ContainerDeposit or SurvivalCommandKind.ContainerWithdraw or
            SurvivalCommandKind.SharedCrateDeposit or SurvivalCommandKind.SharedCrateWithdraw or
            SurvivalCommandKind.UseConsumable or SurvivalCommandKind.FillBucket or SurvivalCommandKind.PourBucket;

        // Decode to values first. No inventory lookup, visit change, command reservation or
        // world mutation can happen until all fields and the exact frame length are valid.
        struct Request
        {
            public uint Id, Visit;
            public SurvivalCommandKind Kind;
            public BlockPosition Position;
            public int Slot, SecondSlot, Count, ExpectedOpen;
            public long Item;
            public ulong ContainerRevision;
            public ItemStack Expected, SecondExpected;
            public ItemId Output;
            public CraftingStation Station;
            public bool Crouching;
            public int PlacementState;
            public bool? EquipLeft;
            public HandSelection Selection;
            public SwingContact Contact;

            public static bool TryRead(ref FastBufferReader reader, out Request command)
            {
                command = default;
                if (!reader.TryBeginRead(sizeof(uint) + sizeof(int))) return false;
                reader.ReadValueSafe(out command.Id);
                reader.ReadValueSafe(out int kind);
                command.Kind = (SurvivalCommandKind)kind;
                command.Slot = -1;
                return command.Id != 0 && command.ReadPayload(ref reader) &&
                    (!CarriesHandSelection(command.Kind) || HandSelection.TryRead(ref reader, out command.Selection)) &&
                    reader.Position == reader.Length;
            }

            bool ReadPayload(ref FastBufferReader reader)
            {
                switch (Kind)
                {
                    case SurvivalCommandKind.SwapSlots:
                        return SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected) &&
                            SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out SecondSlot, out SecondExpected) &&
                            ReadQuantity(ref reader) && ReadEquipHand(ref reader);
                    case SurvivalCommandKind.DropItem:
                        return SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected) &&
                            ReadQuantity(ref reader);
                    case SurvivalCommandKind.RepairTool:
                    case SurvivalCommandKind.UseConsumable:
                        return SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected);
                    case SurvivalCommandKind.SharedCrateDeposit:
                    case SurvivalCommandKind.SharedCrateWithdraw:
                        return ReadContainerTransfer(ref reader);
                    case SurvivalCommandKind.CollectItem:
                    case SurvivalCommandKind.PickupItem:
                        if (!reader.TryBeginRead(sizeof(long))) return false;
                        reader.ReadValueSafe(out Item);
                        return Item > 0 && ReadEquipHand(ref reader);
                    case SurvivalCommandKind.MiningSwing:
                        return SwingContact.TryRead(ref reader, out Contact);
                    case SurvivalCommandKind.DeathDropInventory:
                        if (!reader.TryBeginRead(3 * sizeof(int))) return false;
                        Position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                        return true;
                    case SurvivalCommandKind.CraftRecipe:
                        if (!SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader,
                            SurvivalSyncWireCodec.MaxNetworkItemIdChars, out string output) ||
                            !reader.TryBeginRead(sizeof(int))) return false;
                        reader.ReadValueSafe(out int claimed);
                        Output = string.IsNullOrWhiteSpace(output) ? ItemId.None : new ItemId(output);
                        Station = (CraftingStation)claimed;
                        return true;
                }

                if (!reader.TryBeginRead(sizeof(int) * 4)) return false;
                Position = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                switch (Kind)
                {
                    case SurvivalCommandKind.Refuel:
                        reader.ReadValueSafe(out SecondSlot);
                        return SecondSlot >= LanternSupplies.PlacedFireplace && SecondSlot < Inventory.MaxSlotCount &&
                            SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected) &&
                            (SecondSlot < 0 || SurvivalSyncWireCodec.TryReadItemStack(ref reader, out SecondExpected));
                    case SurvivalCommandKind.SurfacePath:
                        reader.ReadValueSafe(out ExpectedOpen);
                        if (!reader.TryBeginRead(sizeof(int))) return false;
                        reader.ReadValueSafe(out PlacementState);
                        return ExpectedOpen >= 0 && PlacementState >= 0 &&
                            SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected);
                    case SurvivalCommandKind.ToggleDoor:
                        reader.ReadValueSafe(out ExpectedOpen);
                        return true;
                    case SurvivalCommandKind.HarvestResource:
                    case SurvivalCommandKind.PlaceBlock:
                    case SurvivalCommandKind.StripLog:
                    case SurvivalCommandKind.TillSoil:
                    case SurvivalCommandKind.PlantSeed:
                    case SurvivalCommandKind.FillBucket:
                    case SurvivalCommandKind.PourBucket:
                        reader.ReadValueSafe(out Slot);
                        if (Kind != SurvivalCommandKind.PlaceBlock) return true;
                        if (!reader.TryBeginRead(sizeof(bool) + sizeof(int))) return false;
                        reader.ReadValueSafe(out Crouching);
                        reader.ReadValueSafe(out PlacementState);
                        return (PlacementState & ~BlockState.StairMask) == 0;
                    case SurvivalCommandKind.ContainerOpen:
                    case SurvivalCommandKind.StationOpen:
                        reader.ReadValueSafe(out Visit);
                        return Visit == 0;
                    case SurvivalCommandKind.ContainerClose:
                    case SurvivalCommandKind.StationClose:
                        reader.ReadValueSafe(out Visit);
                        return true;
                    case SurvivalCommandKind.ContainerDeposit:
                    case SurvivalCommandKind.ContainerWithdraw:
                        reader.ReadValueSafe(out Visit);
                        return ReadContainerTransfer(ref reader);
                    case SurvivalCommandKind.StationDepositInput:
                    case SurvivalCommandKind.StationDepositFuel:
                    case SurvivalCommandKind.StationCollectOutput:
                    case SurvivalCommandKind.StationWithdrawInput:
                    case SurvivalCommandKind.StationChooseRecipe:
                    case SurvivalCommandKind.StationWithdrawFuel:
                        reader.ReadValueSafe(out Visit);
                        bool valid = StationUsesSlot(Kind)
                            ? SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected)
                            : SurvivalSyncWireCodec.TryReadItemStack(ref reader, out Expected);
                        if (!valid || !reader.TryBeginRead(sizeof(int))) return false;
                        reader.ReadValueSafe(out Count);
                        return true;
                    default:
                        return false;
                }
            }
            bool ReadContainerTransfer(ref FastBufferReader reader)
            {
                if (!reader.TryBeginRead(sizeof(ulong))) return false;
                reader.ReadValueSafe(out ContainerRevision);
                return SurvivalSyncWireCodec.TryReadExpectedSlot(ref reader, out Slot, out Expected);
            }

            bool ReadQuantity(ref FastBufferReader reader)
            {
                if (!reader.TryBeginRead(sizeof(int))) return false;
                reader.ReadValueSafe(out Count);
                return true; // The authority checks it against the exact expected stack.
            }

            bool ReadEquipHand(ref FastBufferReader reader)
            {
                if (!reader.TryBeginRead(1)) return false;
                reader.ReadByteSafe(out byte hand);
                if (hand > 2 || (Kind == SurvivalCommandKind.CollectItem && hand != 0) ||
                    (Kind == SurvivalCommandKind.PickupItem && hand == 0)) return false;
                EquipLeft = hand == 0 ? (bool?)null : hand == 1;
                return true;
            }
        }

        void ExecuteRequest(ulong client, in Request command)
        {
            uint id = command.Id;
            var position = command.Position;
            int slot = command.Slot;
            var expected = command.Expected;
            switch (command.Kind)
            {
                case SurvivalCommandKind.SwapSlots:
                case SurvivalCommandKind.DropItem:
                case SurvivalCommandKind.CollectItem:
                case SurvivalCommandKind.PickupItem:
                    ProcessInventoryCommand(client, id, command.Kind, slot, command.SecondSlot,
                        command.Item, true, expected, command.SecondExpected, command.EquipLeft,
                        command.Selection, command.Count);
                    break;
                case SurvivalCommandKind.MiningSwing:
                    ProcessSwing(client, id, command.Contact, true);
                    break;
                case SurvivalCommandKind.ToggleDoor:
                    ProcessDoor(client, id, position, command.ExpectedOpen, true);
                    break;
                case SurvivalCommandKind.Refuel:
                    ProcessRefuel(client, id, position, command.SecondSlot, slot, expected, command.SecondExpected, true);
                    break;
                case SurvivalCommandKind.SurfacePath:
                    ProcessPath(client, id, position, slot, expected, command.ExpectedOpen, command.PlacementState, true);
                    break;
                case SurvivalCommandKind.HarvestResource:
                    ProcessHostHarvest(client, id, position, ItemStack.Empty, true, slot);
                    break;
                case SurvivalCommandKind.PlaceBlock:
                    ProcessHostPlace(client, id, position, slot, true, command.Crouching, command.PlacementState);
                    break;
                case SurvivalCommandKind.StripLog:
                    ProcessHostStripLog(client, id, position, slot, true);
                    break;
                case SurvivalCommandKind.TillSoil:
                    ProcessHostTill(client, id, position, slot, true);
                    break;
                case SurvivalCommandKind.PlantSeed:
                    ProcessHostPlantSeed(client, id, position, slot, true);
                    break;
                case SurvivalCommandKind.FillBucket:
                    ProcessHostFillBucket(client, id, position, slot, true, command.Selection);
                    break;
                case SurvivalCommandKind.PourBucket:
                    ProcessHostPourBucket(client, id, position, slot, true, command.Selection);
                    break;
                case SurvivalCommandKind.RepairTool:
                    ProcessHostRepair(client, id, slot, true, expected);
                    break;
                case SurvivalCommandKind.UseConsumable:
                    ProcessHostUseConsumable(client, id, slot, true, expected, command.Selection);
                    break;
                case SurvivalCommandKind.DeathDropInventory:
                    ProcessHostDeathDrop(client, id, position, true);
                    break;
                case SurvivalCommandKind.CraftRecipe:
                    ProcessHostCraft(client, id, command.Output, command.Station, true);
                    break;
                case SurvivalCommandKind.ContainerOpen:
                case SurvivalCommandKind.ContainerClose:
                case SurvivalCommandKind.ContainerDeposit:
                case SurvivalCommandKind.ContainerWithdraw:
                    ProcessContainerCommand(client, id, command.Kind, position, command.Visit, slot, expected, true,
                        command.ContainerRevision, command.Selection);
                    break;
                case SurvivalCommandKind.SharedCrateDeposit:
                case SurvivalCommandKind.SharedCrateWithdraw:
                    ProcessHostCrateTransfer(client, id, command.Kind, slot, expected, true,
                        command.ContainerRevision, command.Selection);
                    break;
                case SurvivalCommandKind.StationOpen:
                case SurvivalCommandKind.StationClose:
                case SurvivalCommandKind.StationDepositInput:
                case SurvivalCommandKind.StationDepositFuel:
                case SurvivalCommandKind.StationCollectOutput:
                case SurvivalCommandKind.StationWithdrawInput:
                case SurvivalCommandKind.StationChooseRecipe:
                case SurvivalCommandKind.StationWithdrawFuel:
                    ProcessHostStationCommand(client, id, command.Kind, position, slot, expected,
                        command.Count, true, command.Visit);
                    break;
            }
        }
    }
}
