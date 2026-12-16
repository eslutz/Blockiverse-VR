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
        BlockId swingBlock;
        Vector3 swingContact;
        float swingVolume;
        uint strokeGroup;
        double nextSwing, swingExpiry;
        (int slot, string item, bool single, BlockiverseControllerRole role) swingSelection;

        bool SwingEnabled => SurvivalInteractionActive &&
            (comfortSettings == null || comfortSettings.MiningMethod == SurvivalMiningMethod.Swing);

        void ClearSwingProgress()
        {
            if (!swingCell.HasValue) return;
            swingCell = null;
            MiningProgressCleared?.Invoke();
        }

        void ResetSwings()
        {
            lastFieldSample = 0;
            leftSwing.Reset();
            rightSwing.Reset();
            ClearSwingProgress();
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
            audioBinding.Resolve(this, ref audioCuePlayer);
            audioCuePlayer?.PlayCueAt(BlockiverseBlockFeedbackCues.ToolHitForBlock(BlockRegistry.Default, swingBlock),
                swingContact, swingVolume);
            MiningProgressChanged?.Invoke(position, earned, required);
        }

        bool Teleporting(BlockiverseControllerRole role)
        {
            var hand = inputRig.AnchorFor(role);
            return hand != null && hand.TryGetComponent(out BlockiverseLocomotionRayMediator mediator) &&
                (mediator.TeleportActive || mediator.TeleportRay != null && mediator.TeleportRay.isActiveAndEnabled);
        }

        void TickSwing()
        {
            if (inputRig == null || !WorldActionReady || PlaceModifierActive || directPickupFrame == Time.frameCount ||
                inputRig.HeadPoseDriver == null || Teleporting(BlockiverseControllerRole.Left) ||
                Teleporting(BlockiverseControllerRole.Right))
            {
                ResetSwings();
                return;
            }

            double now = Time.unscaledTimeAsDouble;
            var selection = (survivalSync.SelectedHotbarSlotIndex, survivalSync.LocalEquippedItemId,
                inputRig.SingleControllerEnabled, inputRig.ActiveToolHand);
            if (selection != swingSelection)
            {
                ResetSwings();
                swingSelection = selection;
            }
            if (swingCell is BlockPosition current && (now >= swingExpiry ||
                !interactionController.TryGetBlock(current, out var block) || block != swingBlock))
                ClearSwingProgress();

            // A follow-through can point at the hotbar behind the block. Do not
            // sample through UI or reuse motion from it, but let a valid group live
            // until its original deadline. Menus, tracking loss and equipment
            // changes above still cancel it immediately.
            if (IsInteractionRayOverUi())
            {
                lastFieldSample = 0;
                leftSwing.Reset();
                rightSwing.Reset();
                HarvestTarget = swingCell;
                return;
            }

            if (SampleFieldGear(now)) return;
            string tool = survivalSync.LocalEquippedToolId;
            bool both = tool == null && !inputRig.SingleControllerEnabled;
            bool left = inputRig.ActiveToolHand == BlockiverseControllerRole.Left;
            if (both || left) SampleHand(BlockiverseControllerRole.Left, leftSwing, tool, now);
            if (both || !left) SampleHand(BlockiverseControllerRole.Right, rightSwing, tool, now);
            HarvestTarget = swingCell ?? HarvestTarget;
        }

        void SampleHand(BlockiverseControllerRole role, MiningSwing detector, string tool, double now)
        {
            var anchor = inputRig.AnchorFor(role);
            if (anchor == null || !anchor.IsTracked)
            {
                detector.Reset();
                return;
            }
            if (!detector.Sample(anchor.transform, tool, now, out var hit) || now < nextSwing ||
                !interactionController.TryGetBlock(hit.Cell, out var block) || block == BlockRegistry.Air ||
                !survivalSync.TryEvaluateHarvestWorkSeconds(hit.Cell, out _))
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
            if (swingCell != hit.Cell)
            {
                ClearSwingProgress();
                strokeGroup++;
                swingCell = hit.Cell;
                swingBlock = block;
            }
            swingExpiry = now + 1.25;
            bool left = role == BlockiverseControllerRole.Left;
            float strength = Mathf.InverseLerp(16, 64, hit.Work);
            swingContact = hit.Point;
            swingVolume = Mathf.Lerp(.5f, 1f, strength);
            vfxBinding.Resolve(this, ref vfxCuePlayer);
            vfxCuePlayer?.PlayCue(BlockiverseVfxCue.BlockChipBurst, hit.Point, Mathf.Lerp(.25f, 1f, strength));
            var haptics = left ? inputRig.LeftControllerHaptics : inputRig.RightControllerHaptics;
            haptics?.SendPattern(new BlockiverseHapticPattern(Mathf.Lerp(.2f, .6f, Mathf.Sqrt(strength)), .035f));
            survivalSync.TrySubmitSwing(hit.Cell, block, left, hit.Point, hit.Previous, hit.Normal, strokeGroup);
        }
    }
}
