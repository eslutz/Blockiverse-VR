using System;
using Blockiverse.Core;
using UnityEngine;
using Blockiverse.WorldGen;

namespace Blockiverse.Networking
{
    public sealed class WorldTimeClock : MonoBehaviour
    {
        // Canonical day length: 1 game day = 24000 ticks = 20 real minutes (1200 s) at 20 ticks/second.
        // See docs/rulesets/voxel_world_environment_effects.md §2.
        public const float DefaultDayLengthSeconds = 1200.0f;
        public const float DefaultStartNormalizedTime = 0.22f;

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
        float startNormalizedOffset = DefaultStartNormalizedTime;
        float initialPhase;
        float initialScale;
        bool configured;

        public event Action<int> Ticked;
        internal bool Sleeping { get; set; }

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
                normalizedTime = Normalize(startNormalizedOffset + ElapsedPhase);
                elapsed++;
                Ticked?.Invoke(1);
            }
            return elapsed;
        }

        public float DayLengthSeconds => dayLengthSeconds;
        public float NormalizedTime => normalizedTime;
        public float TimeScale => timeScale;
        public long TotalElapsedTicks => totalElapsedTicks;
        internal uint ControlRevision { get; private set; }

        float ElapsedPhase
        {
            get
            {
                double ticksPerDay = (double)dayLengthSeconds * WorldConstants.TicksPerSecond;
                return (float)(((totalElapsedTicks % ticksPerDay) + tickAccumulator) / ticksPerDay);
            }
        }

        void Awake() => EnsureConfigured();

        void EnsureConfigured()
        {
            if (!configured)
                Configure(dayLengthSeconds, normalizedTime, timeScale);
        }

        public void Configure(float dayLengthSeconds, float startNormalizedTime, float timeScale)
        {
            this.dayLengthSeconds = float.IsFinite(dayLengthSeconds) ? Mathf.Max(0.001f, dayLengthSeconds) : DefaultDayLengthSeconds;
            initialPhase = float.IsFinite(startNormalizedTime) ? Normalize(startNormalizedTime) : DefaultStartNormalizedTime;
            initialScale = float.IsFinite(timeScale) ? Mathf.Max(0, timeScale) : 1f;
            configured = true;
            totalElapsedTicks = 0;
            replicaLead = 0;
            tickAccumulator = 0;
            normalizedTime = startNormalizedOffset = initialPhase;
            this.timeScale = initialScale;
        }

        // A creative time jump or a frozen cycle is local to the world being edited.
        public void ResetForWorld(long ticks)
        {
            Sleeping = false;
            EnsureConfigured();
            startNormalizedOffset = initialPhase;
            timeScale = initialScale;
            RestoreElapsedTicks(ticks);
        }

        public void RestoreElapsedTicks(long ticks)
        {
            EnsureConfigured();
            totalElapsedTicks = Math.Max(0L, ticks);
            replicaLead = 0;
            tickAccumulator = 0;
            normalizedTime = Normalize(startNormalizedOffset + ElapsedPhase);
        }

        // Creative time jumps preserve simulation ticks, including the partial tick.
        public void SetNormalizedTime(float value)
        {
            if (!float.IsFinite(value))
                return;
            EnsureConfigured();
            normalizedTime = Normalize(value);
            startNormalizedOffset = Normalize(normalizedTime - ElapsedPhase);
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
        internal void ApplyHostControls(float phase, float scale, long effectiveTick)
        {
            EnsureConfigured();
            timeScale = scale;
            double ticksPerDay = (double)dayLengthSeconds * WorldConstants.TicksPerSecond;
            double advance = scale == 0 ? 0 : (totalElapsedTicks - effectiveTick) / ticksPerDay;
            normalizedTime = Normalize((float)(phase + advance));
            startNormalizedOffset = Normalize(normalizedTime - ElapsedPhase);
        }

        public void Tick(float deltaSeconds)
        {
            EnsureConfigured();
            if (!Mathf.Approximately(timeScale, 0.0f))
                SetNormalizedTime(normalizedTime + deltaSeconds * timeScale / dayLengthSeconds);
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
            normalizedTime = Normalize(startNormalizedOffset + ElapsedPhase);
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
