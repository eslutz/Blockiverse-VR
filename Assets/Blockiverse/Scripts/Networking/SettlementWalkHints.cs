using System;
using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

namespace Blockiverse.Networking
{
    public sealed partial class MultiplayerSurvivalSync
    {
        SettlementWalkHints walkHints;

#if UNITY_EDITOR || !UNITY_SERVER
        bool trialRequested;

        [ContextMenu("NPCs/Toggle camp and inn navigation trial")]
        void ToggleNavigationTrial() => EnableNavigationTrial(!trialRequested);

        public void EnableNavigationTrial(bool enable)
        {
            if (!Application.isPlaying || !Debug.isDebugBuild) return;
            trialRequested = enable;
            if (enable) StartWalkHints();
            else StopWalkHints();
        }
#endif

        void StartWalkHints()
        {
#if UNITY_EDITOR || !UNITY_SERVER
            if (!trialRequested || !isActiveAndEnabled || walkHints != null || IsActiveClientOnly() ||
                population == null || worldManager == null || worldManager.World != populationWorld || worldManager.Sites == null ||
                worldManager.GameMode != WorldGameMode.Survival) return;
            var manager = ResolveNetworkManagerOrNull();
            if (manager != null && manager.IsListening && !manager.IsHost) return;
            var sites = worldManager.Sites;
            walkHints = new SettlementWalkHints(populationWorld, worldManager.Registry,
                sites.TryFind(WorldSites.Shelter, out var camp) ? camp : null,
                sites.TryFind(WorldSites.Inn, out var inn) ? inn : null);
            population.WalkHints = walkHints;
#endif
        }

        void StopWalkHints()
        {
            if (walkHints == null) return;
            if (population != null) population.WalkHints = null;
            walkHints.Dispose();
            walkHints = null;
        }
    }

    // Host-only experiment. Build two small flat surfaces from runs of walkable
    // voxels instead of scanning GameObjects or rebaking chunks as the terrain changes.
    public sealed class SettlementWalkHints : INpcWalkHints, IDisposable
    {
        const int Radius = 7;
        readonly VoxelWorld world;
        readonly Patch camp, inn;
        readonly NavMeshPath path = new();
        readonly Vector3[] corners = new Vector3[24];
        long lastTick = -1;
        int queries;

        public SettlementWalkHints(VoxelWorld world, BlockRegistry registry, BlockPosition? camp, BlockPosition? inn)
        {
            this.world = world;
            var nav = new NpcNavigation(world, registry);
            if (camp.HasValue) this.camp = new Patch(nav, camp.Value);
            if (inn.HasValue) this.inn = new Patch(nav, inn.Value);
            world.BlockChanged += Changed;
        }

        public void Dispose()
        {
            world.BlockChanged -= Changed;
            camp?.Remove();
            inn?.Remove();
        }

        void Changed(BlockChange change)
        {
            camp?.Invalidate(change.Position);
            inn?.Invalidate(change.Position);
        }

        static Vector3 Centre(BlockPosition p) => new(p.X + .5f, p.Y, p.Z + .5f);

        public bool TryStep(long tick, BlockPosition from, BlockPosition goal, out BlockPosition step)
        {
            step = default;
            if (from == goal || !(camp?.Contains(from, goal) == true || inn?.Contains(from, goal) == true))
                return false;
            if (tick != lastTick) { lastTick = tick; queries = 0; }
            if (queries >= 2) return false;
            queries++;
            const int walkable = 1;
            if (!NavMesh.SamplePosition(Centre(from), out var start, .3f, walkable) ||
                !NavMesh.SamplePosition(Centre(goal), out var end, .3f, walkable) ||
                !NavMesh.CalculatePath(start.position, end.position, walkable, path) ||
                path.status != NavMeshPathStatus.PathComplete) return false;
            int count = path.GetCornersNonAlloc(corners);
            if (count < 2 || count >= corners.Length) return false;
            Vector3 direction = corners[1] - start.position;
            if (Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.z)) < .05f) return false;
            step = Mathf.Abs(direction.x) > Mathf.Abs(direction.z)
                ? NpcNavigation.Offset(from, Math.Sign(direction.x), 0, 0)
                : NpcNavigation.Offset(from, 0, 0, Math.Sign(direction.z));
            return true;
        }

        sealed class Patch
        {
            readonly BlockPosition centre;
            NavMeshSurface surface;
            NavMeshData data;

            public Patch(NpcNavigation nav, BlockPosition centre)
            {
                this.centre = centre;
                var sources = new List<NavMeshBuildSource>();
                for (int z = centre.Z - Radius; z <= centre.Z + Radius; z++)
                {
                    int start = centre.X - Radius;
                    for (int x = start; x <= centre.X + Radius + 1; x++)
                    {
                        if (x <= centre.X + Radius && nav.Walkable(new BlockPosition(x, centre.Y, z))) continue;
                        if (x > start)
                        {
                            var middle = new Vector3((start + x) * .5f, centre.Y - .5f, z + .5f);
                            sources.Add(new NavMeshBuildSource
                            {
                                shape = NavMeshBuildSourceShape.Box,
                                size = new Vector3(x - start, 1, 1),
                                transform = Matrix4x4.Translate(middle)
                            });
                        }
                        start = x + 1;
                    }
                }
                if (sources.Count == 0 || NavMesh.GetSettingsCount() == 0) return;
                var root = new GameObject("Settlement walk trial") { hideFlags = HideFlags.HideAndDontSave };
                surface = root.AddComponent<NavMeshSurface>();
                surface.agentTypeID = NavMesh.GetSettingsByIndex(0).agentTypeID;
                var settings = surface.GetBuildSettings();
                settings.agentRadius = .24f;
                settings.overrideVoxelSize = true;
                settings.voxelSize = .1f;
                int width = 2 * Radius + 1;
                var bounds = new Bounds(Centre(centre), new Vector3(width, 4, width));
                data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
                if (data == null)
                {
                    Remove();
                    return;
                }
                surface.navMeshData = data;
                surface.AddData();
            }

            bool Inside(BlockPosition p) =>
                Math.Abs(p.X - centre.X) <= Radius && Math.Abs(p.Z - centre.Z) <= Radius;

            public bool Contains(BlockPosition start, BlockPosition end) =>
                surface != null && start.Y == centre.Y && end.Y == centre.Y && Inside(start) && Inside(end);

            // An edit to the floor, feet or head invalidates this patch for the
            // session. Never rebake synchronously inside a block-change callback.
            public void Invalidate(BlockPosition p)
            {
                if (surface != null && Math.Abs(p.Y - centre.Y) <= 1 && Inside(p)) Remove();
            }

            public void Remove()
            {
                if (surface != null)
                {
                    surface.RemoveData();
                    surface.navMeshData = null;
                    Release(surface.gameObject);
                    surface = null;
                }
                if (data != null) Release(data);
                data = null;
            }

            static void Release(Object obj)
            {
                if (Application.isPlaying) Object.Destroy(obj);
                else Object.DestroyImmediate(obj);
            }
        }
    }
}
