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
            miningTarget = aim.Context.TakeTarget;
            miningBlock = aim.Context.Solid.Value;
            miningPoint = aim.Point;
            miningSlot = survivalSync.SelectedHotbarSlotIndex;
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
            if (inputRig == null || !hand.Ready || !inputRig.CanInteract(miningHand) ||
                inputRig.ActingHand != miningHand || !SurvivalInteractionActive ||
                survivalSync.SelectedHotbarSlotIndex != miningSlot || survivalSync.LocalEquippedItemId != miningItem)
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
                if (Time.time >= nextMineCueTime)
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

        void UpdateSeat()
        {
            if (inputRig == null) return;
            var seat = survivalSync != null ? survivalSync.LocalSeat : null;
            bool resting = survivalSync != null && survivalSync.LocalResting;
            if (resting && (inputRig.StandPressed || inputRig.UpPressed))
            {
                survivalSync.LeaveFurniture();
                seat = null;
            }
            inputRig.Sitting = seat.HasValue;
            inputRig.Resting = survivalSync != null && survivalSync.LocalResting;
            if (!seat.HasValue) { occupiedSeat = null; return; }
            var origin = inputRig.GetComponent<Unity.XR.CoreUtils.XROrigin>();
            if (origin == null || origin.Camera == null) return;
            var p = seat.Value;
            var eye = origin.Camera.transform.position;
            var center = new Vector3(p.X + .5f, p.Y + .5f, p.Z + .5f);
            if (occupiedSeat == seat)
            {
                // A physical step or locomotion off the seat also stands up.
                if (Vector3.ProjectOnPlane(eye - center, Vector3.up).sqrMagnitude > .64f)
                    survivalSync.LeaveFurniture();
                return;
            }
            // Move the XR origin once. Never animate the tracked head, change
            // viewing direction, or drag a player back after they step away.
            var controller = inputRig.CharacterController;
            bool enabled = controller != null && controller.enabled;
            if (enabled) controller.enabled = false;
            try
            {
                center.y += origin.CameraInOriginSpaceHeight;
                if (origin.MoveCameraToWorldLocation(center)) occupiedSeat = seat;
                else survivalSync.LeaveFurniture();
            }
            finally { if (enabled) controller.enabled = true; }
        }
    }
}
