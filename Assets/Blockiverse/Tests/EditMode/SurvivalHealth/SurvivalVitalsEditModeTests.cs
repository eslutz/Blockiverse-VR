using Blockiverse.Survival;
using Blockiverse.Voxel;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode.SurvivalHealth
{
    public sealed class SurvivalVitalsEditModeTests
    {
        [Test]
        public void NewVitalsStartFull()
        {
            var vitals = new SurvivalVitals();
            Assert.That(vitals.Hunger, Is.EqualTo(100));
            Assert.That(vitals.Thirst, Is.EqualTo(100));
            Assert.That(vitals.Stamina, Is.EqualTo(100));
        }

        [Test]
        public void TickDepletesHungerAndThirstOverTime()
        {
            var vitals = new SurvivalVitals();
            vitals.Tick(SurvivalVitals.HungerTicksPerPoint);
            Assert.That(vitals.Hunger, Is.EqualTo(99));
            // Thirst depletes faster, so one hunger-interval also drops at least one thirst point.
            Assert.That(vitals.Thirst, Is.LessThanOrEqualTo(99));
        }

        [Test]
        public void DifficultyProfilesChangeVitalDepletionRates()
        {
            var easy = new SurvivalVitals();
            var normal = new SurvivalVitals();
            var hard = new SurvivalVitals();

            easy.Tick(SurvivalVitals.HungerTicksPerPoint * 2, SurvivalDifficultyProfile.Easy);
            normal.Tick(SurvivalVitals.HungerTicksPerPoint * 2, SurvivalDifficultyProfile.Normal);
            hard.Tick(SurvivalVitals.HungerTicksPerPoint * 2, SurvivalDifficultyProfile.Hard);

            Assert.That(easy.Hunger, Is.GreaterThan(normal.Hunger));
            Assert.That(hard.Hunger, Is.LessThan(normal.Hunger));
        }

        [TestCase("easy", 108000, 72000, 1200)]
        [TestCase("normal", 72000, 54000, 900)]
        [TestCase("hard", 48000, 36000, 600)]
        public void IdleRatesAndAirWarningsAreExactAcrossBatches(string id, int hunger, int thirst, int air)
        {
            var difficulty = SurvivalDifficultyProfile.FromId(id);
            var batched = new SurvivalVitals();
            batched.ConfigureAir(difficulty);
            Assert.That(batched.AirTicks, Is.EqualTo(air));
            Assert.That(batched.Tick(thirst - 1, difficulty), Is.Zero);
            Assert.That(batched.Thirst, Is.EqualTo(1));
            Assert.That(batched.Tick(1, difficulty), Is.Zero);
            Assert.That(batched.Thirst, Is.Zero);
            int damage = batched.Tick(hunger - thirst - 1, difficulty);
            Assert.That(batched.Hunger, Is.EqualTo(1));
            damage += batched.Tick(1, difficulty);
            Assert.That(batched.Hunger, Is.Zero);
            var single = new SurvivalVitals();
            int expected = 0;
            for (int i = 0; i < hunger; i++) expected += single.Tick(1, difficulty);
            Assert.That(damage, Is.EqualTo(expected));
            Assert.That(batched.TickAir(air * 3 / 4 - 1, true, out bool low, out bool critical), Is.Zero);
            Assert.That(low || critical, Is.False);
            Assert.That(batched.TickAir(1, true, out low, out critical), Is.Zero);
            Assert.That(low && !critical, Is.True);
            Assert.That(batched.TickAir(air / 4 - air / 10, true, out low, out critical), Is.Zero);
            Assert.That(!low && critical, Is.True);
            single.RestoreFrom(100, 100, 100, batched.CaptureProgress());
            Assert.That(single.AirTicks, Is.EqualTo(air / 10));
            Assert.That(single.TickAir(air / 10, true, out low, out critical), Is.Zero);
            Assert.That(single.AirTicks, Is.Zero);
            Assert.That(!low && critical, Is.True, "Resuming in critical air reminds once.");
            Assert.That(single.TickAir(1, true, out low, out critical), Is.Zero);
            Assert.That(low || critical, Is.False);
        }

        [TestCase(225, true, false)]
        [TestCase(91, false, true)]
        [TestCase(30, false, true)]
        [TestCase(0, false, true)]
        [TestCase(226, true, false)]
        public void RestoredBreathAnnouncesCurrentRiskOnlyOnce(int air, bool expectLow, bool expectCritical)
        {
            var before = new SurvivalVitals();
            int spent = before.AirCapacity - air;
            if (air == 0) spent += SurvivalVitals.DrowningDamageIntervalTicks - 1;
            before.TickAir(spent, true, out _, out _);
            var after = new SurvivalVitals();
            after.RestoreFrom(100, 100, 100, before.CaptureProgress());
            Assert.That(after.TickAir(0, true, out bool low, out bool critical), Is.Zero);
            Assert.That(low || critical, Is.False);
            Assert.That(after.TickAir(1, true, out low, out critical),
                Is.EqualTo(before.TickAir(1, true, out _, out _)));
            Assert.That(low, Is.EqualTo(expectLow));
            Assert.That(critical, Is.EqualTo(expectCritical));
            Assert.That(after.AirTicks, Is.EqualTo(before.AirTicks));
            Assert.That(after.CaptureProgress().DrowningTicks, Is.EqualTo(before.CaptureProgress().DrowningTicks));
            after.TickAir(1, true, out low, out critical);
            Assert.That(low || critical, Is.False);

            after.RestoreFrom(100, 100, 100, before.CaptureProgress());
            Assert.That(after.TickAir(1, false, out low, out critical), Is.Zero);
            Assert.That(low || critical, Is.False, "A dry arrival only recovers air.");
            after.TickAir(1, true, out low, out critical);
            Assert.That(low || critical, Is.False, "A dry arrival consumed the reminder.");
        }

        [Test]
        public void OnlySleepTicksAreDiscountedAndTheirResidualSurvivesLoad()
        {
            var v = new SurvivalVitals();
            v.Tick(14400, SurvivalDifficultyProfile.Normal, acceleratedSleep: true);
            Assert.That(v.Hunger, Is.EqualTo(95));
            Assert.That(v.Thirst, Is.EqualTo(94));
            v.Tick(3, SurvivalDifficultyProfile.Normal, acceleratedSleep: true);
            var restored = new SurvivalVitals();
            restored.RestoreFrom(v.Hunger, v.Thirst, v.Stamina, v.CaptureProgress());
            restored.Tick(179);
            Assert.That(restored.Thirst, Is.EqualTo(94));
            restored.Tick(1, SurvivalDifficultyProfile.Normal, acceleratedSleep: true);
            Assert.That(restored.Thirst, Is.EqualTo(93));
            Assert.That(restored.CaptureProgress().ThirstQuarters, Is.Zero);
        }

        [Test]
        public void SurfacingCancelsPendingDamageAndRefillsAirProgressively()
        {
            var v = new SurvivalVitals();
            int interval = SurvivalVitals.DrowningDamageIntervalTicks;
            Assert.That(v.TickAir(v.AirTicks + interval - 1, true, out _, out _), Is.Zero);
            var restored = new SurvivalVitals();
            restored.RestoreFrom(v.Hunger, v.Thirst, v.Stamina, v.CaptureProgress());
            Assert.That(restored.TickAir(1, true, out _, out _), Is.EqualTo(SurvivalVitals.DrowningDamagePerInterval));
            Assert.That(v.TickAir(1, false, out _, out _), Is.Zero);
            Assert.That(v.AirTicks, Is.EqualTo(SurvivalVitals.AirRefillPerTick));
            Assert.That(v.TickAir(v.AirTicks + 1, true, out _, out _), Is.Zero);
            v.TickAir(1000, false, out _, out _);
            Assert.That(v.AirTicks, Is.EqualTo(v.AirCapacity));
            v.TickAir(v.AirTicks, true, out bool low, out bool critical);
            Assert.That(low && critical, Is.True);
            v.ResetToFull();
            Assert.That(v.AirTicks, Is.EqualTo(v.AirCapacity));
        }

        [Test]
        public void EatAndDrinkRestoreClampedToMax()
        {
            var vitals = new SurvivalVitals();
            vitals.Restore(hunger: 50, thirst: 50, stamina: 50);
            vitals.Eat(30);
            Assert.That(vitals.Hunger, Is.EqualTo(80));
            vitals.Eat(100);
            Assert.That(vitals.Hunger, Is.EqualTo(100));
            vitals.Drink(60);
            Assert.That(vitals.Thirst, Is.EqualTo(100));
        }

        [Test]
        public void ConsumablesOnlyBenefitLivingPlayersWithRoomForAtLeastOneEffect()
        {
            var health = new PlayerVitals(75);
            var meters = new SurvivalVitals(80);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.FieldBandage, health, meters), Is.False);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.CleanWaterFlask, health, meters), Is.False);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.BerryMash, health, meters), Is.False);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.TrailRation, health, meters), Is.False);
            meters.Restore(80, 79, 80);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.BerryCluster, health, meters), Is.True);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.CleanWaterFlask, health, meters), Is.True);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.TrailRation, health, meters), Is.False);
            meters.Restore(80, 80, 79);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.CleanWaterFlask, health, meters), Is.True);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.TrailRation, health, meters), Is.True);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.CookedMorsel, health, meters), Is.False);
            meters.Restore(79, 80, 80);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.Flatbread, health, meters), Is.True);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.WorkPlank, health, meters), Is.False);
            health.ApplyDamage(1);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.FieldBandage, health, meters), Is.True);
            health.ApplyDamage(health.MaxHealth);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.FieldBandage, health, meters), Is.False);
            Assert.That(ConsumableEffects.WouldBenefit(ItemId.GrainBundle, health, meters), Is.False);
        }

        [Test]
        public void ConsumableEffectsApplyPreparedFoodRestoresVitals()
        {
            var playerVitals = new PlayerVitals();
            var survivalVitals = new SurvivalVitals();

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.BerryMash, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20 + ConsumableEffects.BerryMashHungerRestore));
            Assert.That(survivalVitals.Thirst, Is.EqualTo(20 + ConsumableEffects.BerryMashThirstRestore));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.Flatbread, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20 + ConsumableEffects.FlatbreadHungerRestore));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.CookedMorsel, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20 + ConsumableEffects.CookedMorselHungerRestore));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.TrailRation, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20 + ConsumableEffects.TrailRationHungerRestore));
            Assert.That(survivalVitals.Stamina, Is.EqualTo(20 + ConsumableEffects.TrailRationStaminaRestore));
        }

        [Test]
        public void ConsumableEffectsApplyCoreTableAndIgnoreNonConsumables()
        {
            var playerVitals = new PlayerVitals(currentHealth: 50);
            var survivalVitals = new SurvivalVitals();

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.FieldBandage, playerVitals, survivalVitals), Is.True);
            Assert.That(playerVitals.CurrentHealth, Is.EqualTo(50 + RecoveryWrap.HealAmount));
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20));
            Assert.That(survivalVitals.Thirst, Is.EqualTo(20));
            Assert.That(survivalVitals.Stamina, Is.EqualTo(20));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.CleanWaterFlask, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20));
            Assert.That(survivalVitals.Thirst, Is.EqualTo(20 + ConsumableEffects.CleanWaterThirstRestore));
            Assert.That(survivalVitals.Stamina, Is.EqualTo(20 + ConsumableEffects.CleanWaterStaminaRestore));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.BerryCluster, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20 + ConsumableEffects.BerryClusterHungerRestore));
            Assert.That(survivalVitals.Thirst, Is.EqualTo(20 + ConsumableEffects.BerryClusterThirstRestore));
            Assert.That(survivalVitals.Stamina, Is.EqualTo(20));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.GrainBundle, playerVitals, survivalVitals), Is.True);
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20 + ConsumableEffects.GrainBundleHungerRestore));
            Assert.That(survivalVitals.Thirst, Is.EqualTo(20));
            Assert.That(survivalVitals.Stamina, Is.EqualTo(20));

            survivalVitals.Restore(hunger: 20, thirst: 20, stamina: 20);
            Assert.That(ConsumableEffects.TryApply(ItemId.BranchwoodLog, playerVitals, survivalVitals), Is.False);
            Assert.That(playerVitals.CurrentHealth, Is.EqualTo(50 + RecoveryWrap.HealAmount));
            Assert.That(survivalVitals.Hunger, Is.EqualTo(20));
            Assert.That(survivalVitals.Thirst, Is.EqualTo(20));
            Assert.That(survivalVitals.Stamina, Is.EqualTo(20));
        }

        [Test]
        public void BlockHazardsExposeCanonicalDamageTable()
        {
            AssertBlockHazard(
                BlockRegistry.Thornbrush,
                "thornbrush",
                BlockHazards.ThornbrushDamage,
                HazardDamageKind.Environmental,
                "thornbrush",
                BlockHazards.ThornbrushIntervalSeconds,
                HazardContactCells.Feet | HazardContactCells.Head);
            AssertBlockHazard(
                BlockRegistry.Campfire,
                "campfire",
                BlockHazards.CampfireDamage,
                HazardDamageKind.Heat,
                "campfire",
                BlockHazards.CampfireIntervalSeconds,
                HazardContactCells.Feet | HazardContactCells.GroundBelow);
            AssertBlockHazard(
                BlockRegistry.Emberflow,
                "emberflow",
                BlockHazards.EmberflowDamage,
                HazardDamageKind.Heat,
                "emberflow",
                BlockHazards.EmberflowIntervalSeconds,
                HazardContactCells.Feet | HazardContactCells.Head | HazardContactCells.GroundBelow);
            AssertBlockHazard(
                BlockRegistry.EmberflowFlow,
                "emberflow",
                BlockHazards.EmberflowDamage,
                HazardDamageKind.Heat,
                "emberflow",
                BlockHazards.EmberflowIntervalSeconds,
                HazardContactCells.Feet | HazardContactCells.Head | HazardContactCells.GroundBelow);

            Assert.That(BlockHazards.TryGetHazard(BlockRegistry.MeadowTurf, out _), Is.False);
        }

        [Test]
        public void StaminaRegeneratesAndIsSpent()
        {
            var vitals = new SurvivalVitals();
            vitals.Restore(hunger: 100, thirst: 100, stamina: 0);

            Assert.That(vitals.TrySpendStamina(10), Is.False, "Cannot spend stamina that is not available.");

            vitals.Tick(SurvivalVitals.StaminaRegenTicksPerPoint * 10);
            Assert.That(vitals.Stamina, Is.EqualTo(10));

            Assert.That(vitals.TrySpendStamina(5), Is.True);
            Assert.That(vitals.Stamina, Is.EqualTo(5));
            Assert.That(vitals.TrySpendStamina(100), Is.False);
            Assert.That(vitals.Stamina, Is.EqualTo(5));
        }

        [Test]
        public void StarvationAndDehydrationDealPeriodicDamage()
        {
            var starving = new SurvivalVitals();
            starving.Restore(hunger: 0, thirst: 100, stamina: 100);
            Assert.That(starving.Tick(SurvivalVitals.StarvationDamageIntervalTicks),
                Is.EqualTo(SurvivalVitals.StarvationDamagePerInterval));

            var both = new SurvivalVitals();
            both.Restore(hunger: 0, thirst: 0, stamina: 100);
            Assert.That(both.Tick(SurvivalVitals.StarvationDamageIntervalTicks),
                Is.EqualTo(SurvivalVitals.StarvationDamagePerInterval * 2));

            var healthy = new SurvivalVitals();
            Assert.That(healthy.Tick(SurvivalVitals.StarvationDamageIntervalTicks), Is.EqualTo(0));
        }

        [Test]
        public void DifficultyProfilesChangeStarvationAndHazardDamage()
        {
            var easy = new SurvivalVitals();
            easy.Restore(hunger: 0, thirst: 100, stamina: 100);
            Assert.That(easy.Tick(SurvivalVitals.StarvationDamageIntervalTicks, SurvivalDifficultyProfile.Easy), Is.EqualTo(0));

            var hard = new SurvivalVitals();
            hard.Restore(hunger: 0, thirst: 100, stamina: 100);
            Assert.That(
                hard.Tick(SurvivalDifficultyProfile.Hard.StarvationDamageIntervalTicks, SurvivalDifficultyProfile.Hard),
                Is.EqualTo(SurvivalDifficultyProfile.Hard.StarvationDamagePerInterval));

            Assert.That(SurvivalDifficultyProfile.Easy.ScaleHazardDamage(2), Is.EqualTo(1));
            Assert.That(SurvivalDifficultyProfile.Normal.ScaleHazardDamage(2), Is.EqualTo(2));
            Assert.That(SurvivalDifficultyProfile.Hard.ScaleHazardDamage(2), Is.EqualTo(3));
            Assert.That(SurvivalDifficultyProfile.Easy.ScaleFallDamage(6), Is.EqualTo(3));
            Assert.That(SurvivalDifficultyProfile.Normal.ScaleFallDamage(6), Is.EqualTo(6));
            Assert.That(SurvivalDifficultyProfile.Hard.ScaleFallDamage(6), Is.EqualTo(9));
        }

        [Test]
        public void EnvironmentExposureRequiresSkyExposedColdPressure()
        {
            var warmNight = new SurvivalEnvironmentExposure(temperatureC: 8.0f, skyExposed: true, isNight: true);
            var shelteredCold = new SurvivalEnvironmentExposure(temperatureC: -8.0f, skyExposed: false, isNight: true, precipitationIntensity: 1.0f, stormIntensity: 1.0f);
            var coldNight = new SurvivalEnvironmentExposure(temperatureC: 2.5f, skyExposed: true, isNight: true);
            var blizzard = new SurvivalEnvironmentExposure(temperatureC: -8.0f, skyExposed: true, isNight: true, precipitationIntensity: 1.0f, stormIntensity: 0.8f);

            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(warmNight), Is.EqualTo(0));
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(shelteredCold), Is.EqualTo(0));
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(coldNight), Is.EqualTo(1));
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(blizzard), Is.EqualTo(3));

            var vitals = new SurvivalVitals();
            Assert.That(
                vitals.TickEnvironmentExposure(SurvivalVitals.EnvironmentExposureDamageIntervalTicks, blizzard),
                Is.EqualTo(SurvivalVitals.EnvironmentExposureDamagePerInterval * 3));
        }

        [Test]
        public void ColdPressureNeedsNightOrFallingWeatherNotAmbientDaytimeAir()
        {
            // A freezing biome in calm daylight must not drain health. Tundra's base temperature is
            // -8 C, it is a selectable starting biome, and the spawn search puts the player on one:
            // without this gate a new world begins killing the player immediately, with a roof as
            // the only counterplay and no heat source implemented anywhere to offset it.
            var frozenCalmDay = new SurvivalEnvironmentExposure(temperatureC: -8.0f, skyExposed: true, isNight: false);
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(frozenCalmDay), Is.EqualTo(0),
                "A tundra spawn in clear daylight must be survivable; ambient cold alone is not damage.");

            // The same place stops being safe the moment snow starts falling on it, or night comes.
            var frozenSnowfallDay = new SurvivalEnvironmentExposure(
                temperatureC: -9.2f, skyExposed: true, isNight: false, precipitationIntensity: 0.3f);
            var frozenCalmNight = new SurvivalEnvironmentExposure(temperatureC: -13.0f, skyExposed: true, isNight: true);

            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(frozenSnowfallDay), Is.EqualTo(1),
                "Snowfall on a freezing biome is exactly the exposure the ruleset asks for (section 12.5).");
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(frozenCalmNight), Is.EqualTo(1),
                "Night restores the danger without needing weather.");

            // Warm biomes never cross the threshold no matter how hard it rains on them.
            var desertStorm = new SurvivalEnvironmentExposure(
                temperatureC: 30.0f, skyExposed: true, isNight: true, precipitationIntensity: 1.0f, stormIntensity: 1.0f);
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(desertStorm), Is.EqualTo(0),
                "The dunes stay warm; a storm there is loud, not lethal.");
        }

        [Test]
        public void NightColdThresholdExcludesItsOwnBoundary()
        {
            // Whether a place that lands exactly on NightColdPressureThresholdC takes damage
            // every night must be a decision, not a consequence of which side of the comparison
            // the boundary falls on (highlands' 8 C base - 5 C night is exactly the 3 C threshold
            // at hypothetical sea level; its real terrain starts at +34 blocks and sits colder).
            var onTheBoundary = new SurvivalEnvironmentExposure(
                temperatureC: SurvivalVitals.NightColdPressureThresholdC, skyExposed: true, isNight: true);
            var justBelow = new SurvivalEnvironmentExposure(
                temperatureC: SurvivalVitals.NightColdPressureThresholdC - 0.1f, skyExposed: true, isNight: true);

            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(onTheBoundary), Is.EqualTo(0),
                "Sitting exactly on the night-cold threshold is safe; the boundary belongs to the safe side.");
            Assert.That(SurvivalVitals.ComputeEnvironmentPressureSources(justBelow), Is.EqualTo(1),
                "Anything genuinely colder than the threshold still applies night-cold pressure.");
        }

        [Test]
        public void FallDamageStartsAfterSafeDistanceAndScalesByDifficulty()
        {
            Assert.That(SurvivalVitals.ComputeFallDamage(SurvivalVitals.FallSafeDistanceMeters, SurvivalDifficultyProfile.Normal), Is.EqualTo(0));
            Assert.That(SurvivalVitals.ComputeFallDamage(SurvivalVitals.FallSafeDistanceMeters + 2.0f, SurvivalDifficultyProfile.Normal), Is.EqualTo(12));
            Assert.That(SurvivalVitals.ComputeFallDamage(SurvivalVitals.FallSafeDistanceMeters + 2.0f, SurvivalDifficultyProfile.Easy), Is.EqualTo(6));
            Assert.That(SurvivalVitals.ComputeFallDamage(SurvivalVitals.FallSafeDistanceMeters + 2.0f, SurvivalDifficultyProfile.Hard), Is.EqualTo(18));
            Assert.That(SurvivalVitals.ComputeFallDamage(40.0f, SurvivalDifficultyProfile.Hard), Is.EqualTo(SurvivalVitals.FallMaxDamage));
        }

        [Test]
        public void ResetToFullRestoresAllVitals()
        {
            var vitals = new SurvivalVitals();
            vitals.Restore(hunger: 10, thirst: 5, stamina: 0);
            vitals.ResetToFull();
            Assert.That(vitals.Hunger, Is.EqualTo(100));
            Assert.That(vitals.Thirst, Is.EqualTo(100));
            Assert.That(vitals.Stamina, Is.EqualTo(100));
        }

        [Test]
        public void RestoreFromClampsOutOfRangeValuesAndResetsAccumulators()
        {
            var vitals = new SurvivalVitals();
            var blizzard = new SurvivalEnvironmentExposure(
                temperatureC: -8.0f,
                skyExposed: true,
                isNight: true,
                precipitationIntensity: 1.0f,
                stormIntensity: 0.8f);

            vitals.Tick(SurvivalVitals.StaminaRegenTicksPerPoint - 1);
            vitals.Restore(hunger: 0, thirst: 100, stamina: 100);
            Assert.That(vitals.Tick(SurvivalVitals.StarvationDamageIntervalTicks - 1), Is.Zero);
            Assert.That(vitals.TickEnvironmentExposure(
                SurvivalVitals.EnvironmentExposureDamageIntervalTicks - 1,
                blizzard), Is.Zero);

            vitals.RestoreFrom(hunger: 150, thirst: -25, stamina: 50);

            Assert.That(vitals.Hunger, Is.EqualTo(100));
            Assert.That(vitals.Thirst, Is.Zero);
            Assert.That(vitals.Stamina, Is.EqualTo(50));

            int subPointTicksAfterRestore = SurvivalVitals.StarvationDamageIntervalTicks - 1;
            Assert.That(vitals.Tick(subPointTicksAfterRestore), Is.Zero);
            Assert.That(vitals.Hunger, Is.EqualTo(100),
                "A partial hunger accumulator from before RestoreFrom must not deplete immediately after load.");
            Assert.That(vitals.TickEnvironmentExposure(1, blizzard), Is.Zero,
                "Environment exposure accumulation from before RestoreFrom must not deal immediate damage after load.");
        }

        static void AssertBlockHazard(
            BlockId block,
            string expectedId,
            int expectedDamage,
            HazardDamageKind expectedKind,
            string expectedSourceId,
            float expectedIntervalSeconds,
            HazardContactCells expectedContactCells)
        {
            Assert.That(BlockHazards.TryGetHazard(block, out BlockHazard hazard), Is.True);
            Assert.That(hazard.Hazard.Id, Is.EqualTo(expectedId));
            Assert.That(hazard.Hazard.DamagePerTick.Amount, Is.EqualTo(expectedDamage));
            Assert.That(hazard.Hazard.DamagePerTick.Kind, Is.EqualTo(expectedKind));
            Assert.That(hazard.Hazard.DamagePerTick.SourceId, Is.EqualTo(expectedSourceId));
            Assert.That(hazard.Hazard.TickIntervalSeconds, Is.EqualTo(expectedIntervalSeconds));
            Assert.That(hazard.ContactCells, Is.EqualTo(expectedContactCells));
        }
    }
}
