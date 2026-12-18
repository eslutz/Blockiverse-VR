using Blockiverse.Voxel;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        SurvivalCommandResult SubmitDoor(BlockPosition position, BlockId current, out bool requestSentToHost)
        {
            const SurvivalCommandKind kind = SurvivalCommandKind.ToggleDoor;
            requestSentToHost = false;
            // Sending the observed state prevents simultaneous attempts to open the
            // same door from turning into an open followed by an accidental close.
            int expectedOpen = Furniture.IsOpen(current) ? 1 : 0;
            if (!IsActiveClientOnly())
                return CompleteLocalCommand(ProcessDoor(ResolveLocalClientId(), 0, position, expectedOpen, false), position);

            if (chunkAuthoritySync != null && !chunkAuthoritySync.HasHostGenerationSnapshotForSession)
                return LastCommandResult = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.AwaitingHostWorldSnapshot);
            uint requestId = AllocateCommandRequestId();
            if (!SendBlockCommandRequest(kind, requestId, position, expectedOpen))
                return RejectPendingCommandLimit(kind, requestId);
            requestSentToHost = true;
            return LastCommandResult = SurvivalCommandResult.RequestSent(kind, requestId);
        }

        SurvivalCommandResult ProcessDoor(ulong clientId, uint requestId, BlockPosition position, int expectedOpen, bool sendResponse)
        {
            const SurvivalCommandKind kind = SurvivalCommandKind.ToggleDoor;
            if (TryRejectDuplicate(clientId, requestId, kind, sendResponse, out var failure) ||
                TryRejectSurvivalCommandForWorldMode(clientId, requestId, kind, sendResponse, out failure) ||
                TryRejectOutOfReach(clientId, requestId, kind, position, sendResponse, out failure))
                return failure;

            var world = ResolveWorld();
            var block = world.Bounds.Contains(position) ? world.GetBlock(position) : BlockRegistry.Air;
            bool open = Furniture.IsOpen(block);
            bool blocked = open && (Occupied(position) ||
                Furniture.TryPartner(position, block, out var partner, out _) &&
                Occupied(partner));
            bool Occupied(BlockPosition at)
            {
                if (IsBlockOccupiedByPlayer(at, clientId, false)) return true;
                if (population == null) return false;
                foreach (var actor in population.Actors)
                    if (actor.Feet == at || actor.InteractionCell == at) return true;
                return false;
            }
            if (!Furniture.IsDoor(block) || (open ? 1 : 0) != expectedOpen || blocked ||
                !ResolveChunkAuthoritySync().TrySubmitMutation(
                    new BlockMutationRequest(clientId, position, Furniture.Toggle(block), block), out _, out _,
                    BlockMutationSubmissionKind.SurvivalCommand).Accepted)
            {
                var denied = SurvivalCommandResult.Reject(kind, SurvivalCommandFailureReason.MutationRejected, requestId);
                SendCommandFailure(clientId, denied, sendResponse);
                return denied;
            }
            var result = SurvivalCommandResult.Accept(kind, requestId);
            SendCommandResult(clientId, result, sendResponse);
            return LastCommandResult = result;
        }
    }
}
