using System;

namespace Blockiverse.Voxel
{
    /// <summary>One oil charge fills the reservoir. Store consumed fuel rather
    /// than a deadline, so stowed lanterns and unloaded columns pause cleanly.
    /// Zero is full. Bit zero is reserved for leaves, bit 24 for provenance.
    /// Each calendar/difficulty combination spends an exact integer per tick.</summary>
    public static class LanternFuel
    {
        public const int Capacity = 6_912_000;
        public const int Wood = Capacity / 6;
        public const int Coal = Capacity / 2;
        public const int Oil = Capacity;
        // This flag follows held stacks and placed cells across save and replication.
        // Fuel values and status percentages always mask it out.
        public const int DaylightStandby = 1 << 23;
        const int Flags = LightSources.Generated | DaylightStandby;
        public static bool Lit(int state) => (state & DaylightStandby) == 0 && !IsEmpty(state);
        public static int OperatingState(int state, int daylight) =>
            daylight <= 6 ? state & ~DaylightStandby : daylight >= 8 ? state | DaylightStandby : state;
        public const int StarterState = Capacity - Wood;

        public static int FullState(WorldDifficulty difficulty) => 0;
        public static bool IsValid(int state) =>
            (state & 1) == 0 && (uint)(state & ~Flags) <= Capacity;

        public static int PortableState(int state) =>
            IsValid(state) ? state & ~Flags : Capacity;

        public static bool IsEmpty(int state) => PortableState(state) >= Capacity;
        public static bool IsLow(int state) => PortableState(state) >= Capacity * 4 / 5;
        public static float Fraction(int state) => (Capacity - PortableState(state)) / (float)Capacity;
        public static int Percent(int state) => (Capacity - PortableState(state) + Capacity / 100 - 1) / (Capacity / 100);

        // A full reservoir lasts 3, 4.5 or 6 in-game days respectively.
        static int Rate(WorldDifficulty difficulty, int dayTicks)
        {
            int halfDays = difficulty == WorldDifficulty.Hard ? 6 : difficulty == WorldDifficulty.Easy ? 12 : 9;
            return Capacity * 2 / halfDays / dayTicks;
        }

        public static int RemainingTicks(int state, WorldDifficulty difficulty, int dayTicks)
        {
            int rate = Rate(difficulty, dayTicks);
            return (Capacity - PortableState(state) + rate - 1) / rate;
        }

        public static int Burn(int state, int ticks, WorldDifficulty difficulty, int dayTicks)
        {
            long consumed = (long)Math.Max(ticks, 0) * Rate(difficulty, dayTicks);
            return (state & Flags) | (int)Math.Min(Capacity, PortableState(state) + consumed);
        }

        public static bool TryAdd(int state, int charge, out int next)
        {
            next = state;
            if (!IsValid(state) || charge <= 0 || charge > PortableState(state)) return false;
            next = state - charge;
            return true;
        }

        public static bool TopOff(VoxelWorld world, BlockPosition lamp)
        {
            if (world == null || !world.Contains(lamp) || world.GetBlock(lamp) != BlockRegistry.Lantern)
                return false;
            int state = world.GetBlockState(lamp);
            if (PortableState(state) == 0) return false;
            world.SetBlock(lamp, BlockRegistry.Lantern, true, state & Flags);
            return true;
        }

        public static void Advance(VoxelWorld world, BlockPosition lamp, int ticks, int daylight = 7)
        {
            int before = world.GetBlockState(lamp);
            int after = OperatingState(before, daylight);
            if (Lit(after)) after = Burn(after, ticks, world.Difficulty, world.DayTicks);
            if (after == before) return;
            // Only publish meaningful transitions. Sending a mesh rebuild and
            // world delta for every simulation tick would swamp large villages.
            // A guest offers a refill from its mirrored state, so it also needs the moment that a
            // plank or coal first fits. Oil fits only once empty, which already changes Lit.
            bool Fits(int charge) => PortableState(before) < charge && PortableState(after) >= charge;
            if (IsLow(before) != IsLow(after) || Lit(before) != Lit(after) || Fits(Wood) || Fits(Coal))
                world.SetBlock(lamp, BlockRegistry.Lantern, true, after);
            else
                world.SetBlockState(lamp, after);
        }
    }
}
