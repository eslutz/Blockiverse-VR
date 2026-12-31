using System;

namespace Blockiverse.Voxel
{
    // Zero is also the value of an absent schema-1 field.
    public enum WorldCalendar { Legacy = 0, Dawn = 1 }

    [Serializable]
    public struct CalendarState
    {
        public WorldCalendar Kind;
        public double Fraction;
        public bool HasControls;
        public float Phase;
        public float Scale;

        public static CalendarState NewWorld => new() { Kind = WorldCalendar.Dawn };
        public bool IsValid => (Kind == WorldCalendar.Legacy || Kind == WorldCalendar.Dawn) &&
            Fraction >= 0 && Fraction < 1 &&
            (!HasControls || Phase >= 0 && Phase < 1 && float.IsFinite(Scale) && Scale >= 0);
    }

    public static class SimulationTime
    {
        public const int TicksPerSecond = 20;
        public const int LegacyTicksPerDay = 24000;
        public const float LegacyStart = .22f;
        public const int DaylightTicks = 20 * 60 * TicksPerSecond;
        public const int NightTicks = 12 * 60 * TicksPerSecond;
        public const int TicksPerDay = DaylightTicks + NightTicks;
        public const float Dawn = .05f;
        public const float Dusk = .55f;
        public const int GrowthPeriodsPerDay = 20;

        public static int DayTicks(WorldCalendar calendar) =>
            calendar == WorldCalendar.Legacy ? LegacyTicksPerDay : TicksPerDay;

        // Keep the integral timeline out of floating point until the modulo.
        // Elapsed ticks also drive fluid, station and survival timers. Changing
        // the solar offset must never advance any of those timers.
        public static float SolarPhase(long ticks, double offsetTicks = 0)
        {
            double t = (ticks % TicksPerDay + offsetTicks) % TicksPerDay;
            if (t < 0) t += TicksPerDay;
            double phase = t < DaylightTicks ? .05d + .5d * t / DaylightTicks
                : .55d + .5d * (t - DaylightTicks) / NightTicks;
            float result = (float)(phase >= 1d ? phase - 1d : phase);
            // Do not round the last fraction of a tick into the next band.
            if (t < DaylightTicks && result >= Dusk) return .54999995f;
            if (t >= DaylightTicks && phase >= 1d && result >= Dawn) return .049999997f;
            return result >= 1f ? 0f : result;
        }

        public static double SolarTick(float phase)
        {
            double p = phase < Dawn ? phase + 1d : phase;
            double tick = p < Dusk ? (p - .05d) * (2 * DaylightTicks)
                : DaylightTicks + (p - .55d) * (2 * NightTicks);
            // Undo the roundoff of a float phase that came from a whole tick.
            double nearest = Math.Round(tick);
            return Math.Abs(tick - nearest) < .002d ? nearest : tick;
        }
    }
}
