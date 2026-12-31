using System;

namespace Blockiverse.Voxel
{
    /// <summary>Fuel belongs to the placed hearth. A recovered fireplace is always cold.</summary>
    public static class FireplaceFuel
    {
        // Two units per least common multiple of all six day/difficulty durations.
        // This keeps bit zero clear and even a full charge below the provenance bit.
        const int Day = 2_304_000;
        public const int Wood = 3 * Day;
        public const int Coal = 7 * Day;
        // Zero is also cold. Persist an explicit marker once spent, so a generated
        // fireplace cannot regain its original fuel on reload or at a late join.
        public const int EmptyState = 2;
        public const int FullState = EmptyState + Coal;

        public static bool IsValid(int state) => (uint)state <= FullState && (state & 1) == 0;
        public static bool Lit(int state) => state > EmptyState && IsValid(state);
        static int Remaining(int state) => Lit(state) ? state - EmptyState : 0;
        public static int Percent(int state) => (Remaining(state) + Coal / 100 - 1) / (Coal / 100);

        static int Rate(WorldDifficulty difficulty, int dayTicks)
        {
            int multiplier = difficulty == WorldDifficulty.Easy ? 4 : difficulty == WorldDifficulty.Normal ? 3 : 2;
            return Day * 2 / multiplier / dayTicks;
        }

        public static int RemainingTicks(int state, WorldDifficulty difficulty, int dayTicks)
        {
            int rate = Rate(difficulty, dayTicks);
            return (Remaining(state) + rate - 1) / rate;
        }

        public static bool TryAdd(int state, int charge, out int next)
        {
            next = state;
            if (!IsValid(state) || (charge != Wood && charge != Coal) || Remaining(state) > Coal - charge)
                return false;
            next = EmptyState + Remaining(state) + charge;
            return true;
        }

        public static int Burn(int state, int ticks, WorldDifficulty difficulty, int dayTicks)
        {
            if (!Lit(state) || ticks <= 0) return state;
            long spent = (long)ticks * Rate(difficulty, dayTicks);
            return EmptyState + (int)Math.Max(0, Remaining(state) - spent);
        }

        public static void Advance(VoxelWorld world, BlockPosition cell, int ticks)
        {
            if (ticks <= 0 || !world.Contains(cell) || world.GetBlock(cell) != BlockRegistry.Fireplace) return;
            int before = world.GetBlockState(cell);
            int after = Burn(before, ticks, world.Difficulty, world.DayTicks);
            if (after == before) return;
            // The first moment another plank fits is 4/7 remaining. That can
            // fall inside a single displayed percentage, but changes the guest's
            // trigger action immediately. Coal fits only at burnout (0%).
            bool plankFitsNow = before > FullState - Wood && after <= FullState - Wood;
            if (plankFitsNow || Percent(before) != Percent(after)) world.SetBlock(cell, BlockRegistry.Fireplace, true, after);
            else world.SetBlockState(cell, after);
        }
    }
}
