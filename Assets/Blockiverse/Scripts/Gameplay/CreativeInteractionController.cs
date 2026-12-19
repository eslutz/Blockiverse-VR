using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed class CreativeInteractionController : MonoBehaviour
    {
        // Forwards the canonical value in Core so the host-side authority check in
        // Blockiverse.Networking (which cannot reference Gameplay) enforces the same reach.
        public const float MaxBlockInteractionReachMeters =
            BlockiverseInteractionLimits.MaxBlockInteractionReachMeters;

        readonly List<SetBlockCommand> undoStack = new();
        // Undone edits eligible for redo (§12.1); cleared whenever a fresh edit lands.
        readonly List<SetBlockCommand> redoStack = new();

        VoxelWorld world;
        BlockRegistry registry;
        CreativeHotbar hotbar;
        PlacementPreview placementPreview;
        VoxelWorldRenderer worldRenderer;
        BlockMutationAuthority mutationAuthority;
        MultiplayerChunkAuthoritySync chunkAuthoritySync;
        Func<BlockPosition, bool> playerOccupancyPredicate;
        bool blockEditingEnabled = true;

        public BlockMutationAuthority MutationAuthority => mutationAuthority;
        public BlockMutationResult LastMutationResult { get; private set; }
        public bool BlockEditingEnabled => blockEditingEnabled;
        public int UndoHistoryCount => undoStack.Count;
        public int RedoHistoryCount => redoStack.Count;

        /// <summary>Raised after a block mutation is locally applied so presentation systems (audio, haptics) can react.</summary>
        public event Action<BlockChange> BlockMutationApplied;
        public event Action<bool> BlockEditingEnabledChanged;

        public void Configure(
            VoxelWorld voxelWorld,
            BlockRegistry blockRegistry,
            CreativeHotbar creativeHotbar,
            PlacementPreview preview,
            Bounds? playerCollisionBounds,
            VoxelWorldRenderer renderer = null,
            BlockMutationAuthority authority = null,
            MultiplayerChunkAuthoritySync authoritySync = null)
        {
            bool worldChanged = world != null && !ReferenceEquals(world, voxelWorld);
            world = voxelWorld ?? throw new ArgumentNullException(nameof(voxelWorld));
            registry = blockRegistry ?? throw new ArgumentNullException(nameof(blockRegistry));
            hotbar = creativeHotbar;
            placementPreview = preview;
            worldRenderer = renderer;
            mutationAuthority = authority ?? BlockMutationAuthority.CreateHost(world, registry);
            chunkAuthoritySync = authoritySync;

            if (worldChanged)
                ResetEditHistory();
        }

        public void ConfigurePlayerOccupancy(Func<BlockPosition, bool> occupancyPredicate)
        {
            playerOccupancyPredicate = occupancyPredicate;
        }

        public void ReleasePlayerOccupancy(Func<BlockPosition, bool> occupancyPredicate)
        {
            if (playerOccupancyPredicate == occupancyPredicate)
                playerOccupancyPredicate = null;
        }

        public void ResetEditHistory()
        {
            undoStack.Clear();
            redoStack.Clear();
            CurrentTarget = null;
            placementPreview?.Hide();
        }

        public static BlockPosition ComputePlacementPosition(BlockPosition targetPosition, Vector3 faceNormal)
        {
            Vector3 rounded = new(
                Mathf.Round(faceNormal.x),
                Mathf.Round(faceNormal.y),
                Mathf.Round(faceNormal.z));

            if (rounded.sqrMagnitude <= Mathf.Epsilon)
                rounded = Vector3.up;

            return targetPosition + new BlockPosition(
                Mathf.Clamp((int)rounded.x, -1, 1),
                Mathf.Clamp((int)rounded.y, -1, 1),
                Mathf.Clamp((int)rounded.z, -1, 1));
        }

        public static BlockPosition ComputeHitBlockPosition(Vector3 hitPoint, Vector3 faceNormal)
        {
            return ToBlockPosition(hitPoint - faceNormal.normalized * 0.001f);
        }

        // The voxel cell containing a Unity world-space point (BlockPosition lives in the
        // engine-free Voxel assembly, so the Vector3 conversion belongs here in Gameplay).
        // Forwards to VoxelWorldCoordinates so the world simulation, which cannot reference this
        // presentation-layer type, shares one implementation. Kept here for its existing callers.
        public static BlockPosition ToBlockPosition(Vector3 worldPosition) =>
            VoxelWorldCoordinates.ToBlockPosition(worldPosition);

        public static bool IsBlockWithinInteractionReach(Vector3 origin, BlockPosition target)
        {
            // Shares the Core implementation with the host-side authority check so a locally
            // legal edit is never rejected as out of reach by the host on a mismatched formula.
            return BlockiverseInteractionLimits.IsWithinReach(
                origin.x,
                origin.y,
                origin.z,
                target.X,
                target.Y,
                target.Z,
                MaxBlockInteractionReachMeters);
        }

        public bool TryBreakBlock(BlockPosition position)
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
                return RejectWorldInputBlocked(position);

            if (!blockEditingEnabled)
                return RejectBlockEditingDisabled(position);

            return TryMutate(position, BlockRegistry.Air, pushUndo: true);
        }

        // Shared by the preview, Creative and Survival. Hitting a plant selects the
        // replaceable plant cell. Solid faces still select the neighbouring cell.
        public BlockPosition ResolvePlacementPosition(BlockPosition targetPosition, Vector3 faceNormal)
        {
            if (TryGetBlock(targetPosition, out BlockId block) && registry.Get(block)?.IsPassable == true &&
                !Furniture.IsOpen(block))
                return targetPosition;

            return ComputePlacementPosition(targetPosition, faceNormal);
        }

        public bool TryPlaceBlock(BlockPosition targetPosition, Vector3 faceNormal)
        {
            if (TryGetBlock(targetPosition, out var target) && Furniture.IsDoor(target))
            {
                if (Furniture.IsOpen(target) && playerOccupancyPredicate != null &&
                    (playerOccupancyPredicate(targetPosition) ||
                    Furniture.TryPartner(targetPosition, target, out var partner, out _) && playerOccupancyPredicate(partner)))
                    return false;
                return TryMutate(targetPosition, Furniture.Toggle(target), pushUndo: true);
            }
            return TryPlaceAt(ResolvePlacementPosition(targetPosition, faceNormal));
        }

        public bool TryPlaceAt(BlockPosition position)
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
                return RejectWorldInputBlocked(position);

            if (!blockEditingEnabled)
                return RejectBlockEditingDisabled(position);

            if (hotbar == null || !CanPlaceBlock(position, hotbar.SelectedBlockId))
                return false;

            BlockId selectedBlock = hotbar.SelectedBlockId;

            if (selectedBlock == BlockRegistry.Air)
                return false;

            return TryMutate(position, selectedBlock, pushUndo: true);
        }

        public bool CanPlaceBlock(BlockPosition position) => CanPlaceBlock(position, hotbar?.SelectedBlockId ?? BlockRegistry.Air);

        bool CanPlaceBlock(BlockPosition position, BlockId block)
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
                return false;

            if (!blockEditingEnabled)
                return false;

            if (!world.Bounds.Contains(position))
                return false;

            // Fluids and passable vegetation are replaceable, not solid. Requiring Air here is what
            // stopped the player building into a lake at all -- see BlockPlacement.
            if (!BlockPlacement.IsReplaceable(world.GetBlock(position), registry))
                return false;

            if (playerOccupancyPredicate != null && playerOccupancyPredicate(position))
                return false;

            if (Furniture.TryPartner(position, block, out var partner, out _) &&
                (!world.Bounds.Contains(partner) || world.GetBlock(partner) != BlockRegistry.Air ||
                 playerOccupancyPredicate != null && playerOccupancyPredicate(partner)))
                return false;

            return true;
        }

        public static bool IsPlayerOccupyingBlock(BlockPosition targetPosition, BlockPosition playerHeadPosition, bool crouching)
        {
            if (targetPosition.X != playerHeadPosition.X || targetPosition.Z != playerHeadPosition.Z)
                return false;

            int feetY = playerHeadPosition.Y - 1;
            return targetPosition.Y == feetY || (!crouching && targetPosition.Y == playerHeadPosition.Y);
        }

        public bool UndoLast()
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
            {
                BlockPosition position = undoStack.Count > 0 ? undoStack[undoStack.Count - 1].Position : default;
                return RejectWorldInputBlocked(position);
            }

            if (!blockEditingEnabled)
            {
                BlockPosition position = undoStack.Count > 0 ? undoStack[undoStack.Count - 1].Position : default;
                return RejectBlockEditingDisabled(position);
            }

            if (undoStack.Count == 0)
                return false;

            SetBlockCommand command = undoStack[undoStack.Count - 1];

            ChunkAuthorityBoundary boundary = ResolveEffectiveBoundary();

            if (!boundary.CanCommitMutations)
            {
                LastMutationResult = BlockMutationResult.Reject(
                    BlockMutationRejectionReason.ClientCannotCommitAuthoritativeState,
                    ChunkCoordinate.FromBlockPosition(command.Position, world.ChunkSize),
                    "Clients must request host validation instead of undoing authoritative chunk mutations locally.");
                return false;
            }

            BlockChange appliedChange = command.AppliedChange;
            var undoRequest = new BlockMutationRequest(
                boundary.LocalClientId,
                appliedChange.Position,
                appliedChange.PreviousBlock,
                expectedCurrentBlock: appliedChange.NewBlock);

            BlockMutationResult result = SubmitMutation(undoRequest, out SetBlockCommand undoCommand, out bool requestSentToHost);
            LastMutationResult = result;

            if (!result.Accepted)
                return requestSentToHost;

            undoStack.RemoveAt(undoStack.Count - 1);

            // The undone edit becomes redoable until a fresh edit invalidates the branch.
            if (redoStack.Count >= GameModeConstants.CreativeUndoHistoryLimit)
                redoStack.RemoveAt(0);
            redoStack.Add(command);

            RebuildChangedChunks();

            if (undoCommand.HasAppliedChange)
                BlockMutationApplied?.Invoke(undoCommand.AppliedChange);

            return true;
        }

        // Re-applies the most recently undone edit (§12.1 redo).
        public bool RedoLast()
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
            {
                BlockPosition position = redoStack.Count > 0 ? redoStack[redoStack.Count - 1].Position : default;
                return RejectWorldInputBlocked(position);
            }

            if (!blockEditingEnabled)
            {
                BlockPosition position = redoStack.Count > 0 ? redoStack[redoStack.Count - 1].Position : default;
                return RejectBlockEditingDisabled(position);
            }

            if (redoStack.Count == 0)
                return false;

            SetBlockCommand command = redoStack[redoStack.Count - 1];

            ChunkAuthorityBoundary boundary = ResolveEffectiveBoundary();
            if (!boundary.CanCommitMutations)
            {
                LastMutationResult = BlockMutationResult.Reject(
                    BlockMutationRejectionReason.ClientCannotCommitAuthoritativeState,
                    ChunkCoordinate.FromBlockPosition(command.Position, world.ChunkSize),
                    "Clients must request host validation instead of redoing authoritative chunk mutations locally.");
                return false;
            }

            BlockChange appliedChange = command.AppliedChange;
            var redoRequest = new BlockMutationRequest(
                boundary.LocalClientId,
                appliedChange.Position,
                appliedChange.NewBlock,
                expectedCurrentBlock: appliedChange.PreviousBlock);

            BlockMutationResult result = SubmitMutation(redoRequest, out SetBlockCommand redoCommand, out bool requestSentToHost);
            LastMutationResult = result;

            if (!result.Accepted)
                return requestSentToHost;

            redoStack.RemoveAt(redoStack.Count - 1);

            if (undoStack.Count >= GameModeConstants.CreativeUndoHistoryLimit)
                undoStack.RemoveAt(0);
            undoStack.Add(command);

            RebuildChangedChunks();

            if (redoCommand.HasAppliedChange)
                BlockMutationApplied?.Invoke(redoCommand.AppliedChange);

            return true;
        }

        // The block the interaction ray currently points at (null when nothing is targeted).
        // Consumed by the creative tools panel for corner selection / pick-block.
        public BlockPosition? CurrentTarget { get; private set; }

        public bool TryGetBlock(BlockPosition position, out BlockId block)
        {
            if (world != null && world.Bounds.Contains(position))
            {
                block = world.GetBlock(position);
                return true;
            }

            block = BlockRegistry.Air;
            return false;
        }

        public void UpdatePreview(BlockPosition targetPosition, Vector3 faceNormal, BlockId? equipped = null)
        {
            CurrentTarget = targetPosition;

            if (placementPreview == null)
                return;

            if (!BlockiverseRuntimeState.AllowWorldInput || !blockEditingEnabled)
            {
                placementPreview?.Hide();
                return;
            }

            BlockPosition placement = ResolvePlacementPosition(targetPosition, faceNormal);
            if (!equipped.HasValue && TryGetBlock(targetPosition, out var target) && Furniture.IsDoor(target))
            {
                UpdatePreviewAtTarget(targetPosition);
                return;
            }
            BlockId id = equipped ?? hotbar?.SelectedBlockId ?? BlockRegistry.Air;
            bool valid = CanPlaceBlock(placement, id);
            BlockPosition support = valid ? ChunkMeshBuilder.LightSupport(world, registry, placement, id) : default;
            placementPreview.ShowAt(placement, valid, id, support);
        }

        /// <summary>Highlights the TARGET block rather than the cell a block would go into.
        ///
        /// For a survival tool that acts on the block it is aimed at — stripping a branchwood log
        /// with an Axe, tilling soil — the placement cell is the empty space NEXT to the target,
        /// so the ordinary preview would point at the wrong cell entirely. The highlight has to
        /// answer "what will this do", and for a tool the answer is "that block".</summary>
        public void UpdatePreviewAtTarget(BlockPosition targetPosition)
        {
            CurrentTarget = targetPosition;
            if (placementPreview == null)
                return;

            placementPreview.ShowAt(targetPosition, true, BlockRegistry.Air, default, highlightTarget: true);
        }

        public void HidePreview(BlockPosition? aimedTarget = null)
        {
            CurrentTarget = aimedTarget;
            placementPreview?.Hide();
        }

        public bool ToggleBlockEditingEnabled()
        {
            SetBlockEditingEnabled(!blockEditingEnabled);
            return blockEditingEnabled;
        }

        public void SetBlockEditingEnabled(bool enabled)
        {
            if (blockEditingEnabled == enabled)
                return;

            blockEditingEnabled = enabled;

            if (!blockEditingEnabled)
                HidePreview();

            BlockEditingEnabledChanged?.Invoke(blockEditingEnabled);
        }

        void EnsureConfigured()
        {
            if (world == null || registry == null || mutationAuthority == null)
                throw new InvalidOperationException("Creative interaction controller has not been configured.");
        }

        bool TryMutate(BlockPosition position, BlockId newBlock, bool pushUndo)
        {
            if (!BlockiverseRuntimeState.AllowWorldInput)
                return RejectWorldInputBlocked(position);

            if (!blockEditingEnabled)
                return RejectBlockEditingDisabled(position);

            BlockMutationRequest request = CreateMutationRequest(position, newBlock);
            BlockMutationResult result = SubmitMutation(request, out SetBlockCommand command, out bool requestSentToHost);
            LastMutationResult = result;

            if (!result.Accepted)
                return requestSentToHost;

            if (pushUndo)
            {
                if (undoStack.Count >= GameModeConstants.CreativeUndoHistoryLimit)
                    undoStack.RemoveAt(0);
                undoStack.Add(command);
                // A fresh edit invalidates the redo branch (standard undo/redo semantics).
                redoStack.Clear();
            }

            RebuildChangedChunks();

            if (command.HasAppliedChange)
                BlockMutationApplied?.Invoke(command.AppliedChange);

            return true;
        }

        bool RejectBlockEditingDisabled(BlockPosition position)
        {
            LastMutationResult = BlockMutationResult.Reject(
                BlockMutationRejectionReason.BlockEditingDisabled,
                ChunkCoordinate.FromBlockPosition(position, world.ChunkSize),
                "Block editing is disabled.");
            return false;
        }

        bool RejectWorldInputBlocked(BlockPosition position)
        {
            LastMutationResult = BlockMutationResult.Reject(
                BlockMutationRejectionReason.WorldInputBlocked,
                ChunkCoordinate.FromBlockPosition(position, world.ChunkSize),
                "World input is blocked by the active UI screen.");
            return false;
        }

        BlockMutationResult SubmitMutation(
            BlockMutationRequest request,
            out SetBlockCommand command,
            out bool requestSentToHost)
        {
            if (chunkAuthoritySync != null)
                return chunkAuthoritySync.TrySubmitMutation(request, out command, out requestSentToHost);

            requestSentToHost = false;
            return mutationAuthority.TryCommit(request, out command);
        }

        BlockMutationRequest CreateMutationRequest(BlockPosition position, BlockId newBlock)
        {
            ChunkAuthorityBoundary boundary = ResolveEffectiveBoundary();

            if (world.Bounds.Contains(position))
            {
                return new BlockMutationRequest(
                    boundary.LocalClientId,
                    position,
                    newBlock,
                    expectedCurrentBlock: world.GetBlock(position));
            }

            return new BlockMutationRequest(boundary.LocalClientId, position, newBlock);
        }

        ChunkAuthorityBoundary ResolveEffectiveBoundary()
        {
            return chunkAuthoritySync != null ? chunkAuthoritySync.CurrentBoundary : mutationAuthority.Boundary;
        }

        void RebuildChangedChunks()
        {
            worldRenderer?.RebuildDirty();
        }

    }
}
