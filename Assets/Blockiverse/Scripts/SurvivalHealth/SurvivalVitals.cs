using System;
using Blockiverse.Core;

namespace Blockiverse.Survival
{
    // Player survival vitals: hunger, thirst, and stamina (0..max, max 100 per the survival
    // menus HUD). Depletion/regen rates are tunable balance constants (the rulesets fix the
    // 0..100 range and persistence fields but not the rates). Hunger/thirst depletion is driven
    // by world ticks; reaching zero applies periodic starvation/dehydration damage that callers
    // route into PlayerVitals. Stamina regenerates over time and is spent by exertion.
    public sealed class SurvivalVitals : ISurvivalVitalsView
    {
        public const int DefaultMax = 100;

        // Normal idle rates are independent of the world's solar calendar.
        public const int HungerTicksPerPoint = 720;
        public const int ThirstTicksPerPoint = 540;
        public const int DrowningDamageIntervalTicks = 40;
        public const int DrowningDamagePerInterval = 2;
        public const int AirRefillPerTick = 6;
        // Stamina recovers one point every second of rest.
        public const int StaminaRegenTicksPerPoint = 20;
        // While starving or dehydrated, deal damage on this cadence. Normal difficulty applies
        // 4 HP/minute per empty vital, enough to make an ignored vital failure urgent.
        public const int StarvationDamageIntervalTicks = 600;
        public const int StarvationDamagePerInterval = 2;
        // Cold weather pressure is tick-driven, not frame-driven, so clients remain aligned with
        // the host's synced weather/time state.
        public const int EnvironmentExposureDamageIntervalTicks = 600;
        public const int EnvironmentExposureDamagePerInterval = 1;
        public const float ColdExposureTemperatureThresholdC = 2.0f;
        // Night-cold threshold, chosen against the §6.2 altitude lapse so the temperate starter
        // biomes stay safe on clear nights across their real terrain, not just at sea level. A
        // pinewild clear night is 10 - 5 - 0.15 °C per block above sea level: the previous 5.0
        // threshold was met exactly at sea level but crossed by every column even one block
        // higher, taxing effectively the whole forest 20 HP per clear night. At 3.0 the pinewild
        // floor stays safe through +13 blocks and clear-night pressure starts at +14 (2.9 °C),
        // meadow and wetland cannot reach it inside the 0-48 playable relief band, and highlands
        // (night terrain at or below -2.1 °C) and tundra stay dangerous. Strictly below, not
        // at-or-below: whether a place that lands exactly on the threshold bleeds every night
        // must be a decision, not a float-boundary accident — pinned by
        // SurvivalVitalsEditModeTests.NightColdThresholdExcludesItsOwnBoundary, and pinned at
        // representative pinewild altitudes by
        // WeatherServiceEditModeTests.TemperateForestOnAClearNightIsNotInColdPressure.
        public const float NightColdPressureThresholdC = 3.0f;
        public const float FallSafeDistanceMeters = 3.0f;
        public const int FallDamagePerMeter = 6;
        public const int FallMaxDamage = 60;

        int hungerAccumulator;
        int thirstAccumulator;
        int staminaAccumulator;
        int starvationAccumulator;
        int dehydrationAccumulator;
        int drowningAccumulator;
        bool remindOnReentry;
        int environmentExposureAccumulator;

        public SurvivalVitals(int max = DefaultMax)
        {
            if (max <= 0)
                throw new ArgumentOutOfRangeException(nameof(max), "Max vital value must be greater than zero.");

            Max = max;
            Hunger = max;
            Thirst = max;
            Stamina = max;
            AirCapacity = AirTicks = SurvivalDifficultyProfile.Normal.AirTicks;
        }

        public int Max { get; }
        public int Hunger { get; private set; }
        public int Thirst { get; private set; }
        public int Stamina { get; private set; }
        public int AirTicks { get; private set; }
        public int AirCapacity { get; private set; }

        public bool IsStarving => Hunger <= 0;
        public bool IsDehydrated => Thirst <= 0;

        public int Tick(int ticks) => Tick(ticks, SurvivalDifficultyProfile.Normal);

        // Advances vitals by the given number of ticks. Returns the health damage to apply this
        // step from starvation/dehydration (0 when both are above zero).
        public int Tick(int ticks, SurvivalDifficultyProfile difficulty, bool acceleratedSleep = false, bool hungerAndThirstEnabled = true)
        {
            if (ticks <= 0)
                return 0;

            if (!difficulty.IsValid)
                difficulty = SurvivalDifficultyProfile.Normal;

            if (!hungerAndThirstEnabled)
            {
                SuppressNeeds();
                Stamina = RegenWithAccumulator(Stamina, ref staminaAccumulator, ticks, difficulty.StaminaRegenTicksPerPoint, Max);
                return 0;
            }
            int rate = acceleratedSleep ? 1 : 4;
            Hunger = Deplete(Hunger, ref hungerAccumulator, ticks, difficulty.HungerTicksPerPoint, rate, out int starving);
            Thirst = Deplete(Thirst, ref thirstAccumulator, ticks, difficulty.ThirstTicksPerPoint, rate, out int dehydrated);
            Stamina = RegenWithAccumulator(Stamina, ref staminaAccumulator, ticks, difficulty.StaminaRegenTicksPerPoint, Max);
            return PeriodicDamage(starving, ref starvationAccumulator, difficulty.StarvationDamageIntervalTicks,
                       difficulty.StarvationDamagePerInterval)
                 + PeriodicDamage(dehydrated, ref dehydrationAccumulator, difficulty.StarvationDamageIntervalTicks,
                       difficulty.StarvationDamagePerInterval);
        }

        public void SuppressNeeds()
        {
            Hunger = Thirst = Max;
            hungerAccumulator = thirstAccumulator = starvationAccumulator = dehydrationAccumulator = 0;
        }

        public void ConfigureAir(SurvivalDifficultyProfile difficulty)
        {
            int capacity = difficulty.AirTicks;
            AirTicks = (int)((long)AirTicks * capacity / AirCapacity);
            AirCapacity = capacity;
        }

        // The caller must have a valid physical head sample. A missing sample
        // suspends this integration entirely, including the recovery timer.
        public int TickAir(int ticks, bool submerged, out bool low, out bool critical)
        {
            low = critical = false;
            if (ticks <= 0) return 0;
            // A restore is silent until a valid physical sample. On land, cancel
            // the reminder. Underwater, announce only the current urgency once.
            bool remind = remindOnReentry;
            remindOnReentry = false;
            if (!submerged)
            {
                drowningAccumulator = 0;
                AirTicks = (int)Math.Min(AirCapacity, AirTicks + (long)ticks * AirRefillPerTick);
                return 0;
            }
            int previous = AirTicks;
            AirTicks = Math.Max(0, previous - ticks);
            critical = (remind || previous > AirCapacity / 10) && AirTicks <= AirCapacity / 10;
            low = (remind ? !critical : previous > AirCapacity / 4) && AirTicks <= AirCapacity / 4;
            return PeriodicDamage(Math.Max(0, ticks - previous), ref drowningAccumulator,
                DrowningDamageIntervalTicks, DrowningDamagePerInterval);
        }

        public int TickEnvironmentExposure(int ticks, SurvivalEnvironmentExposure exposure) =>
            TickEnvironmentExposure(ticks, exposure, SurvivalDifficultyProfile.Normal);

        public int TickEnvironmentExposure(int ticks, SurvivalEnvironmentExposure exposure, SurvivalDifficultyProfile difficulty)
        {
            if (ticks <= 0)
                return 0;

            if (!difficulty.IsValid)
                difficulty = SurvivalDifficultyProfile.Normal;

            int pressureSources = ComputeEnvironmentPressureSources(exposure);
            if (pressureSources <= 0)
            {
                environmentExposureAccumulator = 0;
                return 0;
            }

            environmentExposureAccumulator += ticks;
            int damage = 0;
            while (environmentExposureAccumulator >= difficulty.EnvironmentExposureDamageIntervalTicks)
            {
                environmentExposureAccumulator -= difficulty.EnvironmentExposureDamageIntervalTicks;
                damage += difficulty.EnvironmentExposureDamagePerInterval * pressureSources;
            }
            return damage;
        }

        public void ResetEnvironmentExposure() => environmentExposureAccumulator = 0;

        public static int ComputeEnvironmentPressureSources(SurvivalEnvironmentExposure exposure)
        {
            if (!exposure.SkyExposed)
                return 0;

            // Cold bites at night or while weather is actually falling on the player — not from
            // ambient daytime air alone. Without this gate an inherently sub-zero biome deals
            // continuous damage the instant the world loads: tundra's §6.1 base is -8 °C, "tundra"
            // is a selectable starting biome, and the spawn search deliberately puts the player on
            // one, so a clear-daylight spawn would begin draining health with a roof as the only
            // counterplay and no heat source implemented anywhere to offset it. Gating on night or
            // precipitation restores real counterplay (shelter, or wait out the weather) and keeps
            // cold exposure to what the ruleset actually specifies — §12.5 scopes it to being
            // sky-exposed during a blizzard, and §15.4's "under roof removes weather exposure".
            // The biome model still decides who suffers: any snowfall is lethal in the tundra and
            // no storm is ever cold enough in the dunes.
            bool precipitating = exposure.PrecipitationIntensity > 0.0f;
            if (!exposure.IsNight && !precipitating)
                return 0;

            bool coldEnough = exposure.TemperatureC <= ColdExposureTemperatureThresholdC;
            bool nightCold = exposure.IsNight && exposure.TemperatureC < NightColdPressureThresholdC;
            if (!coldEnough && !nightCold)
                return 0;

            int sources = 1;
            if (exposure.PrecipitationIntensity >= 0.6f)
                sources++;
            if (exposure.StormIntensity >= 0.6f)
                sources++;
            return sources;
        }

        public static int ComputeFallDamage(float fallMeters, SurvivalDifficultyProfile difficulty)
        {
            if (fallMeters <= FallSafeDistanceMeters)
                return 0;

            if (!difficulty.IsValid)
                difficulty = SurvivalDifficultyProfile.Normal;

            int baseDamage = (int)Math.Ceiling((fallMeters - FallSafeDistanceMeters) * FallDamagePerMeter);
            return Math.Min(FallMaxDamage, difficulty.ScaleFallDamage(baseDamage));
        }

        public void Eat(int amount) => Hunger = Add(Hunger, amount, Max);
        public void Drink(int amount) => Thirst = Add(Thirst, amount, Max);
        public void RecoverStamina(int amount) => Stamina = Add(Stamina, amount, Max);

        public SurvivalVitalsProgress CaptureProgress() => new()
        {
            Recorded = true, HungerQuarters = hungerAccumulator, ThirstQuarters = thirstAccumulator,
            StaminaTicks = staminaAccumulator, StarvationTicks = starvationAccumulator,
            DehydrationTicks = dehydrationAccumulator, ExposureTicks = environmentExposureAccumulator,
            AirTicks = AirTicks, AirCapacity = AirCapacity, DrowningTicks = drowningAccumulator
        };

        public void RestoreFrom(int hunger, int thirst, int stamina) => RestoreFrom(hunger, thirst, stamina, default);

        public void RestoreFrom(int hunger, int thirst, int stamina, SurvivalVitalsProgress progress)
        {
            Hunger = Math.Clamp(hunger, 0, Max);
            Thirst = Math.Clamp(thirst, 0, Max);
            Stamina = Math.Clamp(stamina, 0, Max);
            if (!progress.Recorded) progress = default;
            hungerAccumulator = Math.Clamp(progress.HungerQuarters, 0, 4 * SurvivalDifficultyProfile.Easy.HungerTicksPerPoint - 1);
            thirstAccumulator = Math.Clamp(progress.ThirstQuarters, 0, 4 * SurvivalDifficultyProfile.Easy.ThirstTicksPerPoint - 1);
            staminaAccumulator = Math.Clamp(progress.StaminaTicks, 0, StaminaRegenTicksPerPoint - 1);
            starvationAccumulator = Math.Clamp(progress.StarvationTicks, 0, SurvivalDifficultyProfile.Easy.StarvationDamageIntervalTicks - 1);
            dehydrationAccumulator = Math.Clamp(progress.DehydrationTicks, 0, SurvivalDifficultyProfile.Easy.StarvationDamageIntervalTicks - 1);
            environmentExposureAccumulator = Math.Clamp(progress.ExposureTicks, 0, SurvivalDifficultyProfile.Easy.EnvironmentExposureDamageIntervalTicks - 1);
            if (progress.AirCapacity == 600 || progress.AirCapacity == 900 || progress.AirCapacity == 1200)
            {
                AirCapacity = progress.AirCapacity;
                AirTicks = Math.Clamp(progress.AirTicks, 0, AirCapacity);
            }
            else AirTicks = AirCapacity;
            remindOnReentry = AirTicks <= AirCapacity / 4;
            drowningAccumulator = AirTicks == 0 ? Math.Clamp(progress.DrowningTicks, 0, DrowningDamageIntervalTicks - 1) : 0;
        }

        // Spends stamina for an exertion (sprint/jump). Returns false without spending when there
        // is not enough stamina.
        public bool TrySpendStamina(int amount)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount), "Stamina cost must be non-negative.");
            if (amount > Stamina)
                return false;

            Stamina -= amount;
            return true;
        }

        public void ResetToFull()
        {
            RestoreFrom(Max, Max, Max);
        }

        // Restores persisted values (clamped) without resetting accumulators to defaults.
        public void Restore(int hunger, int thirst, int stamina)
        {
            Hunger = Clamp(hunger, Max);
            Thirst = Clamp(thirst, Max);
            Stamina = Clamp(stamina, Max);
        }

        // Quarter ticks make the sleep discount exact at an arbitrary interruption.
        // The damage clock starts on the first tick *after* an empty meter, so
        // advancing an entire batch and advancing a single tick agree.
        static int Deplete(int value, ref int accumulator, int ticks, int ticksPerPoint, int rate, out int emptyTicks)
        {
            long interval = 4L * ticksPerPoint;
            long untilEmpty = Math.Max(0, interval * value - accumulator);
            emptyTicks = (int)Math.Max(0, ticks - (untilEmpty + rate - 1) / rate);
            long accrued = accumulator + (long)ticks * rate;
            int remaining = (int)Math.Max(0, value - accrued / interval);
            accumulator = remaining == 0 ? 0 : (int)(accrued % interval);
            return remaining;
        }

        static int PeriodicDamage(int exposedTicks, ref int accumulator, int interval, int damage)
        {
            long total = exposedTicks > 0 ? accumulator + (long)exposedTicks : 0;
            accumulator = (int)(total % interval);
            return (int)(total / interval) * damage;
        }

        static int RegenWithAccumulator(int value, ref int accumulator, int ticks, int ticksPerPoint, int max)
        {
            if (value >= max)
            {
                accumulator = 0;
                return max;
            }

            accumulator += ticks;
            while (accumulator >= ticksPerPoint && value < max)
            {
                accumulator -= ticksPerPoint;
                value++;
            }
            return value;
        }

        static int Add(int value, int amount, int max)
        {
            if (amount < 0)
                throw new ArgumentOutOfRangeException(nameof(amount), "Restore amount must be non-negative.");
            return Math.Min(max, value + amount);
        }

        static int Clamp(int value, int max) => Math.Max(0, Math.Min(max, value));
    }

    public readonly struct SurvivalEnvironmentExposure
    {
        public SurvivalEnvironmentExposure(
            float temperatureC,
            bool skyExposed,
            bool isNight,
            float precipitationIntensity = 0.0f,
            float stormIntensity = 0.0f)
        {
            TemperatureC = temperatureC;
            SkyExposed = skyExposed;
            IsNight = isNight;
            PrecipitationIntensity = Clamp01(precipitationIntensity);
            StormIntensity = Clamp01(stormIntensity);
        }

        public float TemperatureC { get; }
        public bool SkyExposed { get; }
        public bool IsNight { get; }
        public float PrecipitationIntensity { get; }
        public float StormIntensity { get; }

        static float Clamp01(float value)
        {
            if (float.IsNaN(value) || value <= 0.0f)
                return 0.0f;
            if (value >= 1.0f)
                return 1.0f;
            return value;
        }
    }
}
