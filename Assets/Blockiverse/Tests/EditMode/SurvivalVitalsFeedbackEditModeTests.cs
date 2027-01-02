using System.Collections.Generic;
using System.Reflection;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SurvivalVitalsFeedbackEditModeTests
    {
        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
            BlockiverseRuntimeState.Reset();
        }

        [Test]
        public void RuntimeRaisesDamageLowHealthAndDeathFeedbackEvents()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            int damageEvents = 0;
            int lowHealthEvents = 0;
            int deathEvents = 0;

            runtime.LocalPlayerDamaged += result =>
            {
                Assert.That(result.Kind, Is.EqualTo(HealthChangeKind.Damage));
                damageEvents++;
            };
            runtime.LocalPlayerLowHealth += result =>
            {
                Assert.That(result.CurrentHealth, Is.LessThanOrEqualTo(result.MaxHealth / 4));
                lowHealthEvents++;
            };
            runtime.LocalPlayerDied += () => deathEvents++;

            runtime.Vitals.ApplyDamage(20);
            runtime.Vitals.ApplyDamage(55);
            runtime.Vitals.ApplyDamage(25);

            Assert.That(damageEvents, Is.EqualTo(2), "Fatal damage should use the death channel, not a normal hurt cue.");
            Assert.That(lowHealthEvents, Is.EqualTo(1));
            Assert.That(deathEvents, Is.EqualTo(1));
        }

        [Test]
        public void FeedbackBridgePlaysVitalsAudioCues()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            SurvivalFeedbackBridge bridge = CreateBridge();
            var playedCues = new List<BlockiverseAudioCue>();

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.PlayerHurt, CreateClip("player_hurt"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.LowHealth, CreateClip("low_health"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.PlayerDeath, CreateClip("player_death"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);
            bridge.ConfigureVitalsFeedback(runtime, audioCuePlayer);

            runtime.Vitals.ApplyDamage(20);
            runtime.Vitals.ApplyDamage(55);
            runtime.Vitals.ApplyDamage(25);

            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.PlayerHurt,
                BlockiverseAudioCue.PlayerHurt,
                BlockiverseAudioCue.LowHealth,
                BlockiverseAudioCue.PlayerDeath
            }));
        }

        [Test]
        public void FeedbackBridgePlaysRejectCueForInventoryFullHarvest()
        {
            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            SurvivalFeedbackBridge bridge = CreateBridge();
            string toast = null;
            var playedCues = new List<BlockiverseAudioCue>();

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.ToolWrong, CreateClip("tool_wrong"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);
            SetPrivateField(bridge, "audioCuePlayer", audioCuePlayer);
            bridge.ToastRequested += text => toast = text;

            SurvivalCommandResult result = SurvivalCommandResult.Reject(
                SurvivalCommandKind.HarvestResource,
                SurvivalCommandFailureReason.HarvestRejected,
                harvestFailureReason: BlockHarvestFailureReason.InventoryFull);

            InvokePrivate(bridge, "OnCommandFeedback", result, new BlockPosition(1, 2, 3));

            Assert.That(playedCues, Is.EqualTo(new[] { BlockiverseAudioCue.ToolWrong }));
            Assert.That(toast, Is.Not.Null.And.Not.Empty);

            // Compared against the TABLE, not a literal. This subtitle was hard-coded English
            // ("Inventory full.") until the bridge was localized on 2026-08-25; it now resolves the
            // same entry the gameplay HUD's status toast uses, so the two cannot drift apart in
            // wording — which also means the trailing period went, because the shared entry never
            // had one. Asserting the literal again would re-pin a second wording for one concept.
            // Resolved with a FORCED init and an EXPLICIT locale. The bare
            // StringDatabase.GetLocalizedString(table, key) that stood here returns null outside
            // Play mode, because the locale selection pass never runs there — the same hole this
            // assertion exists to catch in the bridge, reproduced in the check itself.
            string expected = LocalizedEntry("ui.status.survival.inventory_full");

            Assert.That(expected, Is.Not.Null.And.Not.Empty, "table entry missing — positive control failed");
            Assert.That(toast, Is.EqualTo(expected));
        }

        [Test]
        public void InteractionHapticsRequestsVitalsPatterns()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            BlockiverseInteractionHaptics haptics = CreateHaptics();
            var requestedPatterns = new List<BlockiverseHapticPattern>();

            haptics.PatternRequested += requestedPatterns.Add;
            haptics.ConfigureVitalsRuntime(runtime);

            runtime.Vitals.ApplyDamage(20);
            runtime.Vitals.ApplyDamage(55);
            runtime.Vitals.ApplyDamage(25);

            Assert.That(requestedPatterns, Has.Count.EqualTo(4));
            Assert.That(requestedPatterns[0].Amplitude, Is.EqualTo(BlockiverseHapticPattern.PlayerDamage.Amplitude));
            Assert.That(requestedPatterns[2].Amplitude, Is.EqualTo(BlockiverseHapticPattern.LowHealth.Amplitude));
            Assert.That(requestedPatterns[3].Amplitude, Is.EqualTo(BlockiverseHapticPattern.PlayerDeath.Amplitude));
        }

        [Test]
        public void RuntimeMapsConfiguredDifficultyIdsToProfiles()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();

            runtime.ConfigureDifficulty("hard");
            Assert.That(runtime.Difficulty, Is.EqualTo(SurvivalDifficultyProfile.Hard));

            runtime.ConfigureDifficulty("unknown");
            Assert.That(runtime.Difficulty, Is.EqualTo(SurvivalDifficultyProfile.Normal));
        }

        [Test]
        public void RuntimeReportsBedrollSpawnOnlyWhenAUsableBedrollExists()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            worldManager.World.SetBlock(new BlockPosition(2, 1, 2), BlockRegistry.Bedroll, trackChange: false);
            runtime.Configure(null, worldManager);

            Assert.That(runtime.HasBedrollSpawn, Is.True);

            worldManager.World.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.WorkPlank, trackChange: false);

            Assert.That(runtime.HasBedrollSpawn, Is.False,
                "The bedroll option must not show when the spawn cell above it is blocked.");
        }

        [Test]
        public void ABedrollOutInTheFrontierIsARespawnPoint()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            // ADR 0013: the core scan cannot see it; the rest-place index can.
            worldManager.World.LoadFrontierColumn(-1, 0);
            worldManager.World.SetBlock(new BlockPosition(-3, 1, 2), BlockRegistry.Bedroll, trackChange: false);
            runtime.Configure(null, worldManager);

            Assert.That(runtime.HasBedrollSpawn, Is.True);
        }

        [Test]
        public void ARestoredPopulationSurvivesTheTitleStateWhileItsWorldIsEntered()
        {
            var manager = CreateWorldManagerWithFlatWorld();
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                terrain.GenerateNewWorld(), CreativeWorldGenerationPreset.SurvivalGradedSettlements,
                terrain.ContainerLoot, terrain.Sites));
            manager.SetGameMode(WorldGameMode.Survival);
            var sync = CreateSurvivalSync(manager);
            try
            {
                // A save loaded from the title restores its population before the router leaves
                // the title state.
                sync.RestorePopulation(null);
                Assert.That(sync.ExportPopulation(), Is.Not.Null);
                BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: false, inTitleWorld: true);
                InvokePrivate(sync, "RefreshPopulation");
                Assert.That(sync.ExportPopulation(), Is.Not.Null, "the population of the world being entered is kept");
            }
            finally
            {
                BlockiverseRuntimeState.Reset();
            }
        }

        [Test]
        public void InnCheckInSelectsOnlyAnAvailableRoomAndPreservesOtherBedrolls()
        {
            var manager = CreateWorldManagerWithFlatWorld();
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(128, 128, 128, 16, 6401);
            var terrain = new SurvivalTerrainPreset(BlockRegistry.Default, settings);
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                terrain.GenerateNewWorld(), CreativeWorldGenerationPreset.SurvivalGradedSettlements,
                terrain.ContainerLoot, terrain.Sites));
            manager.SetGameMode(WorldGameMode.Survival);
            var sync = CreateSurvivalSync(manager);
            sync.RestorePopulation(null);
            InvokePrivate(sync, "ClearPopulationSession");
            Assert.That(sync.Journal, Is.Not.Null);
            var runtime = CreateVitalsRuntime();
            runtime.Configure(sync, manager);
            var rig = CreateRig();
            var world = manager.World;
            Assert.That(manager.Sites.TryInnBed(out var inn), Is.True);
            var beds = new List<BlockPosition>();
            world.CollectBlockPositions(BlockRegistry.Bedroll, beds);
            foreach (var bed in beds) if (!bed.Equals(inn)) world.SetBlock(bed, BlockRegistry.Air);
            Assert.That(runtime.HasBedrollSpawn, Is.False, "A new arrival has no booking.");
            var other = settings.SpawnPosition;
            var head = new BlockPosition(inn.X, inn.Y + 2, inn.Z);
            world.SetBlock(other, BlockRegistry.Bedroll);
            Assert.That(WorldSites.UsableBed(world, other), Is.True);

            void CheckRespawn(BlockPosition expected)
            {
                runtime.RespawnAtBedroll();
                Assert.That(rig.transform.position, Is.EqualTo(new Vector3(expected.X + .5f, expected.Y + 1, expected.Z + .5f)));
            }
            CheckRespawn(other);
            sync.Journal.completed = sync.Journal.accepted = 1 << (int)NpcQuest.Windows;
            sync.Journal.stayingAtInn = true;
            CheckRespawn(inn);
            world.SetBlock(head, BlockRegistry.WorkPlank);
            CheckRespawn(other);
            world.SetBlock(head, BlockRegistry.Air);
            CheckRespawn(inn);
            world.SetBlock(inn, BlockRegistry.Air);
            CheckRespawn(other);
            world.SetBlock(inn, BlockRegistry.Bedroll);
            sync.Journal.stayingAtInn = false;
            CheckRespawn(other);
        }

        [Test]
        public void PilotGuestSpawnsBesideTheFullBedAndFallsBackWhenTheRoomIsBlocked()
        {
            var manager = CreateWorldManagerWithFlatWorld();
            var path = System.IO.Path.Combine(Application.dataPath, "Blockiverse", "Content", "Structures");
            var catalog = StructurePilotCatalog.Load(path, BlockRegistry.Default);
            manager.InitializeGeneratedWorld(WorldSaveGeneration.GenerateStructurePilot(6401, "small", default, catalog));
            manager.SetGameMode(WorldGameMode.Survival);
            var sync = CreateSurvivalSync(manager);
            sync.RestorePopulation(null);
            InvokePrivate(sync, "ClearPopulationSession");
            var runtime = CreateVitalsRuntime();
            runtime.Configure(sync, manager);
            var rig = CreateRig();
            var world = manager.World;
            var sites = manager.Sites;
            var up = new BlockPosition(0, 1, 0);
            Assert.That(sites.TryInnBed(out var guest), Is.True);
            Assert.That(Furniture.TryUsableWoodenBed(world, guest, out var foot), Is.True);
            Assert.That(sites.TryInnSpawn(world, out var bedside), Is.True);
            Assert.That(runtime.HasInnGuestSpawn, Is.False);

            var rolls = new List<BlockPosition>();
            world.CollectBlockPositions(BlockRegistry.Bedroll, rolls);
            foreach (var roll in rolls) world.SetBlock(roll, BlockRegistry.Air);
            Assert.That(runtime.HasBedrollSpawn, Is.False);
            var camp = manager.Settings.SpawnPosition;
            world.SetBlock(camp, BlockRegistry.Bedroll);
            Assert.That(WorldSites.UsableBed(world, camp), Is.True);
            void CheckRespawn(BlockPosition expected)
            {
                runtime.RespawnAtBedroll();
                Assert.That(rig.transform.position,
                    Is.EqualTo(new Vector3(expected.X + .5f, expected.Y, expected.Z + .5f)));
            }
            CheckRespawn(camp + up);
            sync.Journal.completed = sync.Journal.accepted = 1 << (int)NpcQuest.Windows;
            sync.Journal.stayingAtInn = true;
            Assert.That(runtime.HasInnGuestSpawn, Is.True);
            CheckRespawn(bedside);

            world.SetBlock(bedside + up, BlockRegistry.Graystone);
            Assert.That(runtime.HasInnGuestSpawn, Is.False);
            CheckRespawn(camp + up);
            world.SetBlock(bedside + up, BlockRegistry.Air);
            world.SetBlock(foot, BlockRegistry.Air);
            Assert.That(runtime.HasInnGuestSpawn, Is.False);
            CheckRespawn(camp + up);
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        public void AirDependsOnAValidHeadAndWorldTimeAndRecoversAtTheSurface(FluidFamily family)
        {
            var head = CreateRig();
            var input = head.AddComponent<BlockiverseInputRig>();
            SetPrivateField(input, "heightReset", head.AddComponent<BlockiverseHeightReset>());
            var runtime = CreateVitalsRuntime();
            var manager = CreateWorldManagerWithFlatWorld();
            var sync = CreateSurvivalSync(manager);
            runtime.Configure(sync, manager);
            runtime.ConfigureDifficulty("hard");
            head.transform.position = new Vector3(2.5f, 2.5f, 2.5f);
            SetPrivateField(runtime, "cachedHeadTransform", head.transform);
            manager.World.SetBlock(new BlockPosition(2, 2, 2), FluidBlocks.SourceOf(family), trackChange: false);
            var warnings = new List<VitalWarning>();
            runtime.VitalWarningRaised += warnings.Add;
            void Advance(int ticks) => InvokePrivate(runtime, "OnWorldTick", ticks);
            BlockiverseRuntimeState.SetRouterState(true, false);
            Advance(100);
            BlockiverseRuntimeState.SetRouterState(false, false);
            SetPrivateField(input, "<InputSuspended>k__BackingField", true);
            Advance(100);
            Assert.That(runtime.SurvivalVitals.AirTicks, Is.EqualTo(600));
            SetPrivateField(input, "<InputSuspended>k__BackingField", false);
            Advance(450);
            Assert.That(warnings.Count, Is.EqualTo(1));
            Assert.That(warnings[0].Half, Is.EqualTo(Vital.Air));
            Advance(90);
            Assert.That(warnings.Count, Is.EqualTo(2));
            Assert.That(warnings[1].Quarter, Is.EqualTo(Vital.Air));
            Advance(60);
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
            manager.SetGameMode(WorldGameMode.Creative);
            sync.AcceptWorldMode();
            Advance(SurvivalVitals.DrowningDamageIntervalTicks);
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
            manager.SetGameMode(WorldGameMode.Survival);
            sync.AcceptWorldMode();
            head.transform.position = new Vector3(2.5f, 3.1f, 2.5f);
            Advance(SurvivalVitals.DrowningDamageIntervalTicks);
            Assert.That(runtime.SurvivalVitals.AirTicks, Is.InRange(1, 599));
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
        }

        [Test]
        public void UninterruptedDrowningUsesTheOrdinaryDeathAndRespawnPath()
        {
            var head = CreateRig();
            var input = head.AddComponent<BlockiverseInputRig>();
            SetPrivateField(input, "heightReset", head.AddComponent<BlockiverseHeightReset>());
            var runtime = CreateVitalsRuntime();
            var manager = CreateWorldManagerWithFlatWorld();
            runtime.Configure(CreateSurvivalSync(manager), manager);
            head.transform.position = new Vector3(2.5f, 2.5f, 2.5f);
            SetPrivateField(runtime, "cachedHeadTransform", head.transform);
            manager.World.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Freshwater, trackChange: false);
            int deaths = 0;
            runtime.LocalPlayerDied += () => deaths++;
            runtime.Vitals.RestoreHealth(SurvivalVitals.DrowningDamagePerInterval);
            InvokePrivate(runtime, "OnWorldTick", runtime.SurvivalVitals.AirCapacity);
            Assert.That(deaths, Is.Zero);
            InvokePrivate(runtime, "OnWorldTick", SurvivalVitals.DrowningDamageIntervalTicks);
            Assert.That(deaths, Is.EqualTo(1));
            runtime.Respawn();
            Assert.That(runtime.SurvivalVitals.AirTicks, Is.EqualTo(runtime.SurvivalVitals.AirCapacity));
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
        }

        [Test]
        public void GuestReconnectKeepsLocalFractionsAndLowAirWithoutReplayingTicks()
        {
            var runtime = CreateVitalsRuntime();
            var manager = CreateWorldManagerWithFlatWorld(withClock: true);
            var sync = CreateSurvivalSync(manager);
            runtime.Configure(sync, manager);
            var key = System.Guid.NewGuid().ToString("N");
            try
            {
                InvokePrivate(runtime, "BindGuestVitals", key);
                var clock = manager.WorldTimeClock;
                clock.AdvanceRuntime(3.5f);
                runtime.SurvivalVitals.TickAir(830, true, out _, out _);
                var before = runtime.SurvivalVitals.CaptureProgress();
                clock.RestoreElapsedTicks(0);
                clock.AdvanceRuntime(3.5f);
                Assert.That(runtime.SurvivalVitals.CaptureProgress(), Is.EqualTo(before));
                InvokePrivate(runtime, "BindGuestVitals", (object)null);
                runtime.ResetVitalsToFull();
                InvokePrivate(runtime, "BindGuestVitals", key);
                Assert.That(runtime.SurvivalVitals.CaptureProgress(), Is.EqualTo(before));
            }
            finally
            {
                InvokePrivate(runtime, "BindGuestVitals", (object)null);
                BlockiversePlayerStorage.DeleteKey("Blockiverse.GuestVitals." + key);
            }
        }

        [Test]
        public void RuntimeTicksStarvationAndHazardsOnlyInSurvivalMode()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            MultiplayerSurvivalSync survivalSync = CreateSurvivalSync(worldManager);
            runtime.Configure(survivalSync, worldManager);

            runtime.SurvivalVitals.Restore(hunger: 0, thirst: 0, stamina: 100);
            InvokePrivate(runtime, "OnWorldTick", SurvivalVitals.StarvationDamageIntervalTicks);
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(100 - SurvivalVitals.StarvationDamagePerInterval * 2));

            var headObject = new GameObject("Hazard Head");
            objectsToDestroy.Add(headObject);
            headObject.transform.position = new Vector3(2.5f, 2.5f, 2.5f);
            worldManager.World.SetBlock(new BlockPosition(2, 1, 2), BlockRegistry.Thornbrush, trackChange: false);
            SetPrivateField(runtime, "cachedHeadTransform", headObject.transform);

            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(95));

            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(95),
                "The scan interval/hazard cadence should prevent immediate double damage.");

            worldManager.SetGameMode(WorldGameMode.Creative);
            survivalSync.AcceptWorldMode();
            runtime.Vitals.RestoreHealth(runtime.Vitals.MaxHealth);
            runtime.SurvivalVitals.Restore(hunger: 0, thirst: 0, stamina: 100);

            InvokePrivate(runtime, "OnWorldTick", SurvivalVitals.StarvationDamageIntervalTicks);
            InvokePrivate(runtime, "TickHazards");

            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
        }

        [TestCase(0.65f, 0f)] // Crouched.
        [TestCase(1.15f, 0.7f)] // Seated, leaning into the next column.
        [TestCase(2.05f, 0f)] // Tall enough for a second voxel boundary.
        public void GroundHazardsUseTheCapsuleEvenWhenHeadHeightOrColumnChanges(float eyeHeight, float lean)
        {
            SurvivalVitalsRuntime runtime = CreateHazardRig(eyeHeight, lean, out VoxelWorld world, out _);
            world.SetBlock(new BlockPosition(2, 0, 2), BlockRegistry.Campfire, trackChange: false);
            BlockiverseRuntimeState.SetRouterState(true, false);
            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
            BlockiverseRuntimeState.SetRouterState(false, true);
            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth - BlockHazards.CampfireDamage));
        }

        [Test]
        public void LeaningIntoThornsChecksTheHeadWithoutMovingTheFeetIntoFire()
        {
            SurvivalVitalsRuntime runtime = CreateHazardRig(1.45f, 0.7f, out VoxelWorld world, out _);
            world.SetBlock(new BlockPosition(3, 2, 2), BlockRegistry.Thornbrush, trackChange: false);
            world.SetBlock(new BlockPosition(3, 1, 2), BlockRegistry.Campfire, trackChange: false);
            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth - BlockHazards.ThornbrushDamage));
        }

        [Test]
        public void EmberflowTailOnlyBurnsAnImmersedPlayer()
        {
            var runtime = CreateHazardRig(1.35f, 0f, out VoxelWorld world, out Transform body);
            var sim = new FluidFlowService();
            sim.Configure(world, 59);
            world.BlockChanged += e => sim.OnBlockChanged(world, e);
            world.SetBlock(new BlockPosition(5, 1, 2), BlockRegistry.Emberflow);
            sim.Tick(world, 48);
            var tail = new BlockPosition(2, 1, 2);
            Assert.That(world.GetBlock(tail), Is.EqualTo(BlockRegistry.EmberflowFlow));
            float rim = FluidSurface.WorldY(world, tail, 2.5f, 2.5f);
            Assert.That(rim, Is.InRange(1.30f, 1.65f));
            body.position = new Vector3(2.5f, rim + .18f, 2.5f);
            Physics.SyncTransforms();
            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
            body.position = new Vector3(2.5f, 1f, 2.5f);
            Physics.SyncTransforms();
            SetPrivateField(runtime, "nextHazardScanTime", 0f);
            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth - BlockHazards.EmberflowDamage));
        }

        [Test]
        public void RisingClearOfFireStopsFootContactBeforeTheHeadChangesCells()
        {
            SurvivalVitalsRuntime runtime = CreateHazardRig(1.35f, 0f, out VoxelWorld world, out Transform body);
            world.SetBlock(new BlockPosition(2, 0, 2), BlockRegistry.Campfire, trackChange: false);
            body.position += Vector3.up * 0.4f;
            Physics.SyncTransforms();
            InvokePrivate(runtime, "TickHazards");
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
        }

        [Test]
        public void ANewLifeResetsContactAndDrinkTimersButDoesNotStackOneHazard()
        {
            SurvivalVitalsRuntime runtime = CreateHazardRig(1.5f, 0f, out VoxelWorld world, out _);
            world.SetBlock(new BlockPosition(2, 1, 2), BlockRegistry.EmberflowFlow, trackChange: false);
            world.SetBlock(new BlockPosition(2, 2, 2), BlockRegistry.Emberflow, trackChange: false);
            for (int life = 0; life < 2; life++)
            {
                if (life != 0)
                    runtime.RestorePlayerSaveState(null);
                InvokePrivate(runtime, "TickHazards");
                SetPrivateField(runtime, "nextHazardScanTime", 0f);
                InvokePrivate(runtime, "TickHazards");
                Assert.That(runtime.Vitals.CurrentHealth,
                    Is.EqualTo(runtime.Vitals.MaxHealth - BlockHazards.EmberflowDamage), $"Life {life}");
                Assert.That(runtime.TryDrinkFromWorldSource(), Is.True);
                Assert.That(runtime.TryDrinkFromWorldSource(), Is.False);
            }
        }

        [Test]
        public void LosingTheWorldDetachesItsClockUntilExplicitlyRebound()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager first = CreateWorldManagerWithFlatWorld(withClock: true);
            CreativeWorldManager second = CreateWorldManagerWithFlatWorld(withClock: true);
            WorldTimeClock old = first.WorldTimeClock;
            MultiplayerSurvivalSync sync = CreateSurvivalSync(first);
            runtime.Configure(sync, first);
            const float seconds = (float)SurvivalVitals.HungerTicksPerPoint / WorldConstants.TicksPerSecond;
            old.AdvanceRuntime(seconds);
            int hunger = runtime.SurvivalVitals.Hunger;
            Assert.That(hunger, Is.EqualTo(runtime.SurvivalVitals.Max - 1));

            UnityEngine.Object.DestroyImmediate(first);
            InvokePrivate(runtime, "Update");
            old.AdvanceRuntime(seconds);
            second.WorldTimeClock.AdvanceRuntime(seconds);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(hunger),
                "Neither the detached clock nor another world can spend the player's hunger.");

            runtime.Configure(CreateSurvivalSync(second), second);
            second.WorldTimeClock.AdvanceRuntime(seconds);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(hunger - 1));
        }

        [Test]
        public void RebindingTheWorldClockReleasesTheOldWorldAndAvoidsDuplicateVitalTicks()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager first = CreateWorldManagerWithFlatWorld(withClock: true);
            CreativeWorldManager second = CreateWorldManagerWithFlatWorld(withClock: true);
            Assert.That(second.WorldTimeClock, Is.Not.SameAs(first.WorldTimeClock));
            MultiplayerSurvivalSync sync = CreateSurvivalSync(first);
            runtime.Configure(sync, first);
            InvokePrivate(runtime, "Update");
            const float seconds = (float)SurvivalVitals.HungerTicksPerPoint / WorldConstants.TicksPerSecond;
            first.WorldTimeClock.AdvanceRuntime(seconds);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max - 1));
            runtime.Configure(sync, second);
            runtime.Configure(sync, second);
            InvokePrivate(runtime, "Update");
            first.WorldTimeClock.AdvanceRuntime(seconds);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max - 1));
            second.WorldTimeClock.AdvanceRuntime(seconds);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max - 2));
            InvokePrivate(runtime, "OnDisable");
            second.WorldTimeClock.AdvanceRuntime(seconds);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max - 2));
        }

        SurvivalVitalsRuntime CreateHazardRig(float eyeHeight, float lean, out VoxelWorld world, out Transform body)
        {
            body = CreateRig().transform;
            body.position = new Vector3(2.5f, 1f, 2.5f);
            var controller = body.gameObject.AddComponent<CharacterController>();
            controller.radius = 0.2f;
            controller.height = eyeHeight + 0.1f;
            controller.center = Vector3.up * (controller.height * 0.5f);
            var head = new GameObject("Tracked head").transform;
            head.SetParent(body, false);
            head.localPosition = new Vector3(lean, eyeHeight, 0f);
            Physics.SyncTransforms();
            Assert.That(controller.bounds.min.y, Is.EqualTo(1f).Within(0.01f));
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager manager = CreateWorldManagerWithFlatWorld();
            world = manager.World;
            runtime.Configure(CreateSurvivalSync(manager), manager);
            SetPrivateField(runtime, "cachedHeadTransform", head);
            return runtime;
        }

        [Test]
        public void RuntimeAppliesFallAndEnvironmentPressureOnlyInSurvivalMode()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            MultiplayerSurvivalSync survivalSync = CreateSurvivalSync(worldManager);
            runtime.Configure(survivalSync, worldManager);

            int fallDamage = runtime.ApplyFallImpact(SurvivalVitals.FallSafeDistanceMeters + 2.0f);
            Assert.That(fallDamage, Is.EqualTo(12));
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(88));

            var blizzardExposure = new SurvivalEnvironmentExposure(
                temperatureC: -8.0f,
                skyExposed: true,
                isNight: true,
                precipitationIntensity: 1.0f,
                stormIntensity: 0.8f);
            int environmentDamage = runtime.ApplyEnvironmentExposure(
                SurvivalVitals.EnvironmentExposureDamageIntervalTicks,
                blizzardExposure);

            Assert.That(environmentDamage, Is.EqualTo(SurvivalVitals.EnvironmentExposureDamagePerInterval * 3));
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(85));

            worldManager.SetGameMode(WorldGameMode.Creative);
            survivalSync.AcceptWorldMode();

            Assert.That(runtime.ApplyFallImpact(20.0f), Is.EqualTo(0));
            Assert.That(
                runtime.ApplyEnvironmentExposure(SurvivalVitals.EnvironmentExposureDamageIntervalTicks, blizzardExposure),
                Is.EqualTo(0));
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(85));
        }

        [Test]
        public void RuntimeWorldDrinkAndPlayerSaveStateRoundTrip()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            MultiplayerSurvivalSync survivalSync = CreateSurvivalSync(worldManager);
            runtime.Configure(survivalSync, worldManager);

            runtime.SurvivalVitals.Restore(hunger: 80, thirst: 10, stamina: 70);
            Assert.That(runtime.TryDrinkFromWorldSource(), Is.True);
            Assert.That(runtime.SurvivalVitals.Thirst, Is.EqualTo(10 + SurvivalVitalsRuntime.WorldDrinkThirstRestore));
            Assert.That(runtime.TryDrinkFromWorldSource(), Is.False);

            Assert.That(runtime.BuildPlayerSaveState(), Is.Null, "Headless contexts should not emit player presence.");

            GameObject rig = CreateRig();
            rig.transform.SetPositionAndRotation(new Vector3(3f, 4f, 5f), Quaternion.Euler(0f, 45f, 0f));
            runtime.Vitals.ApplyDamage(25);
            runtime.SurvivalVitals.Restore(hunger: 44, thirst: 33, stamina: 22);

            SavedPlayerState saved = runtime.BuildPlayerSaveState();

            Assert.That(saved, Is.Not.Null);
            Assert.That(saved.PositionX, Is.EqualTo(3f));
            Assert.That(saved.PositionY, Is.EqualTo(4f));
            Assert.That(saved.PositionZ, Is.EqualTo(5f));
            Assert.That(saved.YawDegrees, Is.EqualTo(45f).Within(0.001f));
            Assert.That(saved.Health, Is.EqualTo(75));
            Assert.That(saved.Hunger, Is.EqualTo(44));
            Assert.That(saved.Thirst, Is.EqualTo(33));
            Assert.That(saved.Stamina, Is.EqualTo(22));

            runtime.RestorePlayerSaveState(null);
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(runtime.SurvivalVitals.Thirst, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(runtime.SurvivalVitals.Stamina, Is.EqualTo(runtime.SurvivalVitals.Max));

            runtime.RestorePlayerSaveState(saved);

            Assert.That(rig.transform.position, Is.EqualTo(new Vector3(3f, 4f, 5f)));
            Assert.That(rig.transform.eulerAngles.y, Is.EqualTo(45f).Within(0.001f));
            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(75));
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(44));
            Assert.That(runtime.SurvivalVitals.Thirst, Is.EqualTo(33));
            Assert.That(runtime.SurvivalVitals.Stamina, Is.EqualTo(22));
        }

        [Test]
        public void RespawnedPlayerSaveStateSerializesSpawnAndFullVitalsWithoutMutatingDeath()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            MultiplayerSurvivalSync survivalSync = CreateSurvivalSync(worldManager);
            runtime.Configure(survivalSync, worldManager);
            GameObject rig = CreateRig();
            rig.transform.SetPositionAndRotation(new Vector3(3f, 4f, 5f), Quaternion.Euler(0f, 45f, 0f));
            runtime.SurvivalVitals.Restore(hunger: 44, thirst: 33, stamina: 22);
            runtime.Vitals.ApplyDamage(runtime.Vitals.MaxHealth);

            SavedPlayerState saved = runtime.BuildRespawnedPlayerSaveState();

            Assert.That(saved, Is.Not.Null);
            Assert.That(saved.PositionX, Is.EqualTo(1.5f));
            Assert.That(saved.PositionY, Is.EqualTo(2f));
            Assert.That(saved.PositionZ, Is.EqualTo(1.5f));
            Assert.That(saved.YawDegrees, Is.EqualTo(45f).Within(0.001f));
            Assert.That(saved.Health, Is.EqualTo(runtime.Vitals.MaxHealth));
            Assert.That(saved.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(saved.Thirst, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(saved.Stamina, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(runtime.Vitals.IsDead, Is.True, "Building a respawn-safe save snapshot must not mutate live death state.");
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(44));
        }

        [Test]
        public void RuntimeSpendsStaminaOnAcceptedHarvestFeedbackOnly()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            MultiplayerSurvivalSync survivalSync = CreateSurvivalSync(worldManager);
            runtime.Configure(survivalSync, worldManager);

            runtime.SurvivalVitals.Restore(hunger: 100, thirst: 100, stamina: 10);

            InvokePrivate(
                survivalSync,
                "RaiseCommandFeedback",
                SurvivalCommandResult.Accept(SurvivalCommandKind.HarvestResource, requestId: 0),
                new BlockPosition(1, 2, 3));

            Assert.That(runtime.SurvivalVitals.Stamina, Is.EqualTo(10 - SurvivalVitalsRuntime.HarvestStaminaCost));

            InvokePrivate(
                survivalSync,
                "RaiseCommandFeedback",
                SurvivalCommandResult.Reject(
                    SurvivalCommandKind.HarvestResource,
                    SurvivalCommandFailureReason.HarvestRejected),
                new BlockPosition(1, 2, 3));

            Assert.That(runtime.SurvivalVitals.Stamina, Is.EqualTo(10 - SurvivalVitalsRuntime.HarvestStaminaCost));

            worldManager.SetGameMode(WorldGameMode.Creative);
            survivalSync.AcceptWorldMode();
            InvokePrivate(
                survivalSync,
                "RaiseCommandFeedback",
                SurvivalCommandResult.Accept(SurvivalCommandKind.HarvestResource, requestId: 0),
                new BlockPosition(1, 2, 3));

            Assert.That(runtime.SurvivalVitals.Stamina, Is.EqualTo(10 - SurvivalVitalsRuntime.HarvestStaminaCost));
        }

        [Test]
        public void RuntimeRespawnsAtWorldSpawnAndResetsVitals()
        {
            SurvivalVitalsRuntime runtime = CreateVitalsRuntime();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            MultiplayerSurvivalSync survivalSync = CreateSurvivalSync(worldManager);
            runtime.Configure(survivalSync, worldManager);
            GameObject rig = CreateRig();

            runtime.Vitals.ApplyDamage(runtime.Vitals.MaxHealth);
            runtime.SurvivalVitals.Restore(hunger: 1, thirst: 2, stamina: 3);
            rig.transform.position = Vector3.zero;

            runtime.Respawn();

            Assert.That(runtime.Vitals.CurrentHealth, Is.EqualTo(runtime.Vitals.MaxHealth));
            Assert.That(runtime.Vitals.IsDead, Is.False);
            Assert.That(runtime.SurvivalVitals.Hunger, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(runtime.SurvivalVitals.Thirst, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(runtime.SurvivalVitals.Stamina, Is.EqualTo(runtime.SurvivalVitals.Max));
            Assert.That(rig.transform.position, Is.EqualTo(new Vector3(1.5f, 2f, 1.5f)));
        }

        [Test]
        public void DeathDropsInventoryIntoPersistedStorageCrate()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CreativeWorldManager worldManager = CreateWorldManagerWithFlatWorld();
            var authorityObject = new GameObject("Chunk Authority");
            objectsToDestroy.Add(authorityObject);
            MultiplayerChunkAuthoritySync authority = authorityObject.AddComponent<MultiplayerChunkAuthoritySync>();
            authority.Configure(null, worldManager);
            worldManager.ConfigureAuthoritySync(authority);

            var syncObject = new GameObject("Survival Sync");
            objectsToDestroy.Add(syncObject);
            MultiplayerSurvivalSync survivalSync = syncObject.AddComponent<MultiplayerSurvivalSync>();
            survivalSync.Configure(null, authority, worldManager, itemRegistry, CraftingRecipeBook.CreateDefault(itemRegistry));
            survivalSync.LocalInventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 3));
            survivalSync.LocalInventory.SetSlot(1, new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(12));
            survivalSync.EquipHand(true, 1);
            survivalSync.EquipHand(false, 0);

            var dropPosition = new BlockPosition(2, 2, 2);
            SurvivalCommandResult result = survivalSync.TrySubmitDeathDrop(dropPosition, out bool requestSentToHost);

            Assert.That(requestSentToHost, Is.False);
            Assert.That(result.Accepted, Is.True, result.FailureReason.ToString());
            Assert.That(worldManager.World.GetBlock(dropPosition), Is.EqualTo(BlockRegistry.StorageCrate));
            Assert.That(survivalSync.LocalInventory.GetSlot(0).IsEmpty, Is.True);
            Assert.That(survivalSync.LocalInventory.GetSlot(1).IsEmpty, Is.True);
            Assert.That(survivalSync.HandSlot(true), Is.EqualTo(1));
            Assert.That(survivalSync.HandSlot(false), Is.Zero);
            Assert.That(survivalSync.HandItem(true), Is.Null);
            Assert.That(survivalSync.HandItem(false), Is.Null);
            Assert.That(worldManager.ContainerStore.TryGet(dropPosition, out Inventory deathCache), Is.True);
            Assert.That(deathCache.HasHandSelection, Is.False);
            Assert.That(deathCache.GetSlot(0), Is.EqualTo(new ItemStack(ItemId.BranchwoodLog, 3)));
            Assert.That(deathCache.GetSlot(1), Is.EqualTo(new ItemStack(ItemId.ReedwoodAxe, 1).WithDurability(12)));
        }

        [Test]
        public void ATemporaryRigReleasesControlBackToThePreviousActiveRig()
        {
            var owner = CreateRig();
            var other = CreateRig();
            Assert.That(BlockiversePlayerRigAnchor.TryGetRigTransform(out var current), Is.True);
            Assert.That(current, Is.EqualTo(other.transform));
            InvokePrivate(other.GetComponent<BlockiversePlayerRigAnchor>(), "OnDisable");
            Assert.That(BlockiversePlayerRigAnchor.TryGetRigTransform(out current), Is.True);
            Assert.That(current, Is.EqualTo(owner.transform));
        }

        [Test]
        public void RelocationAndSaveUseTheControllerThatOwnsTheVitals()
        {
            var owner = CreateRig();
            owner.transform.position = new Vector3(1, 3, 2);
            var capsule = owner.AddComponent<CharacterController>();
            var runtime = CreateVitalsRuntime();
            var other = CreateRig();
            other.transform.position = new Vector3(10, 4, 6);
            InvokePrivate(runtime, "OnDisable");
            InvokePrivate(runtime, "OnEnable");

            var state = runtime.BuildPlayerSaveState();
            Assert.That(state.PositionX, Is.EqualTo(owner.transform.position.x));
            state.PositionZ = 17;
            runtime.RestorePlayerSaveState(state);
            Assert.That(owner.transform.position.z, Is.EqualTo(17));
            Assert.That(other.transform.position.z, Is.EqualTo(6));
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            Assert.That(typeof(SurvivalVitalsRuntime).GetField("characterController", flags).GetValue(runtime),
                Is.EqualTo(capsule));
            var falling = typeof(SurvivalVitalsRuntime).GetField("trackingFall", flags);
            falling.SetValue(runtime, true);
            BlockiverseRigPlacement.NotifyRelocation(other.transform);
            Assert.That(falling.GetValue(runtime), Is.True);
            BlockiverseRigPlacement.NotifyRelocation(owner.transform);
            Assert.That(falling.GetValue(runtime), Is.False);

            InvokePrivate(runtime, "OnDisable");
            falling.SetValue(runtime, true);
            BlockiverseRigPlacement.NotifyRelocation(owner.transform);
            Assert.That(falling.GetValue(runtime), Is.True, "Disabled vitals still received teleport events.");
        }

        SurvivalVitalsRuntime CreateVitalsRuntime()
        {
            var gameObject = new GameObject("Survival Vitals Runtime");
            objectsToDestroy.Add(gameObject);
            SurvivalVitalsRuntime runtime = gameObject.AddComponent<SurvivalVitalsRuntime>();
            InvokePrivate(runtime, "OnEnable");
            return runtime;
        }

        MultiplayerSurvivalSync CreateSurvivalSync(CreativeWorldManager worldManager)
        {
            var gameObject = new GameObject("Survival Sync");
            objectsToDestroy.Add(gameObject);
            MultiplayerSurvivalSync sync = gameObject.AddComponent<MultiplayerSurvivalSync>();
            sync.Configure(null, null, worldManager);
            return sync;
        }

        GameObject CreateRig()
        {
            var rig = new GameObject(BlockiverseProject.XrRigRootName);
            BlockiversePlayerRigAnchor anchor = rig.AddComponent<BlockiversePlayerRigAnchor>();
            InvokePrivate(anchor, "OnEnable");
            objectsToDestroy.Add(rig);
            return rig;
        }

        CreativeWorldManager CreateWorldManagerWithFlatWorld(bool withClock = false)
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var settings = new WorldGenerationSettings(6, 4, 6, chunkSize: 2, seed: 59, groundHeight: 1, spawnPosition: new BlockPosition(1, 2, 1));
            var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
            for (int z = 0; z < settings.Bounds.Depth; z++)
            for (int x = 0; x < settings.Bounds.Width; x++)
                world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.MeadowTurf, trackChange: false);

            var gameObject = new GameObject("Creative World Manager");
            objectsToDestroy.Add(gameObject);
            if (withClock)
                gameObject.AddComponent<WorldTimeClock>();
            CreativeWorldManager manager = gameObject.AddComponent<CreativeWorldManager>();
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(registry, settings, world, CreativeWorldGenerationPreset.FlatCreative));
            manager.SetGameMode(WorldGameMode.Survival);
            return manager;
        }

        BlockiverseAudioCuePlayer CreateCuePlayer()
        {
            var gameObject = new GameObject("Audio Cue Player");
            objectsToDestroy.Add(gameObject);
            gameObject.AddComponent<AudioSource>();
            return gameObject.AddComponent<BlockiverseAudioCuePlayer>();
        }

        SurvivalFeedbackBridge CreateBridge()
        {
            var gameObject = new GameObject("Survival Feedback Bridge");
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<SurvivalFeedbackBridge>();
        }

        BlockiverseInteractionHaptics CreateHaptics()
        {
            var gameObject = new GameObject("Interaction Haptics");
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<BlockiverseInteractionHaptics>();
        }

        static AudioClip CreateClip(string name)
        {
            return AudioClip.Create(name, 16, 1, 44100, false);
        }

        // EditMode-safe table lookup: force initialization, then pass the locale explicitly. Both
        // steps are required outside Play mode and neither happens on its own — see UiText, which
        // documents the same two requirements for the same reason.
        static string LocalizedEntry(string key)
        {
            UnityEngine.Localization.Settings.LocalizationSettings
                .InitializationOperation.WaitForCompletion();

            UnityEngine.Localization.Locale locale =
                UnityEngine.Localization.Settings.LocalizationSettings.SelectedLocale
                ?? UnityEngine.Localization.Settings.LocalizationSettings.ProjectLocale
                ?? UnityEngine.Localization.Settings.LocalizationSettings
                    .AvailableLocales?.GetLocale("en");

            Assert.That(locale, Is.Not.Null, "no locale available — cannot resolve the UI table");

            UnityEngine.Localization.Tables.StringTable table =
                UnityEngine.Localization.Settings.LocalizationSettings.StringDatabase
                    .GetTableAsync("UI", locale)
                    .WaitForCompletion();

            return table?.GetEntry(key)?.GetLocalizedString();
        }

        static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(
                fieldName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"{fieldName} should exist.");
            field.SetValue(target, value);
        }

        static void InvokePrivate(object target, string methodName, params object[] args)
        {
            MethodInfo method = target.GetType().GetMethod(
                methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"{methodName} should exist.");
            method.Invoke(target, args);
        }
    }
}
