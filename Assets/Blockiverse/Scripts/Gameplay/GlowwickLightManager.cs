using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    [DefaultExecutionOrder(120)] // after local and remote hand poses
    public sealed partial class GlowwickLightManager : MonoBehaviour
    {
        static readonly BlockPosition[] FittingOffsets =
        {
            new(-1,0,0), new(1,0,0), new(0,-1,0), new(0,1,0), new(0,0,-1), new(0,0,1)
        };
        static readonly Unity.Profiling.ProfilerMarker ReselectMarker = new("Blockiverse.Lighting.SelectEmitters");
        // Realtime punctual-light budget. Quest fills additional lights per object, so this caps
        // total scene cost; the slots are spent on the emitters NEAREST the viewer.
        public const int MaxRuntimePointLights = 24;

        // Only the carried light or the closest placed emitter casts shadows. Cube maps need six
        // atlas slices each — and in the 1024 additional-light atlas both 6 slices (one caster) and
        // 12 slices (two casters) pack onto a 4x4 grid at 256 px per face. A second caster therefore
        // buys no resolution at all while costing another full six-slice shadow sweep.
        public const int MaxShadowCastingLights = 1;

        // Re-pick which emitters own the light slots once the viewer has moved this far, so
        // walking toward a distant torch hands it a slot before it comes into view.
        const float ViewerMoveReselectDistance = 4.0f;
        const float ReselectIntervalSeconds = 0.5f;

        // Eight-metre cells keep local heat queries independent of the 24 light
        // slots. One index serves both purposes, including while fluids move.
        const int CellShift = 3;
        const int CellSize = 1 << CellShift;
        static readonly Vector3 FlameOffset = new(.5f, 1.02f, .5f);
        readonly Dictionary<BlockPosition, HashSet<BlockPosition>> emitters = new();
        readonly Dictionary<BlockPosition, Light> lightsByPosition = new();
        readonly List<BlockPosition> selectionScratch = new(MaxRuntimePointLights);
        readonly float[] selectionDistances = new float[MaxRuntimePointLights];
        readonly HashSet<BlockPosition> selectedScratch = new();
        readonly List<BlockPosition> staleScratch = new();

        VoxelWorld world;
        VoxelEmitterIndex emitterIndex;
        VoxelWorldRenderer modelRenderer;
        bool ownsIndex;
        BlockRegistry blockRegistry;
        BlockiverseAudioCuePlayer audioCuePlayer;
        BlockiverseVfxCuePlayer vfxCuePlayer;
        Transform viewer;
        Vector3 lastSelectionViewerPosition;
        float nextReselectTime;
        bool bound;
        bool slotsDirty;
        // Suppressed during the initial full-world rebuild so loading a save does not chorus
        // dozens of ignite cues at once; only live placements crackle.
        bool igniteFeedbackEnabled;

        public int ActiveEmitterCount { get; private set; }
        public int ActiveLightCount => lightsByPosition.Count + (CarriedLight != null ? 1 : 0);
        int PlacedBudget => CarriedLight != null ? MaxRuntimePointLights - 1 : MaxRuntimePointLights;

        public static bool IsLightEmitter(BlockId block, BlockRegistry registry)
        {
            return registry != null && registry.TryGet(block, out BlockDefinition def) && def.EmissiveLight > 0;
        }

        // Shared with the mesh builder's line-of-sight bake (VoxelLightSampler.EmitterLightOffset)
        // so what the realtime light reaches and what the bake lets it reach always agree.
        public static Vector3 GetLightPosition(BlockPosition position)
        {
            return new Vector3(position.X, position.Y, position.Z) + VoxelLightSampler.EmitterLightOffset;
        }

        public static float GetLightRange(BlockId source) => LightSources.Get(source).Radius;

        // Invert the shader's soft shoulder once for each spectral tint. Match the
        // incremental linear luminance on a white card facing the source at 1 m.
        // Calibrate against clear noon direct sunlight, excluding the ambient probe.
        static readonly Dictionary<(int percent, int radius, Color tint), float> calibrated = new();
        public static float GetLightIntensity(BlockId source) =>
            CalibratedIntensity(LightSources.Get(source), LightColorForBlock(source));

        public static float CalibratedIntensity(LightSourceDefinition profile, Color tint)
        {
            if (profile.Level == 0) return 0;
            var key = (profile.Percent, profile.Radius, tint);
            if (calibrated.TryGetValue(key, out float cached)) return cached;
            var noon = LightingCycleEvaluator.DaySunColor.linear;
            float target = profile.Brightness * LightingCycleEvaluator.DaySunIntensity * Luma(noon);
            Color rgb = tint.linear;
            float edge = 1f - 1f / Mathf.Pow(profile.Radius, 4);
            float lo = 0, hi = 8;
            for (int n = 0; n < 16; ++n)
            {
                float mid = (lo + hi) * .5f;
                Color c = rgb * (mid * edge * edge);
                if (Luma(new Color(Compress(c.r), Compress(c.g), Compress(c.b))) < target)
                    lo = mid;
                else hi = mid;
            }
            return calibrated[key] = (lo + hi) * .5f;

            static float Luma(Color c) => c.r * .2126f + c.g * .7152f + c.b * .0722f;
            static float Compress(float x) => x / (1f + .5f * x);
        }

        public void Configure(VoxelWorld voxelWorld, BlockRegistry blockRegistry, Camera headCamera = null,
            VoxelEmitterIndex sharedEmitters = null)
        {
            if (voxelWorld == null)
                throw new ArgumentNullException(nameof(voxelWorld));
            if (blockRegistry == null)
                throw new ArgumentNullException(nameof(blockRegistry));
            UnbindWorld();
            world = voxelWorld;
            modelRenderer = GetComponent<VoxelWorldRenderer>();
            this.blockRegistry = blockRegistry;
            emitterIndex = sharedEmitters;
            ownsIndex = sharedEmitters == null;
            BindViewer(headCamera);
            if (isActiveAndEnabled)
                BindWorld();
        }

        void BindWorld()
        {
            if (bound)
                return;
            bound = true;
            world.BlockChanged += OnBlockChanged;
            slotsDirty = false;
            nextReselectTime = 0f;
            igniteFeedbackEnabled = false;
            RebuildAllLights();
            igniteFeedbackEnabled = true;
        }

        void OnEnable()
        {
            if (world != null)
                BindWorld();
        }

        public bool TryGetLight(BlockPosition position, out Light light)
        {
            return lightsByPosition.TryGetValue(position, out light);
        }

        public bool IsTrackingEmitter(BlockPosition position)
        {
            return emitters.TryGetValue(Cell(position), out var bucket) && bucket.Contains(position);
        }

        static BlockPosition Cell(BlockPosition p) =>
            new(p.X >> CellShift, p.Y >> CellShift, p.Z >> CellShift);

        static BlockPosition Cell(Vector3 p) =>
            new(Mathf.FloorToInt(p.x / CellSize), Mathf.FloorToInt(p.y / CellSize), Mathf.FloorToInt(p.z / CellSize));

        bool Track(BlockPosition p)
        {
            var key = Cell(p);
            if (!emitters.TryGetValue(key, out var bucket))
                emitters.Add(key, bucket = new HashSet<BlockPosition>());
            if (!bucket.Add(p))
                return false;
            ActiveEmitterCount++;
            return true;
        }

        void RebuildAllLights()
        {
            // The authority has already indexed the restored blocks and submerged wicks.
            // Only standalone presentations need to build the index themselves.
            if (ownsIndex) emitterIndex = new VoxelEmitterIndex(world, blockRegistry);
            emitterIndex.CollectAll(columnScratch);
            TrackCollected();
            FillLightSlots();
        }

        void TrackCollected()
        {
            foreach (var position in columnScratch) Track(position);
            columnScratch.Clear();
        }

        /// <summary>ADR 0013: indexes a frontier column's emitters when it loads. Its blocks and
        /// saved edits arrive without BlockChanged, so lamps and campfires restored out there would
        /// otherwise get no realtime light or fire audio. Slots refill at the next reselect.</summary>
        public void LoadColumn(int chunkX, int chunkZ)
        {
            if (world == null || !bound) return;
            UnloadColumn(chunkX, chunkZ);
            if (ownsIndex) emitterIndex.LoadColumn(chunkX, chunkZ);
            int x0 = chunkX * 16, z0 = chunkZ * 16;
            emitterIndex.CollectInRange(new BlockPosition(x0, 0, z0),
                new BlockPosition(x0 + 15, world.Bounds.Height - 1, z0 + 15), columnScratch);
            if (columnScratch.Count == 0) return;
            TrackCollected();
            slotsDirty = true;
        }

        /// <summary>Forgets a frontier column's emitters, and their lights, before it unloads.</summary>
        public void UnloadColumn(int chunkX, int chunkZ)
        {
            if (!bound) return;
            if (ownsIndex) emitterIndex.UnloadColumn(chunkX, chunkZ);
            if (emitters.Count == 0) return;
            int x0 = chunkX * 16, z0 = chunkZ * 16;
            columnScratch.Clear();
            // Each 16 m column aligns to whole 8 m cells, including at negative coordinates.
            for (int y = 0; y < world.Bounds.Height; y += CellSize)
            for (int z = z0; z < z0 + 16; z += CellSize)
            for (int x = x0; x < x0 + 16; x += CellSize)
                if (emitters.TryGetValue(Cell(new BlockPosition(x, y, z)), out var bucket))
                    columnScratch.AddRange(bucket);
            foreach (var p in columnScratch)
                RemoveLight(p);
            columnScratch.Clear();
        }

        readonly List<BlockPosition> columnScratch = new();

        void OnBlockChanged(BlockChange change)
        {
            if (ownsIndex) emitterIndex.ApplyChange(change);
            // Reposition active fittings if an adjacent face changes their support.
            // Only six potential neighbours, independent of the source radius.
            if (change.PreviousBlock != change.NewBlock && lightsByPosition.Count != 0)
            {
                foreach (var side in FittingOffsets)
                {
                    var p = change.Position + side;
                    if (lightsByPosition.TryGetValue(p, out var fixture) && world.Contains(p) &&
                        LightSources.IsFixture(world.GetBlock(p))) AssignLight(p, fixture);
                }
            }
            if (VoxelEmitterIndex.ChangesWickBelow(world, change, out BlockPosition wick))
            {
                if (FluidBlocks.IsFluid(change.NewBlock)) RemoveLight(wick);
                else AddLight(wick);
            }

            bool wasEmitter = IsLightEmitter(change.PreviousBlock, blockRegistry) &&
                VoxelEmitterIndex.Active(world, change.Position, change.PreviousBlock, change.PreviousState);
            bool isEmitter = IsLightEmitter(change.NewBlock, blockRegistry) &&
                VoxelEmitterIndex.Active(world, change.Position, change.NewBlock, change.NewState);
            if (wasEmitter && isEmitter)
            {
                // A source turning into flowing Emberflow still owns the same slot.
                if (lightsByPosition.TryGetValue(change.Position, out Light current))
                    AssignLight(change.Position, current);
                if (!IsFlame(change.PreviousBlock))
                    PlayIgniteFeedback(change.Position);
                return;
            }

            if (wasEmitter)
                RemoveLight(change.Position);
            if (isEmitter)
                AddLight(change.Position);
        }

        void AddLight(BlockPosition position)
        {
            if (!Track(position))
                return;

            // Deliberately O(budget), never O(all emitters): Emberflow is a live fluid that fires
            // BlockChanged every simulation tick, so a full distance re-sort here would rank
            // thousands of lava cells 20x a second.
            if (lightsByPosition.Count < PlacedBudget)
            {
                Light created = AssignLight(position);
                if (created != null)
                    RefreshShadowCasters();
            }
            else if (TryFindFarthestLight(ResolveViewerPosition(), out BlockPosition farthest, out float farthestDistance))
            {
                // A freshly placed emitter beats a more distant one for the last slot; one that is
                // farther than everything already lit waits for the throttled reselect.
                float candidateDistance = (GetLightPosition(position) - ResolveViewerPosition()).sqrMagnitude;
                if (candidateDistance < farthestDistance)
                {
                    if (AssignLight(position, TakeLight(farthest)) != null)
                        RefreshShadowCasters();
                }
            }

            PlayIgniteFeedback(position);
        }

        bool TryFindFarthestLight(Vector3 viewerPosition, out BlockPosition farthest, out float farthestDistance)
        {
            farthest = default;
            farthestDistance = -1f;

            foreach (BlockPosition position in lightsByPosition.Keys)
            {
                float distance = (GetLightPosition(position) - viewerPosition).sqrMagnitude;
                if (distance > farthestDistance)
                {
                    farthestDistance = distance;
                    farthest = position;
                }
            }

            return farthestDistance >= 0f;
        }

        void RefreshShadowCasters()
        {
            Vector3 viewerPosition = ResolveViewerPosition();
            // Pick a single winner even when several emitters are exactly equidistant.
            Light nearest = null;
            float bestDistance = float.PositiveInfinity;
            foreach (KeyValuePair<BlockPosition, Light> entry in lightsByPosition)
            {
                float distance = (GetLightPosition(entry.Key) - viewerPosition).sqrMagnitude;
                if (entry.Value != null && distance < bestDistance)
                {
                    nearest = entry.Value;
                    bestDistance = distance;
                }
            }

            foreach (Light light in lightsByPosition.Values)
            {
                LightShadows shadows = CarriedLight == null && light == nearest ? LightShadows.Hard : LightShadows.None;
                if (light != null && light.shadows != shadows)
                    light.shadows = shadows;
            }
        }

        // A flame can be in earshot even when nearby lamps or underground
        // fluid own every realtime light. Look up just the cells within reach.
        // Keep particles and heat queries rooted between the logs. Only
        // the acoustic ray needs to originate above their top surface.
        public static Vector3 CampfireSoundPosition(Vector3 flame) =>
            new Vector3(flame.x, Mathf.Floor(flame.y) + ChunkMeshBuilder.CampfireTop + .06f, flame.z);

        public void FindHeatSources(Vector3 listener, out Vector3? campfire, out Vector3? torch, out Vector3? molten,
            List<BlockPosition> smokeSources = null, FixtureFlames sprites = null)
        {
            campfire = torch = molten = null;
            smokeSources?.Clear();
            if (emitters.Count == 0 || !isActiveAndEnabled)
                return;

            float fireRange = BlockiverseAudioCuePlayer.MaxDistanceFor(BlockiverseAudioCue.CampfireLoop);
            float wickRange = BlockiverseAudioCuePlayer.MaxDistanceFor(BlockiverseAudioCue.TorchLoop);
            float lavaRange = BlockiverseAudioCuePlayer.MaxDistanceFor(BlockiverseAudioCue.MoltenShore);
            float campDistance = fireRange * fireRange;
            float torchDistance = wickRange * wickRange;
            float moltenDistance = lavaRange * lavaRange;
            float range = Mathf.Max(fireRange, Mathf.Max(wickRange, lavaRange));
            Vector3 radius = Vector3.one * (smokeSources == null ? range : Mathf.Max(range, 20f));
            BlockPosition min = Cell(listener - FlameOffset - radius);
            BlockPosition max = Cell(listener - FlameOffset + radius);
            for (int x = min.X; x <= max.X; x++)
            for (int y = min.Y; y <= max.Y; y++)
            for (int z = min.Z; z <= max.Z; z++)
            {
                if (!emitters.TryGetValue(new BlockPosition(x, y, z), out var bucket))
                    continue;

                foreach (var cell in bucket)
                {
                    Vector3 point = FlamePosition(cell);
                    BlockId block = world.GetBlock(cell);
                    float distance = (point - listener).sqrMagnitude;
                    bool fireplace = block == BlockRegistry.Fireplace;
                    if (block == BlockRegistry.Lantern && sprites != null && distance < 144f)
                        sprites.AddLantern(world, cell, listener);
                    bool camp = fireplace || block == BlockRegistry.Campfire;
                    if (camp && smokeSources != null && distance <= 400f &&
                        !(cell.Y + 1 < world.Bounds.Height &&
                          FluidBlocks.IsFluid(world.GetBlock(new BlockPosition(cell.X, cell.Y + 1, cell.Z)))))
                    {
                        // Retain the closest fires independently of the audible loop or shadow budget.
                        int at = smokeSources.Count;
                        while (at > 0 && (GetLightPosition(smokeSources[at - 1]) - listener).sqrMagnitude >
                            (GetLightPosition(cell) - listener).sqrMagnitude) at--;
                        if (at < HearthSmokeVolume.MaxSources)
                        {
                            if (smokeSources.Count == HearthSmokeVolume.MaxSources)
                                smokeSources.RemoveAt(smokeSources.Count - 1);
                            smokeSources.Insert(at, cell);
                        }
                    }
                    if (distance >= campDistance && distance >= torchDistance && distance >= moltenDistance)
                        continue;

                    bool liquid = block == BlockRegistry.Emberflow || (block == BlockRegistry.EmberflowFlow &&
                        (!world.HasFlowField || world.FlowLevel(cell) > 0));
                    if (!liquid && !IsFlame(block))
                        continue;
                    if (distance >= (liquid ? moltenDistance : camp ? campDistance : torchDistance) ||
                        Covered(cell, camp, fireplace))
                        continue;

                    if (liquid)
                        (molten, moltenDistance) = (point, distance);
                    else if (camp)
                        (campfire, campDistance) = (point, distance);
                    else
                        (torch, torchDistance) = (point, distance);
                }
            }
        }

        bool Covered(BlockPosition cell, bool camp, bool fireplace)
        {
            var top = new BlockPosition(cell.X, cell.Y + 1, cell.Z);
            if (!world.Contains(top))
                return false;
            BlockId cover = world.GetBlock(top);
            if (FluidBlocks.IsFluid(cover)) return true;
            // A fireplace opens to the side, and a flue above a campfire is hollow.
            if (fireplace || (camp && cover == BlockRegistry.Chimney)) return false;
            return blockRegistry.TryGet(cover, out var definition) && definition.HasGroundCollider;
        }

        static bool IsFlame(BlockId block) => block == BlockRegistry.Campfire || block == BlockRegistry.Fireplace ||
            block == BlockRegistry.Glowwick || block == BlockRegistry.SparkFlare;

        Vector3 FlamePosition(BlockPosition cell)
        {
            BlockId id = world.GetBlock(cell);
            float height = id == BlockRegistry.Fireplace ? .29f : id == BlockRegistry.Campfire ? .17f : id == BlockRegistry.Glowwick ? .77f :
                id == BlockRegistry.SparkFlare ? .82f : FlameOffset.y;
            if (id == BlockRegistry.Glowwick && modelRenderer != null && modelRenderer.GroveModels)
            {
                var support = ChunkMeshBuilder.LightSupport(world, blockRegistry, cell, id);
                height = ChunkMeshBuilder.LightBottom(BlockRegistry.Glowwick, support) + HeldItemGeometry.GroveTorchLength + .02f;
                const float offset = ChunkMeshBuilder.WallLightOffset;
                return new Vector3(cell.X + .5f + support.X * offset, cell.Y + height, cell.Z + .5f + support.Z * offset);
            }
            return new Vector3(cell.X + .5f, cell.Y + height, cell.Z + .5f);
        }

        void PlayIgniteFeedback(BlockPosition position)
        {
            if (!igniteFeedbackEnabled || !Application.isPlaying || !IsFlame(world.GetBlock(position)) ||
                !Blockiverse.Core.BlockiverseRuntimeState.AllowWorldInput)
                return;

            if (viewer == null)
                BindViewer(Camera.main);

            Vector3 lightPosition = FlamePosition(position);
            audioCuePlayer?.PlayCueAt(BlockiverseAudioCue.TorchIgnite, lightPosition);
            vfxCuePlayer?.PlayCue(BlockiverseVfxCue.TorchSpark, lightPosition);
        }

        void RemoveLight(BlockPosition position)
        {
            var key = Cell(position);
            if (!emitters.TryGetValue(key, out var bucket) || !bucket.Remove(position))
                return;
            ActiveEmitterCount--;
            if (bucket.Count == 0)
                emitters.Remove(key);

            if (!lightsByPosition.ContainsKey(position))
                return;
            DestroyLight(position);
            // Refilling the freed slot needs a scan over every emitter, so defer it to the
            // throttled reselect instead of paying it on each lava tick.
            slotsDirty = true;
        }

        void ClearLights()
        {
            ClearCarriers();
            DestroyLight(CarriedLight);
            CarriedLight = null;
            CarriedBlock = BlockRegistry.Air;
            foreach (Light light in lightsByPosition.Values)
                DestroyLight(light);

            lightsByPosition.Clear();
            emitters.Clear();
            ActiveEmitterCount = 0;
        }

        void Update()
        {
            if (world == null || blockRegistry == null)
                return;

            if (Time.time < nextReselectTime)
                return;

            nextReselectTime = Time.time + ReselectIntervalSeconds;

            Vector3 viewerPosition = ResolveViewerPosition();
            bool viewerMoved = (viewerPosition - lastSelectionViewerPosition).sqrMagnitude >=
                               ViewerMoveReselectDistance * ViewerMoveReselectDistance;

            // Re-ranking which emitters own slots only matters when the budget is oversubscribed
            // or a slot was freed.
            bool needsReselect = slotsDirty ||
                                 ActiveEmitterCount > PlacedBudget ||
                                 lightsByPosition.Count != ActiveEmitterCount;

            if (needsReselect && (slotsDirty || viewerMoved))
            {
                slotsDirty = false;
                FillLightSlots();
                return;
            }

            // Even when every emitter keeps its slot, walking across a lit room changes WHICH ones
            // are nearest, and only the nearest few are allowed to cast shadows.
            if (viewerMoved)
            {
                lastSelectionViewerPosition = viewerPosition;
                RefreshShadowCasters();
            }
        }

        void BindViewer(Camera camera)
        {
            viewer = camera != null ? camera.transform : null;
            waterView = camera != null ? camera.GetComponentInParent<BlockiverseWaterView>(true) : null;
            audioCuePlayer = camera != null ? camera.GetComponentInParent<BlockiverseAudioCuePlayer>(true) : null;
            vfxCuePlayer = camera != null ? camera.GetComponentInParent<BlockiverseVfxCuePlayer>(true) : null;
        }

        Vector3 ResolveViewerPosition()
        {
            if (viewer == null)
                BindViewer(Camera.main);

            // With no camera (EditMode fixtures, headless tests) fall back to the manager's own
            // position so selection stays deterministic instead of silently creating no lights.
            return viewer != null ? viewer.position : transform.position;
        }

        // Keep just the closest 24 candidates. A distant emitter costs one
        // comparison once the buffer fills. No world-sized sort or closure.
        void ConsiderLight(BlockPosition position, float distance)
        {
            int count = selectionScratch.Count;
            if (count == PlacedBudget && distance >= selectionDistances[count - 1])
                return;

            if (count < PlacedBudget)
                selectionScratch.Add(position);
            int slot = selectionScratch.Count - 1;
            while (slot > 0 && selectionDistances[slot - 1] > distance)
            {
                selectionScratch[slot] = selectionScratch[slot - 1];
                selectionDistances[slot] = selectionDistances[slot - 1];
                slot--;
            }
            selectionScratch[slot] = position;
            selectionDistances[slot] = distance;
        }

        void FillLightSlots()
        {
            if (world == null || blockRegistry == null)
                return;

            using var scope = ReselectMarker.Auto();
            Vector3 viewerPosition = ResolveViewerPosition();
            lastSelectionViewerPosition = viewerPosition;

            selectionScratch.Clear();
            foreach (var bucket in emitters.Values)
                foreach (var position in bucket)
                    ConsiderLight(position, (GetLightPosition(position) - viewerPosition).sqrMagnitude);

            // Reassign lights that lose their slot in this pass. Crossing a dense
            // cave never needs more than the budget, even before end-of-frame Destroy.
            staleScratch.Clear();
            selectedScratch.Clear();
            foreach (BlockPosition position in selectionScratch)
                selectedScratch.Add(position);
            foreach (BlockPosition position in lightsByPosition.Keys)
                if (!selectedScratch.Contains(position))
                    staleScratch.Add(position);

            int available = staleScratch.Count;
            foreach (BlockPosition position in selectionScratch)
            {
                if (!lightsByPosition.ContainsKey(position))
                    AssignLight(position, available > 0 ? TakeLight(staleScratch[--available]) : null);
            }

            while (available > 0)
                DestroyLight(staleScratch[--available]);

            RefreshShadowCasters();
        }

        Light AssignLight(BlockPosition position, Light light = null)
        {
            if (!blockRegistry.TryGet(world.GetBlock(position), out BlockDefinition definition) ||
                definition.EmissiveLight <= 0)
            {
                DestroyLight(light);
                return null;
            }

            if (light == null)
            {
                var lightObject = new GameObject("Glowwick Light");
                lightObject.transform.SetParent(transform, worldPositionStays: false);
                light = lightObject.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                // PunctualOcclusion is the sole occluder for these shadows.
                light.shadowStrength = 1f;
                // Emitters sit inside their own voxel. Bias beyond the block face.
                light.shadowNearPlane = .6f;
                light.renderMode = LightRenderMode.ForcePixel;
            }

            light.transform.position = new Vector3(position.X, position.Y, position.Z) +
                VoxelLightSampler.EmitterOffset(world, blockRegistry, position, definition.Id);
            light.shadowNearPlane = LightSources.IsFixture(definition.Id) ? .09f : .6f;
            var profile = LightSources.Get(definition.Id);
            light.color = LightColorForBlock(definition.Id);
            light.range = profile.Radius;
            light.intensity = CalibratedIntensity(profile, light.color);

            lightsByPosition[position] = light;
            return light;
        }

        Light TakeLight(BlockPosition position)
        {
            lightsByPosition.Remove(position, out Light light);
            return light;
        }

        void DestroyLight(BlockPosition position) => DestroyLight(TakeLight(position));

        static void DestroyLight(Light light)
        {
            if (light == null)
                return;

            // Runtime destruction is deferred until the end of the frame.
            light.enabled = false;
            GameObject lightObject = light.gameObject;
            if (Application.isPlaying)
                Destroy(lightObject);
            else
                DestroyImmediate(lightObject);
        }

        public static Color LightColorForBlock(BlockId block)
        {
            if (block == BlockRegistry.EverlightLantern) return new Color(.78f, .98f, 1f);
            if (block == BlockRegistry.LumenLamp)
                return new Color(0.74f, 0.94f, 1.0f);
            if (block == BlockRegistry.SparkFlare)
                return new Color(1.0f, 0.72f, 0.28f);
            if (block == BlockRegistry.Campfire || block == BlockRegistry.Fireplace || block == BlockRegistry.Emberflow || block == BlockRegistry.EmberflowFlow)
                return new Color(1.0f, 0.45f, 0.18f);
            if (block == BlockRegistry.LumenQuartzCluster)
                return new Color(0.54f, 0.93f, 1.0f);
            if (block == BlockRegistry.StaropalGeode)
                return new Color(0.88f, 0.68f, 1.0f);

            return new Color(1.0f, 0.78f, 0.36f);
        }

        void OnDisable() => UnbindWorld();

        void OnDestroy() => UnbindWorld();

        void UnbindWorld()
        {
            if (!bound)
                return;
            bound = false;
            igniteFeedbackEnabled = false;
            world.BlockChanged -= OnBlockChanged;
            ClearLights();
        }
    }
}
