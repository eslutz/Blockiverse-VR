using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Unity.Netcode;
using Unity.Profiling;
using UnityEngine;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        const string LocalProfile = "local";
        readonly List<NpcView> visibleNpcs = new(NpcCatalog.MaxActors);
        readonly List<NpcPlayer> npcPlayers = new();
        readonly Dictionary<ulong, string> populationKeys = new();
        const string GuestKeyPrefix = "guest-";
        readonly Dictionary<string, ulong> populationClients = new(StringComparer.Ordinal);
        readonly Dictionary<ulong, Vector3> previousHead = new();
        readonly HashSet<(ulong player, bool left)> wetWicks = new();
        readonly List<ulong> unobservedClients = new();
        // Profiler markers for the Quest frame-time budget in docs/testing/living-settlements.md.
        static readonly Unity.Profiling.ProfilerMarker AdvanceMarker = new("Blockiverse.Npc.Advance");
        static readonly Unity.Profiling.ProfilerMarker PublishMarker = new("Blockiverse.Npc.Publish");
#if ENABLE_PROFILER
        // Aggregate all accelerated decisions in a frame. A queue and the
        // worst late decision are gauges, never summed over a sleep range.
        static ProfilerCounterValue<int> CountNpc(string metric) =>
            new(ProfilerCategory.Scripts, "Blockiverse.Npc." + metric, ProfilerMarkerDataUnit.Count,
                ProfilerCounterOptions.FlushOnEndOfFrame | ProfilerCounterOptions.ResetToZeroOnFlush);
        static ProfilerCounterValue<int> actorCount = CountNpc("Actors");
        static ProfilerCounterValue<int> decisions = CountNpc("Decisions");
        static ProfilerCounterValue<int> late = CountNpc("MaxDecisionDelayTicks");
        static ProfilerCounterValue<int> pending = CountNpc("PathQueue");
        static ProfilerCounterValue<int> paths = CountNpc("LocalSearches");
        static ProfilerCounterValue<int> nodes = CountNpc("LocalNodes");
        static ProfilerCounterValue<int> deferred = CountNpc("DeferredPaths");
        static ProfilerCounterValue<int> blocked = CountNpc("BlockedPaths");
        static ProfilerCounterValue<int> failed = CountNpc("FailedPaths");
        static ProfilerCounterValue<int> idle = CountNpc("IdleWorkerDecisions");
        static ProfilerCounterValue<int> batches = CountNpc("CompletedBatches");
        static ProfilerCounterValue<int> handoffs = CountNpc("SupplyHandoffs");
#endif
        VoxelWorld populationWorld;
        NpcSimulation population;
        long populationTick = -1;
        int observationFrame = -1;
        NpcProfile journal;
        long nextPredictedStrike;

#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
        public NpcDecisionSample ReviewDecision => population?.LastDecision ?? default;
#endif
        public IReadOnlyList<NpcView> VisibleNpcs => visibleNpcs;
        public long ActorSample => lastNpcSnapshot >= 0 ? lastNpcSnapshot : populationTick;
        // A journal interaction can republish the local actor list at the same
        // simulation tick. This revision is local and never sent on the wire.
        public long LocalViewRevision { get; private set; }
        public NpcProfile Journal => journal;
        public BlockPosition SurveyPoint { get; private set; }
        public bool AdultSoloAvailable => BlockiverseMetaSocialPolicy.IsEntitledAdult &&
            ResolveNetworkManagerOrNull()?.IsListening != true;
        public event Action<int> EncounterDamage;
        public event Action<int> NpcFocusRequested;
        public bool CanInspectNpc => NpcFocusRequested != null;
        public void InspectNpc(int id) => NpcFocusRequested?.Invoke(id);
        public event Action<NpcResult> NpcFeedback;
        public event Action<uint, bool, string> NpcRequestFinished;
        public uint LastNpcRequest => nextNpcRequest;
        public bool GuestActions => IsActiveClientOnly();
        public event Action JournalChanged;

        public NpcSave ExportPopulation() => populationWorld != null && populationWorld == worldManager?.World
            ? population?.Save() : null;

        public void RestorePopulation(NpcSave saved)
        {
            ResetRest();
            visibleNpcs.Clear();
            ResetGardens();
            previousHead.Clear();
            wetWicks.Clear();
            populationTick = lastNpcSnapshot = -1;
            observationFrame = -1;
            journal = null;
            SurveyPoint = default;
            populationWorld = worldManager?.World;
            population = null;
            if (populationWorld == null || worldManager.Sites == null || IsActiveClientOnly()) return;
            population = new NpcSimulation(populationWorld, worldManager.Registry, worldManager.Sites,
                worldManager.Settings.SpawnPosition, worldManager, saved);
            SurveyPoint = population.Cellar;
            population.PlayerUsing = PlayerUsing;
            population.IsConnected = IsProfileConnected;
            population.Damage += OnHostEncounterDamage;
            population.ProfileChanged += OnHostJournalChanged;
            // Every one of the 128 profiles is connected or holds an Everlight, so this player
            // gets no journal until another player leaves. Rare enough to be worth a line in the host log.
            population.ProfileRefused += key => Core.BlockiverseLog.Warning(Core.BlockiverseLogCategory.Networking,
                $"Resident profiles are full ({NpcSimulation.MaxProfiles}, all connected or holding an Everlight); {key} has no journal until another player leaves.");
            population.Drop += OnHostEncounterDrop;
            population.SharedEverlightExists = SharedEverlightExists;
            population.RestoreKiln = RestoreKiln;
            population.OpenEntrance = OpenSettlementEntrance;
            population.CloseEntrance = CloseSettlementEntrance;
            population.StationInUse = PlayerStationInUse;
        }

        bool SharedEverlightExists()
        {
            static bool Has(Inventory bag) => bag?.CountOf(ItemId.EverlightLantern) > 0;
            if (Has(BuildPersistedInventory()) || Has(SharedCrateInventory)) return true;
            foreach (var bag in inventoriesByClientId.Values) if (Has(bag)) return true;
            foreach (var bag in stashedInventoriesByIdentityKey.Values) if (Has(bag)) return true;
            foreach (var drop in GroundItems.Items) if (drop.Stack.ItemId == ItemId.EverlightLantern) return true;
            var containers = worldManager.ContainerStore;
            if (containers != null)
                foreach (var at in containers.Positions)
                    if (Has(containers.GetOrNull(at))) return true;
            return false;
        }

        bool PlayerStationInUse(BlockPosition position)
        {
            if (localStation.Model != null && localStation.Position == position) return true;
            foreach (var visit in stationObservers.Values)
                if (visit.Position == position) return true;
            if (!stationModels.TryGetValue(position, out var station)) return false;
            if (station.IsActive || !station.Output.IsEmpty || !station.Fuel.IsEmpty) return true;
            for (int i = 0; i < station.InputSlotCount; i++)
                if (!station.GetInput(i).IsEmpty) return true;
            return false;
        }

        void ClearPopulationSession()
        {
            ResetRest(leavingSession: true);
            populationKeys.Clear();
            populationClients.Clear();
            ResetGardens();
            previousHead.Clear();
            wetWicks.Clear();
            npcSequences.Clear();
            lastNpcSnapshot = -1;
            nextPredictedStrike = 0;
            nextNpcRequest = 0;
            lastNpcReply = 0;
            visibleNpcs.Clear();
            journal = null;
            if (population != null) journal = population.Profile(LocalProfile)?.JournalCopy();
        }

        void ForgetPopulationClient(ulong clientId)
        {
            ForgetRest(clientId);
            if (populationKeys.Remove(clientId, out var key))
            {
                populationClients.Remove(key);
                // A guest key is minted fresh for each connection, so nobody can come back to
                // this profile. Drop it now rather than letting it hold one of the 128 slots.
                if (key.StartsWith(GuestKeyPrefix, StringComparison.Ordinal)) population?.Forget(key);
            }
            previousHead.Remove(clientId);
            wetWicks.Remove((clientId, false));
            wetWicks.Remove((clientId, true));
            npcSequences.Remove(clientId);
        }

        string PopulationKey(ulong clientId)
        {
            if (clientId == ResolveLocalClientId()) return LocalProfile;
            if (populationKeys.TryGetValue(clientId, out string cached)) return cached;
            // LAN test instances may share a login. Never reuse another active
            // player's journal or store the join credential in a world snapshot.
            string key;
            if (playerIdentityKeysByClientId.TryGetValue(clientId, out string identity))
            {
                using var hash = SHA256.Create();
                key = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes("journal/" + identity)));
            }
            else key = GuestKeyPrefix + Guid.NewGuid().ToString("N");
            populationKeys[clientId] = key;
            return key;
        }

        bool IsProfileConnected(string key)
        {
            var manager = ResolveNetworkManagerOrNull();
            if (manager == null || !manager.IsListening) return key == LocalProfile;
            if (!manager.IsServer) return false;
            foreach (ulong id in manager.ConnectedClientsIds)
                if ((id != manager.LocalClientId || manager.IsHost) && CanShareInventoryWith(id) &&
                    PopulationKey(id) == key) return true;
            return false;
        }

        void RefreshPopulation()
        {
            var context = worldManager;
            // The title screen keeps the last world's mode, but it never hosts a population.
            if (context?.World == null || context.GameMode != WorldGameMode.Survival || BlockiverseRuntimeState.InTitleWorld)
            {
                if (visibleNpcs.Count != 0) visibleNpcs.Clear();
                // A save loaded from the title restores its population before the router leaves
                // the title state, while meshes bake and the comfort fade runs. That population
                // belongs to the world being entered, not the title's (which is always a fresh
                // world), so hold it, unsimulated, until gameplay starts.
                if (population != null && populationWorld == context?.World &&
                    context.GameMode == WorldGameMode.Survival)
                    return;
                if (localBeds.Count != 0) ResetGardens();
                if (!IsActiveClientOnly())
                {
                    population = null;
                    populationWorld = null;
                }
                return;
            }
            // Replicas only consume the host's snapshots. They need no local
            // spawning or AI data to keep a received view on screen.
            if (IsActiveClientOnly() || context.Sites == null) return;
            if (populationWorld != context.World || population == null) RestorePopulation(null);
            var clock = context.WorldTimeClock;
            if (population == null || clock == null ||
                populationTick >= 0 && clock.TotalElapsedTicks < populationTick + NpcSimulation.Period) return;
            if (AdvancePopulation(clock)) PublishPopulation();
        }

        void ObservePopulation()
        {
            observationFrame = Time.frameCount;
            npcPlayers.Clear();
            populationClients.Clear();
            unobservedClients.Clear();
            var manager = ResolveNetworkManagerOrNull();
            bool hosting = manager != null && manager.IsListening && manager.IsServer;
            if (hosting)
            {
                foreach (ulong id in manager.ConnectedClientsIds)
                    if ((id != manager.LocalClientId || manager.IsHost) && CanShareInventoryWith(id)) ObserveClient(id);
            }
            else if (!BlockiverseRuntimeState.InTitleWorld) ObserveClient(ResolveLocalClientId());
        }

        // The host observes the rigs once per frame. Accelerated ticks can run
        // several decisions against those poses before publishing one sample.
        bool AdvancePopulation(WorldTimeClock clock)
        {
            if (observationFrame != Time.frameCount) ObservePopulation();
            populationTick = clock.TotalElapsedTicks;
            var weather = worldManager.GetWeatherSyncState().State;
            population.Wet = weather is WorldGen.WeatherState.LightRain or WorldGen.WeatherState.HeavyRain or WorldGen.WeatherState.Thunderstorm;
            population.Storm = weather is WorldGen.WeatherState.HeavyRain or WorldGen.WeatherState.Thunderstorm or
                WorldGen.WeatherState.HeavySnow or WorldGen.WeatherState.Blizzard;
            using (AdvanceMarker.Auto())
                if (!population.Advance(populationTick, clock.NormalizedTime, npcPlayers)) return false;
#if ENABLE_PROFILER
            var metrics = population.LastDecision;
            actorCount.Value = population.Actors.Count;
            decisions.Value += metrics.Decisions;
            late.Value = Math.Max(late.Value, metrics.LateTicks);
            pending.Value = metrics.QueuedPaths;
            paths.Value += metrics.LocalSearches;
            nodes.Value += metrics.LocalNodes;
            deferred.Value += metrics.DeferredPaths;
            blocked.Value += metrics.BlockedPaths;
            failed.Value += metrics.FailedPaths;
            idle.Value += metrics.IdleWorkers;
            batches.Value += metrics.Batches;
            handoffs.Value += metrics.Handoffs;
#endif
            return true;
        }

        void PublishPopulation()
        {
            using var publishing = PublishMarker.Auto();
            for (int i = 0; i < npcPlayers.Count; i++)
            {
                var player = npcPlayers[i];
                if (player.Key == LocalProfile)
                {
                    visibleNpcs.Clear();
                    CollectNearby(player, visibleNpcs);
                    population.NearbyBeds(player.Feet, bedScratch);
                    PublishBeds();
                    journal ??= population.Profile(player.Key)?.JournalCopy();
                }
                else SendNpcSnapshot(populationClients[player.Key], player);
            }
            foreach (ulong id in unobservedClients)
                SendNpcSnapshot(id, new NpcPlayer(PopulationKey(id), default, GetInventory(id)), empty: true);
        }

        void CollectNearby(NpcPlayer player, List<NpcView> output)
        {
            var actors = population.Actors;
            for (int i = 0; i < actors.Count; i++)
                if (NpcNavigation.Distance2(actors[i].Feet, player.Feet) <= 48 * 48)
                    output.Add(new NpcView(actors[i], player.Key, population.Day, (byte)population.LightAt(actors[i].Feet)));
        }

        void ObserveClient(ulong id)
        {
            if (!TryObserve(id, true, out var observation))
            {
                // A guest whose pose is stale still gets an empty sample, so their
                // screen clears instead of holding the last actors frozen in place.
                if (id != ResolveLocalClientId()) unobservedClients.Add(id);
                return;
            }
            npcPlayers.Add(observation);
            populationClients[observation.Key] = id;
        }

        bool TryObserve(ulong id, bool trackMotion, out NpcPlayer player, bool? strikeLeft = null)
        {
            player = default;
            if (!TryResolveClientHead(id, out Pose head) || !Finite(head.position) ||
                populationWorld == null || !populationWorld.Contains(ToBlockPosition(head.position))) return false;
            var feet = FeetBelow(populationWorld, ToBlockPosition(head.position));
            bool local = id == ResolveLocalClientId();
            PlayerCapsule? capsule = local
                ? BlockiverseNetworkAvatarRig.LocalCapsule(head.position, localBody, ResolveLocalCrouchActive())
                : (PlayerCapsule?)null;
            var bag = GetInventory(id);
            BlockiverseNetworkAvatarRig rig = null;
            if (!local)
            {
                var manager = ResolveNetworkManagerOrNull();
                if (manager == null || !manager.ConnectedClients.TryGetValue(id, out var client) || client.PlayerObject == null ||
                    !client.PlayerObject.TryGetComponent(out rig)) return false;
                capsule = rig.RemoteCapsule(TryResolveKnownClientCrouch(id, out var crouching) && crouching);
            }

            bool primaryLeft = local ? LocalToolHandIsLeft : rig.EquippedToolIsLeft;
            bool actionLeft = strikeLeft ?? (local ? focusLeft : primaryLeft);
            int equipped = local ? HandSlot(actionLeft) : -1;
            int emission = 0;
            BlockPosition socket = default;
            // The action hand and the light source can differ. Try the other
            // hand if the primary torch is submerged or blocked by terrain.
            for (int hand = 0; hand < 2; hand++)
            {
                bool other = hand != 0;
                bool left = primaryLeft != other;
                if (other && emission > 0 && (local || left != actionLeft)) break;
                int slot;
                Pose grip = default;
                if (local)
                {
                    if (!(other ? OtherHandTracked : LocalToolHandTracked) ||
                        localTrackedHead == null || localTrackedHead.parent == null) continue;
                    slot = HandSlot(left);
                }
                else
                {
                    if (!rig.TryEquippedPose(out slot, out grip, other)) continue;
                    if (left == actionLeft) equipped = slot;
                }
                if (emission > 0 || slot < 0 || slot >= bag.HotbarSlotCount) continue;
                var stack = bag.GetSlot(slot);
                bool wick = stack.ItemId == ItemId.Glowwick;
                if (!wick) wetWicks.Remove((id, left));
                if (!wick && stack.ItemId != ItemId.EverlightLantern &&
                    (stack.ItemId != ItemId.Lantern || !LanternFuel.Lit(stack.Durability))) continue;
                if (local)
                {
                    var controller = BlockiverseNetworkAvatarRig.FindController(localTrackedHead.parent, left);
                    if (!BlockiverseNetworkAvatarRig.IsControllerTracked(controller)) continue;
                    grip = new Pose(controller.position, controller.rotation);
                }
                var block = wick ? BlockRegistry.Glowwick : stack.ItemId == ItemId.Lantern ?
                    BlockRegistry.Lantern : BlockRegistry.EverlightLantern;
                Vector3 point = grip.position + (wick ? grip.forward : grip.up) * LightSources.GripOffset(block);
                var at = ToBlockPosition(point);
                if (!populationWorld.Contains(at) || (point - head.position).sqrMagnitude > 3.24f ||
                    BlockRegistry.Default.Get(populationWorld.GetBlock(at)).BlocksLight ||
                    !ClearVoxelPath(populationWorld, head.position, point, null)) continue;
                if (wick)
                {
                    Vector3 lower = point - Vector3.up * .06f;
                    if (FluidSurface.TrySample(populationWorld, at, point.x, point.y, point.z, out _) ||
                        wetWicks.Contains((id, left)) && FluidSurface.TrySample(populationWorld, ToBlockPosition(lower),
                            lower.x, lower.y, lower.z, out _))
                    {
                        wetWicks.Add((id, left));
                        continue;
                    }
                    wetWicks.Remove((id, left));
                }
                socket = at;
                emission = LightSources.Get(block).Level;
            }
            bool moving = previousHead.TryGetValue(id, out var last) && (head.position - last).sqrMagnitude > .0225f;
            if (trackMotion) previousHead[id] = head.position;
            var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            player = new NpcPlayer(PopulationKey(id), feet, bag, equipped, forward.x, forward.z, socket, emission, moving,
                local && AdultSoloAvailable, capsule);
            return true;
        }

#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
        public int ConversationDay => population?.Day ?? -1;
        public bool ConversationStorm => population?.Storm == true;

        bool ConversationPlayer(out NpcPlayer observer)
        {
            observer = default;
            return AdultSoloAvailable && population != null && worldManager?.GameMode == WorldGameMode.Survival &&
                populationWorld == worldManager.World && TryObserve(ResolveLocalClientId(), false, out observer);
        }

        public bool CanSpeakLocally(int id, NpcKind kind) =>
            ConversationPlayer(out var observer) && population.CanSpeak(observer, id, kind);

        public bool KeepResidentListening(int id, NpcKind kind)
        {
            if (!ConversationPlayer(out var observer) || !population.CanSpeak(observer, id, kind)) return false;
            population.ListenTo(id, observer.Feet, observer.Key);
            return true;
        }

        public void StopResidentListening(int id) => population?.StopListening(id);

        public bool RespondLocally(int id, NpcKind kind, SpokenIntent intent, bool clear, bool confirmed) =>
            ConversationPlayer(out var observer) && population.ApplySpokenTreatment(observer, id, kind, intent, clear, confirmed);
#endif

        public bool TryInteractNpc(int id, NpcRequest request) => TryInteractNpc(id, request, out _);

        public bool TryInteractNpc(int id, NpcRequest request, out NpcResult reply, bool? strikeLeft = null)
        {
            reply = default;
            if (worldManager?.GameMode != WorldGameMode.Survival || request > NpcRequest.Last) return false;
            if (IsActiveClientOnly())
            {
                if (!SendNpcRequest(id, request, strikeLeft)) return false;
                if (request == NpcRequest.Strike) nextPredictedStrike = ResolveWorldTick() + StrikeRules.CooldownTicks;
                return true;
            }
            NpcResult result = ProcessNpcRequest(ResolveLocalClientId(), id, request, strikeLeft);
            reply = new NpcResult(result.Accepted, result.Spoken, result.InventoryChanged,
                ReplyActor(id, request), result.Detail);
            NpcFeedback?.Invoke(reply);
            return result.Accepted;
        }

        // A guard request carries an inventory slot in the actor field, not a resident, so its
        // reply belongs to no speaker; the journal waits for actor 0 (NpcJournalController.SendGear).
        static int ReplyActor(int id, NpcRequest request) => request == NpcRequest.EquipGuard ? 0 : id;

        NpcResult ProcessNpcRequest(ulong client, int id, NpcRequest request, bool? strikeLeft)
        {
            if (population == null || worldManager?.GameMode != WorldGameMode.Survival || populationWorld != worldManager.World ||
                !TryObserve(client, false, out var observation, strikeLeft))
                return NpcResult.No("Wait for a tracked player pose.");
            var result = population.Request(observation, id, request);
            // A solo journal pauses the simulation clock. Show care and party
            // changes immediately without advancing the world.
            if (result.Accepted && observation.Key == LocalProfile)
            {
                visibleNpcs.Clear();
                CollectNearby(observation, visibleNpcs);
                LocalViewRevision++;
            }
            if (result.InventoryChanged) SendInventorySnapshot(client);
            return result;
        }

        void OnHostJournalChanged(string key)
        {
            if (key != LocalProfile) return;
            journal = population.Profile(key)?.JournalCopy();
            JournalChanged?.Invoke();
        }

        void OnHostEncounterDamage(NpcPlayer player, float amount)
        {
            if (!populationClients.TryGetValue(player.Key, out ulong client)) return;
            int damage = Mathf.Clamp(Mathf.RoundToInt(amount), 1, 16);
            if (client == ResolveLocalClientId()) EncounterDamage?.Invoke(damage);
            else SendNpcDamage(client, damage);
            SendInventorySnapshot(client);
        }

        void OnHostEncounterDrop(NpcPlayer player, ItemStack stack, BlockPosition position)
        {
            if (!populationClients.TryGetValue(player.Key, out ulong client)) return;
            GroundItems.TrySpawn(stack, position.X + .5f, position.Y + .2f, position.Z + .5f,
                ResolveWorldTick(), client.ToString(System.Globalization.CultureInfo.InvariantCulture), out _);
        }

        bool OpenSettlementEntrance(BlockPosition at) =>
            !IsActiveClientOnly() && ResolveChunkAuthoritySync() != null &&
            chunkAuthoritySync.TrySubmitMutation(new BlockMutationRequest(ResolveLocalClientId(), at,
                BlockRegistry.DoorleafOpen, BlockRegistry.Doorleaf), out _, out _,
                BlockMutationSubmissionKind.SurvivalCommand).Accepted;

        bool CloseSettlementEntrance(BlockPosition at)
        {
            ulong client = ResolveLocalClientId();
            var upper = at + new BlockPosition(0, 1, 0);
            return !IsActiveClientOnly() && !IsBlockOccupiedByPlayer(at, client, false) &&
                !IsBlockOccupiedByPlayer(upper, client, false) && ResolveChunkAuthoritySync() != null &&
                chunkAuthoritySync.TrySubmitMutation(new BlockMutationRequest(client, at,
                    BlockRegistry.Doorleaf, BlockRegistry.DoorleafOpen), out _, out _,
                    BlockMutationSubmissionKind.SurvivalCommand).Accepted;
        }

        bool RestoreKiln(NpcPlayer player, BlockPosition at) =>
            populationClients.TryGetValue(player.Key, out ulong client) && ResolveChunkAuthoritySync() != null &&
            chunkAuthoritySync.TrySubmitMutation(new BlockMutationRequest(client, at, BlockRegistry.ClayKiln, BlockRegistry.Air),
                out _, out _, BlockMutationSubmissionKind.SurvivalCommand).Accepted;
    }
}
