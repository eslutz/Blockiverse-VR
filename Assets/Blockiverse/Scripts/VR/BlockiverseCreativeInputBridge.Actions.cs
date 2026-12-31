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
            public readonly uint Generation;
            public readonly ulong Order;
            public readonly UseVerb Use;
            public readonly TakeVerb Take;
            public readonly float Sent;
            public readonly Vector3 From;
            public readonly ItemId Item;
            public readonly int Actor;
            public Press(BlockiverseInputRig rig, Role hand, ulong order, UseVerb use = default, TakeVerb take = default,
                Vector3 from = default, ItemId item = default, int actor = 0)
            {
                Hand = hand;
                Generation = rig.InteractionGeneration(hand);
                Order = order;
                Use = use;
                Take = take;
                Sent = Time.unscaledTime;
                From = from;
                Item = item;
                Actor = actor;
            }
        }

        ulong pressOrder, leftAccepted, rightAccepted;
        readonly Dictionary<uint, Press> commands = new();
        readonly Dictionary<uint, Press> edits = new();
        readonly Dictionary<uint, Press> requests = new();
        readonly List<uint> stale = new();
        Press? pendingRest;
        int resultActor;
        float resultUntil;
        string resultText;

        void ClearEdits() => edits.Clear();
        void ResetActions()
        {
            edits.Clear();
            commands.Clear();
            requests.Clear();
            resultActor = 0;
            resultText = null;
            pendingRest = null;
            leftAccepted = rightAccepted = pressOrder = 0;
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
#if UNITY_EDITOR || DEBUG
            if (BlockiverseTrace.Enabled)
                BlockiverseTrace.Write("pointer", "accepted",
                    $"{{\"hand\":\"{press.Hand}\",\"use\":\"{press.Use}\",\"take\":\"{press.Take}\",\"order\":{press.Order}}}");
#endif
            if (inputRig == null || !inputRig.CanDeliver(press.Hand, press.Generation)) return;
            ref ulong accepted = ref (press.Hand == Role.Left ? ref leftAccepted : ref rightAccepted);
            if (press.Order <= accepted) return;
            accepted = press.Order;
            if (press.Use == UseVerb.Place) InteractionLearning.Placed();
            if (press.Take == TakeVerb.Break) InteractionLearning.Mined();
            if (press.Take == TakeVerb.PickUp && groundPresenter != null)
                groundPresenter.Summon(press.Item, press.From, inputRig.AnchorFor(press.Hand));
            if (press.Use != UseVerb.None) InteractionLearning.Complete(Lesson.Use);
            if (press.Take != TakeVerb.None) InteractionLearning.Complete(Lesson.Take);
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

        void EditFinished(uint id, bool accepted, BlockChange change)
        {
            if (edits.Remove(id, out var press) && accepted) Accepted(press);
        }

        void NpcFinished(uint id, bool accepted, string line)
        {
            if (requests.Remove(id, out var press)) WorldReply(press, accepted, line);
        }

        // Use the original press for local and delayed replies, even when the
        // other hand is now active or the creature has left the ray.
        void WorldReply(Press press, bool accepted, string line)
        {
            if (accepted) Accepted(press);
            if (press.Use == UseVerb.Strike && inputRig != null && inputRig.CanDeliver(press.Hand, press.Generation))
                inputRig.StrikeFeedback(press.Hand, accepted);
            if (string.IsNullOrEmpty(line)) return;
            if (press.Use == UseVerb.Strike)
            {
                resultActor = press.Actor;
                resultText = line;
                resultUntil = Time.unscaledTime + .8f;
            }
            AimFeedback?.Invoke(new InteractionAim { Response = line, Refused = !accepted });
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
            var press = new Press(inputRig, hand.Role, ++pressOrder, action, actor: c.Actor?.Id ?? 0);
            switch (action)
            {
                case UseVerb.Select: return;
                case UseVerb.None:
                    if (c.Actor is { } target && target.Kind.Hostile()) inputRig.StrikeFeedback(hand.Role, false);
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
                    SubmitNpc(press, action switch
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
                    if (hand.HeldSlot < 0 || hand.HeldSlot != survivalSync.HandSlot(hand.Role == Role.Left) ||
                        hand.InventoryRevision != survivalSync.LocalInventory.Revision ||
                        survivalSync.LocalInventory.GetSlot(hand.HeldSlot) != c.Held) return;
                    InvalidateFoodApproach();
                    Complete(press, survivalSync.TrySubmitUseConsumable(out var consumed, hand.HeldSlot), consumed);
                    return;
            }

            if (c.Creative)
                Creative(press, interactionController.TryPlaceBlock(c.Target, aim.Normal, aim.PlacementState));
            else if (c.Block.HasValue && !(pendingRest.HasValue && action is UseVerb.Sleep or UseVerb.Sit))
                Complete(press, survivalSync.TrySubmitUse(c.Target, c.Placement, out var sent, aim.PlacementState), sent);
        }

        bool SubmitNpc(Press press, NpcRequest request)
        {
            bool accepted = survivalSync.TryInteractNpc(press.Actor, request, out var reply,
                request == NpcRequest.Strike ? press.Hand == Role.Left : (bool?)null);
            if (accepted && survivalSync.GuestActions) requests[survivalSync.LastNpcRequest] = press;
            else WorldReply(press, accepted, reply.Text);
            return accepted;
        }

        void OnTake(Hand hand)
        {
            var aim = hand.Aim;
            var c = aim.Context;
            var press = new Press(inputRig, hand.Role, ++pressOrder, take: aim.Decision.Grip, from: aim.PickupOrigin, item: aim.Pickup);
            switch (aim.Decision.Grip)
            {
                case TakeVerb.Stop:
                    CancelMining();
                    Accepted(press);
                    break;
                case TakeVerb.PickUp:
                    Complete(press, survivalSync.TrySubmitPickup(c.Drop, out var sent, hand.Role == Role.Left), sent);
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
