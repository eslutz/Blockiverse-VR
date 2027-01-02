using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class CreativeInteractionController : MonoBehaviour
    {
        // Forwards the canonical value in Core so the host-side authority check in
        // Blockiverse.Networking (which cannot reference Gameplay) enforces the same reach.
        public const float MaxBlockInteractionReachMeters =
            BlockiverseInteractionLimits.MaxBlockInteractionReachMeters;

        public WorldEditService Edits { get; } = new();
        readonly HashSet<uint> pendingEdits = new();
        uint pendingReplay;
        public event Action<uint> LocalEditSubmitted;
        public event Action<uint, bool, BlockChange> EditFeedback;
        public event Action PendingEditsReset;
        public BlockId? SelectedBlock => hotbar != null ? hotbar.SelectedBlockId : null;

        VoxelWorld world;
        BlockRegistry registry;
        CreativeHotbar hotbar;
        PlacementPreview placementPreview;
        VoxelWorldRenderer worldRenderer;
        BlockMutationAuthority mutationAuthority;
        MultiplayerChunkAuthoritySync chunkAuthoritySync;
        Func<BlockPosition, bool> playerOccupancyPredicate;

        public BlockMutationAuthority MutationAuthority => mutationAuthority;
        public BlockMutationResult LastMutationResult { get; private set; }
        public int UndoHistoryCount => Edits.UndoCount;
        public int RedoHistoryCount => Edits.RedoCount;

        /// <summary>Raised after a block mutation is locally applied so presentation systems (audio, haptics) can react.</summary>
        public event Action<BlockChange> BlockMutationApplied;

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
            if (placementPreview != preview) ReleaseHandPreviews();
            placementPreview = preview;
            worldRenderer = renderer;
            mutationAuthority = authority ?? BlockMutationAuthority.CreateHost(world, registry);
            if (chunkAuthoritySync != authoritySync)
            {
                StopObserving();
                chunkAuthoritySync = authoritySync;
                if (chunkAuthoritySync != null)
                {
                    chunkAuthoritySync.LocalMutationCompleted += OnLocalMutation;
                    chunkAuthoritySync.LocalMutationsReset += CancelRequests;
                }
            }

            if (worldChanged)
                ResetEditHistory();
        }

        public void ConfigurePlayerOccupancy(Func<BlockPosition, bool> occupancyPredicate,
            Func<BlockPosition, BlockId, int, bool> stairOccupancy = null)
        {
            playerOccupancyPredicate = Edits.History.Occupied = occupancyPredicate;
            Edits.History.StairOccupied = stairOccupancy;
        }

        public void ReleasePlayerOccupancy(Func<BlockPosition, bool> occupancyPredicate)
        {
            if (playerOccupancyPredicate == occupancyPredicate)
                ConfigurePlayerOccupancy(null);
        }

        public void ResetEditHistory()
        {
            CancelRequests();
            Edits.Reset();
            CancelTool();
            HidePreview();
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

        // A freestanding flight has no target cell diagonally above its end.
        // Extend from either end without requiring temporary scaffolding.
        // Side faces widen the same flight. Other supports use the hand bearing.
        public BlockPosition ResolveStairPlacement(BlockPosition target, Vector3 normal, BlockId stair, ref int facing)
        {
            if (stair == BlockRegistry.Lantern && TryGetBlock(target, out var hook) && hook == BlockRegistry.LanternPost)
                return target + new BlockPosition(0, 1, 0);
            if (!BlockState.IsStair(stair) || !TryGetBlock(target, out var support) || !BlockState.IsStair(support))
                return ResolvePlacementPosition(target, normal);
            facing = world.GetBlockState(target);
            var rise = BlockState.StairDirection(facing);
            var step = new BlockPosition(rise.X, 1, rise.Z);
            float end = normal.x * rise.X + normal.z * rise.Z;
            if (normal.y > .5f || end > .5f) return target + step;
            if (normal.y < -.5f || end < -.5f) return target + new BlockPosition(-rise.X, -1, -rise.Z);
            return ComputePlacementPosition(target, normal);
        }

        public bool TryPlaceBlock(BlockPosition targetPosition, Vector3 faceNormal, int placementState = 0)
        {
            if (TryGetBlock(targetPosition, out var target) && Furniture.IsDoor(target))
            {
                if (Furniture.IsOpen(target) && playerOccupancyPredicate != null &&
                    (playerOccupancyPredicate(targetPosition) ||
                    Furniture.TryPartner(targetPosition, target, out var partner, out _) && playerOccupancyPredicate(partner)))
                    return false;
                return TryMutate(targetPosition, Furniture.Toggle(target), pushUndo: true);
            }
            var cell = ResolveStairPlacement(targetPosition, faceNormal, SelectedBlock ?? BlockRegistry.Air, ref placementState);
            return TryPlaceAt(cell, placementState);
        }

        public bool TryPlaceAt(BlockPosition position, int placementState = 0)
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
                return RejectWorldInputBlocked(position);

            if (hotbar == null || !CanPlaceBlock(position, hotbar.SelectedBlockId, placementState))
                return false;

            BlockId selectedBlock = hotbar.SelectedBlockId;

            if (selectedBlock == BlockRegistry.Air)
                return false;

            return TryMutate(position, selectedBlock, pushUndo: true, placementState);
        }

        public bool CanPlaceBlock(BlockPosition position) => CanPlaceBlock(position, hotbar?.SelectedBlockId ?? BlockRegistry.Air);

        public bool CanPlaceBlock(BlockPosition position, BlockId block, int placementState = 0)
        {
            EnsureConfigured();

            if (!BlockiverseRuntimeState.AllowWorldInput)
                return false;

            if (!world.Contains(position))
                return false;

            // Fluids and passable vegetation are replaceable, not solid. Requiring Air here is what
            // stopped the player building into a lake at all -- see BlockPlacement.
            if (!LightSources.ValidPostEdit(world, registry, position, block, placementState)) return false;
            if (!BlockPlacement.Supported(world, registry, position, block) ||
                !BlockPlacement.IsReplaceable(world.GetBlock(position), registry))
                return false;

            if (Edits.History.IsOccupied(position, block, placementState))
                return false;

            if (Furniture.TryPartner(position, block, out var partner, out _, placementState) &&
                (!world.Contains(partner) || world.GetBlock(partner) != BlockRegistry.Air ||
                 playerOccupancyPredicate != null && playerOccupancyPredicate(partner)))
                return false;

            return true;
        }

        public bool UndoLast() => Replay(true) is WorldEditResult.Success or WorldEditResult.Pending;
        public bool RedoLast() => Replay(false) is WorldEditResult.Success or WorldEditResult.Pending;

        public WorldEditResult Replay(bool undo, bool fromTools = false, bool offline = true)
        {
            EnsureConfigured();
            if (!fromTools && !BlockiverseRuntimeState.AllowWorldInput)
            {
                RejectWorldInputBlocked(default);
                return WorldEditResult.Unavailable;
            }
            if (pendingEdits.Count > 0 || pendingReplay != 0) return WorldEditResult.Unavailable;
            return Edits.History.Replay(world, undo, ReplayBlock, offline &&
                (chunkAuthoritySync == null || !chunkAuthoritySync.IsClientRequestMode));
        }

        WorldEditResult ReplayBlock(BlockChange edit)
        {
            var request = new BlockMutationRequest(ResolveEffectiveBoundary().LocalClientId, edit);
            var result = SubmitMutation(request, out var command, out var sent);
            LastMutationResult = result;
            if (sent)
            {
                pendingReplay = result.RpcRequestId;
                LocalEditSubmitted?.Invoke(pendingReplay);
                return WorldEditResult.Pending;
            }
            if (!result.Accepted) return WorldEditResult.Conflict;
            RebuildChangedChunks();
            if (command.HasAppliedChange) PublishEdit(0, true, command.AppliedChange);
            return WorldEditResult.Success;
        }

        void OnLocalMutation(uint id, bool accepted, BlockChange change)
        {
            if (id == 0) return;
            if (id == pendingReplay)
            {
                pendingReplay = 0;
                Edits.History.Acknowledge(accepted);
            }
            else if (pendingEdits.Remove(id))
            {
                if (accepted) Edits.History.RecordBlock(change);
            }
            else return;

            PublishEdit(id, accepted, change);
        }

        void PublishEdit(uint id, bool accepted, BlockChange change)
        {
            EditFeedback?.Invoke(id, accepted, change);
            if (accepted) BlockMutationApplied?.Invoke(change);
        }

        void CancelRequests()
        {
            pendingEdits.Clear();
            pendingReplay = 0;
            Edits.History.Acknowledge(false);
            PendingEditsReset?.Invoke();
        }

        void StopObserving()
        {
            if (chunkAuthoritySync != null)
            {
                chunkAuthoritySync.LocalMutationCompleted -= OnLocalMutation;
                chunkAuthoritySync.LocalMutationsReset -= CancelRequests;
            }
            CancelRequests();
        }

        void OnDestroy()
        {
            StopObserving();
            ReleaseHandPreviews();
        }

        public BlockPosition? CurrentTarget { get; private set; }

        public bool TryGetBlock(BlockPosition position, out BlockId block)
        {
            if (world != null && world.Contains(position))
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

            if (!BlockiverseRuntimeState.AllowWorldInput)
            {
                placementPreview?.Hide();
                return;
            }

            if (!equipped.HasValue && TryGetBlock(targetPosition, out var target) && Furniture.IsDoor(target))
            {
                UpdatePreviewAtTarget(targetPosition);
                return;
            }
            BlockId id = equipped ?? hotbar?.SelectedBlockId ?? BlockRegistry.Air;
            int facing = 0;
            var placement = ResolveStairPlacement(targetPosition, faceNormal, id, ref facing);
            bool valid = CanPlaceBlock(placement, id, facing);
            BlockPosition support = BlockState.Directional(id) ? BlockState.StairDirection(facing) :
                valid ? ChunkMeshBuilder.LightSupport(world, registry, placement, id) : default;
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
            HideHandPreviews();
            if (placementPreview != null) placementPreview.Hide();
        }

        void EnsureConfigured()
        {
            if (world == null || registry == null || mutationAuthority == null)
                throw new InvalidOperationException("Creative interaction controller has not been configured.");
        }

        bool TryMutate(BlockPosition position, BlockId newBlock, bool pushUndo, int placementState = 0)
        {
            if (!BlockiverseRuntimeState.AllowWorldInput)
                return RejectWorldInputBlocked(position);

            if (Edits.History.Waiting)
            {
                LastMutationResult = BlockMutationResult.Reject(BlockMutationRejectionReason.PendingRequestLimitReached,
                    ChunkCoordinate.FromBlockPosition(position, world.ChunkSize), "Wait for the previous undo or redo.");
                return false;
            }

            BlockMutationRequest request = CreateMutationRequest(position, newBlock, placementState);
            BlockMutationResult result = SubmitMutation(request, out SetBlockCommand command, out bool requestSentToHost);
            LastMutationResult = result;

            if (requestSentToHost && pushUndo && pendingEdits.Add(result.RpcRequestId))
                LocalEditSubmitted?.Invoke(result.RpcRequestId);
            if (!result.Accepted) return requestSentToHost;
            if (pushUndo && command.HasAppliedChange) Edits.History.RecordBlock(command.AppliedChange);

            RebuildChangedChunks();

            if (command.HasAppliedChange)
                PublishEdit(0, true, command.AppliedChange);

            return true;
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

        BlockMutationRequest CreateMutationRequest(BlockPosition position, BlockId newBlock, int placementState)
        {
            ChunkAuthorityBoundary boundary = ResolveEffectiveBoundary();

            if (world.Contains(position))
            {
                if (BlockState.Directional(newBlock) || BlockState.Directional(world.GetBlock(position)) ||
                    (BlockState.CanSurface(newBlock) && placementState != 0) ||
                    (BlockState.CanSurface(world.GetBlock(position)) && world.GetBlockState(position) != 0))
                    return new BlockMutationRequest(boundary.LocalClientId, new BlockChange(position,
                        world.GetBlock(position), newBlock, world.GetBlockState(position), placementState));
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
