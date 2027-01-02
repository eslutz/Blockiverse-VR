using System;

namespace Blockiverse.Voxel
{
    // Percent is reflected luminance at one block on a neutral, sun-facing reference.
    // Source strength is in simulation units, never in Unity intensity units.
    public readonly struct LightSourceDefinition
    {
        public readonly int Level, Percent, Radius, MinSpacing, MaxSpacing;
        public readonly bool Cool, Portable, Flame;
        public readonly float Height;
        public float Brightness => Percent * .01f;

        public LightSourceDefinition(int level, int percent, int radius, bool cool = false,
            bool portable = false, bool flame = false, float height = 0, int min = 0, int max = 0)
        {
            if ((uint)level > LightSources.Maximum || (uint)percent > 100 || radius < 0 ||
                radius > LightSources.MaxRadius) throw new ArgumentOutOfRangeException(nameof(level));
            Level = level; Percent = percent; Radius = radius; Cool = cool; Portable = portable;
            Flame = flame; Height = height; MinSpacing = min; MaxSpacing = max;
        }

        public int Gameplay(float distance)
        {
            if (distance >= Radius || distance < 0) return 0;
            return Math.Clamp(Level - (int)Math.Ceiling(distance), 0, LightSources.GameplayMax);
        }
    }

    public static class LightSources
    {
        public const int Maximum = 30, GameplayMax = 15, MaxRadius = 24;
        public const int Generated = 1 << 24;
        public static readonly LightSourceDefinition Staropal = new(5, 15, 5, true);
        public static readonly LightSourceDefinition Quartz = new(7, 25, 7, true);
        public static readonly LightSourceDefinition Torch = new(8, 35, 8, portable: true, flame: true, height: .60f, min: 6, max: 8);
        public static readonly LightSourceDefinition Flow = new(9, 40, 7);
        public static readonly LightSourceDefinition Ember = new(10, 50, 9);
        public static readonly LightSourceDefinition Lantern = new(12, 55, 12, portable: true, flame: true, height: .32f, min: 10, max: 14);
        public static readonly LightSourceDefinition Fire = new(12, 65, 10, flame: true);
        public static readonly LightSourceDefinition Flare = new(15, 95, 15, flame: true);
        public static readonly LightSourceDefinition Lumen = new(18, 80, 20, true, height: .65f, min: 20, max: 24);
        public static readonly LightSourceDefinition Everlight = new(20, 90, 24, true, true, height: .32f);

        public static LightSourceDefinition Get(BlockId id)
        {
            if (id == BlockRegistry.Glowwick) return Torch;
            if (id == BlockRegistry.Lantern) return Lantern;
            if (id == BlockRegistry.LumenLamp) return Lumen;
            if (id == BlockRegistry.EverlightLantern) return Everlight;
            if (id == BlockRegistry.Campfire || id == BlockRegistry.Fireplace) return Fire;
            if (id == BlockRegistry.SparkFlare) return Flare;
            if (id == BlockRegistry.Emberflow) return Ember;
            if (id == BlockRegistry.EmberflowFlow) return Flow;
            if (id == BlockRegistry.StaropalGeode) return Staropal;
            if (id == BlockRegistry.LumenQuartzCluster) return Quartz;
            return default;
        }

        // The contact face is inferred identically by mesh jobs, previews and live lights.
        public const float WallOffset = 5f / 16f;
        static readonly BlockPosition[] Walls = { new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1) };

        public static bool CanSupport(BlockDefinition def)
        {
            var block = def.Id;
            return def.IsSolid && def.HasGroundCollider && !IsFixture(block) &&
                !FurnitureGeometry.HasParts(block) && !Furniture.IsDoor(block) &&
                block != BlockRegistry.PantryJar && block != BlockRegistry.ReedBasket &&
                block != BlockRegistry.PondBasket && block != BlockRegistry.Campfire && block != BlockRegistry.Fireplace;
        }

        // The two halves remain ordinary items. Removing the lamp first preserves
        // its charge through the same harvest transaction as a loose fixture.
        public static bool ValidPostEdit(VoxelWorld world, BlockRegistry registry, BlockPosition p, BlockId next, int nextState = 0)
        {
            // An empty hook occupies an air cell. Check the unseen half of beds
            // and doors here so the placement preview and host reject the same edit.
            if (!ValidPostCell(world, registry, p, next, nextState)) return false;
            return !Furniture.TryPartner(p, next, out var partner, out var other, nextState) ||
                world.Contains(partner) && ValidPostCell(world, registry, partner, other, BlockState.Default);
        }

        static bool ValidPostCell(VoxelWorld world, BlockRegistry registry, BlockPosition p, BlockId next, int nextState)
        {
            var below = p + new BlockPosition(0, -1, 0);
            var above = p + new BlockPosition(0, 1, 0);
            bool hasAbove = world.Contains(above);
            if (next == BlockRegistry.LanternPost)
                return hasAbove && world.GetBlock(above) == BlockRegistry.Air &&
                    world.Contains(below) && CanSupport(registry.Get(world.GetBlock(below))) &&
                    world.GetBlock(below) != BlockRegistry.LanternPost;
            if (world.GetBlock(p) == BlockRegistry.LanternPost && hasAbove &&
                IsFixture(world.GetBlock(above))) return false;
            if (hasAbove && world.GetBlock(above) == BlockRegistry.LanternPost && !CanSupport(registry.Get(next)))
                return false;
            if (!world.Contains(below) || world.GetBlock(below) != BlockRegistry.LanternPost ||
                next == BlockRegistry.Lantern || next == BlockRegistry.Air) return true;
            // Creative undo can restore a removed civic beacon, but ordinary
            // empty hooks only take portable fuel-burning Lanterns.
            return next == BlockRegistry.LumenLamp && nextState == Generated &&
                (world.GetBlockState(below) & Generated) != 0;
        }

        public static BlockPosition Support(VoxelWorld world, BlockRegistry registry, BlockPosition cell,
            BlockChange? beforeEdit = null)
        {
            bool Solid(BlockPosition offset)
            {
                var test = cell + offset;
                if (!world.Contains(test)) return false;
                var block = beforeEdit is BlockChange edit && edit.Position == test
                    ? edit.PreviousBlock : world.GetBlock(test);
                return CanSupport(registry.Get(block));
            }
            var below = cell + new BlockPosition(0, -1, 0);
            if (world.Contains(below) && (beforeEdit is BlockChange prior && prior.Position == below ?
                prior.PreviousBlock : world.GetBlock(below)) == BlockRegistry.LanternPost)
                return new BlockPosition(0, -1, 0);
            if (Solid(new BlockPosition(0, -1, 0))) return default;
            foreach (var direction in Walls) if (Solid(direction)) return direction;
            var above = new BlockPosition(0, 1, 0);
            return Solid(above) ? above : default;
        }

        public static float Bottom(BlockId id, BlockPosition support)
        {
            if (support == default) return 0f;
            if (support.Y < 0) return id == BlockRegistry.LumenLamp ? .125f : .44f;
            if (support.Y == 1) return id == BlockRegistry.Glowwick ? .25f : 1f - Get(id).Height;
            return id == BlockRegistry.Glowwick ? .25f : id == BlockRegistry.LumenLamp ? .175f : .5f;
        }

        // Supercover traversal shared by generation and authoritative sight checks.
        public static bool Clear(VoxelWorld world, BlockPosition from, BlockPosition to,
            BlockRegistry registry = null, bool light = true)
        {
            registry ??= BlockRegistry.Default;
            if (!world.Contains(from) || !world.Contains(to)) return false;
            int ax = Math.Abs(to.X - from.X), ay = Math.Abs(to.Y - from.Y), az = Math.Abs(to.Z - from.Z);
            int sx = Math.Sign(to.X - from.X), sy = Math.Sign(to.Y - from.Y), sz = Math.Sign(to.Z - from.Z);
            int x = 1, y = 1, z = 1;
            while (from != to)
            {
                double tx = ax == 0 ? double.MaxValue : (double)x / ax;
                double ty = ay == 0 ? double.MaxValue : (double)y / ay;
                double tz = az == 0 ? double.MaxValue : (double)z / az;
                double nearest = Math.Min(tx, Math.Min(ty, tz));
                int mask = (tx == nearest ? 1 : 0) | (ty == nearest ? 2 : 0) | (tz == nearest ? 4 : 0);
                for (int sub = mask; sub != 0; sub = (sub - 1) & mask)
                {
                    var test = from + new BlockPosition( (sub & 1) != 0 ? sx : 0, (sub & 2) != 0 ? sy : 0, (sub & 4) != 0 ? sz : 0);
                    if (test == to) continue;
                    // ADR 0013: a ray can pass through a column that is not loaded; it sees nothing.
                    if (!world.Contains(test)) return false;
                    var block = registry.Get(world.GetBlock(test));
                    if (light ? block.BlocksLight && block.LightTransmission <= 0 &&
                        !(block.Id == BlockRegistry.Chimney && world.Openings.Contains(test)) : block.HasGroundCollider) return false;
                }
                if ((mask & 1) != 0) { from = from + new BlockPosition( sx, 0, 0); x += 2; }
                if ((mask & 2) != 0) { from = from + new BlockPosition( 0, sy, 0); y += 2; }
                if ((mask & 4) != 0) { from = from + new BlockPosition( 0, 0, sz); z += 2; }
            }
            return true;
        }

        // The authoritative socket is independent of the player's local skin.
        // Torches point forward from the grip. Lanterns hang below the bail.
        public static float GripOffset(BlockId id) =>
            id == BlockRegistry.Glowwick ? Torch.Height * .72f : -Get(id).Height * 10f / 16f;

        public static bool IsFixture(BlockId id) => Get(id).Height > 0;
        // Axis probes sample the nearest illuminated side of a cell, so a touching
        // crystal still reads as its full 7 or 5. Crops never use this: they need sunlight.
        public static int ProbeLight(BlockId id, float distance) =>
            distance >= Get(id).Radius ? 0 : Gameplay(id, Math.Max(0, distance - 1));

        public static int Gameplay(BlockId id, float distance) => Get(id).Gameplay(distance);
    }
}
