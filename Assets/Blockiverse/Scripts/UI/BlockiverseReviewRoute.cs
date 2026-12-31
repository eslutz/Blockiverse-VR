#if UNITY_EDITOR || (UNITY_ANDROID && DEBUG && BLOCKIVERSE_REVIEW_ROUTE)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UIElements;
using UnityEngine.XR;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.XR.OpenXR.Features;
#endif

namespace Blockiverse.UI
{
    // A synthetic viewer path for measuring the renderer and streamer. It does
    // not exercise player locomotion, collision or wearer comfort.
    public sealed partial class BlockiverseReviewRoute : MonoBehaviour
    {
        const int StandardSeed = 6401;
        int seed = StandardSeed;
#if BLOCKIVERSE_COMPARISON
        const string Package = BlockiverseProject.ComparisonApplicationIdentifier;
#else
        const string Package = BlockiverseProject.ReviewApplicationIdentifier;
#endif

#if UNITY_ANDROID && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
#endif
        static void LaunchOnce()
        {
            if (!Debug.isDebugBuild || Application.identifier != Package) return;
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using var intent = activity.Call<AndroidJavaObject>("getIntent");
            if (intent.Call<string>("getStringExtra", "blockiverse_review_route") != "6401") return;

            // An exported Android activity can receive intents from other apps.
            // Require a fresh, single-use file in the review app's private sandbox too.
            using var files = activity.Call<AndroidJavaObject>("getFilesDir");
            string folder = files.Call<string>("getAbsolutePath");
            string marker = Path.Combine(folder, "review-6401.once");
            if (!File.Exists(marker)) return;
            double age = (DateTime.UtcNow - File.GetLastWriteTimeUtc(marker)).TotalSeconds;
            File.Delete(marker);
            if (age < 0 || age > 120) return;
            var route = new GameObject(nameof(BlockiverseReviewRoute)).AddComponent<BlockiverseReviewRoute>();
            route.receiptPath = Path.Combine(folder, "review-6401.json");
            route.report.profileStages = intent.Call<string>("getStringExtra", "blockiverse_review_profile") == "stages";
            route.probe = intent.Call<string>("getStringExtra", "blockiverse_review_profile") == "probe";
            route.scenarios = intent.Call<string>("getStringExtra", "blockiverse_review_profile") == "scenarios";
            string mode = intent.Call<string>("getStringExtra", "blockiverse_review_profile");
            route.pace = mode is "dry-walk" or "dry-sprint" ? mode : null;
            route.comparison = mode == "comparison";
            route.integrated = mode == "integrated";
            route.scenarios |= route.integrated;
            if (mode == "workloads") route.SelectWorkloads();
            route.report.traceGraphics = route.scenarios &&
                intent.Call<string>("getStringExtra", "blockiverse_review_graphics") == "trace";
            route.report.profileStages |= route.scenarios || route.comparison || route.pace != null;
            // Another world shows whether a result holds beyond the one that was tuned.
            if (int.TryParse(intent.Call<string>("getStringExtra", "blockiverse_review_seed"), out int other)) route.seed = other;
            route.keepAlive = route.seed != StandardSeed;
            route.report.seed = route.seed; // A receipt can be written before the first frame.
            // Two settings a run can change without another build.
            int.TryParse(intent.Call<string>("getStringExtra", "blockiverse_review_coarse"), out route.coarse);
            route.automatic = !route.comparison && intent.Call<string>("getStringExtra", "blockiverse_review_resolution") != "fixed";
            route.report.presenceOverridden = intent.Call<string>("getStringExtra", "blockiverse_review_presence") == "overridden";
            route.report.run = intent.Call<string>("getStringExtra", "blockiverse_review_run");
            route.power = activity.Call<AndroidJavaObject>("getSystemService", "power");
        }
        [Serializable]
        class Receipt
        {
            public string run, status, utc, package, version, build, device, unity;
            public bool profileStages, presenceOverridden, traceGraphics;
            // Whether the headset can lower the resolution by itself, and whether this run let it.
            public bool automaticResolutionSupported, automaticResolution;
            public int coarseChunks; // From how many chunks away two blocks were drawn as one.
            public bool titleReady, worldReady, rigReady;
            public int startupPauses;
            public XRState startup, lastBeforePause;
            public string skipped; // A scenario this world has no place for.
            public int seed, viewChunks, eyeWidth, eyeHeight;
            public float hz, foveation;
            public List<Leg> legs = new();
        }

        [Serializable]
        sealed class Leg
        {
            public string name, weather;
            public Vector2 from, to;
            public float seconds, fps, phase, warmupSeconds;
            public int frames, overBudget, longestMissStreak, dropped = -1, emptyColumnFrames;
            public int overBudgetBeyondPrecision, visibleLand, visibleAir, visibleWater;
            public int presentedActors, npcShadowCasters, gen0Collections;
            public int multiPeriodIntervals, estimatedExtraPeriods;
            public int peakVisualQueue, peakColliderQueue, finalColumns, loaded, released, rebuilt, cooked;
            public float lastBusySecond;
            public long unityAllocatedBytes, managedHeapBytes;
            public int thermalStatus = -1;
            // The frame time includes waiting for the display. The two threads' own times do not.
            public Distribution intervalMs, cpuFrameMs, mainThreadMs, renderThreadMs, gpuFrameMs, xrGpuMs, gcBytes;
            // The share of the eye picture's width and height that was drawn, and the lowest.
            public Distribution viewportScale;
            public float lowestViewportScale;
            public Stage[] stages;
            public LoopPeak slowestLoop;
        }

        // Native Unity work on the worst PlayerLoop sample. CSV sample numbers start at zero
        // for each leg. These markers overlap the existing stages, especially job waits.
        [Serializable]
        sealed class LoopPeak
        {
            public int sample = -1;
            public float ms;
            public string[] names;
            public float[] durationsMs;
        }

        [Serializable]
        sealed class Stage
        {
            public string name;
            public Distribution cpuMs;
        }

        // Collect separately from the low-overhead route. A sample is one frame in
        // which a marker actually ran. Nested markers are inclusive and cannot be
        // added together. Worker generation is deliberately not main-thread time.
        sealed class StageRecorders : IDisposable
        {
            static readonly string[] Names =
            {
                "Blockiverse.Frontier.Demand", "Blockiverse.Frontier.Generate",
                "Blockiverse.Frontier.Adopt", "Blockiverse.Frontier.Release",
                "Blockiverse.Frontier.Lighting", "Blockiverse.Frontier.Presentation",
                "Blockiverse.Frontier.Simulation", "Blockiverse.Frontier.Fluids", "Blockiverse.Lighting.SelectEmitters",
                "Blockiverse.VoxelWorldRenderer.RebuildDirty",
                "Blockiverse.ChunkMeshBuilder.Build", "Blockiverse.VoxelWorldRenderer.Upload",
                "Blockiverse.VoxelWorldRenderer.Cook", "Blockiverse.Npc.Advance", "Blockiverse.Npc.Publish",
                "Blockiverse.VoxelWorldRenderer.RebuildChunk", "Blockiverse.VoxelWorldRenderer.Visibility",
                "Blockiverse.VoxelWorldRenderer.PendingDistant", "Blockiverse.DistantChunkMesh.Build",
                "Blockiverse.VoxelWorldRenderer.Copy", "Blockiverse.VoxelWorldRenderer.Publish",
                "Blockiverse.VoxelWorldRenderer.DistantUpload", "Blockiverse.World.LeafDecay",
                "Blockiverse.World.CropGrowth", "Blockiverse.World.Tick", "Blockiverse.Npc.Present",
                "Blockiverse.Npc.SyncViews", "Blockiverse.Npc.Speaker", "Blockiverse.Npc.RequestAsset",
                "Blockiverse.Npc.AssetReady", "Blockiverse.Npc.ReleaseAsset", "Blockiverse.Npc.SendSnapshot",
                // Unity's own steps of a frame, to see how much is not terrain work.
                "PlayerLoop", "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
                "FixedUpdate.PhysicsFixedUpdate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
                "Camera.Render", "CullScriptable", "WaitForJobGroupID", "Gfx.WaitForPresentOnGfxThread", "XR.WaitForGPU", "PostLateUpdate.PlayerUpdateCanvases",
                "TimeUpdate.WaitForLastPresentationAndUpdateTime", "PreLateUpdate.DirectorUpdateAnimationBegin",
                // Everything else a frame can wait for: the headset's own frame loop, drawing and sound.
                "Initialization.XREarlyUpdate", "EarlyUpdate.XRUpdate", "EarlyUpdate.UpdatePreloading",
                "PostLateUpdate.FinishFrameRendering", "PostLateUpdate.PresentAfterDraw", "PostLateUpdate.UpdateAudio",
                "PostLateUpdate.XRPostLateUpdate", "PostLateUpdate.XRPreEndFrame",
                "GC.Collect"
            };
            // One row a frame, so late frames can be compared with the ones on time.
            public static readonly string[] Extra = { "interval", "main", "mainWait", "render", "cpu", "gpu",
                "visualQueue", "colliderQueue", "rebuilt", "cooked", "columns", "terrainMesh", "terrainCollision", "terrainColumns",
                "elapsed", "eyeX", "eyeY", "eyeZ", "immersed", "fluidFamily", "liveBubbles",
                "allocatedBytes", "viewportScale", "actors", "decisions", "localSearches", "localNodes", "deferredPaths",
                "drawCalls", "batches", "setPass", "triangles" };
            // Native counts are sampled separately from timed markers. Population
            // counters are reset by Unity at frame end, so idle frames report zero.
            static readonly (ProfilerCategory category, string name)[] CountNames =
            {
                (ProfilerCategory.Scripts, "Blockiverse.Npc.Actors"),
                (ProfilerCategory.Scripts, "Blockiverse.Npc.Decisions"),
                (ProfilerCategory.Scripts, "Blockiverse.Npc.LocalSearches"),
                (ProfilerCategory.Scripts, "Blockiverse.Npc.LocalNodes"),
                (ProfilerCategory.Scripts, "Blockiverse.Npc.DeferredPaths"),
                (ProfilerCategory.Render, "Draw Calls Count"),
                (ProfilerCategory.Render, "Batches Count"),
                (ProfilerCategory.Render, "SetPass Calls Count"),
                (ProfilerCategory.Render, "Triangles Count")
            };
            readonly ProfilerRecorder[] countRecorders = new ProfilerRecorder[CountNames.Length];
            // Preserve the frame-start and autosave windows even if a larger,
            // unrelated stall owns the one slowestLoop snapshot for a leg.
            // Reuse the existing recorders and keep their nested timings separate.
            static readonly string[] WindowNames =
            {
                "PreLateUpdate.EndGraphicsJobsAfterScriptUpdate",
                "PostLateUpdate.PlayerSendFrameStarted",
                "Blockiverse.WorldSession.StartAutoSave",
                "Blockiverse.Weather.LightningStrike"
            };
            static readonly int Width = Extra.Length + Names.Length + WindowNames.Length;
            readonly int[] windowIndices = new int[WindowNames.Length];
            readonly float[] rows;
            readonly string[] legNames;
            int row, buffered;

            public StageRecorders() : this(8192) { }

            public StageRecorders(int capacity)
            {
                rows = new float[checked(capacity * Width)];
                legNames = new string[capacity];
            }
            readonly ProfilerRecorder[] counters = new ProfilerRecorder[Names.Length];
            readonly List<ProfilerRecorderSample> samples = new(8192);
            readonly float[] duration = new float[8192];

            // The way of recording that worked on one machine recorded nothing on the headset. Try a
            // few on something that runs every frame, and use the first that sees it.
            static readonly ProfilerRecorderOptions[] Ways =
            {
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread,
                ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately,
                ProfilerRecorderOptions.Default
            };
            int way;
            static readonly int LoopIndex = Array.IndexOf(Names, "PlayerLoop");
            readonly List<ProfilerRecorder> loopCounters = new();
            string[] loopNames;
            public LoopPeak Peak { get; private set; }

            // The hitch seen well into the swim exceeded the sum even of several overlapping
            // stages. Include the remaining native loop steps present on this build, without
            // keeping another 8192 samples per counter or editing Unity's player loop.
            readonly Dictionary<string, ProfilerCategory> categories = new(StringComparer.Ordinal);
            public int DiscoveryPasses { get; private set; }

            public void Prepare()
            {
                if (loopNames != null) return;
                // One native enumeration per capture. Each description.Name marshals a
                // managed string, so enumerating again per marker distorted the first leg.
                var requested = new HashSet<string>(Names, StringComparer.Ordinal);
                OpenLoopCounters(requested);
                for (int i = 0; i < countRecorders.Length; i++)
                    countRecorders[i] = ProfilerRecorder.StartNew(CountNames[i].category, CountNames[i].name);
            }

            void OpenLoopCounters(HashSet<string> requested)
            {
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                ++DiscoveryPasses;
                var names = new List<string>();
                var seen = new HashSet<string>(Names, StringComparer.Ordinal);
                string[] prefixes = { "TimeUpdate.", "Initialization.", "EarlyUpdate.", "FixedUpdate.",
                    "PreUpdate.", "Update.", "PreLateUpdate.", "PostLateUpdate.", "Shader.", "Blockiverse.WorldSession." };
                foreach (var handle in handles)
                {
                    var marker = ProfilerRecorderHandle.GetDescription(handle);
                    if (marker.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                    string name = marker.Name;
                    if (requested.Remove(name))
                    {
                        categories.Add(name, marker.Category);
                        continue;
                    }
                    bool relevant = name is "GC.CollectIncremental" or "GarbageCollectAssets" or "UnloadUnusedAssets";
                    foreach (string prefix in prefixes)
                        if (name.StartsWith(prefix, StringComparison.Ordinal)) { relevant = true; break; }
                    if (!relevant || !seen.Add(name)) continue;
                    var recorder = new ProfilerRecorder(handle, 1, Ways[way]);
                    if (!recorder.Valid) continue;
                    if (!recorder.IsRunning) recorder.Start();
                    names.Add(name);
                    loopCounters.Add(recorder);
                }
                loopNames = names.ToArray();
                for (int i = 0; i < WindowNames.Length; ++i)
                    windowIndices[i] = Array.IndexOf(loopNames, WindowNames[i]);
            }

            public IEnumerator ChooseWay()
            {
                var loopCategory = FindLoopCategory();
                for (int i = 0; i < Ways.Length; i++)
                {
                    long seen = 0;
                    using (var probe = Start("PlayerLoop", i, loopCategory))
                        for (int frame = 0; frame < 20; frame++)
                        {
                            yield return null;
                            seen = Math.Max(seen, probe.Valid ? probe.LastValue : 0);
                        }
                    Debug.Log($"[ReviewRoute] recorder {i}: {seen} ns");
                    if (seen <= 0) continue;
                    way = i;
                    break;
                }
            }

            static ProfilerCategory FindLoopCategory()
            {
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                foreach (var handle in handles)
                {
                    var found = ProfilerRecorderHandle.GetDescription(handle);
                    if (found.Name == "PlayerLoop") return found.Category;
                }
                return ProfilerCategory.Scripts;
            }

            static ProfilerRecorder Start(string name, int way, ProfilerCategory category)
            {
                var recorder = new ProfilerRecorder(category, name, 8192, Ways[way]);
                if (recorder.Valid && !recorder.IsRunning) recorder.Start();
                return recorder;
            }

            public void Begin()
            {
                Prepare();
                Peak = new LoopPeak { names = loopNames, durationsMs = new float[loopCounters.Count] };
                for (int i = 0; i < Names.Length; i++)
                {
                    if (!counters[i].Valid)
                    {
                        counters[i] = Start(Names[i], way, categories.TryGetValue(Names[i], out var category)
                            ? category : ProfilerCategory.Scripts);
                        if (!counters[i].Valid) Debug.Log("[ReviewRoute] no profiler marker " + Names[i]);
                    }
                    else
                    {
                        counters[i].Reset();
                        if (!counters[i].IsRunning) counters[i].Start();
                    }
                }
                row = 0;
            }

            // Keep the original sample order. The interval, profiler and frame timing streams
            // arrive at different offsets on Quest. Correlate nearby samples offline.
            public void Row(float[] extra)
            {
                if (buffered + row >= legNames.Length) throw new InvalidOperationException("Frame trace capacity exceeded.");
                int at = (buffered + row++) * Width;
                Array.Copy(extra, 0, rows, at, Extra.Length - countRecorders.Length);
                for (int i = 0; i < countRecorders.Length; i++)
                {
                    var counter = countRecorders[i];
                    rows[at + Extra.Length - countRecorders.Length + i] =
                        counter.Valid && counter.Count > 0 ? counter.LastValue : -1;
                }
                for (int i = 0; i < counters.Length; i++)
                    rows[at + Extra.Length + i] = counters[i].Valid ? counters[i].LastValue * 1e-6f : 0;
                for (int i = 0; i < windowIndices.Length; ++i)
                    rows[at + Extra.Length + Names.Length + i] = windowIndices[i] < 0
                        ? -1 : loopCounters[windowIndices[i]].LastValue * 1e-6f;
                float ms = rows[at + Extra.Length + LoopIndex];
                if (ms <= Peak.ms) return;
                Peak.sample = row - 1;
                Peak.ms = ms;
                for (int i = 0; i < loopCounters.Count; i++)
                    Peak.durationsMs[i] = loopCounters[i].LastValue * 1e-6f;
            }

            // The runtime reports repeats late. Formatting a CSV here can appear
            // as a large stall in the next leg, particularly on a cold transition.
            public void EndLeg(string path, string leg, bool deferExport)
            {
                Array.Fill(legNames, leg, buffered, row);
                buffered += row;
                if (!deferExport) Flush(path);
            }

            public void Flush(string path)
            {
                if (buffered == 0) return;
                using var file = new StreamWriter(path, append: true);
                var number = new char[48];
                if (file.BaseStream.Position == 0)
                    file.WriteLine("leg," + string.Join(",", Extra) + "," + string.Join(",", Names) + "," + string.Join(",", WindowNames));
                int width = Width;
                for (int i = 0; i < buffered; i++)
                {
                    file.Write(legNames[i]);
                    for (int j = 0; j < width; j++)
                    {
                        file.Write(',');
                        if (!rows[i * width + j].TryFormat(number, out int length, "0.###", System.Globalization.CultureInfo.InvariantCulture))
                            throw new InvalidOperationException("Frame sample exceeds the output buffer.");
                        file.Write(number, 0, length);
                    }
                    file.WriteLine();
                }
                buffered = 0;
            }

            public Stage[] Finish()
            {
                var result = new Stage[Names.Length];
                for (int i = 0; i < counters.Length; i++)
                {
                    result[i] = new Stage { name = Names[i] };
                    if (!counters[i].Valid) continue;
                    samples.Clear();
                    counters[i].CopyTo(samples);
                    int n = 0;
                    foreach (var sample in samples)
                        if (sample.Count > 0 && sample.Value > 0) duration[n++] = sample.Value * 1e-6f;
                    result[i].cpuMs = Distribution.Read(duration, n);
                }
                return result;
            }

            public void Dispose()
            {
                foreach (var recorder in countRecorders)
                    if (recorder.Valid) recorder.Dispose();
                foreach (var recorder in loopCounters) recorder.Dispose();
                loopCounters.Clear();
                for (int i = 0; i < counters.Length; i++)
                    if (counters[i].Valid) counters[i].Dispose();
            }
        }

        [Serializable]
        public struct Distribution
        {
            public int samples;
            public float p50, p95, p99, max;

            public static Distribution Read(float[] source, int count)
            {
                if (count == 0) return default;
                Array.Sort(source, 0, count);
                return new Distribution
                {
                    samples = count, p50 = source[(count - 1) / 2],
                    p95 = source[(count * 95 - 1) / 100], p99 = source[(count * 99 - 1) / 100],
                    max = source[count - 1]
                };
            }
        }

        // A 60 second segment at up to 120 Hz fits without sample-time growth.
        readonly float[] frames = new float[8192], cpu = new float[8192], main = new float[8192],
            render = new float[8192], gpu = new float[8192], extra = new float[StageRecorders.Extra.Length],
            xrGpu = new float[8192], gc = new float[8192], scale = new float[8192];
        readonly FrameTiming[] timing = new FrameTiming[1];
        readonly float[] terrainLast = new float[3];
        readonly double[] terrainTotal = new double[3];
        Receipt report = new();
        string receiptPath;
        string FramesPath => Path.ChangeExtension(receiptPath, ".frames.csv");
        AndroidJavaObject power;
        CreativeWorldManager world;
        VoxelWorldRenderer voxels;
        XRDisplaySubsystem display;
        XROrigin origin;
        IBlockiverseInputRig input;
        ProfilerRecorder allocations;
        StageRecorders stages;
        GraphicsTrace graphicsTrace;
        FrontierGenerator frontier;
        Vector3 home;
        Quaternion heading;
        Pose rest;
        Leg active;
        // Builds can use different calendars. Hold the sun so shadows and sky cost
        // the same in each. World ticks and weather continue normally.
        const float Noon = .25f;
        float sun = Noon;
        bool driving, interrupted;
        ulong lastFrameStart;
        bool probe;
        string pace;

        // Run unattended only. Do not synthesize a pose or override any
        // runtime power, proximity, tracking, focus or suspension signal here.
        // Horizon OS can withhold head tracking from an unworn headset. An operator
        // can turn the proximity sensor off outside the app and declare it at launch.
        // The headset then reports a wearer, so stillness replaces that signal.
        [Serializable]
        public struct XRState
        {
            public bool focused, running, device, tracked, presenceKnown, worn;
            public bool Ready => ReadyWhen(false);
            public bool ReadyWhen(bool presenceOverridden) =>
                focused && running && device && tracked && presenceKnown && worn == presenceOverridden;
        }

        XRState ReadXR()
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return new XRState
            {
                focused = Application.isFocused,
                running = display != null && display.running,
                device = head.isValid,
                tracked = head.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked,
                presenceKnown = head.TryGetFeatureValue(CommonUsages.userPresence, out bool worn),
                worn = worn
            };
        }

        bool SafeToDrive() => bench || ReadXR().ReadyWhen(report.presenceOverridden) &&
            (!report.presenceOverridden || ReadHead(out var now) && AtRest(rest, now));

        // An unattended run is worthless without the reason it stopped.
        string Blocked()
        {
            if (interrupted) return "application suspended";
            if (!SafeToDrive())
                return $"headset {JsonUtility.ToJson(ReadXR())} at rest {ReadHead(out var now) && AtRest(rest, now)}";
            if (!BlockiverseRuntimeState.AllowWorldInput && !(panel && BlockiverseRuntimeState.WorldRunning))
            {
                var vitals = FindAnyObjectByType<SurvivalVitalsRuntime>();
                return vitals != null && vitals.HealthView.IsDead ? "player died" : "a menu took world input";
            }
            // The menu gives movement back whenever it applies a panel. The route still owns it.
            if (panel) input.LocomotionSuppressed = true;
            return input.LocomotionSuppressed ? null : "locomotion released";
        }

        static bool ReadHead(out Pose pose)
        {
            var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            pose = Pose.identity;
            return head.TryGetFeatureValue(CommonUsages.devicePosition, out pose.position) &&
                head.TryGetFeatureValue(CommonUsages.deviceRotation, out pose.rotation);
        }

        // Tracking jitter on a desk is millimeters. Lifting the headset exceeds this at once.
        public static bool AtRest(Pose rest, Pose now) =>
            Vector3.Distance(rest.position, now.position) <= .1f && Quaternion.Angle(rest.rotation, now.rotation) <= 10f;

        void Save(string status)
        {
            report.status = status;
            File.WriteAllText(receiptPath, JsonUtility.ToJson(report));
            Debug.Log($"[ReviewRoute] {status} ({report.legs.Count} segments)");
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused || receiptPath == null) return;
            if (driving)
            {
                interrupted = true;
                Save("failed: suspended during route");
            }
            else if (report.status == "initializing" || report.status == "suspended during startup")
            {
                report.lastBeforePause = report.startup;
                report.startupPauses++;
                Save("suspended during startup");
            }
        }

        IEnumerator Start()
        {
            if (receiptPath == null) yield break;
            report.utc = DateTime.UtcNow.ToString("O");
            report.build = Application.buildGUID;
            report.package = Application.identifier;
            report.version = Application.version;
            report.device = SystemInfo.deviceModel;
            report.unity = Application.unityVersion;
            report.seed = seed;
            Save("initializing");
            var routine = Run();
            try
            {
                while (true)
                {
                    bool more;
                    try { more = routine.MoveNext(); }
                    catch (Exception error)
                    {
                        Save("failed: " + error.GetType().Name + " " + error.Message);
                        throw;
                    }
                    if (!more) break;
                    yield return null;
                }
                Save("complete");
            }
            finally
            {
                if (allocations.Valid) allocations.Dispose();
                stages?.Dispose();
                graphicsTrace?.Dispose();
                power?.Dispose();
                if (driving && origin != null)
                {
                    world.FrontierColumnReady -= ColumnLoaded;
                    world.FrontierColumnReleased -= ColumnReleased;
                    origin.transform.SetPositionAndRotation(home, heading);
                    BlockiverseRigPlacement.NotifyRelocation(origin.transform);
                    input.LocomotionSuppressed = false;
                }
                driving = false;
            }
        }

        void ColumnLoaded(int x, int z) { if (active != null) active.loaded++; }
        void ColumnReleased(int x, int z) { if (active != null) active.released++; }

        // 0 keeps the distance the game uses.
        int coarse;
        bool automatic = true;

        void AutomaticResolution(bool on)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var feature = UnityEngine.XR.OpenXR.OpenXRSettings.Instance?.GetFeature<AutomaticDynamicResolutionFeature>();
            if (feature != null && feature.enabled)
            {
                AutomaticDynamicResolutionFeature.SetUsingSuggestedResolutionScale(on);
                report.automaticResolutionSupported = AutomaticDynamicResolutionFeature.IsAutomaticDynamicResolutionScalingSupported();
                report.automaticResolution = AutomaticDynamicResolutionFeature.usingSuggestedResolutionScale;
            }
            else on = false;
#endif
            origin.Camera.allowDynamicResolution = on;
            // The headset may have lowered it before this was switched off.
            if (!on && display != null) display.scaleOfAllViewports = 1;
        }

        IEnumerator Run()
        {
            yield return null;
            double deadline = Time.realtimeSinceStartupAsDouble + 60;
            BlockiverseMenuController menu = null;
            var displays = new List<XRDisplaySubsystem>();
            while (true)
            {
                if (menu == null) menu = FindAnyObjectByType<BlockiverseMenuController>();
                if (world == null) world = FindAnyObjectByType<CreativeWorldManager>();
                if (display == null || !display.running)
                {
                    SubsystemManager.GetSubsystems(displays);
                    display = displays.Find(item => item.running);
                }
                report.startup = ReadXR();
                report.titleReady = menu != null && menu.IsActiveScreen(MenuActions.TitleScreen);
                report.worldReady = world != null;
                if (BlockiversePlayerRigAnchor.TryGetRigTransform(out var rig))
                {
                    origin = rig.GetComponent<XROrigin>();
                    input = rig.GetComponent<IBlockiverseInputRig>();
                }
                report.rigReady = origin != null && origin.Camera != null && input != null;
                if (report.titleReady && report.worldReady && report.rigReady &&
                    (bench || report.startup.ReadyWhen(report.presenceOverridden) && ReadHead(out rest))) break;
                if (Time.realtimeSinceStartupAsDouble > deadline)
                    throw new TimeoutException(report.presenceOverridden
                        ? "Need the title, focused XR display and tracked headset with its proximity sensor off."
                        : "Need the title, focused XR display and tracked, unworn headset.");
                yield return null;
            }
            if (menu.ChoosingMovement) menu.DispatchAction(MenuActions.ChooseWalk);
            menu.DispatchAction(MenuActions.TitleNewWorld);
            yield return null;
            var screen = FindAnyObjectByType<NewWorldScreenController>(FindObjectsInactive.Include);
            while (screen == null || screen.Root?.Q<TextField>("bv-name-field") == null ||
                screen.Root.Q<TextField>("bv-seed-field") == null)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("New World screen.");
                if (screen == null) screen = FindAnyObjectByType<NewWorldScreenController>(FindObjectsInactive.Include);
                yield return null;
            }
            var form = screen.Root;
            form.Q<TextField>("bv-name-field").value = "Review 6401";
            form.Q<TextField>("bv-seed-field").value = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (menu.PendingNewWorldConfig?.Seed != (ulong)seed || menu.PendingNewWorldConfig.IsCreativeMode)
                throw new InvalidOperationException("Survival seed was not accepted.");
            menu.DispatchAction(MenuActions.NewWorldCreate);
            deadline = Time.realtimeSinceStartupAsDouble + 180;
            while (!BlockiverseRuntimeState.AllowWorldInput || BlockiverseRuntimeState.InTitleWorld)
            {
                if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException("World startup.");
                yield return null;
            }
            if (world.World == null || world.Settings.Seed != seed || world.World.Bounds.Width != 384 ||
                world.GameMode != WorldGameMode.Survival || world.Sites == null || world.Frontier == null)
                throw new InvalidOperationException("Unexpected world.");
            if (!SafeToDrive()) throw new InvalidOperationException("XR no longer ready.");
            report.hz = display != null && display.TryGetDisplayRefreshRate(out var hz) ? hz : -1;
            report.foveation = display?.foveatedRenderingLevel ?? 0;
            report.eyeWidth = XRSettings.eyeTextureWidth;
            report.eyeHeight = XRSettings.eyeTextureHeight;
            report.viewChunks = world.Frontier.ViewChunks;
            voxels = world.GetComponent<BlockiverseWorldPresentation>().Renderer;
            if (coarse > 0) voxels.CoarseChunks = coarse;
            report.coarseChunks = voxels.CoarseChunks;
            AutomaticResolution(automatic);
            frontier = new FrontierGenerator(seed, world.World.Bounds.Height);
            home = origin.transform.position;
            heading = origin.transform.rotation;
            input.LocomotionSuppressed = true;
            driving = true;
            world.FrontierColumnReady += ColumnLoaded;
            world.FrontierColumnReleased += ColumnReleased;
            if (report.profileStages)
            {
                // Reserve once before warm-up, including the final sample per leg.
                // Both continuous routes fit even at 120 Hz. Other modes keep
                // their existing single-leg buffer and checkpoint policy.
                int capacity = scenarios ? Scenarios.Length * (scenarioSeconds * 120 + 1)
                        + (integrated ? 2 * ((bench ? 3 : 30) * 120 + 1) : 0)
                    : pace != null ? 3 * (30 * 120 + 1) : 8192;
                stages = new StageRecorders(capacity);
                File.Delete(FramesPath);
            }
            if (stages != null)
            {
                var choosing = stages.ChooseWay();
                while (choosing.MoveNext()) yield return null;
                stages.Prepare();
            }
            allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");

            var spawn = new Vector2(192, 192);
            var camp = new Vector2(180, 216);
            var uphill = Uphill(world.Sites, camp);
            var landing = new Vector2(362, 194);
            var bank = new Vector2(385, 191);
            var meadow = new Vector2(609, 182);
            // Warm the running seed before taking the stationary sample. Leave the
            // outlying terrain cold until the first trip across the frontier.
            double readyAt = Time.realtimeSinceStartupAsDouble + (bench ? 1 : 15);
            while (Time.realtimeSinceStartupAsDouble < readyAt)
            {
                if (Blocked() is { } reason) throw new InvalidOperationException("Warm-up interrupted: " + reason);
                Position(spawn);
                yield return null;
            }
            if (pace != null)
            {
                // Use a fresh world per speed. Check the longer transect in both modes.
                int start = world.World.Bounds.Width - 48;
                const int seconds = 30;
                float sprint = BlockiverseComfortSettings.RunSpeed(Walk);
                var from = DryStart(start, Mathf.CeilToInt(seconds * sprint));
                var to = from + Vector2.right * (seconds * (pace == "dry-walk" ? Walk : sprint));
                weather = WeatherState.Clear;
                world.SetWeather(weather.Value);
                foreach (string prefix in new[] { "cold", "return", "repeat" })
                {
                    var leg = prefix == "return" ? Measure(prefix + "-" + pace, to, from, seconds)
                        : Measure(prefix + "-" + pace, from, to, seconds);
                    while (leg.MoveNext()) yield return null;
                }
                stages?.Flush(FramesPath);
                yield break;
            }
            if (comparison)
            {
                var pair = CompareShadows(camp);
                while (pair.MoveNext()) yield return null;
                yield break;
            }
            if (probe)
            {
                // The hill top is left out: standing there hurts the player within a minute.
                var middle = Vector2.Lerp(uphill, camp, .5f);
                var probing = Probe(new[] { ("spawn", spawn, spawn, 5),
                    ("middle", middle, middle + (camp - middle).normalized * .01f, 12),
                    ("far", meadow, meadow + (bank - meadow).normalized * .01f, 40),
                    // The slowest stretch of the walks back.
                    ("return", Vector2.Lerp(meadow, bank, .384f), Vector2.Lerp(meadow, bank, .384f) + (bank - meadow).normalized * .01f, 20) });
                while (probing.MoveNext()) yield return null;
                yield break;
            }
            if (scenarios || report is WorkloadReceipt)
            {
                var running = report is WorkloadReceipt stress
                    ? RunWorkloads(camp, stress) : RunScenarios(camp, uphill, bank, meadow);
                while (running.MoveNext()) yield return null;
                if (stages != null)
                {
                    // No more rows can be added. Only format the completed
                    // arrays on the worker. Keep XR and safety checks here.
                    string path = FramesPath;
                    var writer = stages;
                    var export = System.Threading.Tasks.Task.Run(() => writer.Flush(path));
                    while (true)
                    {
                        if (interrupted || !SafeToDrive())
                            throw new InvalidOperationException("Route interrupted during frame export.");
                        if (export.IsCompleted) break;
                        yield return null;
                    }
                    export.GetAwaiter().GetResult();
                }
                yield break;
            }
            foreach (var leg in new (string name, Vector2 from, Vector2 to, int seconds)[]
            {
                ("spawn", spawn, spawn, 60), ("camp", camp, camp, 60),
                ("uphill", camp, uphill, 60), ("recovery", uphill, uphill, 15),
                ("return", uphill, camp, 60),
                ("frontier-arrival", landing, bank, 15),
                ("cold", bank, meadow, 60), ("cold-return", meadow, bank, 60),
                ("repeat", bank, meadow, 60), ("repeat-return", meadow, bank, 60),
                ("settle", bank, bank, 15)
            })
            {
                var segment = Measure(leg.name, leg.from, leg.to, leg.seconds);
                while (segment.MoveNext()) yield return null;
            }
        }

        // Seed 6401 has no recorded head track. Pick a reproducible uphill
        // transect of 60 seconds at normal walking speed. Prefer an early
        // shoreline on the left and dry ground along the route.
        public static Vector2 Uphill(WorldSites sites, Vector2 camp)
        {
            int best = int.MinValue;
            Vector2 end = camp;
            for (int degrees = 0; degrees < 360; degrees += 15)
            {
                float angle = degrees * Mathf.Deg2Rad;
                var forward = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                var left = new Vector2(-forward.y, forward.x);
                var target = camp + 108 * forward;
                int rise = Ground(target) - Ground(camp);
                if (rise <= 0) continue;
                int score = rise;
                for (int d = 4; d <= 108; d += 4)
                {
                    var point = camp + d * forward;
                    if (Ground(point) < WorldConstants.SeaLevel) score -= 5;
                    if (d <= 32 && Ground(point + left * 12) < WorldConstants.SeaLevel) score += 3;
                }
                if (score <= best) continue;
                best = score;
                end = target;
            }
            if (end == camp) throw new InvalidOperationException("No uphill endpoint.");
            return end;
            int Ground(Vector2 p) => sites.SurfaceY(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
        }

        Vector2 DryStart(int start, int distance)
        {
            // Keep the original origin if possible, then prefer the smallest eastward
            // shift. A wet column invalidates every window spanning it. Scan each
            // column at most once and never populate chunks before the cold leg.
            int limit = world.World.Bounds.Width + 16 * WorldConstants.ChunkSize;
            int best = limit + 1, row = -1;
            for (int i = 0; i < 300 && best > start; i++)
            {
                int z = 192 + (i % 2 == 0 ? i / 2 : -(i + 1) / 2);
                int first = start;
                for (int x = start; first < best; x++)
                {
                    if (Surface(x, z) <= WorldConstants.SeaLevel) first = x + 1;
                    else if (x - first == distance)
                    {
                        best = first;
                        row = z;
                        break;
                    }
                }
            }
            if (row < 0) throw new InvalidOperationException(
                $"No dry {distance}-block route for seed {seed} with start X in [{start}, {limit}].");
            return new Vector2(best, row);
        }

        int Surface(int x, int z) => x < world.World.Bounds.Width
            ? world.Sites.SurfaceY(x, z) : frontier.SurfaceY(x, z);

        bool Position(Vector2 point)
        {
            int x = Mathf.RoundToInt(point.x), z = Mathf.RoundToInt(point.y);
            int surface = Surface(x, z);
            int feet = Mathf.Max(surface, WorldConstants.SeaLevel) + 1;
            if (measuredFeet.HasValue) feet = measuredFeet.Value;
            if (depth > 0) feet = WorldConstants.SeaLevel - depth - 1;
            if (!origin.MoveCameraToWorldLocation(new Vector3(point.x + .5f,
                feet + BlockiverseComfortSettings.FixedStandingEyeHeight, point.y + .5f)))
                throw new InvalidOperationException("XR origin rejected the route pose.");
            return world.World.Contains(new BlockPosition(x, feet, z));
        }

        // Quantized timestamps may differ by a microsecond. Keep the original
        // counter too so older receipts remain directly comparable.
        public static bool BeyondClockPrecision(float ms) => ms > 1000f / 72 + .001f;

        IEnumerator Measure(string name, Vector2 from, Vector2 to, int seconds)
        {
            Save("running: " + name);
            double announced = Time.realtimeSinceStartupAsDouble;
            if (!SafeToDrive()) throw new InvalidOperationException("Headset no longer clear for automated measurement.");
            Vector2 direction = from == to ? Vector2.up : (to - from).normalized;
            origin.MatchOriginUpCameraForward(Vector3.up, new Vector3(direction.x, 0, direction.y));
            Position(from);
            world.WorldTimeClock.SetNormalizedTime(sun);
            Tend();
            double pinAt = 5;
            for (int i = 0; i < 5; i++) yield return null; // Let receipt writes and the timing pipeline flush.
            active = new Leg { name = name, from = from, to = to, weather = world.CurrentWeatherState,
                phase = world.WorldTimeClock.NormalizedTime };
            int c = 0, g = 0, xg = 0, a = 0, streak = 0, sc = 0;
            int rebuiltBefore = voxels.RebuiltChunks, cookedBefore = voxels.CookedColliders;
            var water = stages == null ? null : origin.GetComponent<BlockiverseWaterView>();
            stages?.Begin();
            int collections = GC.CollectionCount(0);
            double started = Time.realtimeSinceStartupAsDouble;
            active.warmupSeconds = (float)(started - announced);
            double elapsed;
            do
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                elapsed = Time.realtimeSinceStartupAsDouble - started;
                if (Blocked() is { } reason) throw new InvalidOperationException("Route interrupted: " + reason);
                if (active.frames == frames.Length) throw new InvalidOperationException("Sample capacity exceeded.");
                Tend();
                if (elapsed >= pinAt)
                {
                    world.WorldTimeClock.SetNormalizedTime(sun);
                    pinAt += 5;
                }
                float interval = Time.unscaledDeltaTime * 1000f;
                frames[active.frames++] = interval;
                if (BeyondClockPrecision(interval)) active.overBudgetBeyondPrecision++;
                // Preserve the exact 72 Hz budget count for earlier comparisons.
                // Quantized XR ticks can straddle it by nanoseconds. Estimate
                // extra periods separately, before rounding the CSV samples.
                if (interval > 1500f / 72)
                {
                    active.multiPeriodIntervals++;
                    active.estimatedExtraPeriods += Mathf.CeilToInt(interval * (72f / 1000f) - .5f) - 1;
                }
                if (interval > 1000f / 72)
                {
                    active.overBudget++;
                    active.longestMissStreak = Math.Max(active.longestMissStreak, ++streak);
                }
                else streak = 0;
                if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].frameStartTimestamp > lastFrameStart)
                {
                    lastFrameStart = timing[0].frameStartTimestamp;
                    if (timing[0].cpuFrameTime > 0)
                    {
                        cpu[c] = (float)timing[0].cpuFrameTime;
                        main[c] = (float)timing[0].cpuMainThreadFrameTime;
                        render[c++] = (float)timing[0].cpuRenderThreadFrameTime;
                    }
                    if (timing[0].gpuFrameTime > 0) gpu[g++] = (float)timing[0].gpuFrameTime;
                }
                float gpuSample = -1;
                if (display != null && display.TryGetAppGPUTimeLastFrame(out float secondsGpu) && secondsGpu > 0)
                {
                    gpuSample = secondsGpu * 1000;
                    xrGpu[xg++] = gpuSample;
                }
                // XRDisplaySubsystem reports drops since the previous update.
                int drops = -1;
                if (display != null && display.TryGetDroppedFrameCount(out drops) && drops >= 0)
                    active.dropped = Math.Max(0, active.dropped) + drops;
                else drops = -1;
                if (display != null) scale[sc++] = display.appliedViewportScale;
                if (allocations.Valid && allocations.Count > 0) gc[a++] = allocations.LastValue;
                int visuals = voxels.PendingVisualRebuildCount;
                int colliders = voxels.PendingColliderRebuildCount;
                active.peakVisualQueue = Math.Max(active.peakVisualQueue, visuals);
                active.peakColliderQueue = Math.Max(active.peakColliderQueue, colliders);
                if (stages != null)
                {
                    extra[0] = interval;
                    extra[1] = (float)timing[0].cpuMainThreadFrameTime;
                    extra[2] = (float)timing[0].cpuMainThreadPresentWaitTime;
                    extra[3] = (float)timing[0].cpuRenderThreadFrameTime;
                    extra[4] = (float)timing[0].cpuFrameTime;
                    extra[5] = xg > 0 ? xrGpu[xg - 1] : 0;
                    extra[6] = visuals;
                    extra[7] = colliders;
                    extra[8] = voxels.RebuiltChunks - rebuiltBefore;
                    extra[9] = voxels.CookedColliders - cookedBefore;
                    extra[10] = active.loaded;
                    // This frame's terrain work has run already, but the interval is the last frame's.
                    for (int i = 0; i < 3; i++)
                    {
                        double total = voxels.TerrainBudget.TotalMilliseconds((TerrainWorkBudget.Work)i);
                        extra[11 + i] = terrainLast[i];
                        terrainLast[i] = (float)(total - terrainTotal[i]);
                        terrainTotal[i] = total;
                    }
                    var eye = origin.Camera.transform.position;
                    extra[14] = (float)elapsed;
                    extra[15] = eye.x;
                    extra[16] = eye.y;
                    extra[17] = eye.z;
                    extra[18] = water == null ? -1 : water.EyeUnderwater ? 1 : 0;
                    extra[19] = water != null && water.IsSubmerged ? (int)water.SubmergedFamily : -1;
                    extra[20] = water != null && water.BubbleVolume != null ? water.BubbleVolume.LiveCount : 0;
                    extra[21] = allocations.Valid && allocations.Count > 0 ? allocations.LastValue : -1;
                    extra[22] = display != null && sc > 0 ? scale[sc - 1] : -1;
                    stages.Row(extra);
                    graphicsTrace?.Row(active.frames - 1, (float)elapsed, gpuSample, drops);
                }
                if (visuals + colliders > 0 || world.Frontier.Busy) active.lastBusySecond = (float)elapsed;
                if (turnRate != 0)
                    origin.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0, turnRate * (float)elapsed, 0) *
                        new Vector3(direction.x, 0, direction.y));
                if (!Position(Vector2.Lerp(from, to, (float)(elapsed / seconds)))) active.emptyColumnFrames++;
                perform?.Invoke((float)elapsed);
            } while (elapsed < seconds);
            active.seconds = (float)elapsed;
            active.gen0Collections = GC.CollectionCount(0) - collections;
            active.fps = active.frames / active.seconds;
            active.intervalMs = Distribution.Read(frames, active.frames);
            active.cpuFrameMs = Distribution.Read(cpu, c);
            active.mainThreadMs = Distribution.Read(main, c);
            active.renderThreadMs = Distribution.Read(render, c);
            active.rebuilt = voxels.RebuiltChunks - rebuiltBefore;
            active.cooked = voxels.CookedColliders - cookedBefore;
            active.gpuFrameMs = Distribution.Read(gpu, g);
            active.xrGpuMs = Distribution.Read(xrGpu, xg);
            active.gcBytes = Distribution.Read(gc, a);
            active.viewportScale = Distribution.Read(scale, sc);
            active.lowestViewportScale = sc > 0 ? scale[0] : 0;
            stages?.EndLeg(FramesPath, name, pace != null || scenarios || report is WorkloadReceipt);
            active.stages = stages?.Finish();
            active.slowestLoop = stages?.Peak;
            active.unityAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong();
            active.managedHeapBytes = Profiler.GetMonoUsedSizeLong();
            active.finalColumns = world.World.FrontierColumnCount;
            var sync = FindAnyObjectByType<MultiplayerSurvivalSync>();
            var presenter = FindAnyObjectByType<NpcWorldPresenter>();
            if (presenter != null)
            {
                active.presentedActors = presenter.VisibleCount;
                active.npcShadowCasters = presenter.ShadowCasterCount;
            }
            if (sync != null)
                foreach (var npc in sync.VisibleNpcs)
                {
                    if (!npc.Kind.Animal() || npc.Tamed) continue;
                    switch (npc.Kind.Motion())
                    {
                        case NpcMotion.Walk:
                        case NpcMotion.Shorebird: active.visibleLand++; break;
                        case NpcMotion.Fly: active.visibleAir++; break;
                        default: active.visibleWater++; break;
                    }
                }
            if (power != null) active.thermalStatus = power.Call<int>("getCurrentThermalStatus");
            report.legs.Add(active);
            active = null;
        }
    }
}
#endif
