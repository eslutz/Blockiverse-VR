using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        // Preserve press order across asynchronous host replies. A rejected
        // request, auto-collection, Belt change or UI click cannot take the item.
        readonly struct Press
        {
            public readonly Role Hand;
            public readonly ulong Order;
            public readonly UseVerb Use;
            public readonly TakeVerb Take;
            public readonly float Sent;
            public readonly Vector3 From;
            public readonly ItemId Item;
            public Press(Role hand, ulong order, UseVerb use = default, TakeVerb take = default,
                Vector3 from = default, ItemId item = default)
            {
                Hand = hand;
                Order = order;
                Use = use;
                Take = take;
                Sent = Time.unscaledTime;
                From = from;
                Item = item;
            }
        }

        ulong pressOrder, lastAct;
        readonly Dictionary<uint, Press> commands = new();
        readonly Dictionary<uint, Press> edits = new();
        readonly Dictionary<uint, Press> requests = new();
        readonly List<uint> stale = new();
        Press? pendingRest;

        void ClearEdits() => edits.Clear();
        void ResetActions()
        {
            edits.Clear();
            commands.Clear();
            requests.Clear();
            pendingRest = null;
            lastAct = pressOrder = 0;
        }

        void ExpireActions()
        {
            float threshold = Time.unscaledTime - MultiplayerSurvivalSync.PendingCommandRequestTimeoutSeconds;
            if (pendingRest.HasValue && pendingRest.Value.Sent < threshold) pendingRest = null;
            RemoveStale(commands);
            RemoveStale(requests);
            void RemoveStale(Dictionary<uint, Press> pending)
            {
                if (pending.Count == 0) return;
                foreach (var pair in pending)
                    if (pair.Value.Sent < threshold) stale.Add(pair.Key);
                foreach (uint key in stale) pending.Remove(key);
                stale.Clear();
            }
        }

        void Accepted(Press press)
        {
            if (inputRig == null) return;
            if (press.Use == UseVerb.Place) InteractionLearning.Placed();
            if (press.Take == TakeVerb.Break) InteractionLearning.Mined();
            if (press.Take == TakeVerb.PickUp && groundPresenter != null)
                groundPresenter.Summon(press.Item, press.From, inputRig.AnchorFor(press.Hand));
            if (press.Use != UseVerb.None) InteractionLearning.Complete(Lesson.Use);
            if (press.Take != TakeVerb.None) InteractionLearning.Complete(Lesson.Take);
            if (press.Order <= lastAct) return;
            lastAct = press.Order;
            if (miningHand != press.Hand && (mining || tunnelling)) CancelMining();
            inputRig.DidAct(press.Hand);
        }

        void CommandFinished(SurvivalCommandResult result, BlockPosition position)
        {
            if (result.CommandKind is SurvivalCommandKind.PickupItem or SurvivalCommandKind.CollectItem &&
                result.Accepted && inputRig != null)
                inputRig.Coach.Collected = true;
            if (result.CommandKind == SurvivalCommandKind.HarvestResource && result.Accepted)
                InteractionLearning.Mined();
            if (result.RequestId == tunnelRequest && tunnelRequest != 0)
            {
                tunnelRequest = 0;
                if (!result.Accepted) CancelMining();
            }
            if (result.RequestId != 0 && commands.Remove(result.RequestId, out var press) && result.Accepted)
                Accepted(press);
        }

        void EditFinished(uint id, bool accepted)
        {
            if (edits.Remove(id, out var press) && accepted) Accepted(press);
        }

        void NpcFinished(uint id, bool accepted)
        {
            if (requests.Remove(id, out var press) && accepted) Accepted(press);
        }

        void RestFinished(bool accepted)
        {
            if (pendingRest is not { } press) return;
            pendingRest = null;
            if (accepted) Accepted(press);
        }

        void Complete(Press press, SurvivalCommandResult result, bool sent)
        {
            if (result.Accepted) Accepted(press);
            else if (sent && result.PendingHostValidation)
            {
                if (result.RequestId != 0) commands[result.RequestId] = press;
                else if (press.Use is UseVerb.Sleep or UseVerb.Sit) pendingRest = press;
            }
        }

        void Creative(Press press, bool submitted)
        {
            if (!submitted) return;
            var result = interactionController.LastMutationResult;
            if (result.Accepted) Accepted(press);
            else if (result.PendingHostValidation) edits[result.RpcRequestId] = press;
        }

        void OnUse(Hand hand)
        {
            var aim = hand.Aim;
            var c = aim.Context;
            var action = aim.Decision.Trigger;
            var press = new Press(hand.Role, ++pressOrder, action);
            switch (action)
            {
                case UseVerb.Select: return;
                case UseVerb.None:
                    if (aim.Decision.Hint != UseHint.None) AimFeedback?.Invoke(aim);
                    return;
                case UseVerb.ApplyTool:
                    if (interactionController.ApplyTool(c.Target)) Accepted(press);
                    return;
                case UseVerb.Visit:
                case UseVerb.Care:
                    if (!c.Actor.HasValue || !survivalSync.CanInspectNpc) return;
                    survivalSync.InspectNpc(c.Actor.Value.Id);
                    Accepted(press);
                    return;
                case UseVerb.Identify:
                    AimFeedback?.Invoke(aim);
                    Accepted(press);
                    return;
                case UseVerb.Strike:
                case UseVerb.Feed:
                case UseVerb.RecoverPack:
                case UseVerb.MarkExit:
                case UseVerb.RestoreHearth:
                    SubmitNpc(press, c.Actor?.Id ?? 0, action switch
                    {
                        UseVerb.Feed => NpcRequest.Feed,
                        UseVerb.Strike => NpcRequest.Strike,
                        UseVerb.RecoverPack => NpcRequest.Table,
                        UseVerb.MarkExit => NpcRequest.MarkExit,
                        _ => NpcRequest.Restore
                    });
                    return;
                case UseVerb.Eat:
                case UseVerb.Drink:
                case UseVerb.Bandage:
                    Complete(press, survivalSync.TrySubmitUseConsumable(out var consumed), consumed);
                    return;
            }

            if (c.Creative)
                Creative(press, interactionController.TryPlaceBlock(c.Target, aim.Normal));
            else if (c.Block.HasValue && !(pendingRest.HasValue && action is UseVerb.Sleep or UseVerb.Sit))
                Complete(press, survivalSync.TrySubmitUse(c.Target, c.Placement, out var sent), sent);
        }

        bool SubmitNpc(Press press, int actor, NpcRequest request)
        {
            if (!survivalSync.TryInteractNpc(actor, request)) return false;
            if (survivalSync.GuestActions) requests[survivalSync.LastNpcRequest] = press;
            else Accepted(press);
            return true;
        }

        void OnTake(Hand hand)
        {
            var aim = hand.Aim;
            var c = aim.Context;
            var press = new Press(hand.Role, ++pressOrder, take: aim.Decision.Grip, from: aim.Point, item: aim.Pickup);
            switch (aim.Decision.Grip)
            {
                case TakeVerb.Stop:
                    CancelMining();
                    Accepted(press);
                    break;
                case TakeVerb.PickUp:
                    Complete(press, survivalSync.TrySubmitPickup(c.Drop, out var sent), sent);
                    break;
                case TakeVerb.Mine:
                    if (StartMining(hand)) Accepted(press);
                    break;
                case TakeVerb.Break:
                    Creative(press, interactionController.TryBreakBlock(c.TakeTarget));
                    break;
            }
        }
    }
}
