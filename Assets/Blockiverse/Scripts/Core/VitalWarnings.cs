using System;

namespace Blockiverse.Core
{
    [Flags]
    public enum Vital { None = 0, Health = 1, Food = 2, Water = 4, Stamina = 8, Air = 16 }

    public readonly struct VitalWarning
    {
        public readonly Vital Half;
        public readonly Vital Quarter;
        public bool Critical => Quarter != Vital.None;
        public bool Any => Critical || Half != Vital.None;

        public VitalWarning(Vital half, Vital quarter)
        {
            // A large fall can cross both thresholds. Announce the urgent one once.
            Half = half & ~quarter;
            Quarter = quarter;
        }
    }

    // A loaded world establishes a baseline. A persistent low value keeps its
    // pip, but only a downward crossing asks for a caption, a sound and a buzz.
    public struct VitalWarnings
    {
        bool sampled;
        Vital previousHalf, previousQuarter;
        public Vital Low => previousQuarter;

        public VitalWarning Sample(int health, int maxHealth, int food, int water, int stamina, int max)
        {
            Vital half = Vital.None, quarter = Vital.None;
            Include(Vital.Health, health, maxHealth, ref half, ref quarter);
            Include(Vital.Food, food, max, ref half, ref quarter);
            Include(Vital.Water, water, max, ref half, ref quarter);
            Include(Vital.Stamina, stamina, max, ref half, ref quarter);
            var crossing = sampled
                ? new VitalWarning(half & ~previousHalf, quarter & ~previousQuarter) : default;
            previousHalf = half;
            previousQuarter = quarter;
            sampled = true;
            return crossing;
        }

        static void Include(Vital item, int value, int max, ref Vital half, ref Vital quarter)
        {
            if (max <= 0) return;
            if (2L * value <= max) half |= item;
            if (4L * value <= max) quarter |= item;
        }
    }
}
