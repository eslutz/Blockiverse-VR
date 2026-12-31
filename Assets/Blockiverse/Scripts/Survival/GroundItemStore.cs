using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.Survival
{
    public sealed class GroundItem
    {
        internal GroundItem(
            long id,
            ItemStack stack,
            float x,
            float y,
            float z,
            long spawnedTick,
            string droppedByPlayerId,
            long protectedUntilTick,
            long despawnTick)
        {
            Id = id;
            Stack = stack;
            X = x;
            Y = y;
            Z = z;
            SpawnedTick = spawnedTick;
            DroppedByPlayerId = droppedByPlayerId ?? string.Empty;
            ProtectedUntilTick = protectedUntilTick;
            DespawnTick = despawnTick;
        }

        public long Id { get; }
        public ItemStack Stack { get; }
        public float X { get; }
        public float Y { get; }
        public float Z { get; }
        public long SpawnedTick { get; }
        public string DroppedByPlayerId { get; }
        public long ProtectedUntilTick { get; }
        public long DespawnTick { get; }

        public bool IsExpired(long worldTick) => Stack.ItemId != ItemId.EverlightLantern && worldTick >= DespawnTick;

        public bool IsProtectedFrom(string playerId, long worldTick)
        {
            return worldTick < ProtectedUntilTick &&
                   !string.IsNullOrEmpty(DroppedByPlayerId) &&
                   !string.Equals(DroppedByPlayerId, playerId ?? string.Empty, StringComparison.Ordinal);
        }

        public float DistanceSquaredTo(float x, float y, float z)
        {
            float dx = X - x;
            float dy = Y - y;
            float dz = Z - z;
            return dx * dx + dy * dy + dz * dz;
        }
    }

    public sealed class GroundItemStore
    {
        public const int MaxSavedItems = 128;
        public const float PickupRadiusBlocks = 2.5f;
        public const float MergeRadiusBlocks = 1.25f;
        // The centre of the shared pickup target, one half-model above its support.
        public const float CenterHeight = .09f;
        public const int RecentDropProtectionSeconds = 3;
        public const int DespawnSeconds = 10 * 60;
        public const int RecentDropProtectionTicks = RecentDropProtectionSeconds * SimulationTime.TicksPerSecond;
        public const int DespawnTicks = DespawnSeconds * SimulationTime.TicksPerSecond;

        readonly List<GroundItem> items = new();
        readonly ItemRegistry itemRegistry;
        VoxelWorld terrain;
        uint? supportStamp;
        // Only the preflight copy holds cells that will disappear on commit.
        BlockPosition? removed, companion;
        long nextId = 1;

        public GroundItemStore(ItemRegistry itemRegistry = null)
        {
            this.itemRegistry = itemRegistry ?? ItemRegistry.Default;
        }

        public IReadOnlyList<GroundItem> Items => items;
        public int Count => items.Count;
        public int Revision { get; private set; }

        // Host and solo use the live voxel column, including edits newer than
        // the collider mesh. An unloaded frontier column has no valid answer.
        // Keep the saved point until the base and its edits have been adopted.
        public void RefreshSupport(VoxelWorld world)
        {
            if (!ReferenceEquals(terrain, world)) supportStamp = null;
            terrain = world;
            // New items resolve their own support. Existing items move only when
            // the terrain does, so reading the store every frame stays cheap.
            if (terrain == null || supportStamp == terrain.ContentStamp) return;
            supportStamp = terrain.ContentStamp;
            // Resolve settled bases first, then the others bottom-up. Keep item
            // order stable for IDs, pickups and save order. Both scratch spans
            // are bounded by MaxSavedItems and never outlive this edit.
            Span<int> settled = stackalloc int[items.Count];
            Span<(int index, float x, float y, float z)> pending = stackalloc (int, float, float, float)[items.Count];
            int bases = 0, moving = 0;
            for (int i = 0; i < items.Count; ++i)
            {
                var item = items[i];
                float x = item.X, z = item.Z;
                float y = SupportAndClearWalls(ref x, item.Y, ref z);
                if (x == item.X && z == item.Z && Math.Abs(item.Y - y) < .0001f)
                {
                    settled[bases++] = i;
                    continue;
                }
                int slot = moving++;
                while (slot > 0 && items[pending[slot - 1].index].Y > item.Y)
                {
                    pending[slot] = pending[slot - 1];
                    --slot;
                }
                pending[slot] = (i, x, y, z);
            }
            for (int n = 0; n < moving; ++n)
            {
                var (i, x, y, z) = pending[n];
                var item = items[i];
                Settle(item.Stack, ref x, ref y, ref z, bases, settled);
                settled[bases++] = i;
                if (item.X == x && item.Z == z && Math.Abs(item.Y - y) < .0001f) continue;
                items[i] = new GroundItem(item.Id, item.Stack, x, y, z, item.SpawnedTick,
                    item.DroppedByPlayerId, item.ProtectedUntilTick, item.DespawnTick);
                Revision++;
            }
        }

        // Deterministic contact resolution runs on the authority and in the
        // harvest preflight. Keep the center and rotated footprint in the same
        // voxel on a deflection so a pile cannot push an item through a wall.
        public const float Clearance = .33f; // diagonal of the largest .23 m display
        public const float LayerHeight = .23f;

        float SupportAndClearWalls(ref float x, float y, ref float z)
        {
            float height = SupportedHeight(x, y, z);
            if (terrain == null) return height;
            int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z), cy = (int)Math.Floor(height);
            if (!terrain.Contains(new BlockPosition(cx, cy, cz))) return height;
            bool Wall(int sx, int sz)
            {
                var cell = new BlockPosition(sx, cy, sz);
                if (!terrain.Contains(cell) || cell == removed || cell == companion) return false;
                return BlockRegistry.Default.Get(terrain.GetBlock(cell)).HasGroundCollider;
            }
            // Keep the item's corners out of the wall. Preserve an arbitrary
            // drop point beside an open cell or on an unloaded frontier.
            const float inset = Clearance * .5f;
            float originalX = x, originalZ = z;
            if (x < cx + inset && Wall(cx - 1, cz)) x = cx + inset;
            if (x > cx + 1 - inset && Wall(cx + 1, cz)) x = cx + 1 - inset;
            if (z < cz + inset && Wall(cx, cz - 1)) z = cz + inset;
            if (z > cz + 1 - inset && Wall(cx, cz + 1)) z = cz + 1 - inset;
            int dx = x < cx + inset ? -1 : x > cx + 1 - inset ? 1 : 0;
            int dz = z < cz + inset ? -1 : z > cz + 1 - inset ? 1 : 0;
            if (dx != 0 && dz != 0 && Wall(cx + dx, cz + dz))
            {
                x = dx < 0 ? cx + inset : cx + 1 - inset;
                z = dz < 0 ? cz + inset : cz + 1 - inset;
            }
            return x == originalX && z == originalZ ? height : SupportedHeight(x, y, z);
        }

        // Closest approach in the horizontal plane during a deflection.
        // Sweeping the entire segment catches a thin obstruction even if
        // both endpoints are clear. This also runs in harvest preflight.
        public static float SweepDistanceSquared(float x, float z, float endX, float endZ, float px, float pz)
        {
            float dx = endX - x, dz = endZ - z;
            float span = dx * dx + dz * dz;
            float t = span > 0 ? Math.Clamp(((px - x) * dx + (pz - z) * dz) / span, 0f, 1f) : 0f;
            float toX = x + dx * t - px, toZ = z + dz * t - pz;
            return toX * toX + toZ * toZ;
        }
        void Settle(ItemStack stack, ref float x, ref float y, ref float z, int count, ReadOnlySpan<int> settled = default)
        {
            if (terrain == null || count == 0) return;
            int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z);
            if (!terrain.Contains(new BlockPosition(cx, (int)Math.Floor(y), cz))) return;
            float floor = y;
            float Height(float px, float pz, ReadOnlySpan<int> order)
            {
                float height = floor;
                for (int i = 0; i < count; i++)
                {
                    var other = items[order.IsEmpty ? i : order[i]];
                    float dx = px - other.X, dz = pz - other.Z;
                    if (dx * dx + dz * dz >= Clearance * Clearance || other.Y < floor - LayerHeight ||
                        other.Y > height + LayerHeight + .0001f) continue;
                    height = Math.Max(height, other.Y + LayerHeight);
                }
                return height;
            }

            float best = Height(x, z, settled);
            if (best == floor) return;
            float contact = best;
            float bx = x, bz = z, distance = 0;
            // A nearly centred block can rest on a flat block. Limit the free
            // standing tower to three, then let further drops spill around it.
            bool Flat(ItemStack value) => itemRegistry.Get(value.ItemId).BlockId is BlockId id &&
                BlockRegistry.Default.Get(id).HasGroundCollider && !BlockState.IsStair(id);
            if (Flat(stack) && best - floor <= LayerHeight * 2 + .0001f)
            {
                for (int n = 0; n < count; n++)
                {
                    var top = items[settled.IsEmpty ? n : settled[n]];
                    if (Math.Abs(top.Y + LayerHeight - best) > .0001f ||
                        top.DistanceSquaredTo(x, top.Y, z) > .055f * .055f || !Flat(top.Stack)) continue;
                    y = top.Y + 2 * CenterHeight;
                    return;
                }
            }
            // Find a supported landing for a tipping or unbalanced drop.
            for (int i = 0; i < 9; ++i)
            {
                float px = cx + .166f + i % 3 * .334f, pz = cz + .166f + i / 3 * .334f;
                float d = (px - x) * (px - x) + (pz - z) * (pz - z);
                if (best == floor && d >= distance) continue;
                float candidate = Height(px, pz, settled);
                if (candidate > best || (candidate == best && d >= distance)) continue;
                if (Math.Abs(SupportedHeight(px, floor, pz) - floor) > .001f) continue;
                bool blocked = false;
                for (int j = 0; j < count; j++)
                {
                    var other = items[settled.IsEmpty ? j : settled[j]];
                    if (other.Y + LayerHeight <= contact + .0001f ||
                        other.Y >= contact + LayerHeight) continue;
                    if (SweepDistanceSquared(x, z, px, pz, other.X, other.Z) >= Clearance * Clearance) continue;
                    blocked = true;
                    break;
                }
                if (blocked) continue;
                distance = d;
                best = candidate;
                bx = px;
                bz = pz;
            }
            x = bx;
            z = bz;
            y = best;
        }

        float SupportedHeight(float x, float y, float z)
        {
            if (terrain == null) return y;
            int cx = (int)Math.Floor(x), cz = (int)Math.Floor(z), cy = (int)Math.Floor(y);
            if (!terrain.Contains(new BlockPosition(cx, cy, cz))) return y;

            float Top(int level)
            {
                var p = new BlockPosition(cx, level, cz);
                if (p == removed || p == companion) return -1;
                var block = terrain.GetBlock(p);
                if (block == BlockRegistry.Air) return -1;
                if (FluidBlocks.IsFluid(block)) return FluidSurface.WorldY(terrain, p, x, z);
                int snow = BlockRegistry.SnowDepth(block);
                if (snow > 0) return level + snow / 16f;
                if (BlockState.IsStair(block))
                {
                    // The upstream corner can collide with the next tread
                    // before the centre reaches the riser.
                    int state = terrain.GetBlockState(p);
                    var direction = BlockState.StairDirection(state);
                    return level + BlockState.StairHeight(state,
                        x - cx + direction.X * Clearance * .5f, z - cz + direction.Z * Clearance * .5f);
                }
                if (FurnitureGeometry.HasParts(block))
                {
                    // A seat, mattress or table only supports a stack where its
                    // actual mesh covers the point. Use the highest board there.
                    float px = (x - cx) * 16, pz = (z - cz) * 16, height = -1;
                    foreach (var part in FurnitureGeometry.At(terrain, p, block, removed, companion))
                        if (px >= part.X && px <= part.X + part.Width && pz >= part.Z && pz <= part.Z + part.Depth)
                            height = Math.Max(height, part.Y + part.Height);
                    return height < 0 ? -1 : level + height / 16f;
                }
                return BlockRegistry.Default.Get(block).HasGroundCollider ? level + 1 : -1;
            }

            // If support was built into the item, lift it to the first clear
            // surface. Never fall through a wall into an unrelated chamber.
            float top = Top(cy);
            if (top >= 0)
            {
                while (top + CenterHeight >= cy + 1 && ++cy < terrain.Bounds.Height)
                {
                    float next = Top(cy);
                    if (next < 0) break;
                    top = next;
                }
            }
            else
                while (cy > 0 && top < 0) top = Top(--cy);
            float center = Math.Max(0, top) + CenterHeight;
            return center < terrain.Bounds.Height ? center : y;
        }

        public GroundItem Find(long id)
        {
            for (int i = 0; i < items.Count; i++)
                if (items[i].Id == id)
                    return items[i];
            return null;
        }

        public void Clear()
        {
            if (items.Count == 0)
                return;

            // Never reuse an ID across a world change while a previous request is in flight.
            items.Clear();
            Revision++;
        }

        // Check the complete harvest before mutating the world. A partial stack can fill an
        // inventory slot and its remainder can merge on the ground, even at the save limit.
        public bool CanAcceptDrops(Inventory inventory, IReadOnlyList<ItemStack> drops,
            float x, float y, float z, long worldTick, string owner, bool allowOverflow = true,
            BlockPosition? removedCell = null, BlockPosition? removedCompanion = null, VoxelWorld world = null)
        {
            if (drops.Count == 0 || (drops.Count == 1 &&
                (drops[0].IsEmpty || inventory.GetAvailableCapacity(drops[0]) >= drops[0].Count)))
                return true;

            Inventory trial = inventory.Copy();
            GroundItemStore overflow = null;
            for (int i = 0; i < drops.Count; i++)
            {
                ItemStack remainder = trial.Add(drops[i]);
                if (remainder.IsEmpty)
                    continue;

                if (!allowOverflow)
                    return false;
                if (overflow == null)
                {
                    // GroundItem is immutable. Trial merges replace references only in this copy.
                    overflow = new GroundItemStore(itemRegistry)
                    {
                        nextId = this.nextId, removed = removedCell, companion = removedCompanion
                    };
                    overflow.items.AddRange(items);
                    // An apparent nearby stack can be left high on another
                    // shelf after mining. Preflight the actual landing points.
                    overflow.RefreshSupport(world ?? terrain);
                }
                if (!overflow.TrySpawn(remainder, x, y, z, worldTick, owner, out _))
                    return false;
            }
            return true;
        }

        public GroundItem Spawn(ItemStack stack, float x, float y, float z, long worldTick,
            string droppedByPlayerId = null)
        {
            if (worldTick < 0 || worldTick > long.MaxValue - DespawnTicks)
                throw new ArgumentOutOfRangeException(nameof(worldTick));
            if (!TrySpawn(stack, x, y, z, worldTick, droppedByPlayerId, out GroundItem item))
                throw new InvalidOperationException("No space for a new ground item.");
            return item;
        }

        public bool TrySpawn(
            ItemStack stack,
            float x,
            float y,
            float z,
            long worldTick,
            string droppedByPlayerId,
            out GroundItem item)
        {
            item = null;
            if (worldTick < 0 || worldTick > long.MaxValue - DespawnTicks)
                return false;
            if (stack.IsEmpty)
                throw new ArgumentException("Ground items require a non-empty stack.", nameof(stack));

            if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
                throw new ArgumentOutOfRangeException(nameof(x), "Ground items require finite coordinates.");

            int maxStack = itemRegistry.Get(stack.ItemId).MaxStackSize;
            if (stack.Count > maxStack)
                throw new ArgumentOutOfRangeException(nameof(stack));

            RemoveExpired(worldTick);
            y = SupportAndClearWalls(ref x, y, ref z);
            // A new protected drop must never give the dropper ownership of a neighbour's items.
            string owner = droppedByPlayerId ?? string.Empty;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem nearby = items[i];
                if (nearby.DroppedByPlayerId != owner || !nearby.Stack.CanStackWith(stack) ||
                    nearby.DistanceSquaredTo(x, y, z) > MergeRadiusBlocks * MergeRadiusBlocks ||
                    nearby.Stack.Count + stack.Count > maxStack)
                    continue;

                items[i] = new GroundItem(nearby.Id, nearby.Stack.WithCount(nearby.Stack.Count + stack.Count),
                    nearby.X, nearby.Y, nearby.Z, worldTick, owner,
                    owner.Length == 0 ? worldTick : worldTick + RecentDropProtectionTicks,
                    worldTick + DespawnTicks);
                Revision++;
                item = items[i];
                return true;
            }

            if (items.Count >= MaxSavedItems)
                return false;
            float surface = y;
            Settle(stack, ref x, ref y, ref z, items.Count);
            if (y > surface)
            {
                // An overfull pile must reject a new drop before inventory
                // changes, never push it up through a low ceiling.
                for (int layer = (int)Math.Floor(surface) + 1; layer <= y + LayerHeight - CenterHeight; ++layer)
                {
                    var cell = new BlockPosition((int)Math.Floor(x), layer, (int)Math.Floor(z));
                    if (!terrain.Contains(cell) || (cell != removed && cell != companion &&
                        BlockRegistry.Default.Get(terrain.GetBlock(cell)).HasGroundCollider)) return false;
                }
            }
            item = new GroundItem(
                nextId++,
                stack,
                x,
                y,
                z,
                worldTick,
                droppedByPlayerId,
                string.IsNullOrEmpty(droppedByPlayerId) ? worldTick : worldTick + RecentDropProtectionTicks,
                worldTick + DespawnTicks);
            items.Add(item);
            Revision++;
            return true;
        }

        // Reload each saved stack independently. Spawning would merge adjacent stacks and
        // restart both timers. Fresh monotonic IDs invalidate picks from the previous world.
        public void RestoreStack(ItemStack stack, float x, float y, float z, long worldTick,
            int remainingTicks, int protectionTicks, string owner)
        {
            if (stack.IsEmpty || stack.Count > itemRegistry.Get(stack.ItemId).MaxStackSize ||
                !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) ||
                remainingTicks <= 0 || remainingTicks > DespawnTicks || protectionTicks < 0 ||
                protectionTicks > RecentDropProtectionTicks || protectionTicks > remainingTicks ||
                items.Count >= MaxSavedItems || worldTick < 0 || worldTick > long.MaxValue - remainingTicks)
                throw new ArgumentException("Invalid stored ground item.");

            long expiry = worldTick + remainingTicks;
            y = SupportAndClearWalls(ref x, y, ref z);
            Settle(stack, ref x, ref y, ref z, items.Count);
            items.Add(new GroundItem(nextId++, stack, x, y, z, expiry - DespawnTicks, owner,
                worldTick + protectionTicks, expiry));
            Revision++;
        }

        public int RemoveExpired(long worldTick)
        {
            int removed = 0;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (!items[i].IsExpired(worldTick))
                    continue;

                items.RemoveAt(i);
                supportStamp = null;
                removed++;
            }

            if (removed > 0)
                Revision++;
            return removed;
        }

        public bool TryPickupNearest(
            Inventory inventory,
            float x,
            float y,
            float z,
            long worldTick,
            string playerId,
            out ItemStack pickedUp)
        {
            if (inventory == null)
                throw new ArgumentNullException(nameof(inventory));

            pickedUp = ItemStack.Empty;
            RemoveExpired(worldTick);

            int bestIndex = -1;
            float bestDistanceSquared = PickupRadiusBlocks * PickupRadiusBlocks;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem item = items[i];
                if (item.IsProtectedFrom(playerId, worldTick))
                    continue;

                float distanceSquared = item.DistanceSquaredTo(x, y, z);
                if (!(distanceSquared <= bestDistanceSquared) || inventory.GetAvailableCapacity(item.Stack) < item.Stack.Count)
                    continue;

                bestDistanceSquared = distanceSquared;
                bestIndex = i;
            }

            if (bestIndex < 0)
                return false;

            return TryCollect(bestIndex, inventory, out pickedUp, out _, -1, -1);
        }

        public bool TryPickup(long id, Inventory inventory, float x, float y, float z, long worldTick,
            string playerId, out ItemStack pickedUp, int reserveEmptySlot = -1) =>
            TryPickup(id, inventory, x, y, z, worldTick, playerId, out pickedUp, out _, reserveEmptySlot, -1);

        public bool TryPickup(long id, Inventory inventory, float x, float y, float z, long worldTick,
            string playerId, out ItemStack pickedUp, out int receivedSlot, int reserveEmptySlot, int reserveOther,
            bool preferBelt = false)
        {
            pickedUp = ItemStack.Empty;
            receivedSlot = -1;
            for (int i = 0; i < items.Count; i++)
            {
                GroundItem item = items[i];
                if (item.Id == id && !item.IsExpired(worldTick) && !item.IsProtectedFrom(playerId, worldTick) &&
                    item.DistanceSquaredTo(x, y, z) <= PickupRadiusBlocks * PickupRadiusBlocks)
                    return TryCollect(i, inventory, out pickedUp, out receivedSlot, reserveEmptySlot, reserveOther, preferBelt);
            }
            return false;
        }

        bool TryCollect(int index, Inventory inventory, out ItemStack pickedUp, out int receivedSlot,
            int reserveEmptySlot, int reserveOther, bool preferBelt = false)
        {
            pickedUp = ItemStack.Empty;
            GroundItem pickup = items[index];
            if (!inventory.TryAddAll(pickup.Stack, out receivedSlot, reserveEmptySlot, reserveOther, preferBelt))
                return false;

            pickedUp = pickup.Stack;
            items.RemoveAt(index);
            supportStamp = null;
            Revision++;
            return true;
        }
    }
}
