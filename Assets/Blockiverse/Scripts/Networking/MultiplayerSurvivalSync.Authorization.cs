using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        bool TryRejectOutOfReach(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            BlockPosition targetPosition,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            // Local commands and offline simulation have no remote sender. On either
            // kind of listening host, a missing player is never an unrestricted edit.
            if (!sendResponse || !CanProcessHostRequests())
                return false;

            if (TryResolveClientWorldPosition(clientId, out Vector3 requesterPosition) &&
                IsBlockWithinInteractionReach(requesterPosition, targetPosition))
                return false;

            result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.OutOfReach, requestId);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        // All direct, host and dedicated operations enter here. Closing a visit
        // remains legal after the player has left reach or the world has changed.
        bool TryRejectCommand(ulong client, uint id, SurvivalCommandKind kind, bool remote,
            out SurvivalCommandResult failure, BlockPosition? target = null, bool alreadyReserved = false)
        {
            failure = default;
            if (!alreadyReserved && TryRejectDuplicate(client, id, kind, remote, out failure))
                return true;
            if (kind is SurvivalCommandKind.ContainerClose or SurvivalCommandKind.StationClose)
                return false;
            if (TryRejectSurvivalCommandForWorldMode(client, id, kind, remote, out failure))
                return true;
            return target.HasValue && TryRejectOutOfReach(client, id, kind, target.Value, remote, out failure);
        }

        SurvivalCommandResult PublishInventoryChange(ulong client, SurvivalCommandResult result, bool remote)
        {
            SendInventorySnapshot(client);
            SendCommandResult(client, result, remote);
            RefreshLocalInventoryReference();
            LastCommandResult = result;
            return result;
        }

        bool TryRejectSurvivalCommandForWorldMode(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            var context = worldManager;
            if (sendResponse ? context != null && context.GameMode == WorldGameMode.Survival : Capabilities.HasInventory)
                return false;

            result = SurvivalCommandResult.Reject(commandKind, SurvivalCommandFailureReason.GameModeRejected, requestId);
            SendCommandFailure(clientId, result, sendResponse);
            return true;
        }

        // Reject a stale action and send the latest stack before replying. A delayed
        // click must never consume, repair, drop or swap whatever replaced the old item.
        bool MatchesSnapshot(ulong clientId, ItemStack actual, ItemStack expected)
        {
            // The host burns held lamps continuously but sends only whole-percent
            // updates. Allow ordinary drift within one pulse, never an increase in
            // charge or replacement of the stack. Operations use actual, not expected.
            if (actual.Equals(expected) || LanternSupplies.WithinBurnUpdate(actual, expected))
                return true;

            SendInventorySnapshot(clientId);
            return false;
        }

        bool TryRejectDuplicate(
            ulong clientId,
            uint requestId,
            SurvivalCommandKind commandKind,
            bool sendResponse,
            out SurvivalCommandResult result)
        {
            result = default;

            if (requestId == 0)
                return false;

            ProcessedRequestWindow processedRequests = GetProcessedRequests(clientId);
            if (!processedRequests.Add(requestId))
            {
                result = SurvivalCommandResult.DuplicateResult(commandKind, requestId);
                SendInventorySnapshot(clientId);
                SendSharedCrateSnapshot(clientId);
                SendCommandResult(clientId, result, sendResponse);
                return true;
            }

            return false;
        }

        void SendCommandFailure(ulong clientId, SurvivalCommandResult result, bool sendResponse)
        {
            RejectedCommandCount++;
            SendCommandResult(clientId, result, sendResponse);
            LastCommandResult = result;
        }

        ProcessedRequestWindow GetProcessedRequests(ulong clientId)
        {
            if (!processedRequestsByClientId.TryGetValue(clientId, out ProcessedRequestWindow processedRequests))
            {
                processedRequests = new ProcessedRequestWindow();
                processedRequestsByClientId.Add(clientId, processedRequests);
            }

            return processedRequests;
        }
    }
}
