#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
using System;
using System.Collections;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.UI
{
    // Conditions the standard route leaves out: night, weather, turning, digging, water and an open
    // panel. The standard route holds noon and mostly clear weather, so it stays comparable between builds.
    public sealed partial class BlockiverseReviewRoute
    {
        const float Midnight = .75f, Walk = 1.8f;
        // Shorter only in the desktop test, which has no headset and so sets bench as well.
        int scenarioSeconds = 45;
        bool bench;
        public static readonly string[] Scenarios =
        {
            "day-camp", "night-camp", "night-walk", "rain-camp", "storm-new-terrain", "blizzard-camp",
            "turn-heavy-view", "digging", "underwater", "pack-open"
        };

        bool scenarios;
        bool comparison;
        bool integrated;
        int? measuredFeet;
        WeatherState? weather;      // held against the world's own changes
        float turnRate;             // degrees a second
        int depth;                  // eye below the water surface, in blocks. 0 stands on the ground
        bool panel;                 // a non-pausing panel may own the hands
        bool keepAlive;             // the synthetic viewer ignores danger, so keep it from dying
        Action<float> perform;      // once a frame, with the elapsed seconds
        double tendAt;
        SurvivalVitalsRuntime vitals;

        void Tend()
        {
            if (Time.realtimeSinceStartupAsDouble < tendAt) return;
            tendAt = Time.realtimeSinceStartupAsDouble + 1;
            if (weather is { } state && world.GetWeatherSyncState().State != state) world.SetWeather(state);
            if (!keepAlive) return;
            if (vitals == null) vitals = FindAnyObjectByType<SurvivalVitalsRuntime>();
            if (vitals != null && !vitals.HealthView.IsDead) vitals.ResetVitalsToFull();
        }

        // Fixed resolution, same clock and direction in each pair. Reverse
        // the order on the coast to expose warm-up and thermal effects.
        IEnumerator CompareShadows(Vector2 camp)
        {
            keepAlive = true;
            sun = Noon;
            weather = WeatherState.Clear;
            tendAt = 0;
            var lighting = FindAnyObjectByType<BlockiverseLightingCycleController>();
            if (lighting == null) throw new InvalidOperationException("Missing sun controller.");
            var original = lighting.ReviewShadowStyle;
            int width = world.World.Bounds.Width;
            var shore = Vector2.zero;
            float best = float.PositiveInfinity;
            for (int z = 16; z < width - 20; z++)
            for (int x = 16; x < width - 16; x++)
            {
                var point = new Vector2(x, z);
                float distance = (point - camp).sqrMagnitude;
                int y = world.Sites.SurfaceY(x, z);
                if (distance >= best || y <= WorldConstants.SeaLevel || y > WorldConstants.SeaLevel + 3 ||
                    world.Sites.SurfaceY(x, z + 4) >= WorldConstants.SeaLevel) continue;
                best = distance;
                shore = point;
            }
            if (shore == Vector2.zero) throw new InvalidOperationException("No open shoreline.");
            try
            {
                foreach (var (name, at, style) in new[] {
                    ("camp-hard", camp, LightShadows.Hard), ("camp-soft", camp, LightShadows.Soft),
                    ("shore-soft", shore, LightShadows.Soft), ("shore-hard", shore, LightShadows.Hard) })
                {
                    lighting.ReviewShadowStyle = style;
                    var ready = Settle(at, at);
                    while (ready.MoveNext()) yield return null;
                    if (lighting.SunLight == null || lighting.SunLight.shadows != style)
                        throw new InvalidOperationException("Inactive shadow mode: " + name);
                    var leg = Measure(name, at, at, bench ? 2 : 12);
                    while (leg.MoveNext()) yield return null;
                }
            }
            finally { lighting.ReviewShadowStyle = original; }
        }

        // Resolve geometry in the current seed. These are camera paths, not
        // physics tests. The lodge aisle passes the indoor fire and both doors.
        IEnumerator VisitSettlement()
        {
            if (!world.Sites.TryFind(WorldSites.Shelter, out var lodge))
                throw new InvalidOperationException("No camp for integrated run.");
            var centre = new Vector2(lodge.X, lodge.Z);
            float nearest = float.PositiveInfinity;
            var shore = Vector2.zero;
            var facing = Vector2.up;
            foreach (var trail in world.Sites.Trails)
            for (int i = 1; i < trail.Length; i++)
            {
                var p = trail[i];
                if (p.Y != WorldConstants.SeaLevel ||
                    world.World.GetBlock(new BlockPosition(p.X, p.Y - 1, p.Z)) != BlockRegistry.WorkPlank) continue;
                var point = new Vector2(p.X, p.Z);
                float distance = (point - centre).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                shore = point;
                facing = (new Vector2(trail[i - 1].X, trail[i - 1].Z) - point).normalized;
            }
            if (shore == Vector2.zero) throw new InvalidOperationException("No generated water-level walkway.");
            try
            {
                foreach (var (name, from, to, feet) in new[] {
                    ("lodge", centre - 5 * Vector2.up, centre + 6 * Vector2.up, lodge.Y),
                    ("shoreline", shore, shore + facing * .01f, WorldConstants.SeaLevel) })
                {
                    measuredFeet = feet;
                    turnRate = name == "shoreline" ? 12 : 0;
                    var ready = Settle(from, to);
                    while (ready.MoveNext()) yield return null;
                    var leg = Measure(name, from, to, bench ? 3 : 30);
                    while (leg.MoveNext()) yield return null;
                }
            }
            finally { measuredFeet = null; turnRate = 0; }
        }

        IEnumerator RunScenarios(Vector2 camp, Vector2 uphill, Vector2 bank, Vector2 meadow)
        {
            keepAlive = true;
            float walked = Walk * scenarioSeconds;
            var climb = camp + (uphill - camp).normalized * walked;
            // The far return is slowest about 40 percent of the way back, looking at the start area.
            var heavy = Vector2.Lerp(meadow, bank, .4f);
            var fresh = new Vector2(bank.x, 60);
            var presentation = world.GetComponent<BlockiverseWorldPresentation>();
            var menu = FindAnyObjectByType<BlockiverseMenuController>();
            foreach (string name in Scenarios)
            {
                sun = name.StartsWith("night") ? Midnight : Noon;
                weather = name switch
                {
                    "rain-camp" => WeatherState.HeavyRain,
                    "storm-new-terrain" => WeatherState.Thunderstorm,
                    "blizzard-camp" => WeatherState.Blizzard,
                    _ => WeatherState.Clear
                };
                tendAt = 0;
                if (integrated && name == "pack-open")
                {
                    var extraLegs = VisitSettlement();
                    while (extraLegs.MoveNext()) yield return null;
                }
                Vector2 from = camp, to = camp;
                if (name == "night-walk") to = climb;
                if (name == "storm-new-terrain") (from, to) = (fresh, fresh + Vector2.right * walked);
                if (name == "turn-heavy-view") (from, to) = (heavy, heavy + (bank - heavy).normalized * .01f);
                if (name == "underwater")
                {
                    if (!Deep(world.Sites, world.World.Bounds.Width, out from))
                    {
                        Debug.Log("[ReviewRoute] no deep water, underwater left out");
                        report.skipped = name;
                        continue;
                    }
                    to = from + Vector2.up * 16;
                    depth = 2;
                }
                if (name == "turn-heavy-view") turnRate = 45;
                DigSample dug = null;
                if (name == "digging")
                {
                    dug = new(world.World);
                    digStep = -1;
                    perform = elapsed => Dig(camp, elapsed, dug, presentation);
                }
                try
                {
                    if (report.traceGraphics && name is ("digging" or "underwater"))
                    {
                        graphicsTrace = new GraphicsTrace();
                        graphicsTrace.Start(name);
                    }
                    // New terrain is part of that measurement. Everything else starts with the view complete.
                    if (name != "storm-new-terrain")
                    {
                        var ready = Settle(from, to);
                        while (ready.MoveNext()) yield return null;
                    }
                    // Turning the viewer closes a panel, so open it last.
                    if (name == "pack-open")
                    {
                        panel = true;
                        menu.DispatchAction(MenuActions.MenuPack);
                        if (BlockiverseRuntimeState.AllowWorldInput) throw new InvalidOperationException("The pack did not open.");
                    }
                    int duration = scenarioSeconds;
#if UNITY_EDITOR
                    // Preserve the original speed, positions and event times in the
                    // profiled windows. Keep unrelated legs at their normal bench length.
                    if (bench && report.profileStages)
                        duration = name switch
                        {
                            "night-walk" or "storm-new-terrain" => scenarioSeconds,
                            "underwater" or "pack-open" => Math.Min(24, scenarioSeconds),
                            _ => Math.Min(3, scenarioSeconds)
                        };
                    to = Vector2.Lerp(from, to, duration / (float)scenarioSeconds);
#endif
                    graphicsTrace?.Snapshot(name, true);
                    var segment = Measure(name, from, to, duration);
                    while (segment.MoveNext()) yield return null;
                    graphicsTrace?.Write(receiptPath, report.run, name);
                    if (panel && BlockiverseRuntimeState.AllowWorldInput) throw new InvalidOperationException("The pack closed.");
                }
                finally
                {
                    graphicsTrace?.Dispose();
                    graphicsTrace = null;
                    turnRate = depth = 0;
                    panel = false;
                    perform = null;
                    if (dug != null)
                    {
                        dug.Restore();
                        presentation.RebuildDirty();
                    }
                }
            }
        }

        // Capture once, before the first cut. Both the repeated backfill and
        // final cleanup must expose the original state to mesh callbacks.
        public sealed class DigSample
        {
            readonly VoxelWorld world;
            readonly List<(BlockPosition at, BlockId block, int state)> cells = new(9);

            public DigSample(VoxelWorld world) => this.world = world;

            public void Apply(BlockPosition at, bool backfill)
            {
                int index = 0;
                while (index < cells.Count && cells[index].at != at) index++;
                if (index == cells.Count) cells.Add((at, world.GetBlock(at), world.GetBlockState(at)));
                var original = cells[index];
                if (backfill) world.SetBlock(at, original.block, true, original.state);
                else world.SetBlock(at, BlockRegistry.Air);
            }

            public void Restore()
            {
                foreach (var (at, block, state) in cells) world.SetBlock(at, block, true, state);
            }
        }

        // One block out or back in every quarter second in front of the viewer, three deep, like steady mining.
        void Dig(Vector2 stand, float elapsed, DigSample dug, BlockiverseWorldPresentation presentation)
        {
            const int cells = 9;
            int step = (int)(elapsed * 4);
            if (step == digStep) return;
            digStep = step;
            int cell = step % cells, x = Mathf.RoundToInt(stand.x) - 1 + cell % 3, z = Mathf.RoundToInt(stand.y) + 2;
            var at = new BlockPosition(x, world.Sites.SurfaceY(x, z) - cell / 3, z);
            dug.Apply(at, step / cells % 2 != 0);
            presentation.RebuildDirty();
        }
        int digStep;

        IEnumerator Settle(Vector2 from, Vector2 to)
        {
            Save("settling");
            Vector2 direction = from == to ? Vector2.up : (to - from).normalized;
            origin.MatchOriginUpCameraForward(Vector3.up, new Vector3(direction.x, 0, direction.y));
            world.WorldTimeClock.SetNormalizedTime(sun);
            double began = Time.realtimeSinceStartupAsDouble, elapsed;
            do
            {
                elapsed = Time.realtimeSinceStartupAsDouble - began;
                Tend();
                if (Blocked() is { } reason) throw new InvalidOperationException("Settling interrupted: " + reason);
                Position(from);
                yield return null;
            } while (elapsed < (bench ? 1 : 5) || elapsed < 25 && (world.Frontier.Busy ||
                voxels.PendingVisualRebuildCount + voxels.PendingColliderRebuildCount > 0));
        }

        // A straight 16 block swim over a bed at least five blocks down, nearest the middle of the start area.
        public static bool Deep(WorldSites sites, int width, out Vector2 from)
        {
            from = default;
            int best = int.MaxValue, middle = width / 2;
            for (int x = 16; x < width - 16; x += 4)
            for (int z = 16; z < width - 32; z += 4)
            {
                int away = (x - middle) * (x - middle) + (z - middle) * (z - middle);
                if (away >= best) continue;
                bool deep = true;
                for (int d = 0; d <= 16 && deep; d += 2) deep = sites.SurfaceY(x, z + d) <= WorldConstants.SeaLevel - 5;
                if (!deep) continue;
                best = away;
                from = new Vector2(x, z);
            }
            return best != int.MaxValue;
        }
    }
}
#endif
