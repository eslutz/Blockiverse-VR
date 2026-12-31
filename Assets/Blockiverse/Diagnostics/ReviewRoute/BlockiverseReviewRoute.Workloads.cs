#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
using System;
using System.Collections;
using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.UI
{
    public sealed partial class BlockiverseReviewRoute
    {
        // Separate receipt type keeps even the JSON schema of the established
        // twelve-leg comparison unchanged. The existing per-frame recorder
        // already captures physics, renderer and local navigation counters.
        [Serializable]
        sealed class WorkloadReceipt : Receipt
        {
            public int vegetationCells, dropWaves, awakeDropFrames, peakAwakeDrops;
            public int navigationSamples, decisions, searches, nodes, deferred, blocked, failed;
        }

        void SelectWorkloads() => report = new WorkloadReceipt { profileStages = true };

        // Sample real generated foliage rather than changing any terrain.
        // Count crossed plant cells in the 15 x 16 patch in front of the viewer.
        int PlantCells(int x, int z)
        {
            int n = 0;
            for (int dz = 1; dz <= 16; dz++)
            for (int dx = -7; dx <= 7; dx++)
            {
                int y = world.Sites.SurfaceY(x + dx, z + dz) + 1;
                if (y <= WorldConstants.SeaLevel) continue;
                var at = new BlockPosition(x + dx, y, z + dz);
                if (!world.World.Contains(at)) continue;
                var id = world.World.GetBlock(at);
                if (id != BlockRegistry.Air && !BlockPlacement.IsGroundFind(id) &&
                    world.Registry.Get(id).RenderShape == BlockRenderShape.Cross) ++n;
            }
            return n;
        }

        bool OpenLane(int x, int z)
        {
            int previous = world.Sites.SurfaceY(x, z);
            for (int i = 0; i <= 10; ++i)
            {
                int y = world.Sites.SurfaceY(x, z + i);
                if (y <= WorldConstants.SeaLevel || Math.Abs(y - previous) > 1) return false;
                for (int h = 1; h <= 2; h++)
                {
                    var cell = new BlockPosition(x, y + h, z + i);
                    if (!world.World.Contains(cell)) return false;
                    var id = world.World.GetBlock(cell);
                    if (id != BlockRegistry.Air && !world.Registry.Get(id).IsPassable) return false;
                }
                previous = y;
            }
            return true;
        }

        // Two resting points per cell. Feed the same pooled presenter and
        // physics scene as a real drop without adding inventory, saves or
        // pickup candidates. Replace only the second row of bodies per wave.
        const int PileCount = 12;
        bool PileLocations(int x, int z, Vector3[] positions)
        {
            int count = 0;
            var eyeFloor = world.Sites.SurfaceY(x, z);
            for (int dz = 3; dz <= 6; ++dz)
            for (int dx = -2; dx <= 2; ++dx)
            {
                int y = world.Sites.SurfaceY(x + dx, z + dz);
                var floor = new BlockPosition(x + dx, y, z + dz);
                var above = new BlockPosition(x + dx, y + 1, z + dz);
                if (Math.Abs(y - eyeFloor) > 1 || y <= WorldConstants.SeaLevel ||
                    !world.Registry.Get(world.World.GetBlock(floor)).HasGroundCollider ||
                    world.World.GetBlock(above) != BlockRegistry.Air) continue;
                positions[count++] = new Vector3(x + dx + .5f, y + 1 + GroundItemStore.CenterHeight, z + dz + .5f);
                if (count == positions.Length) return true;
            }
            return false;
        }

        IEnumerator RunWorkloads(Vector2 camp, WorkloadReceipt result)
        {
            const int duration = 20;
            int seconds = bench ? 4 : duration;
            keepAlive = true;
            sun = Noon;
            weather = WeatherState.Clear;
            tendAt = 0;
            var sync = world.SurvivalSession;
            var drops = origin.GetComponent<IReviewGroundItemPresentation>();
            var icons = origin.GetComponent<BlockiverseItemIconLibrary>();
            if (sync == null || drops == null || icons == null || !icons.GroveModels)
                throw new InvalidOperationException("Workloads require Grove, the live drop presenter and the host population.");
            var points = new Vector3[PileCount];
            Vector2 grove = default, landing = default;
            // Bound setup work per frame and keep checking tracking throughout.
            for (int z = 64; z <= 304; z += 12)
            {
                if (Blocked() is { } reason) throw new InvalidOperationException("Patch search interrupted: " + reason);
                for (int x = 64; x <= 320; x += 12)
                {
                    if (!OpenLane(x, z)) continue;
                    int count = PlantCells(x, z);
                    if (count > result.vegetationCells)
                    {
                        grove = new Vector2(x, z);
                        result.vegetationCells = count;
                    }
                    if (landing == default && PileLocations(x, z, points)) landing = new Vector2(x, z);
                }
                yield return null;
            }
            if (result.vegetationCells < 24 || landing == default)
                throw new InvalidOperationException("No dense planting or clear landing area for drop physics.");

            var far = grove + 10 * Vector2.up;
            var settling = Settle(grove, far);
            while (settling.MoveNext()) yield return null;
            var segment = Measure("dense-vegetation", grove, far, seconds);
            while (segment.MoveNext()) yield return null;

            settling = Settle(landing, landing);
            while (settling.MoveNext()) yield return null;
            var items = new List<GroundItemView>(2 * PileCount);
            long id = 0;
            for (int i = 0; i < PileCount; ++i)
                items.Add(new GroundItemView(++id, ItemId.Graystone.Value, points[i] - .16f * Vector3.right));
            try
            {
                drops.Hide();
                drops.ReviewDrops = items;
                float next = 0;
                perform = elapsed =>
                {
                    int awake = drops.AwakeDropBodies;
                    if (awake > 0) ++result.awakeDropFrames;
                    result.peakAwakeDrops = Math.Max(awake, result.peakAwakeDrops);
                    if (elapsed < next) return;
                    next = elapsed + .87f;
                    ++result.dropWaves;
                    if (items.Count > PileCount) items.RemoveRange(PileCount, PileCount);
                    for (int i = 0; i < PileCount; ++i)
                        items.Add(new GroundItemView(++id, ItemId.WorkPlank.Value, points[i] + .16f * Vector3.right));
                };
                segment = Measure("active-drops", landing, landing, seconds);
                while (segment.MoveNext()) yield return null;
            }
            finally
            {
                perform = null;
                drops.ReviewDrops = null;
                drops.Hide();
            }
            if (result.peakAwakeDrops < 6 || result.awakeDropFrames == 0)
                throw new InvalidOperationException("Drop presenter did not simulate the pile.");

            // Time real AI work. Poll the authoritative decision once per new
            // simulation tick, including when Unity's profiler counters are off.
            var end = camp + Vector2.up * 10;
            settling = Settle(camp, end);
            while (settling.MoveNext()) yield return null;
            long seen = sync.ActorSample;
            try
            {
                perform = _ =>
                {
                    if (seen == sync.ActorSample) return;
                    seen = sync.ActorSample;
                    var sample = sync.ReviewDecision;
                    result.navigationSamples++;
                    result.decisions += sample.Decisions;
                    result.searches += sample.LocalSearches;
                    result.nodes += sample.LocalNodes;
                    result.deferred += sample.DeferredPaths;
                    result.blocked += sample.BlockedPaths;
                    result.failed += sample.FailedPaths;
                };
                segment = Measure("npc-navigation", camp, end, bench ? 12 : duration);
                while (segment.MoveNext()) yield return null;
            }
            finally { perform = null; }
            if (result.decisions == 0 || result.searches == 0 || result.nodes == 0)
                throw new InvalidOperationException("The settlement did not exercise NPC navigation.");
        }
    }
}
#endif
