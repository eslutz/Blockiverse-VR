using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string SwingProgressMessage = "Blockiverse.Survival.SwingProgress";
        const double SwingLifetime = 1.25;
        const double SwingInterval = .2;
        const double SwingJitter = .04;
        const int SwingFixedBytes = 3 * sizeof(int) + sizeof(int) + sizeof(uint) + sizeof(byte) + 9 * sizeof(float);
        readonly Dictionary<ulong, SwingState> swings = new();
        readonly Dictionary<uint, uint> pendingSwingGroups = new();

        public event Action<BlockPosition, uint, int, int> SwingProgress;
        public event Action<BlockPosition, uint> SwingCompleted;

        // The group correlates progress with the player's current target. Only the transport
        // request ID identifies a single swing. Hands share cadence, never strike progress.
        readonly struct SwingContact
        {
            public readonly BlockPosition Position;
            public readonly BlockId Block;
            public readonly int Slot;
            public readonly ItemStack Equipment;
            public readonly bool Left;
            public readonly Vector3 Point, Previous, Normal;
            public readonly uint Group;

            public SwingContact(BlockPosition position, BlockId block, int slot, ItemStack equipment,
                bool left, Vector3 point, Vector3 previous, Vector3 normal, uint group)
            {
                Position = position;
                Block = block;
                Slot = slot;
                Equipment = equipment;
                Left = left;
                Point = point;
                Previous = previous;
                Normal = normal;
                Group = group;
            }

            public bool SameTarget(SwingContact other) =>
                Group == other.Group && Position == other.Position && Block == other.Block &&
                Left == other.Left && Slot == other.Slot && Equipment == other.Equipment;

            public void Write(ref FastBufferWriter writer)
            {
                SurvivalSyncWireCodec.WriteBlockPosition(ref writer, Position);
                writer.WriteValueSafe(Block.Value);
                writer.WriteValueSafe(Group);
                writer.WriteValueSafe((byte)(Left ? 1 : 0));
                writer.WriteValueSafe(Point);
                writer.WriteValueSafe(Previous);
                writer.WriteValueSafe(Normal);
                SurvivalSyncWireCodec.WriteExpectedSlot(ref writer, Slot, Equipment);
            }

            public static bool TryRead(ref FastBufferReader reader, out SwingContact contact)
            {
                contact = default;
                if (!reader.TryBeginRead(SwingFixedBytes + sizeof(int)))
                    return false;
                var cell = SurvivalSyncWireCodec.ReadBlockPosition(ref reader);
                reader.ReadValueSafe(out int block);
                reader.ReadValueSafe(out uint group);
                reader.ReadValueSafe(out byte hand);
                reader.ReadValueSafe(out Vector3 point);
                reader.ReadValueSafe(out Vector3 previous);
                reader.ReadValueSafe(out Vector3 normal);
                // Only swings allow -1 here. A bare hand cannot claim any item.
                reader.ReadValueSafe(out int slot);
                if (block <= 0 || hand > 1 || slot < -1 ||
                    !SurvivalSyncWireCodec.TryReadItemStack(ref reader, out var item) ||
                    (slot == -1 && !item.IsEmpty) ||
                    reader.Position != reader.Length)
                    return false;
                contact = new SwingContact(cell, new BlockId(block), slot, item, hand == 1,
                    point, previous, normal, group);
                return true;
            }
        }

        sealed class SwingState
        {
            public SwingContact Contact;
            public int Work;
            public double Expires, NextAllowed;
        }

        bool TryGetSwingEquipment(Inventory bag, int slot, out ItemStack equipment)
        {
            equipment = GetHotbarSlotOrEmpty(bag, slot);
            if (slot == -1) return true;
            if (!IsHotbarSlot(bag, slot)) return false;
            return equipment.IsEmpty || ResolveItemRegistry().TryGet(equipment.ItemId, out var definition) &&
                definition.Kind == ItemKind.Tool;
        }

        public void TrySubmitSwing(BlockPosition position, BlockId expected, bool left, Vector3 point,
            Vector3 previousPoint, Vector3 normal, uint strokeGroup)
        {
            int slot = HandSlot(left);
            if (CurrentMode != PlayerModeState.Survival || !TryGetSwingEquipment(LocalInventory, slot, out var equipment) ||
                (IsActiveClientOnly() && (!HasHostInventorySnapshotForSession || chunkAuthoritySync == null ||
                                          !chunkAuthoritySync.HasHostGenerationSnapshotForSession)))
            {
                SwingProgress?.Invoke(position, strokeGroup, 0, 0);
                return;
            }

            var hit = new SwingContact(position, expected, slot, equipment, left,
                point, previousPoint, normal, strokeGroup);
            if (!IsActiveClientOnly())
            {
                ProcessSwing(ResolveLocalClientId(), 0, hit, false);
                return;
            }

            uint id = AllocateCommandRequestId();
            if (SendCommandRequest(SurvivalCommandKind.MiningSwing, id, hit.Write, position))
                pendingSwingGroups.Add(id, strokeGroup);
            else
                SwingProgress?.Invoke(position, strokeGroup, 0, 0);
        }

        void ProcessSwing(ulong client, uint id, SwingContact hit, bool remote)
        {
            if (remote && !GetProcessedRequests(client).Add(id))
            {
                ReportSwing(client, id, hit, 0, 0, true);
                return;
            }
            double now = HostCommandTimeSeconds;
            if (!swings.TryGetValue(client, out var state))
                swings.Add(client, state = new SwingState());

            if (now + SwingJitter < state.NextAllowed ||
                !TryValidateSwing(client, hit, remote, out int work, out int required))
            {
                state.Work = 0;
                ReportSwing(client, id, hit, 0, 0, remote);
                return;
            }

            // Preserve the long-term cadence. A single early packet may borrow jitter
            // tolerance, but the next deadline still advances by a full interval.
            state.NextAllowed = Math.Max(now, state.NextAllowed) + SwingInterval;
            if (now >= state.Expires || !state.Contact.SameTarget(hit))
                state.Work = 0;
            state.Contact = hit;
            state.Expires = now + SwingLifetime;
            state.Work = (int)Math.Min(required, (long)state.Work + work);
            if (state.Work < required)
            {
                ReportSwing(client, id, hit, state.Work, required, remote);
                return;
            }

            state.Work = 0;
            // Only the completed, host-priced strike uses the existing harvest transaction.
            // This preserves capacity, authority, drops, wear, inventory and world replication.
            var result = CommitHostHarvest(client, id, hit.Position, hit.Equipment, remote, hit.Slot, completedSwing: true);
            if (!remote)
            {
                if (result.Accepted) SwingCompleted?.Invoke(hit.Position, hit.Group);
                SwingProgress?.Invoke(hit.Position, hit.Group, 0, 0);
                CompleteLocalCommand(result, hit.Position);
            }
        }

        bool TryValidateSwing(ulong client, SwingContact hit, bool remote, out int work, out int required)
        {
            work = required = 0;
            var world = ResolveWorldOrNull();
            if (world == null || !world.Contains(hit.Position) || hit.Block == BlockRegistry.Air ||
                world.GetBlock(hit.Position) != hit.Block ||
                (remote && worldManager.GameMode != WorldGameMode.Survival))
                return false;
            var items = GetInventory(client);
            if (!TryGetSwingEquipment(items, hit.Slot, out var equipment) || !equipment.Equals(hit.Equipment) ||
                (remote && (!items.HasHandSelection || hit.Slot != (hit.Left ? items.LeftSlot : items.RightSlot))))
                return false;

            bool tool = !equipment.IsEmpty;
            if (!TryResolveSwingHand(client, hit, remote, out Vector3 head, out Vector3 hand) ||
                !IsBlockWithinInteractionReach(head, hit.Position) ||
                !ValidSwingContact(world, head, hand, tool, hit.Point, hit.Previous, hit.Normal, hit.Position, hit.Block))
                return false;

            float speed = Vector3.Dot(hit.Previous - hit.Point, hit.Normal.normalized) / .04f;
            work = MiningFormula.SwingWork(speed);
            if (work <= 0)
                return false;
            var preview = ResolveHarvestService().TryPreviewHarvest(world, items, hit.Position,
                hit.Equipment, allowGroundDrops: true);
            int tier = tool ? ResolveEquippedDefinition(client, hit.Slot).ToolTier : 0;
            required = MiningFormula.RequiredSwingTicks(preview, tier);
            return preview.Succeeded && required > 0 && required < int.MaxValue;
        }

        bool TryResolveSwingHand(ulong client, SwingContact hit, bool remote,
            out Vector3 head, out Vector3 hand)
        {
            head = hand = default;
            if (remote)
            {
                var server = ResolveNetworkManagerOrNull();
                return server != null && server.IsServer &&
                    server.ConnectedClients.TryGetValue(client, out var peer) &&
                    peer.PlayerObject != null &&
                    peer.PlayerObject.TryGetComponent(out BlockiverseNetworkAvatarRig rig) &&
                    rig.TryResolveRemoteSwing(hit.Left, hit.Slot, out head, out hand);
            }

            if (localTrackedHead == null || localTrackedHead.parent == null ||
                hit.Slot != HandSlot(hit.Left) ||
                !(LocalToolHandIsLeft == hit.Left ? LocalToolHandTracked : OtherHandTracked))
                return false;
            var controller = BlockiverseNetworkAvatarRig.FindController(localTrackedHead.parent, hit.Left);
            if (!BlockiverseNetworkAvatarRig.IsControllerTracked(controller))
                return false;
            head = localTrackedHead.position;
            hand = controller.position;
            return true;
        }

        // The host validates the swept segment against its own voxels. A dedicated
        // server has no rendered chunk meshes or player camera to raycast against.
        internal static bool ValidSwingContact(VoxelWorld world, Vector3 head, Vector3 hand, bool tool,
            Vector3 point, Vector3 previous, Vector3 normal, BlockPosition cell, BlockId block)
        {
            if (!Finite(head) || !Finite(hand) || !Finite(point) || !Finite(previous) || !Finite(normal) ||
                Mathf.Abs(normal.sqrMagnitude - 1f) > .02f ||
                (point - previous).sqrMagnitude > .64f * .64f ||
                (head - hand).sqrMagnitude > 1.7f * 1.7f ||
                (point - hand).sqrMagnitude > (tool ? .9f * .9f : .36f * .36f) ||
                !BlockRegistry.Default.TryGet(block, out var definition))
                return false;

            Vector3 offset = point - new Vector3(cell.X + .5f, cell.Y + .5f, cell.Z + .5f);
            const float tolerance = .015f;
            if (Mathf.Max(Mathf.Abs(offset.x), Mathf.Max(Mathf.Abs(offset.y), Mathf.Abs(offset.z))) > .5f + tolerance)
                return false;
            if (definition.RenderShape == BlockRenderShape.Cube)
            {
                // Sphere casts on a corner can legitimately return a diagonal normal.
                // Every non-negligible component must point out through an actual face.
                if (!OnFace(offset.x, normal.x) || !OnFace(offset.y, normal.y) || !OnFace(offset.z, normal.z) ||
                    Vector3.Dot(head - point, normal) < -tolerance)
                    return false;
            }

            static bool OnFace(float offset, float direction) =>
                Mathf.Abs(direction) < .02f || offset * Mathf.Sign(direction) >= .5f - tolerance;

            // End just outside the contacted face to avoid treating it as an obstruction.
            Vector3 outside = point + normal * .005f;
            return ClearVoxelPath(world, head, outside, cell) && ClearVoxelPath(world, previous, outside, cell) &&
                ClearVoxelPath(world, hand, outside, cell);
        }

        void ReportSwing(ulong client, uint id, SwingContact hit, int work, int required, bool remote)
        {
            if (!remote)
            {
                SwingProgress?.Invoke(hit.Position, hit.Group, work, required);
                return;
            }
            using var writer = new FastBufferWriter(3 * sizeof(int), Allocator.Temp);
            writer.WriteValueSafe(id);
            writer.WriteValueSafe(work);
            writer.WriteValueSafe(required);
            ResolveNetworkManager().CustomMessagingManager.SendNamedMessage(SwingProgressMessage, client, writer);
        }

        void HandleSwingProgress(ulong sender, FastBufferReader reader)
        {
            if (!IsMessageFromHost(sender) || reader.Length - reader.Position != 3 * sizeof(int))
                return;
            reader.ReadValueSafe(out uint id);
            reader.ReadValueSafe(out int work);
            reader.ReadValueSafe(out int required);
            if (work < 0 || required < 0 || (required == 0 ? work != 0 : work == 0 || work >= required) ||
                !pendingSwingGroups.TryGetValue(id, out uint group) ||
                !TryCompletePendingCommandRequest(id, SurvivalCommandKind.HarvestResource, out var pending))
                return;
            pendingSwingGroups.Remove(id);
            CommandRetired?.Invoke(id);
            SwingProgress?.Invoke(pending.position, group, work, required);
        }

        void ClearPendingSwing(uint id, BlockPosition position)
        {
            if (pendingSwingGroups.Remove(id, out uint group))
                SwingProgress?.Invoke(position, group, 0, 0);
        }
    }
}
