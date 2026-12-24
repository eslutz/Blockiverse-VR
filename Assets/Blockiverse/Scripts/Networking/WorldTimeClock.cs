using System;
using Blockiverse.Core;
using UnityEngine;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;

namespace Blockiverse.Networking
{
    public sealed class WorldTimeClock : MonoBehaviour
    {
        public const float DefaultDayLengthSeconds = (float)SimulationTime.TicksPerDay / SimulationTime.TicksPerSecond;
        public const float DefaultStartNormalizedTime = SimulationTime.Dawn;

        // The daylight window over NormalizedTime, shared by the presentation layers (ambience,
        // music), the survival night-cold threshold, and the §6.2 night temperature modifier so
        // they all agree on when night starts. Aliased to WorldConstants rather than re-declared:
        // a second literal here is exactly how this drifted out of step with WeatherService before.
        public const float DayStartNormalizedTime = WorldConstants.DayStartNormalizedTime;
        public const float NightStartNormalizedTime = WorldConstants.NightStartNormalizedTime;

        public static bool IsDay(float normalizedTime) => WorldConstants.IsDay(normalizedTime);

        // The sky reaches the horizon at phase zero and peaks at 0.25.
        // Keep the day counter and saved ticks on their own simulation timeline.
        public static int ClockMinutes(float normalizedTime)
        {
            const int minutesPerDay = 24 * 60;
            int minutes = Mathf.FloorToInt(Normalize(normalizedTime) * minutesPerDay);
            return (minutes + 6 * 60) % minutesPerDay;
        }

        [SerializeField] float dayLengthSeconds = DefaultDayLengthSeconds;
        [SerializeField] float normalizedTime = DefaultStartNormalizedTime;
        [SerializeField] float timeScale = 1.0f;

        // The sub-tick remainder belongs to this timeline only. Derive the displayed
        // phase from ticks on each frame to avoid accumulating a float error all day.
        double tickAccumulator;
        double replicaLead;
        long totalElapsedTicks;
        double startOffsetTicks;
        float initialDaySeconds;
        float initialPhase;
        float initialScale;
        bool configured;

        public event Action<int> Ticked;
        internal bool Sleeping { get; set; }
        public bool AdvancingSleep { get; private set; }

        // Sleep advances the same absolute ticks as ordinary play. Jumping
        // the clock would bypass weather draws, crops, station heat and fluids.
        public int AdvanceSleep(int budget, long limit = long.MaxValue, Func<bool> stillSleeping = null)
        {
            EnsureConfigured();
            int elapsed = 0;
            // For a peer the authoritative endpoint also resolves fractional
            // frame offsets which straddle dawn by a single tick.
            while (elapsed < budget && totalElapsedTicks < limit &&
                   (limit != long.MaxValue || !IsDay(normalizedTime) && !BlockiverseRuntimeState.IsGamePaused &&
                    timeScale > 0 && (stillSleeping == null || stillSleeping())))
            {
                totalElapsedTicks++;
                normalizedTime = CurrentPhase();
                elapsed++;
                AdvancingSleep = true;
                try { Ticked?.Invoke(1); }
                finally { AdvancingSleep = false; }
            }
            return elapsed;
        }

        public float DayLengthSeconds => dayLengthSeconds;
        public float NormalizedTime => normalizedTime;
        public float TimeScale => timeScale;
        public long TotalElapsedTicks => totalElapsedTicks;
        internal uint ControlRevision { get; private set; }

        public WorldCalendar Calendar { get; private set; } = WorldCalendar.Dawn;
        public long DayIndex => totalElapsedTicks / SimulationTime.DayTicks(Calendar);
        public double Fraction => tickAccumulator;
        public CalendarState CaptureCalendar() => new()
        {
            Kind = Calendar, Fraction = tickAccumulator, HasControls = true,
            Phase = normalizedTime, Scale = timeScale
        };

        double Cycle => (double)dayLengthSeconds * WorldConstants.TicksPerSecond;
        double PhaseTicks(float phase) => Calendar == WorldCalendar.Dawn
            ? SimulationTime.SolarTick(phase) : phase * Cycle;
        float CurrentPhase(double advance = 0) => Calendar == WorldCalendar.Dawn
            ? SimulationTime.SolarPhase(totalElapsedTicks, startOffsetTicks + tickAccumulator + advance)
            : Normalize((float)((totalElapsedTicks % Cycle + tickAccumulator + startOffsetTicks + advance) / Cycle));

        void Awake() => EnsureConfigured();

        void EnsureConfigured()
        {
            if (!configured)
                Configure(dayLengthSeconds, normalizedTime, timeScale);
        }

        public void Configure(float dayLengthSeconds, float startNormalizedTime, float timeScale)
        {
            this.dayLengthSeconds = float.IsFinite(dayLengthSeconds) ? Mathf.Max(0.001f, dayLengthSeconds) : DefaultDayLengthSeconds;
            initialDaySeconds = this.dayLengthSeconds;
            Calendar = this.dayLengthSeconds == DefaultDayLengthSeconds ? WorldCalendar.Dawn : WorldCalendar.Legacy;
            initialPhase = float.IsFinite(startNormalizedTime) ? Normalize(startNormalizedTime) : DefaultStartNormalizedTime;
            initialScale = float.IsFinite(timeScale) ? Mathf.Max(0, timeScale) : 1f;
            configured = true;
            totalElapsedTicks = 0;
            replicaLead = 0;
            tickAccumulator = 0;
            normalizedTime = initialPhase;
            startOffsetTicks = PhaseTicks(initialPhase);
            this.timeScale = initialScale;
        }

        // A creative time jump or a frozen cycle is local to the world being edited.
        public void ResetForWorld(long ticks)
        {
            Sleeping = false;
            EnsureConfigured();
            dayLengthSeconds = initialDaySeconds;
            Calendar = initialDaySeconds == DefaultDayLengthSeconds ? WorldCalendar.Dawn : WorldCalendar.Legacy;
            startOffsetTicks = PhaseTicks(initialPhase);
            timeScale = initialScale;
            RestoreElapsedTicks(ticks);
        }

        public void RestoreElapsedTicks(long ticks)
        {
            EnsureConfigured();
            totalElapsedTicks = Math.Max(0L, ticks);
            replicaLead = 0;
            tickAccumulator = 0;
            normalizedTime = CurrentPhase();
        }

        public void RestoreCalendar(CalendarState saved, long ticks)
        {
            if (!saved.IsValid) throw new ArgumentOutOfRangeException(nameof(saved));
            EnsureConfigured();
            Calendar = saved.Kind;
            timeScale = initialScale;
            dayLengthSeconds = (float)SimulationTime.DayTicks(Calendar) / SimulationTime.TicksPerSecond;
            startOffsetTicks = PhaseTicks(Calendar == WorldCalendar.Legacy ? SimulationTime.LegacyStart : SimulationTime.Dawn);
            RestoreElapsedTicks(ticks);
            tickAccumulator = saved.Fraction;
            if (saved.HasControls)
                ApplyHostControls(saved.Phase, saved.Scale, ticks, saved.Fraction);
            else
                normalizedTime = CurrentPhase();
        }

        // Creative time jumps preserve simulation ticks, including the partial tick.
        public void SetNormalizedTime(float value)
        {
            if (!float.IsFinite(value))
                return;
            EnsureConfigured();
            normalizedTime = Normalize(value);
            startOffsetTicks = PhaseTicks(normalizedTime) - totalElapsedTicks % Cycle - tickAccumulator;
            ControlRevision++;
        }

        public void SetTimeScale(float value)
        {
            EnsureConfigured();
            if (!float.IsFinite(value))
                return;
            timeScale = Mathf.Max(0.0f, value);
            ControlRevision++;
        }

        // A phase is meaningful at its source tick. Late arrival must not reset the
        // initial configuration used by ResetForWorld or replay simulation ticks.
        internal void ApplyHostControls(float phase, float scale, long effectiveTick, double fraction = 0)
        {
            EnsureConfigured();
            timeScale = scale;
            tickAccumulator = fraction;
            startOffsetTicks = PhaseTicks(phase) - (scale == 0 ? totalElapsedTicks : effectiveTick) % Cycle - fraction;
            normalizedTime = CurrentPhase();
        }

        public void Tick(float deltaSeconds)
        {
            EnsureConfigured();
            if (!Mathf.Approximately(timeScale, 0.0f))
                SetNormalizedTime(CurrentPhase((double)deltaSeconds * timeScale * WorldConstants.TicksPerSecond));
        }

        public void AdvanceRuntime(float deltaSeconds)
        {
            if (BlockiverseRuntimeState.IsGamePaused || !(deltaSeconds > 0f))
                return;

            EnsureConfigured();
            if (Mathf.Approximately(timeScale, 0.0f))
                return;

            double ticks = tickAccumulator + (double)deltaSeconds * timeScale * WorldConstants.TicksPerSecond;
            if (replicaLead > 0)
            {
                double held = Math.Min(replicaLead, ticks);
                ticks -= held;
                replicaLead -= held;
            }
            if (ticks > int.MaxValue || totalElapsedTicks >= long.MaxValue - (long)ticks)
                return;

            int elapsed = (int)ticks;
            tickAccumulator = ticks - elapsed;
            AdvanceTimeline(elapsed);
        }

        // A periodic correction is not a load. Emit missed ticks through the normal
        // simulation event. If slightly ahead, wait for the host instead of running
        // growth, fluid and survival ticks a second time after a rewind.
        internal void FollowHostTicks(int difference)
        {
            replicaLead = Math.Max(0, -difference);
            tickAccumulator = 0;
            AdvanceTimeline(Math.Max(0, difference));
        }

        void AdvanceTimeline(int elapsed)
        {
            totalElapsedTicks += elapsed;
            normalizedTime = CurrentPhase();
            if (elapsed > 0)
                Ticked?.Invoke(elapsed);
        }

        void Update()
        {
            if (!Sleeping) AdvanceRuntime(Time.deltaTime);
        }

        static float Normalize(float value)
        {
            value %= 1.0f;
            return value < 0.0f ? value + 1.0f : value;
        }
    }
}
