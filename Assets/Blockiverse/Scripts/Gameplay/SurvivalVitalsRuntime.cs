using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Persistence;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Runtime integration of the local player's survival vitals (voxel_survival_ruleset §13):
    // owns the PlayerVitals + SurvivalVitals instances, ticks hunger/thirst/stamina from the
    // world clock (with starvation/dehydration and cold-exposure damage), applies contact hazard
    // damage from hazardous blocks (thornbrush, campfire, emberflow), applies fall impact damage,
    // applies consumable effects when the survival sync confirms an item was consumed, and exposes
    // death/respawn to the menu layer.
    //
    // Vitals are local-player simulation state (each peer simulates its own player); only the
    // consumable inventory decrement is host-authoritative, via MultiplayerSurvivalSync.
    [DisallowMultipleComponent]
    public sealed class SurvivalVitalsRuntime : MonoBehaviour, ISurvivalVitalsContext
    {
        // Consumable effect amounts live with the effect table in ConsumableEffects; hazard
        // damage amounts and rates live with the hazard table in BlockHazards.
        const float HazardScanIntervalSeconds = 0.25f;
        // Lifted off the capsule base so the sample lands inside the cell the player is standing
        // in rather than the one below it when the capsule rests exactly on a block boundary.
        const float FeetSampleHeightMeters = 0.1f;
        // How far below the capsule base IsControllerLanded probes for solid ground. Must exceed
        // the hover gap GravityProvider can leave (its grounding sphere-cast reaches 0.04 m below
        // the rig origin while the capsule base sits skinWidth above it, so the capsule can come
        // to rest ~0.06 m off the floor with no contact ever reported), and stay below the
        // per-frame fall step at damaging speeds so a genuinely airborne frame never reads as
        // grounded (a fall just past the 3 m safe distance already moves ~0.13 m per 60 Hz frame).
        const float LandingProbeDepthMeters = 0.1f;
        const float WorldDrinkCooldownSeconds = 1.5f;
        public const int HarvestStaminaCost = 2;
        public const int WorldDrinkThirstRestore = 15;

        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [SerializeField] CreativeWorldManager worldManager;
        [SerializeField] CharacterController characterController;

        WorldTimeClock worldTimeClock;
        BlockiversePlayerRigAnchor rigAnchor;
        IBlockiverseInputRig inputRig;
        bool underwater;
        string guestVitalsKey;
        long lastGuestTick = -1;
        Transform cachedHeadTransform;
        SceneBinding<CreativeWorldManager> worldBinding;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        float nextHazardScanTime;
        float nextWorldDrinkTime;
        bool trackingFall;
        float airbornePeakY;
        bool deathDropSubmitted;
        bool hasLastDeathDropPosition;
        bool vitalsEventsWired;
        BlockPosition lastDeathDropPosition;
        readonly Dictionary<string, float> nextHazardApplyTimes = new();
        readonly List<BlockPosition> bedrollPositions = new();
        SurvivalDifficultyProfile difficulty = SurvivalDifficultyProfile.Normal;

        public PlayerVitals Vitals { get; } = new PlayerVitals();
        public bool HungerAndThirstEnabled => worldManager == null || worldManager.World?.CreationOptions.HungerAndThirstEnabled != false;
        public SurvivalVitals SurvivalVitals { get; } = new SurvivalVitals();

        // Core read-model seams (IPlayerVitalsView / ISurvivalVitalsView) so UI binds vitals
        // without referencing the Blockiverse.Survival.Health assembly.
        public IPlayerVitalsView HealthView => Vitals;
        public ISurvivalVitalsView SurvivalVitalsView => SurvivalVitals;

        // Whether hunger/thirst/stamina are actually meaningful right now. SurvivalVitalsView
        // always returns a live instance regardless of mode — switching to Creative stops ticking
        // it, it does not remove it — so a UI that binds on presence alone renders stale/default
        // survival readings in Creative instead of hiding the rows. Public so GameplayStatsController
        // can gate visibility on the mode rather than on whether an instance exists.
        public bool IsSurvivalModeActive => InSurvivalMode;

        // Fired when the local player's health reaches zero; the menu layer shows the death screen.
        public event Action LocalPlayerDied;
        // Expose a signal to presentation without handing out mutable health objects.
        public event Action LocalDamageTaken;
        public event Action<VitalWarning> VitalWarningRaised;
        VitalWarnings vitalWarnings;
        public Vital LowVitals => vitalWarnings.Low;
        public event Action<HealthChangeResult> LocalPlayerDamaged;
        public event Action<HealthChangeResult> LocalPlayerLowHealth;
        // Presentation hooks. Vitals is simulation state, so it raises events and lets the
        // feedback bridge decide what they sound like (ruleset §1 decoupled presentation).
        public event Action WorldDrinkTaken;

        public bool HasBedrollSpawn => TryResolveBedrollSpawnPosition(out _);
        public bool HasInnGuestSpawn => worldManager != null && worldManager.Sites is { } sites &&
            sites.TryInnBed(out var bed) && sites.PilotGuestBed(bed) && TryResolveInnSpawnPosition(out _);
        public bool HasDeathDropPosition => hasLastDeathDropPosition;
        public BlockPosition LastDeathDropPosition => lastDeathDropPosition;
        public SurvivalDifficultyProfile Difficulty => difficulty;
        public string DifficultyId => difficulty.Id;

        public void Configure(MultiplayerSurvivalSync sync, CreativeWorldManager manager)
        {
            UnwireSurvivalSync();
            syncBinding.Assign(ref survivalSync, sync);
            worldBinding.Assign(ref worldManager, manager);
            if (!isActiveAndEnabled)
                return;
            RefreshClock();
            WireSurvivalSync();
        }

        public void ConfigureDifficulty(string difficultyId)
        {
            difficulty = SurvivalDifficultyProfile.FromId(difficultyId);
            SurvivalVitals.ConfigureAir(difficulty);
            if (worldManager != null && worldManager.World != null)
                worldManager.World.Difficulty = difficulty.Kind;
        }

        void OnEnable()
        {
            WireVitalsEvents();
            ResolveReferences();
            BindRig(ResolveRigTransform());
            ResolveHeadTransform();
            RefreshClock();
            WireSurvivalSync();
        }

        void OnDisable()
        {
            UnwireVitalsEvents();
            BindRig(null);
            cachedHeadTransform = null;
            trackingFall = false;
            UnwireSurvivalSync();
            SetClock(null);
        }

        void WireVitalsEvents()
        {
            if (vitalsEventsWired)
                return;

            Vitals.HealthChanged += OnVitalsHealthChanged;
            Vitals.Died += OnVitalsDied;
            vitalsEventsWired = true;
        }

        void UnwireVitalsEvents()
        {
            if (!vitalsEventsWired)
                return;

            Vitals.HealthChanged -= OnVitalsHealthChanged;
            Vitals.Died -= OnVitalsDied;
            vitalsEventsWired = false;
        }

        void SetClock(WorldTimeClock clock)
        {
            if (worldTimeClock == clock)
                return;

            if (worldTimeClock != null)
                worldTimeClock.Ticked -= OnWorldTick;
            worldTimeClock = clock;
            if (worldTimeClock != null)
                worldTimeClock.Ticked += OnWorldTick;
        }

        void RefreshClock()
        {
            // A manager may swap its clock. A detached manager must stop ticking this player,
            // even when its old clock or an unrelated additive scene is still alive.
            worldBinding.Resolve(this, ref worldManager, FindObjectsInactive.Include);
            SetClock(worldManager != null ? worldManager.WorldTimeClock : null);
        }

        void Update()
        {
            RefreshClock();
            TickHazards();
            TickFallDamage();
            if (!InSurvivalMode || Vitals.IsDead)
            {
                vitalWarnings = default;
                return;
            }
            var alert = vitalWarnings.Sample(Vitals.CurrentHealth, Vitals.MaxHealth, SurvivalVitals.Hunger,
                SurvivalVitals.Thirst, SurvivalVitals.Stamina, SurvivalVitals.Max);
            if (alert.Any) VitalWarningRaised?.Invoke(alert);
        }

        void ResolveReferences()
        {
            syncBinding.Resolve(this, ref survivalSync, FindObjectsInactive.Include);
            ResolveCharacterController();
        }

        void WireSurvivalSync()
        {
            if (survivalSync == null)
                return;

            survivalSync.EncounterDamage -= OnEncounterDamage;
            survivalSync.EncounterDamage += OnEncounterDamage;
            survivalSync.ConsumableConsumed -= OnConsumableConsumed;
            survivalSync.ConsumableConsumed += OnConsumableConsumed;
            survivalSync.ConfigureLocalConsumableCheck(WouldBenefitFrom);
            survivalSync.WorldDrinkRequested -= OnWorldDrinkRequested;
            survivalSync.WorldDrinkRequested += OnWorldDrinkRequested;
            survivalSync.GuestProfileChanged -= BindGuestVitals;
            survivalSync.GuestProfileChanged += BindGuestVitals;
            BindGuestVitals(survivalSync.GuestProfileKey);
            survivalSync.CommandFeedback -= OnCommandFeedback;
            survivalSync.CommandFeedback += OnCommandFeedback;
        }

        void UnwireSurvivalSync()
        {
            BindGuestVitals(null);
            if (survivalSync == null)
                return;

            survivalSync.GuestProfileChanged -= BindGuestVitals;
            survivalSync.EncounterDamage -= OnEncounterDamage;
            survivalSync.ReleaseLocalConsumableCheck(WouldBenefitFrom);
            survivalSync.ConsumableConsumed -= OnConsumableConsumed;
            survivalSync.WorldDrinkRequested -= OnWorldDrinkRequested;
            survivalSync.CommandFeedback -= OnCommandFeedback;
        }

        // The host owns inventory and clock. Guest needs are private, belong to
        // this world, and must never move the rig on reconnect. The ordinary
        // player save and a guest profile share the same vitals representation.
        void BindGuestVitals(string scope)
        {
            string key = scope == null ? null : "Blockiverse.GuestVitals." + scope;
            if (guestVitalsKey == key) return;
            if (guestVitalsKey != null)
            {
                var saved = CaptureVitals();
                if (Vitals.IsDead)
                {
                    saved.Health = Vitals.MaxHealth;
                    saved.Hunger = saved.Thirst = saved.Stamina = SurvivalVitals.Max;
                    saved.Progress = default;
                }
                BlockiversePlayerStorage.SetString(guestVitalsKey, JsonUtility.ToJson(saved));
            }
            guestVitalsKey = key;
            lastGuestTick = -1;
            if (key == null) return;
            string json = BlockiversePlayerStorage.GetString(key);
            SavedPlayerState state = null;
            try { if (!string.IsNullOrEmpty(json)) state = JsonUtility.FromJson<SavedPlayerState>(json); }
            catch (ArgumentException) { BlockiversePlayerStorage.DeleteKey(key); }
            if (state == null || state.Health <= 0) ResetVitalsToFull();
            else
            {
                ResetContactState();
                hasLastDeathDropPosition = false;
                RestoreVitals(state);
            }
        }

        // Vitals only deplete (and hazards only damage) in survival mode; creative players are immune.
        bool InSurvivalMode =>
            survivalSync != null && survivalSync.Capabilities.HasVitals &&
            (!worldBinding.HasBound || worldManager != null);

        void OnEncounterDamage(int damage)
        {
            if (!BlockiverseRuntimeState.IsGamePaused && InSurvivalMode && !Vitals.IsDead && damage > 0 && damage <= 16)
                Vitals.ApplyDamage(damage);
        }

        void OnWorldTick(int ticks)
        {
            if (ticks <= 0 || !BlockiverseRuntimeState.WorldRunning || !InSurvivalMode || Vitals.IsDead)
                return;

            if (guestVitalsKey != null && worldTimeClock != null)
            {
                long end = worldTimeClock.TotalElapsedTicks;
                // Replaying a corrected world snapshot must not charge the same
                // local need twice. Skipped offline time never creates a debt.
                if (end <= lastGuestTick) return;
                if (lastGuestTick >= 0) ticks = (int)Math.Min(ticks, end - lastGuestTick);
                lastGuestTick = end;
                if (worldManager != null && worldManager.World != null && worldManager.World.Difficulty != difficulty.Kind)
                    difficulty = SurvivalDifficultyProfile.FromKind(worldManager.World.Difficulty);
                if (SurvivalVitals.AirCapacity != difficulty.AirTicks) SurvivalVitals.ConfigureAir(difficulty);
            }
            int starvationDamage = SurvivalVitals.Tick(ticks, difficulty,
                worldTimeClock != null && worldTimeClock.AdvancingSleep, HungerAndThirstEnabled);
            if (starvationDamage > 0)
                Vitals.ApplyDamage(starvationDamage);

            int environmentDamage = TickEnvironmentExposure(ticks);
            if (environmentDamage > 0)
                Vitals.ApplyDamage(environmentDamage);

            if (Vitals.IsDead || worldManager == null || worldManager.World == null || inputRig == null ||
                !inputRig.HasTrackedHead) return;
            ResolveHeadTransform();
            if (cachedHeadTransform == null) return;
            var eye = cachedHeadTransform.position;
            underwater = FluidSubmersion.TrySampleEye(worldManager.World, eye.x, eye.y, eye.z, underwater,
                out var family) && FluidBlocks.IsWater(family);
            int damage = SurvivalVitals.TickAir(ticks, underwater, out bool low, out bool critical);
            if (low) VitalWarningRaised?.Invoke(new VitalWarning(Vital.Air, Vital.None));
            if (critical) VitalWarningRaised?.Invoke(new VitalWarning(Vital.None, Vital.Air));
            if (damage > 0) Vitals.ApplyDamage(damage);
        }

        // Periodic scan of the cells the player occupies/stands on for hazardous blocks; each
        // hazard applies its damage on its own cadence while contact persists.
        void TickHazards()
        {
            if (BlockiverseRuntimeState.IsGamePaused || !InSurvivalMode || Vitals.IsDead)
                return;

            if (Time.time < nextHazardScanTime)
                return;

            nextHazardScanTime = Time.time + HazardScanIntervalSeconds;

            // XR cameras can spawn after enable; refresh the cache lazily until one exists.
            ResolveHeadTransform();

            VoxelWorld world = worldManager != null ? worldManager.World : null;
            if (world == null || cachedHeadTransform == null)
                return;

            Vector3 headPoint = cachedHeadTransform.position;
            CharacterController controller = ResolveCharacterController();
            Vector3 feetPoint, groundPoint;
            if (controller != null && controller.enabled && controller.gameObject.activeInHierarchy)
            {
                // Leaning or crouching moves the eyes independently of the collision capsule.
                Bounds bounds = controller.bounds;
                var sole = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                feetPoint = sole + Vector3.up * FeetSampleHeightMeters;
                groundPoint = sole - Vector3.up * LandingProbeDepthMeters;
            }
            else
            {
                // Head-only fallback for a rig that has not yet acquired its controller.
                feetPoint = headPoint - Vector3.up;
                groundPoint = feetPoint - Vector3.up;
            }

            CheckHazardCell(world, headPoint, HazardContactCells.Head);
            CheckHazardCell(world, feetPoint, HazardContactCells.Feet);
            CheckHazardCell(world, groundPoint, HazardContactCells.GroundBelow);
        }

        // Applies the cell's hazard when the block is hazardous and triggers on this contact
        // cell; TryApplyHazard's per-hazard throttle dedupes multi-cell contact in one scan.
        void CheckHazardCell(VoxelWorld world, Vector3 point, HazardContactCells contact)
        {
            BlockPosition cell = CreativeInteractionController.ToBlockPosition(point);
            if (!world.Contains(cell))
                return;

            BlockId id = world.GetBlock(cell);
            if (BlockHazards.TryGetHazard(id, out BlockHazard hazard) &&
                (hazard.ContactCells & contact) != 0 &&
                (!FluidBlocks.IsFlow(id) || FluidSurface.TrySample(world, cell, point.x, point.y, point.z, out _)))
            {
                TryApplyHazard(hazard.Hazard);
            }
        }

        void TryApplyHazard(HazardVolumeDefinition hazard)
        {
            if (nextHazardApplyTimes.TryGetValue(hazard.Id, out float nextApply) && Time.time < nextApply)
                return;

            nextHazardApplyTimes[hazard.Id] = Time.time + hazard.TickIntervalSeconds;
            Vitals.ApplyDamage(difficulty.ScaleHazardDamage(hazard.DamagePerTick.Amount));
        }

        int TickEnvironmentExposure(int ticks)
        {
            if (worldManager == null || !TryResolveHeadPosition(out Vector3 headPosition))
            {
                SurvivalVitals.ResetEnvironmentExposure();
                return 0;
            }

            // Query at the head cell, not just its altitude: cold exposure is what makes the tundra
            // and the highland peaks dangerous, and both of those are biome/altitude facts about
            // where the player is standing rather than properties of the sky overhead.
            BlockPosition headCell = CreativeInteractionController.ToBlockPosition(headPosition);
            if (!worldManager.TryEvaluateEnvironment(headCell, out EnvironmentState environment))
            {
                SurvivalVitals.ResetEnvironmentExposure();
                return 0;
            }

            bool isNight = worldTimeClock != null && !WorldTimeClock.IsDay(worldTimeClock.NormalizedTime);
            var exposure = new SurvivalEnvironmentExposure(
                environment.Temperature,
                // Light transmission and exposure to precipitation differ
                // under clear glass, in fluid and under a thin roof.
                skyExposed: WeatherExposure.Sample(worldManager.World, headCell, headPosition).IsOpen,
                isNight,
                environment.PrecipitationIntensity,
                environment.StormIntensity);
            return SurvivalVitals.TickEnvironmentExposure(ticks, exposure, difficulty);
        }

        public void ResetFallTracking() => trackingFall = false;

        void ResetContactState()
        {
            underwater = false;
            vitalWarnings = default;
            ResetFallTracking();
            nextHazardScanTime = 0f;
            nextWorldDrinkTime = 0f;
            nextHazardApplyTimes.Clear();
            deathDropSubmitted = false;
        }

        void TickFallDamage()
        {
            // Freeze an actual fall across pause. Only a relocation or a change
            // in player state should discard its peak.
            if (BlockiverseRuntimeState.IsGamePaused)
                return;
            if (!InSurvivalMode || Vitals.IsDead)
            {
                trackingFall = false;
                return;
            }

            CharacterController controller = ResolveCharacterController();
            if (controller == null)
            {
                trackingFall = false;
                return;
            }

            float currentY = controller.transform.position.y;

            // Water breaks a fall (voxel_survival_ruleset §5.6): dropping into freshwater or brine
            // cancels the tracked fall instead of charging impact damage on the seabed. Emberflow
            // does not — landing in lava hurts, on top of the contact hazard it already applies.
            // Before the fluid physics layer existed the player could not fall at all, so this
            // path never ran; it becomes reachable the moment gravity stops treating water as
            // ground, which is why it ships alongside that fix rather than after it.
            if (TryGetFeetFluidFamily(controller, out FluidFamily feetFluid) &&
                feetFluid != FluidFamily.Emberflow)
            {
                trackingFall = false;
                airbornePeakY = currentY;
                return;
            }

            if (!IsControllerLanded(controller))
            {
                if (!trackingFall)
                {
                    trackingFall = true;
                    airbornePeakY = currentY;
                }
                else if (currentY > airbornePeakY)
                {
                    airbornePeakY = currentY;
                }
                return;
            }

            if (!trackingFall)
            {
                airbornePeakY = currentY;
                return;
            }

            float fallMeters = airbornePeakY - currentY;
            trackingFall = false;
            airbornePeakY = currentY;
            ApplyFallImpact(fallMeters);
        }

        // Whether the player's capsule has landed for fall-damage purposes. CharacterController
        // .isGrounded alone is not enough: it only reflects the latest Move call, and XRI's
        // GravityProvider stops issuing moves the moment its own head-based grounding sphere-cast
        // sees solid terrain — a cast whose reach is 0.04 m below the rig origin (radius 0.09,
        // distance buffer -0.05) while the capsule base sits skinWidth above the origin. A fall
        // whose last airborne frame ends inside that window stops with the capsule hovering a few
        // centimetres off the floor: gravity is blocked, no further Move ever runs, isGrounded
        // stays false forever, and the tracked fall would never be charged. Deterministic at the
        // water-physics fixture's pinned 60 Hz step; a per-fall frame-phase lottery on device.
        // So also treat solid ground just below the capsule as landed, probing with the same
        // solid-terrain-only mask gravity grounds on — fluid must stay invisible to this probe
        // (water is never a landing surface; the §5.6 feet-fluid check above handles fluids).
        static bool IsControllerLanded(CharacterController controller)
        {
            if (controller.isGrounded)
                return true;

            Bounds bounds = controller.bounds;
            float probeRadius = Mathf.Max(0.05f, controller.radius - controller.skinWidth);
            var probeOrigin = new Vector3(bounds.center.x, bounds.min.y + probeRadius, bounds.center.z);
            return Physics.SphereCast(
                new Ray(probeOrigin, Vector3.down),
                probeRadius,
                LandingProbeDepthMeters,
                BlockiverseProject.VoxelGroundLayerMask,
                QueryTriggerInteraction.Ignore);
        }

        // The fluid family occupying the player's feet cell, if any. Sampled from the collision
        // capsule rather than the rig transform so it stays correct while crouching and under
        // real-player-height tracking, both of which move the capsule relative to the origin.
        bool TryGetFeetFluidFamily(CharacterController controller, out FluidFamily family)
        {
            family = default;

            VoxelWorld world = worldManager != null ? worldManager.World : null;
            if (world == null)
                return false;

            Bounds bounds = controller.bounds;
            var feetPoint = new Vector3(bounds.center.x, bounds.min.y + FeetSampleHeightMeters, bounds.center.z);
            BlockPosition feetCell = CreativeInteractionController.ToBlockPosition(feetPoint);

            return FluidSurface.TrySample(world, feetCell, feetPoint.x, feetPoint.y, feetPoint.z, out family);
        }

        public int ApplyFallImpact(float fallMeters)
        {
            if (BlockiverseRuntimeState.IsGamePaused || !InSurvivalMode || Vitals.IsDead)
                return 0;

            int damage = SurvivalVitals.ComputeFallDamage(fallMeters, difficulty);
            if (damage > 0)
                Vitals.ApplyDamage(damage);
            return damage;
        }

        public int ApplyEnvironmentExposure(int ticks, SurvivalEnvironmentExposure exposure)
        {
            if (BlockiverseRuntimeState.IsGamePaused || !InSurvivalMode || Vitals.IsDead)
                return 0;

            int damage = SurvivalVitals.TickEnvironmentExposure(ticks, exposure, difficulty);
            if (damage > 0)
                Vitals.ApplyDamage(damage);
            return damage;
        }

        CharacterController ResolveCharacterController()
        {
            if (characterController != null)
                return characterController;

            Transform rig = ResolveRigTransform();
            BindRig(rig);
            characterController = rig != null ? rig.GetComponent<CharacterController>() : null;
            return characterController;
        }

        bool TryResolveHeadPosition(out Vector3 position)
        {
            ResolveHeadTransform();

            if (cachedHeadTransform != null)
            {
                position = cachedHeadTransform.position;
                return true;
            }

            Transform rig = ResolveRigTransform();
            if (rig != null)
            {
                position = rig.position;
                return true;
            }

            position = default;
            return false;
        }

        Transform ResolveRigTransform()
        {
            if (characterController != null)
                return characterController.transform;
            return BlockiversePlayerRigAnchor.TryGetRigTransform(out Transform rig) ? rig : null;
        }

        void BindRig(Transform rig)
        {
            var next = rig != null ? rig.GetComponent<BlockiversePlayerRigAnchor>() : null;
            if (rigAnchor == next)
                return;
            if (rigAnchor != null)
                rigAnchor.Relocated -= ResetFallTracking;
            rigAnchor = next;
            inputRig = rigAnchor != null ? rigAnchor.GetComponent<IBlockiverseInputRig>() : null;
            underwater = false;
            if (rigAnchor != null)
                rigAnchor.Relocated += ResetFallTracking;
            cachedHeadTransform = null;
            ResetFallTracking();
        }

        void ResolveHeadTransform()
        {
            if (cachedHeadTransform != null)
                return;
            var camera = BlockiverseRigPlacement.ResolveHeadCamera(ResolveRigTransform());
            cachedHeadTransform = camera != null ? camera.transform : null;
        }

        bool WouldBenefitFrom(ItemId item) => ConsumableEffects.WouldBenefit(item, Vitals, SurvivalVitals, HungerAndThirstEnabled);

        void OnConsumableConsumed(ItemStack consumed)
        {
            if (!consumed.IsEmpty)
                ConsumableEffects.TryApply(consumed.ItemId, Vitals, SurvivalVitals);
        }

        void OnWorldDrinkRequested()
        {
            TryDrinkFromWorldSource();
        }

        void OnCommandFeedback(SurvivalCommandResult result, BlockPosition _)
        {
            if (result.Accepted && result.CommandKind == SurvivalCommandKind.HarvestResource)
                TrySpendHarvestStamina();
        }

        public bool TrySpendHarvestStamina()
        {
            if (BlockiverseRuntimeState.IsGamePaused || !InSurvivalMode || Vitals.IsDead || SurvivalVitals.Stamina <= 0)
                return false;

            int cost = Math.Min(HarvestStaminaCost, SurvivalVitals.Stamina);
            return SurvivalVitals.TrySpendStamina(cost);
        }

        // ── Player save state (world persistence) ────────────────────────────

        // Captures the local player's presence (rig position/heading) and vitals for a save.
        // Returns null when no rig exists (headless/server contexts).
        public SavedPlayerState BuildPlayerSaveState()
        {
            Transform rig = ResolveRigTransform();
            if (rig == null)
                return null;

            Vector3 position = rig.position;
            var saved = CaptureVitals();
            saved.PositionX = position.x;
            saved.PositionY = position.y;
            saved.PositionZ = position.z;
            saved.YawDegrees = rig.eulerAngles.y;
            return saved;
        }

        SavedPlayerState CaptureVitals() => new()
            {
                Health = Vitals.CurrentHealth,
                Hunger = SurvivalVitals.Hunger,
                Thirst = SurvivalVitals.Thirst,
                Stamina = SurvivalVitals.Stamina,
                Progress = SurvivalVitals.CaptureProgress()
            };

        // Death-return saves must persist the state the player will resume from, even if the menu
        // action order changes. Build a post-respawn snapshot without mutating live vitals.
        public SavedPlayerState BuildRespawnedPlayerSaveState()
        {
            SavedPlayerState state = BuildPlayerSaveState();
            if (state == null || !Vitals.IsDead)
                return state;

            BlockPosition spawn = ResolveSpawnPosition();
            state.PositionX = spawn.X + 0.5f;
            state.PositionY = spawn.Y;
            state.PositionZ = spawn.Z + 0.5f;
            state.Health = Vitals.MaxHealth;
            state.Hunger = SurvivalVitals.Max;
            state.Thirst = SurvivalVitals.Max;
            state.Stamina = SurvivalVitals.Max;
            state.Progress = default;
            return state;
        }

        // Restores the local player's presence and vitals from a save. A save without player
        // state is a fresh spawn: vitals reset to full so the previous session's hunger/damage
        // never leaks into the loaded world (the caller positions the rig at the world spawn).
        public void RestorePlayerSaveState(SavedPlayerState state)
        {
            if (state == null)
            {
                ResetVitalsToFull();
                return;
            }

            ResetContactState();
            hasLastDeathDropPosition = false;
            BlockiverseRigPlacement.PositionAt(
                new Vector3(state.PositionX, state.PositionY, state.PositionZ),
                state.YawDegrees, ResolveRigTransform());
            RestoreVitals(state);
        }

        void RestoreVitals(SavedPlayerState state)
        {
            Vitals.RestoreHealth(state.Health);
            SurvivalVitals.RestoreFrom(state.Hunger, state.Thirst, state.Stamina, state.Progress);
            if (!HungerAndThirstEnabled) SurvivalVitals.SuppressNeeds();
        }

        // Full health/hunger/thirst/stamina without moving the rig.
        public void ResetVitalsToFull()
        {
            ResetContactState();
            hasLastDeathDropPosition = false;
            Vitals.RestoreHealth(Vitals.MaxHealth);
            SurvivalVitals.RestoreFrom(SurvivalVitals.Max, SurvivalVitals.Max, SurvivalVitals.Max);
        }

        // Drinks directly from a world fluid source (freshwater): restores thirst on a short
        // cooldown. Vitals are local-player simulation state, so no host round-trip is needed.
        public bool TryDrinkFromWorldSource()
        {
            if (BlockiverseRuntimeState.IsGamePaused || !InSurvivalMode || Vitals.IsDead || Time.time < nextWorldDrinkTime)
                return false;

            nextWorldDrinkTime = Time.time + WorldDrinkCooldownSeconds;
            SurvivalVitals.Drink(WorldDrinkThirstRestore);
            WorldDrinkTaken?.Invoke();
            return true;
        }

        void OnVitalsDied(HealthChangeResult result)
        {
            if (survivalSync != null) survivalSync.SetAwaitingRespawn(true);
            SubmitDeathDropIfNeeded();
            LocalPlayerDied?.Invoke();
        }

        void OnVitalsHealthChanged(HealthChangeResult result)
        {
            if (result.Kind != HealthChangeKind.Damage || result.AppliedAmount <= 0 || result.DidDie)
                return;

            LocalPlayerDamaged?.Invoke(result);
            LocalDamageTaken?.Invoke();
            if (survivalSync != null) survivalSync.LeaveFurniture();

            int lowHealthThreshold = result.MaxHealth / 4;
            if (result.PreviousHealth > lowHealthThreshold && result.CurrentHealth <= lowHealthThreshold)
                LocalPlayerLowHealth?.Invoke(result);
        }

        // Respawns the local player at the world spawn: restores all vitals and moves the rig.
        public void Respawn()
        {
            BlockPosition spawn = ResolveSpawnPosition();
            RespawnAt(spawn);
        }

        // Respawns over a placed bedroll when one is available; falls back to world spawn if the
        // bedroll was removed after the death screen was shown.
        public void RespawnAtBedroll()
        {
            BlockPosition spawn = TryResolveBedrollSpawnPosition(out BlockPosition bedrollSpawn)
                ? bedrollSpawn
                : ResolveSpawnPosition();
            RespawnAt(spawn);
        }

        void RespawnAt(BlockPosition spawn)
        {
            ResetContactState();
            Vitals.RespawnAt(spawn);
            if (survivalSync != null) survivalSync.SetAwaitingRespawn(false);
            SurvivalVitals.ResetToFull();
            BlockiverseRigPlacement.PositionAtSpawn(spawn, ResolveRigTransform());
        }

        void SubmitDeathDropIfNeeded()
        {
            if (deathDropSubmitted || !InSurvivalMode || survivalSync == null)
                return;

            deathDropSubmitted = true;
            BlockPosition dropPosition = ResolveCurrentRigBlockPosition();
            SurvivalCommandResult result = survivalSync.TrySubmitDeathDrop(dropPosition, out _);
            if (result.Accepted || result.PendingHostValidation)
            {
                lastDeathDropPosition = dropPosition;
                hasLastDeathDropPosition = true;
            }
        }

        BlockPosition ResolveCurrentRigBlockPosition()
        {
            Transform rig = ResolveRigTransform();
            if (rig != null)
                return CreativeInteractionController.ToBlockPosition(rig.position);

            if (cachedHeadTransform != null)
                return CreativeInteractionController.ToBlockPosition(cachedHeadTransform.position);

            return ResolveSpawnPosition();
        }

        bool TryResolveInnSpawnPosition(out BlockPosition spawnPosition)
        {
            spawnPosition = default;
            return survivalSync != null && survivalSync.Journal?.stayingAtInn == true &&
                worldManager != null && worldManager.World is { } world &&
                worldManager.Sites != null && worldManager.Sites.TryInnSpawn(world, out spawnPosition);
        }

        bool TryResolveBedrollSpawnPosition(out BlockPosition spawnPosition)
        {
            VoxelWorld world = worldManager != null ? worldManager.World : null;
            if (world == null)
            {
                spawnPosition = default;
                return false;
            }

            if (TryResolveInnSpawnPosition(out spawnPosition)) return true;

            bedrollPositions.Clear();
            world.CollectBlockPositions(BlockRegistry.Bedroll, bedrollPositions);
            // ADR 0013: that scan covers only the core. Loaded frontier bedrolls are in the
            // rest-place index, which follows streamed columns in and out.
            var rest = world.RestPlaces();
            while (rest.MoveNext())
            {
                BlockPosition place = rest.Current;
                if (!world.Bounds.Contains(place) && world.GetBlock(place) == BlockRegistry.Bedroll)
                    bedrollPositions.Add(place);
            }
            if (bedrollPositions.Count == 0)
            {
                spawnPosition = default;
                return false;
            }

            BlockPosition reference = ResolveSpawnPosition();
            BlockPosition best = default;
            int bestDistance = int.MaxValue;
            bool found = false;
            BlockPosition innBed = default;
            bool hasInn = worldManager.Sites != null && worldManager.Sites.TryInnBed(out innBed);
            foreach (BlockPosition bedroll in bedrollPositions)
            {
                // The public inn is never a portable spawn fallback.
                if (hasInn && bedroll == innBed || !WorldSites.UsableBed(world, bedroll)) continue;
                var candidate = new BlockPosition(bedroll.X, bedroll.Y + 1, bedroll.Z);

                int dx = bedroll.X - reference.X;
                int dy = bedroll.Y - reference.Y;
                int dz = bedroll.Z - reference.Z;
                int distance = dx * dx + dy * dy + dz * dz;
                if (!found || distance < bestDistance)
                {
                    best = candidate;
                    bestDistance = distance;
                    found = true;
                }
            }

            spawnPosition = best;
            return found;
        }

        BlockPosition ResolveSpawnPosition()
        {
            if (worldManager != null && worldManager.Settings != null)
                return worldManager.Settings.SpawnPosition;

            // No generation settings (e.g. an authoritative snapshot client): stand on the highest
            // solid block at the world's center column.
            VoxelWorld world = worldManager != null ? worldManager.World : null;
            if (world == null)
                return new BlockPosition(0, 1, 0);

            int x = world.Bounds.Width / 2;
            int z = world.Bounds.Depth / 2;
            int surfaceY = StructureService.FindSurfaceY(world, x, z);
            return new BlockPosition(x, surfaceY >= 0 ? surfaceY + 1 : 1, z);
        }
    }
}
