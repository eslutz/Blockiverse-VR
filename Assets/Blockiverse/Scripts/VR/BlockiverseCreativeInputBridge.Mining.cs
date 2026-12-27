using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        const float MineHitCueIntervalSeconds = .4f;
        const float AimGrace = .2f;
        Role miningHand;
        uint miningGeneration;
        int miningSlot;
        string miningItem;
        bool mining, tunnelling;
        BlockPosition miningTarget;
        BlockId miningBlock;
        Vector3 miningPoint;
        float miningElapsedSeconds, miningRequiredSeconds, nextMineCueTime, aimLost;
        uint tunnelRequest;
        float tunnelStart;

        bool StartMining(Hand hand)
        {
            var aim = hand.Aim;
            if (!hand.Ready || !aim.Context.Solid.HasValue || !aim.Harvest.Succeeded ||
                !SurvivalInteractionActive || !inputRig.CanInteract(hand.Role)) return false;
            ResetSwings();
            CancelMining();
            mining = inputRig.Mining = true;
            miningHand = hand.Role;
            miningGeneration = inputRig.InteractionGeneration(miningHand);
            miningTarget = aim.Context.TakeTarget;
            miningBlock = aim.Context.Solid.Value;
            miningPoint = aim.Point;
            miningSlot = survivalSync.FocusedSlot;
            miningItem = survivalSync.LocalEquippedItemId;
            miningElapsedSeconds = aimLost = 0f;
            miningRequiredSeconds = Mathf.Max(.001f, aim.Harvest.WorkRequired / (float)MiningFormula.TicksPerSecond);
            nextMineCueTime = Time.time;
            RaiseMiningProgress();
            return true;
        }

        void TickMining()
        {
            if (!mining && !tunnelling) return;
            var hand = For(miningHand);
            if (inputRig == null || !hand.Ready || !inputRig.CanDeliver(miningHand, miningGeneration) ||
                !inputRig.CanInteract(miningHand) ||
                inputRig.ActingHand != miningHand || !SurvivalInteractionActive ||
                survivalSync.FocusedSlot != miningSlot || survivalSync.LocalEquippedItemId != miningItem)
            {
                CancelMining();
                return;
            }

            bool held = inputRig.TakeHeld(miningHand);
            var current = hand.Aim.Context;
            if (tunnelling)
            {
                if (!held || Time.unscaledTime - tunnelStart > MultiplayerSurvivalSync.PendingCommandRequestTimeoutSeconds)
                    CancelMining();
                else if (tunnelRequest == 0 && current.Solid.HasValue &&
                    (current.TakeTarget != miningTarget || current.Solid.Value != miningBlock))
                    StartMining(hand);
                return;
            }
            if (current.Solid != miningBlock || current.TakeTarget != miningTarget)
            {
                aimLost += Time.deltaTime;
                if (aimLost <= AimGrace) return;
                CancelMining();
                if (held)
                {
                    if (!StartMining(hand)) BeginTunnel(0);
                }
                return;
            }

            aimLost = 0;
            miningPoint = hand.Aim.Point;
            miningElapsedSeconds += Time.deltaTime;
            RaiseMiningProgress();
            if (miningElapsedSeconds < miningRequiredSeconds)
            {
                if (Time.deltaTime > 0 && Time.time >= nextMineCueTime)
                {
                    nextMineCueTime = Time.time + MineHitCueIntervalSeconds;
                    PlayMineStrikeFeedback();
                }
                return;
            }
            CancelMining();
            inputRig.PressingHand = miningHand;
            try
            {
                var result = survivalSync.TrySubmitHarvest(miningTarget, out var sent);
                if (held && (result.Accepted || sent))
                    BeginTunnel(sent ? result.RequestId : 0);
            }
            finally { inputRig.PressingHand = null; }
        }

        void BeginTunnel(uint id)
        {
            tunnelling = inputRig.Mining = true;
            tunnelStart = Time.unscaledTime;
            tunnelRequest = id;
        }

        void CancelMining()
        {
            bool wasMining = mining;
            mining = tunnelling = false;
            if (inputRig != null) inputRig.Mining = false;
            tunnelRequest = 0;
            if (wasMining) MiningProgressCleared?.Invoke();
        }

        void UpdateProgress()
        {
            if (mining)
            {
                ref var aim = ref For(miningHand).Aim;
                aim.Contact = miningTarget;
                aim.Context.Solid = miningBlock;
                aim.Point = miningPoint;
                aim.Progress = Mathf.Clamp01(miningElapsedSeconds / miningRequiredSeconds);
                aim.Visible = true;
            }
            else if (swingCell.HasValue)
            {
                ref var aim = ref For(swingHand).Aim;
                if (!For(swingHand).Ready) return;
                aim.Contact = swingCell;
                aim.Progress = swingProgress;
                aim.Point = swingContact;
                aim.Visible = true;
                aim.Context.Solid = swingBlock;
            }
        }

        void PlayMineStrikeFeedback()
        {
            var haptics = miningHand == Role.Left ? inputRig.LeftControllerHaptics : inputRig.RightControllerHaptics;
            haptics?.SendPattern(BlockiverseHapticPattern.MiningImpact);
            audioBinding.Resolve(this, ref audioCuePlayer);
            vfxBinding.Resolve(this, ref vfxCuePlayer);

            var worldCenter = new Vector3(miningTarget.X + 0.5f, miningTarget.Y + 0.5f, miningTarget.Z + 0.5f);
            BlockiverseAudioCue cue = interactionController != null &&
                                      interactionController.TryGetBlock(miningTarget, out BlockId targetBlock)
                ? BlockiverseBlockFeedbackCues.ToolHitForBlock(BlockRegistry.Default, targetBlock)
                : BlockiverseAudioCue.ToolHitSoft;
            if (audioCuePlayer != null)
                audioCuePlayer.PlayCueAt(cue, worldCenter);
            if (vfxCuePlayer != null)
                vfxCuePlayer.PlayCue(BlockiverseVfxCue.BlockChipBurst, worldCenter);
        }

        void RaiseMiningProgress()
        {
            if (miningRequiredSeconds <= 0f)
                return;

            MiningProgressChanged?.Invoke(
                miningTarget,
                miningElapsedSeconds,
                miningRequiredSeconds);
        }

        BlockPosition? occupiedSeat;

        bool StandOnFloor(BlockPosition feet)
        {
            if (inputRig == null || !inputRig.TrySetSeatPose(feet, false)) return false;
            occupiedSeat = null;
            return true;
        }

        // Only turn on entry, never while seated or on a bed. A fixed cardinal
        // order breaks ties between tables, independent of the approach angle.
        Vector3 TableDirection(BlockPosition seat)
        {
            if (interactionController == null || survivalSync.LocalSeat == null) return default;
            for (int distance = 1; distance <= 2; distance++)
                for (int side = 0; side < 4; side++)
                {
                    int x = side == 0 ? 1 : side == 1 ? -1 : 0;
                    int z = side == 2 ? 1 : side == 3 ? -1 : 0;
                    var point = new BlockPosition(seat.X + x * distance, seat.Y, seat.Z + z * distance);
                    if (!interactionController.TryGetBlock(point, out var block)) continue;
                    if (block != BlockRegistry.Table && block != BlockRegistry.BuildTable) continue;
                    if (distance == 2 && (!interactionController.TryGetBlock(
                        new BlockPosition(seat.X + x, seat.Y, seat.Z + z), out var between) ||
                        between != BlockRegistry.Air)) continue;
                    return new Vector3(x, 0, z);
                }
            return default;
        }

        void UpdateSeat()
        {
            if (inputRig == null) return;
            if (survivalSync != null && survivalSync.LocalResting && inputRig.StandPressed)
                survivalSync.LeaveFurniture();

            // A guest remains seated until the host has reserved a safe exit.
            var seat = survivalSync != null ? survivalSync.LocalSeat ?? survivalSync.LocalBed : null;
            inputRig.Resting = survivalSync != null && survivalSync.LocalResting;
            if (!seat.HasValue)
            {
                occupiedSeat = null;
                inputRig.SetSeated(false);
                return;
            }
            if (occupiedSeat != seat && inputRig.TrySetSeatPose(seat.Value, true, TableDirection(seat.Value)))
                occupiedSeat = seat;
        }
    }
}
