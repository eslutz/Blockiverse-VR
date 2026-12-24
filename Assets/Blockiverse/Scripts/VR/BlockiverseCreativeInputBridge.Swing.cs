using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        readonly MiningSwing leftSwing = new(), rightSwing = new();
        BlockPosition? swingCell;
        BlockiverseControllerRole swingHand;
        float swingProgress;
        Press swingPress;
        BlockId swingBlock;
        Vector3 swingContact;
        float swingVolume;
        uint strokeGroup;
        double nextSwing, swingExpiry;
        (int leftSlot, string leftItem, int rightSlot, string rightItem, bool single) swingSelection;

        bool SwingEnabled => SurvivalInteractionActive &&
            (comfortSettings == null || comfortSettings.SwingEnabled);

        void ClearSwingProgress()
        {
            if (!swingCell.HasValue) return;
            swingCell = null;
            swingProgress = 0;
            MiningProgressCleared?.Invoke();
        }

        void ResetSwings()
        {
            leftStrike = rightStrike = default;
            leftSwing.Reset();
            rightSwing.Reset();
            ClearSwingProgress();
        }

        void ConfirmSwing(BlockPosition position, uint group)
        {
            if (group != strokeGroup || swingCell != position || inputRig == null || !SwingEnabled) return;
            Accepted(swingPress);
        }

        void OnSwingProgress(BlockPosition position, uint group, int earned, int required)
        {
            if (group != strokeGroup || swingCell != position || !SwingEnabled) return;
            if (required <= 0 || earned >= required)
            {
                ClearSwingProgress();
                return;
            }

            // Haptics and chips respond on contact. Only a confirmed partial hit
            // gets a tap. The final harvest owns its material break or refusal.
            swingProgress = earned / (float)required;
            ConfirmSwing(position, group);
            audioBinding.Resolve(this, ref audioCuePlayer);
            audioCuePlayer?.PlayCueAt(BlockiverseBlockFeedbackCues.ToolHitForBlock(BlockRegistry.Default, swingBlock),
                swingContact, swingVolume);
            MiningProgressChanged?.Invoke(position, earned, required);
        }

        void TickSwing()
        {
            // A transient loss of aim pauses sampling without extending the life
            // of a confirmed stroke. Menus and lost input cancel the job.
            if (inputRig == null || inputRig.HeadPoseDriver == null || inputRig.InputSuspended ||
                inputRig.PanelOwnsInput || !BlockiverseRuntimeState.AllowWorldInput || interactionController == null)
            {
                ResetSwings();
                return;
            }

            double now = Time.unscaledTimeAsDouble;
            var selection = (survivalSync.HandSlot(true), survivalSync.HandItem(true),
                survivalSync.HandSlot(false), survivalSync.HandItem(false), inputRig.SingleControllerEnabled);
            if (selection != swingSelection)
            {
                ResetSwings();
                swingSelection = selection;
            }
            if (swingCell is BlockPosition current && (now >= swingExpiry ||
                !interactionController.TryGetBlock(current, out var block) || block != swingBlock))
                ClearSwingProgress();
            SampleHand(BlockiverseControllerRole.Right, rightSwing, now);
            SampleHand(BlockiverseControllerRole.Left, leftSwing, now);
        }

        void SampleHand(BlockiverseControllerRole role, MiningSwing detector, double now)
        {
            bool left = role == BlockiverseControllerRole.Left;
            var anchor = inputRig.AnchorFor(role);
            string tool = survivalSync.HandTool(left);
            bool eligible = inputRig.CanInteract(role) && anchor != null && anchor.IsTracked &&
                !inputRig.Teleporting(BlockiverseControllerRole.Left) && !inputRig.Teleporting(BlockiverseControllerRole.Right);
            int slot = survivalSync.HandSlot(left);
            if (eligible && slot >= 0 && Blockiverse.Survival.FieldGear.Power(survivalSync.LocalInventory.GetSlot(slot).ItemId) > 0)
            {
                detector.Reset();
                SampleFieldGear(role, anchor.transform, now);
                return;
            }
            if (left) leftStrike = default;
            else rightStrike = default;
            if (!eligible || (tool == null && survivalSync.HandItem(left) != null))
            {
                detector.Reset();
                return;
            }
            if (!detector.Sample(anchor.transform, tool, now, out var hit) || now < nextSwing ||
                !interactionController.TryGetBlock(hit.Cell, out var block) || block == BlockRegistry.Air ||
                !survivalSync.CanSwingAt(hit.Cell, left))
                return;

            Vector3 head = inputRig.HeadPoseDriver.transform.position;
            Vector3 path = hit.Point - head;
            if (Physics.Raycast(head, path.normalized, out var obstruction, path.magnitude - .005f,
                BlockiverseProject.InteractionLayerMask, QueryTriggerInteraction.Ignore))
            {
                var chunk = obstruction.collider.GetComponentInParent<VoxelChunkTarget>();
                if (chunk == null || !chunk.TryGetHitBlock(obstruction, out var first) || first != hit.Cell)
                    return;
            }
            nextSwing = now + .2;
            inputRig.ReportSwing(role);
            swingPress = new Press(inputRig, role, ++pressOrder, take: Blockiverse.Networking.TakeVerb.Mine);
            if (swingCell != hit.Cell || role != swingHand)
            {
                ClearSwingProgress();
                strokeGroup++;
                swingCell = hit.Cell;
                swingHand = role;
                swingBlock = block;
            }
            swingExpiry = now + 1.25;
            float strength = Mathf.InverseLerp(16, 64, hit.Work);
            swingContact = hit.Point;
            swingVolume = Mathf.Lerp(.5f, 1f, strength);
            vfxBinding.Resolve(this, ref vfxCuePlayer);
            vfxCuePlayer?.PlayCue(BlockiverseVfxCue.BlockChipBurst, hit.Point, Mathf.Lerp(.25f, 1f, strength));
            var haptics = left ? inputRig.LeftControllerHaptics : inputRig.RightControllerHaptics;
            haptics?.SendPattern(new BlockiverseHapticPattern(Mathf.Lerp(.2f, .6f, Mathf.Sqrt(strength)), .035f));
            inputRig.PressingHand = role;
            try { survivalSync.TrySubmitSwing(hit.Cell, block, left, hit.Point, hit.Previous, hit.Normal, strokeGroup); }
            finally { inputRig.PressingHand = null; }
        }
    }
}
