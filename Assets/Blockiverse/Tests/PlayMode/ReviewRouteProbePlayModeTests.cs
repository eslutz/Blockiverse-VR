#if UNITY_EDITOR
using System.Collections;
using Blockiverse.WorldGen;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.UI;
using Blockiverse.Voxel;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR;

namespace Blockiverse.Tests.PlayMode
{
    // A probe that quietly does nothing, or leaves its last look behind, wastes a headset session.
    public sealed class ReviewRouteProbePlayModeTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
        static readonly Regex Line = new(@"map (?<look>\S+) terrain renderers (?<n>\d+) draws (?<draws>\d+) triangles (?<tris>\d+) .*eye target (?<eye>.*)$");

        // Six 30-second legs already fill Unity's default timeout before either world loads.
        [UnityTest, Timeout(420000)]
        public IEnumerator DryPairUsesTheSameUnbrokenRoute()
        {
            Vector2? start = null;
            foreach (string pace in new[] { "dry-walk", "dry-sprint" })
            {
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                var route = new GameObject(pace).AddComponent<BlockiverseReviewRoute>();
                void Set(string key, object value) => typeof(BlockiverseReviewRoute).GetField(key, Private).SetValue(route, value);
                object Get(object obj, string key) => obj.GetType().GetField(key, Private | BindingFlags.Public).GetValue(obj);
                Set("bench", true);
                Set("pace", pace);
                Set("receiptPath", System.IO.Path.Combine(Application.temporaryCachePath, pace + ".json"));
                try
                {
                    var report = Get(route, "report");
                    float deadline = Time.realtimeSinceStartup + 300;
                    while (Time.realtimeSinceStartup < deadline && (string)Get(report, "status") != "complete")
                    {
                        // The uncapped Editor can exhaust the device recorder in seconds.
                        // Pace only this functional test. Its timings are never benchmarks.
                        if (Get(route, "active") != null) System.Threading.Thread.Sleep(10);
                        yield return null;
                    }
                    Assert.That(Get(report, "status"), Is.EqualTo("complete"));
                    Assert.That(Get(report, "seed"), Is.EqualTo(6401));
                    var legs = (IList)Get(report, "legs");
                    Assert.That(legs.Count, Is.EqualTo(3));
                    var from = (Vector2)Get(legs[0], "from");
                    start ??= from;
                    Assert.That(from, Is.EqualTo(start.Value));
                    float speed = pace == "dry-walk" ? 1.8f : BlockiverseComfortSettings.RunSpeed(1.8f);
                    var to = from + Vector2.right * (30 * speed);
                    TestContext.WriteLine($"{pace} {from} to {to}");
                    var world = (CreativeWorldManager)Get(route, "world");
                    var terrain = new FrontierGenerator(6401, world.World.Bounds.Height);
                    int last = Mathf.CeilToInt(from.x + 30 * BlockiverseComfortSettings.RunSpeed(1.8f));
                    for (int x = (int)from.x; x <= last; x++)
                    {
                        int z = (int)from.y;
                        int floor = x < world.World.Bounds.Width ? world.Sites.SurfaceY(x, z) : terrain.SurfaceY(x, z);
                        Assert.That(floor, Is.GreaterThan(WorldConstants.SeaLevel), $"Wet column at {x},{z}");
                    }
                    for (int i = 0; i < legs.Count; i++)
                    {
                        Assert.That(Get(legs[i], "from"), Is.EqualTo(i == 1 ? to : from));
                        Assert.That(Get(legs[i], "to"), Is.EqualTo(i == 1 ? from : to));
                        Assert.That((float)Get(legs[i], "seconds"), Is.GreaterThanOrEqualTo(30));
                        Assert.That((int)Get(legs[i], "frames"), Is.Positive);
                    }
                }
                finally { if (route != null) Object.Destroy(route.gameObject); }
            }
        }

        [UnityTest]
        public IEnumerator StageProfileSeesTheTerrainWork()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var renderer = Object.FindAnyObjectByType<CreativeWorldManager>().GetComponent<BlockiverseWorldPresentation>().Renderer;
            var type = typeof(BlockiverseReviewRoute).GetNestedType("StageRecorders", BindingFlags.NonPublic);
            var stages = System.Activator.CreateInstance(type);
            var extra = new float[((string[])type.GetField("Extra").GetValue(null)).Length];
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "stages.csv");
            System.IO.File.Delete(path);
            try
            {
                var begin = type.GetMethod("Begin");
                begin.Invoke(stages, null);
                begin.Invoke(stages, null);
                Assert.That(type.GetProperty("DiscoveryPasses").GetValue(stages), Is.EqualTo(1),
                    "Multiple legs share a single lookup of all profiler markers.");
                int rebuilt = renderer.RebuiltChunks;
                for (int i = 0; i < 20; i++)
                {
                    if (i == 10) renderer.RebuildAll();
                    yield return null;
                    type.GetMethod("Row").Invoke(stages, new object[] { extra });
                }
                Assert.That(renderer.RebuiltChunks, Is.GreaterThan(rebuilt), "The world is meshed again.");
                type.GetMethod("Write").Invoke(stages, new object[] { path, "test" });
            }
            finally { ((System.IDisposable)stages).Dispose(); }
            var lines = System.IO.File.ReadAllLines(path);
            Assert.That(lines, Has.Length.EqualTo(21));
            var names = lines[0].Split(',');
            foreach (string field in new[] { "actors", "decisions", "localSearches", "localNodes", "deferredPaths", "drawCalls" })
                Assert.That(names.Count(n => n == field), Is.EqualTo(1), field);
            Assert.That(lines.Skip(1).All(line => line.Split(',').Length == names.Length), Is.True);
            foreach (string name in new[] { "Blockiverse.VoxelWorldRenderer.RebuildChunk", "Blockiverse.ChunkMeshBuilder.Build", "PlayerLoop" })
            {
                int column = System.Array.IndexOf(names, name);
                Assert.That(lines.Skip(1).Sum(l => float.Parse(l.Split(',')[column], System.Globalization.CultureInfo.InvariantCulture)),
                    Is.GreaterThan(0), name);
            }
            var peak = type.GetProperty("Peak").GetValue(stages);
            var markerNames = (string[])peak.GetType().GetField("names").GetValue(peak);
            var durations = (float[])peak.GetType().GetField("durationsMs").GetValue(peak);
            Assert.That(markerNames, Is.Unique);
            Assert.That(durations.Length, Is.EqualTo(markerNames.Length));
            Assert.That(durations.Any(ms => ms > 0f), Is.True, "Capture the other active Unity player loop phases.");
            int sample = (int)peak.GetType().GetField("sample").GetValue(peak);
            int loop = System.Array.IndexOf(names, "PlayerLoop");
            var times = lines.Skip(1).Select(l => float.Parse(l.Split(',')[loop], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.That(times[sample], Is.EqualTo(times.Max()));
            Assert.That((float)peak.GetType().GetField("ms").GetValue(peak), Is.EqualTo(times[sample]).Within(.001f));
        }

        // The whole scenario route on the desktop, in a second world, so a headset session is not the first try.
        [UnityTest, Timeout(600000)]
        public IEnumerator EveryScenarioRunsInTheConditionsItNames([Values(6401, 2718)] int seed)
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            string path = System.IO.Path.Combine(Application.temporaryCachePath, "scenarios.json");
            var route = new GameObject("Scenarios").AddComponent<BlockiverseReviewRoute>();
            Set("bench", true);
            Set("scenarios", true);
            Set("scenarioSeconds", 3);
            Set("seed", seed);
            int coarse = seed == 2718 ? 12 : 0;
            Set("coarse", coarse);
            Set("receiptPath", path);
            var held = new Dictionary<string, (string weather, float sun, float eye, float turned, int edits, bool world, PrecipitationKind falling)>();
            CreativeWorldManager world = null;
            string running = null;
            float facing = 0;
            int edits = 0;
            bool immersed = false, surfacedAfterSwim = false;
            void Read(string text, string stack, LogType type)
            {
                var m = Regex.Match(text, @"^\[ReviewRoute\] running: (\S+)");
                if (m.Success) (running, edits) = (m.Groups[1].Value, 0);
                else if (text.StartsWith("[ReviewRoute] settling")) running = null;
            }
            void Count(BlockChange change) => edits++;
            Application.logMessageReceived += Read;
            VoxelWorld watched = null;
            try
            {
                float limit = Time.realtimeSinceStartup + 540;
                string status = null;
                while (Time.realtimeSinceStartup < limit)
                {
                    status = (string)Get(Get(route, "report"), "status");
                    if (status == "complete" || status != null && status.StartsWith("failed")) break;
                    if (world == null) world = Object.FindAnyObjectByType<CreativeWorldManager>();
                    if (running != null && Get(route, "active") != null)
                    {
                        if (watched != world.World)
                        {
                            if (watched != null) watched.BlockChanged -= Count;
                            (watched = world.World).BlockChanged += Count;
                        }
                        var origin = (XROrigin)Get(route, "origin");
                        var head = origin.Camera.transform;
                        if (running == "underwater")
                            immersed |= origin.GetComponent<BlockiverseWaterView>().EyeUnderwater;
                        else if (running == "pack-open" && immersed)
                            surfacedAfterSwim |= !origin.GetComponent<BlockiverseWaterView>().IsSubmerged;
                        held.TryGetValue(running, out var before);
                        float turned = held.ContainsKey(running) ? before.turned + Mathf.Abs(Mathf.DeltaAngle(facing, head.eulerAngles.y)) : 0;
                        facing = head.eulerAngles.y;
                        held[running] = (world.CurrentWeatherState, world.WorldTimeClock.NormalizedTime, head.position.y, turned,
                            edits, BlockiverseRuntimeState.AllowWorldInput, before.falling);
                        var sky = Object.FindAnyObjectByType<BlockiverseWeatherVolume>();
                        if (sky != null && sky.CurrentEmissionRate > 0 && sky.GetComponentsInChildren<ParticleSystem>().Any(p => p.particleCount > 0))
                        {
                            var seen = held[running];
                            seen.falling = sky.ActiveKind;
                            held[running] = seen;
                        }
                    }
                    yield return null;
                }
                Assert.That(status, Is.EqualTo("complete"));
            }
            finally
            {
                Application.logMessageReceived -= Read;
                if (watched != null) watched.BlockChanged -= Count;
                if (route != null) Object.Destroy(route.gameObject);
            }
            foreach (var pair in held) TestContext.WriteLine($"{pair.Key}: {pair.Value}");
            Assert.That(world.Settings.Seed, Is.EqualTo(seed));
            int wanted = coarse > 0 ? coarse : VoxelWorldRenderer.DefaultCoarseChunks;
            Assert.That(world.GetComponent<BlockiverseWorldPresentation>().Renderer.CoarseChunks, Is.EqualTo(wanted));
            Assert.That((int)Get(Get(route, "report"), "coarseChunks"), Is.EqualTo(wanted), "The receipt names the distance.");
            Assert.That((string)Get(Get(route, "report"), "skipped"), Is.Null.Or.Empty);
            Assert.That(held.Keys, Is.EqualTo(BlockiverseReviewRoute.Scenarios), "Each scenario ran, in order.");
            foreach (var (name, now) in held)
            {
                Assert.That(now.weather, Is.EqualTo(name switch { "rain-camp" => "HeavyRain", "storm-new-terrain" => "Thunderstorm",
                    "blizzard-camp" => "Blizzard", _ => "Clear" }), name);
                Assert.That(now.sun, Is.EqualTo(name.StartsWith("night") ? .75f : .25f).Within(.02f), name);
                Assert.That(now.world, Is.EqualTo(name != "pack-open"), name);
                if (name is "rain-camp" or "storm-new-terrain") Assert.That(now.falling, Is.EqualTo(PrecipitationKind.Rain), name);
                if (name == "blizzard-camp") Assert.That(now.falling, Is.EqualTo(PrecipitationKind.Snow), name);
                Assert.That(now.eye < Blockiverse.WorldGen.WorldConstants.SeaLevel, Is.EqualTo(name == "underwater"), name);
                Assert.That(now.turned, name == "turn-heavy-view" ? Is.GreaterThan(90) : Is.LessThan(5), name);
            }
            Assert.That(held["digging"].edits, Is.InRange(9, 16));
            Assert.That(immersed, Is.True, "The eye must enter actual water, not just be below sea level.");
            Assert.That(surfacedAfterSwim, Is.True, "The post-swim leg must leave the water effect.");

            void Set(string field, object value) => typeof(BlockiverseReviewRoute).GetField(field, Private).SetValue(route, value);
            object Get(object from, string field) => from.GetType().GetField(field, Private | BindingFlags.Public).GetValue(from);
        }

        [UnityTest]
        public IEnumerator EveryProbeLookChangesThePictureAndPutsItBack()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            var world = Object.FindAnyObjectByType<CreativeWorldManager>();
            var rig = GameObject.Find(BlockiverseProject.XrRigRootName).GetComponent<XROrigin>();
            var renderer = world.GetComponent<BlockiverseWorldPresentation>().Renderer;
            float limit = Time.realtimeSinceStartup + 90;
            while (renderer.PendingVisualRebuildCount > 0 && Time.realtimeSinceStartup < limit) yield return null;
            // Batch mode displays nothing, so Unity does not announce a render by itself. This proves the
            // Boot scene's terrain listens for it and hides chunks from the real head camera.
            // Call only our own listeners. OpenXR listens too, and would start a headset session that never draws
            // a frame in batch mode. That stops Unity's clock for every later test.
            Assert.That(RenderListeners(typeof(VoxelWorldRenderer).Assembly), Is.Positive, "The terrain must listen for rendering.");
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetSubsystems(displays);
            limit = Time.realtimeSinceStartup + 10;
            while (!Application.isBatchMode && displays.Count > 0 && !displays.Exists(d => d.running) && Time.realtimeSinceStartup < limit) yield return null;
            var display = displays.Find(d => d.running);

            var route = new GameObject("Probe").AddComponent<BlockiverseReviewRoute>();
            Set("world", world);
            Set("origin", rig);
            Set("display", display);
            Set("farBlocks", 24f);

            var seen = new Dictionary<string, Match>();
            void Read(string text, string stack, LogType type)
            {
                var m = Line.Match(text);
                if (m.Success) seen[m.Groups["look"].Value] = m;
            }
            Application.logMessageReceived += Read;
            var before = State();
            try
            {
                foreach (string look in ((string[])typeof(BlockiverseReviewRoute).GetField("Looks", Private).GetValue(null))
                    .Union((string[])typeof(BlockiverseReviewRoute).GetField("LandLooks", Private).GetValue(null)))
                {
                    Call("Look", look);
                    for (int i = 0; i < 30; i++) yield return null;
                    Call("Census", look);
                    Call("Restore");
                    Assert.That(State(), Is.EqualTo(before), look + " left something changed.");
                }
            }
            finally
            {
                Application.logMessageReceived -= Read;
                Object.Destroy(route.gameObject);
            }
            foreach (var m in seen.Values) TestContext.WriteLine(m.Value);
            Assert.That(Count("shipped-again", "tris"), Is.EqualTo(Count("shipped", "tris")));
            Assert.That(Count("everything", "tris"), Is.GreaterThan(Count("shipped", "tris")), "Hidden chunks have to come back.");
            Assert.That(Count("everything-fixed", "tris"), Is.EqualTo(Count("everything", "tris")));
            Assert.That(Count("fixed-size", "tris"), Is.EqualTo(Count("shipped", "tris")));
            Assert.That(Count("full-detail", "tris"), Is.GreaterThanOrEqualTo(Count("shipped", "tris")));
            Assert.That(Count("far-no-plants", "tris"), Is.LessThan(Count("shipped", "tris")));
            Assert.That(Count("far-none", "tris"), Is.LessThan(Count("far-no-plants", "tris")));
            // This world has no land far enough away for LandLooks. TerrainVisibilityPlayModeTests covers it.
            // A batch run draws no eye images, even with a simulated headset. The headset's own log shows this one.
            if (seen["shipped"].Groups["eye"].Value == "none")
            {
                TestContext.WriteLine("No eye image in this run, so small-view was not checked.");
                yield break;
            }
            Assert.That(seen["small-view"].Groups["eye"].Value, Is.Not.EqualTo(seen["shipped"].Groups["eye"].Value), "Fewer pixels were not drawn.");

            int RenderListeners(Assembly ours)
            {
                var blocks = (IEnumerable)typeof(Application).Assembly.GetType("UnityEngine.BeforeRenderHelper")
                    .GetField("s_OrderBlocks", Private).GetValue(null);
                var calls = blocks.Cast<object>().Select(b => (System.Delegate)b.GetType().GetField("callback", Private | BindingFlags.Public).GetValue(b))
                    .Where(c => c != null).SelectMany(c => c.GetInvocationList()).Where(c => c.Method.DeclaringType.Assembly == ours).ToArray();
                foreach (var call in calls) call.DynamicInvoke();
                return calls.Length;
            }
            int Count(string look, string field) => int.Parse(seen[look].Groups[field].Value);
            void Set(string field, object value) => typeof(BlockiverseReviewRoute).GetField(field, Private).SetValue(route, value);
            void Call(string method, params object[] args) => typeof(BlockiverseReviewRoute).GetMethod(method, Private).Invoke(route, args);
            string[] State() => Object.FindObjectsByType<VoxelChunkTarget>(FindObjectsInactive.Exclude)
                .SelectMany(t => t.GetComponentsInChildren<MeshRenderer>())
                .Select(r => r.transform.parent.name + r.name + r.forceRenderingOff + r.forceMeshLod + r.shadowCastingMode + string.Join(",", r.sharedMaterials.Select(m => m.GetEntityId().ToString())))
                .OrderBy(s => s).ToArray();
        }
    }
}
#endif
