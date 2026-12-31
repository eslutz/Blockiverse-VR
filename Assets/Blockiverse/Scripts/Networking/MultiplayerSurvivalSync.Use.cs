using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        public bool UseOpensStorageOrStation(BlockPosition position)
        {
            VoxelWorld world = ResolveWorldOrNull();
            if (world == null || !world.Contains(position)) return false;
            var block = world.GetBlock(position);
            return ContainerInventoryStore.IsContainerBlock(block) ||
                StationProximity.TryGetActiveStation(world, position, out _);
        }

        public UseContext DescribeUse(BlockPosition? target, BlockPosition placement, NpcView? actor = null, bool? leftHand = null)
        {
            var held = leftHand.HasValue ? GetHotbarSlotOrEmpty(LocalInventory, HandSlot(leftHand.Value)) : EquippedItem;
            var world = ResolveWorldOrNull();
            var c = new UseContext
            {
                Held = held, Resting = LocalResting, Actor = actor, Placement = placement,
                SelectedBlock = EquippedPlacementBlock
            };
            if (!held.IsEmpty && ItemRegistry.Default.TryGet(held.ItemId, out var item) &&
                item.Kind == ItemKind.Consumable && localConsumableCheck != null)
                c.NoBenefit = !localConsumableCheck(held.ItemId);

            if (actor.HasValue || FieldGear.Power(held.ItemId) > 0)
                DescribeEncounter(ref c);
            if (target is not { } at || world == null || !world.Contains(at)) return c;

            if (GardenTarget(world, at, held, out var floor) && TryGetBed(floor, out var bed))
            {
                at = floor;
                c.Garden = bed;
            }
            c.Target = at;
            var block = world.GetBlock(at);
            c.Block = block;
            c.PathPreview = held.ItemId == ItemId.GravelPath || held.ItemId == ItemId.StonePath ||
                BlockState.CanSurface(block) && itemRegistry.TryGet(held.ItemId, out var brush) &&
                brush.ToolClass == HarvestToolKind.Spade;
            if (block == BlockRegistry.Lantern || block == BlockRegistry.Fireplace)
            {
                c.GroundState = world.GetBlockState(at);
                // Like flares, fixtures receive authoritative state transitions
                // on guests, not a new world delta every simulation tick.
                c.MirroredFuel = IsActiveClientOnly();
            }
            if (BlockState.CanSurface(block))
            {
                c.GroundState = world.GetBlockState(at);
                c.CanSurface = !c.Garden.HasValue && BlockState.ExposedGround(world, at);
            }
            bool headTracked = TryResolveClientWorldPosition(ResolveLocalClientId(), out var head);
            c.OutsideReach |= headTracked && !IsBlockWithinInteractionReach(head, at);
            c.OutsideStationReach = headTracked && !StationProximity.IsWithinRadius(ToBlockPosition(head), at);

            if (Furniture.IsBed(block) || Furniture.IsSeat(block))
                c.Rest = CheckRest(ResolveLocalClientId(), at, out _);

            if (world.Contains(placement))
            {
                var existing = world.GetBlock(placement);
                c.EmptyCell = existing == BlockRegistry.Air;
                c.CanPlace = (!headTracked || IsBlockWithinInteractionReach(head, placement)) &&
                    BlockPlacement.IsReplaceable(existing, BlockRegistry.Default);
            }
            if (block == BlockRegistry.TendedSoil)
            {
                var above = NpcNavigation.Offset(at, 0, 1, 0);
                c.SpaceAbove = world.Contains(above) && world.GetBlock(above) == BlockRegistry.Air;
            }
            if (!held.IsEmpty && FarmingService.IsTillableBlock(block) &&
                ItemRegistry.Default.TryGet(held.ItemId, out var tool) && tool.ToolClass == HarvestToolKind.Tiller)
                c.WaterAvailable = LocalInventory.FindFirstSlot(ItemId.CleanWaterFlask) >= 0 ||
                    FarmingService.HasFreshwaterNearby(world, at);
            return c;
        }

        // Predict only what the local snapshot can show. Strike and line of
        // sight are always checked again by the host when it receives the action.
        void DescribeEncounter(ref UseContext c)
        {
            if (!TryGetLocalFeet(out var feet))
            {
                c.OutsideReach = c.Actor.HasValue;
                return;
            }
            if (c.Actor is { } actor)
            {
                c.OutsideReach = !NpcReach.CanInteract(worldManager.World, worldManager.Registry,
                    feet, actor.InteractionCell);
                c.DistanceSquared = NpcNavigation.Distance2(feet, actor.Feet);
                c.CoolingDown = ResolveWorldTick() < (population?.Profile(LocalProfile)?.nextStrike ?? nextPredictedStrike);
                c.Fleeing = actor.Action is NpcAction.Cower or NpcAction.Recoil;
            }
            if (FieldGear.Power(c.Held.ItemId) == 0) return;
            for (int i = 0; i < visibleNpcs.Count; i++)
            {
                var other = visibleNpcs[i];
                if (!other.Kind.Hostile() || NpcNavigation.Distance2(feet, other.Feet) > 36) continue;
                c.HostileNear = true;
                break;
            }
        }

        public bool TryGetLocalFeet(out BlockPosition feet)
        {
            feet = default;
            var world = ResolveWorldOrNull();
            if (world == null || !TryResolveClientBlockPosition(ResolveLocalClientId(), out var eye) ||
                !world.Contains(eye)) return false;
            feet = FeetBelow(world, eye);
            return true;
        }

        BlockPosition FeetBelow(VoxelWorld world, BlockPosition eye)
        {
            for (int y = 1; y <= 3 && eye.Y >= y; y++)
            {
                var below = NpcNavigation.Offset(eye, 0, -y, 0);
                if (world.Contains(below) && worldManager.Registry.Get(world.GetBlock(below)).HasGroundCollider)
                    return NpcNavigation.Offset(below, 0, 1, 0);
            }
            return eye;
        }

        public SurvivalCommandResult TrySubmitUse(BlockPosition targetBlock, BlockPosition placement, out bool requestSentToHost, int placementState = 0)
        {
            var c = DescribeUse(targetBlock, placement);
            var decision = UseVerbResolver.Resolve(c);
            requestSentToHost = false;
            var cell = c.Target;
            int slot = FocusedSlot;
            switch (decision.Trigger)
            {
                case UseVerb.None when c.Rest == RestOutcome.TooFar:
                case UseVerb.Sit:
                case UseVerb.Sleep:
                    return SubmitRest(cell, out requestSentToHost);
                case UseVerb.OpenDoor:
                case UseVerb.CloseDoor:
                    return SubmitDoor(cell, c.Block.Value, out requestSentToHost);
                case UseVerb.OpenContainer:
                case UseVerb.OpenStation:
                    return OpenStorageOrStation(cell, c.Block.Value, out requestSentToHost);
                case UseVerb.DrinkWater:
                    WorldDrinkRequested?.Invoke();
                    return LastCommandResult = SurvivalCommandResult.Accept(SurvivalCommandKind.None, 0);
                case UseVerb.Strip:
                    return TrySubmitStripLog(cell, out requestSentToHost, slot);
                case UseVerb.Refuel:
                    return TryRefuelLantern(cell, c.Block == BlockRegistry.Fireplace
                        ? LanternSupplies.PlacedFireplace : LanternSupplies.PlacedLantern, slot, out requestSentToHost);
                case UseVerb.DirtPath:
                case UseVerb.GravelPath:
                case UseVerb.StonePath:
                case UseVerb.RemovePath:
                    return SubmitPath(c, slot, out requestSentToHost);
                case UseVerb.Till:
                    return TrySubmitTill(cell, out requestSentToHost, slot);
                case UseVerb.Plant:
                case UseVerb.PlantGarden:
                case UseVerb.Gather:
                case UseVerb.Compost:
                case UseVerb.Tend:
                case UseVerb.Retrieve:
                case UseVerb.ChangeRoute:
                    return TrySubmitPlantSeed(cell, out requestSentToHost, slot);
                case UseVerb.Fill:
                    return TrySubmitFillBucket(cell, out requestSentToHost, slot);
                case UseVerb.Pour:
                    return TrySubmitPourBucket(placement, out requestSentToHost, slot);
                case UseVerb.Eat:
                case UseVerb.Drink:
                case UseVerb.Bandage:
                    return TrySubmitUseConsumable(out requestSentToHost, slot);
                case UseVerb.Place:
                    return TrySubmitPlace(placement, out requestSentToHost, slot, placementState);
                default:
                    var reason = decision.Hint switch
                    {
                        UseHint.NoBenefit => SurvivalCommandFailureReason.NoConsumableBenefit,
                        UseHint.MoveCloser => SurvivalCommandFailureReason.OutOfReach,
                        UseHint.NeedsWater => SurvivalCommandFailureReason.TillRequiresWater,
                        UseHint.CannotPlace => SurvivalCommandFailureReason.PlacementRejected,
                        _ => SurvivalCommandFailureReason.NotPlaceable
                    };
                    return CompleteLocalCommand(SurvivalCommandResult.Reject(SurvivalCommandKind.None, reason, 0), cell);
            }
        }

        SurvivalCommandResult OpenStorageOrStation(BlockPosition targetBlock, BlockId block, out bool requestSentToHost)
        {
            // A second grip click before a reply must not replace the visit the
            // first reply is about to display.
            foreach (var pending in pendingCommandRequests)
            {
                if (pending.Value.kind is not (SurvivalCommandKind.ContainerOpen or SurvivalCommandKind.StationOpen))
                    continue;
                requestSentToHost = false;
                return SurvivalCommandResult.RequestSent(pending.Value.kind, pending.Key);
            }
            if (ContainerInventoryStore.IsContainerBlock(block))
                return SubmitContainerCommand(SurvivalCommandKind.ContainerOpen, targetBlock, -1, default, out requestSentToHost);
            if (StationProximity.TryGetActiveStation(ResolveWorldOrNull(), targetBlock, out CraftingStation type) &&
                !SmeltingStationModel.IsTimedStation(type))
            {
                // Browsing instant recipes is local. The host rechecks proximity, inputs
                // and output capacity on every craft, including after the table is removed.
                requestSentToHost = false;
                if (!WithinStationReach(ResolveLocalClientId(), targetBlock))
                    return CompleteLocalCommand(SurvivalCommandResult.Reject(SurvivalCommandKind.StationOpen,
                        SurvivalCommandFailureReason.OutOfReach, 0), targetBlock);
                LastCommandResult = SurvivalCommandResult.Accept(SurvivalCommandKind.StationOpen, requestId: 0);
                StationOpenRequested?.Invoke(targetBlock, type);
                return LastCommandResult;
            }
            return TrySubmitStationOpen(targetBlock, out requestSentToHost);
        }
    }
}
