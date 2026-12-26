using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Npc;
using Unity.Profiling;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    internal static class NpcAssetMetrics
    {
        internal static readonly ProfilerMarker Request = new("Blockiverse.Npc.RequestAsset");
        internal static readonly ProfilerMarker Ready = new("Blockiverse.Npc.AssetReady");
        internal static readonly ProfilerMarker Release = new("Blockiverse.Npc.ReleaseAsset");
#if ENABLE_PROFILER
        internal static ProfilerCounterValue<int> Pending = new("Blockiverse.Npc.PendingAssets");
        internal static ProfilerCounterValue<int> Retained = new("Blockiverse.Npc.RetainedAssets");
#endif
    }

    // Unity owns the imported objects. Only active consumers keep a lease.
    // Native ResourceRequests cannot be aborted. Releasing a pending lease
    // detaches the consumer immediately and retires the result on completion.
    internal sealed class NpcAsset<T> : IDisposable where T : UnityEngine.Object
    {
        static readonly Dictionary<string, Entry> active = new(StringComparer.Ordinal);
        internal static int ResourceCount => active.Count;

        sealed class Entry
        {
            public readonly string path;
            public int users;
            public bool ready;
            public T value;
            bool retiring;
            double idleSince;

            // Unloading a clip whose voice stopped in the same frame makes the main thread wait
            // for the mixer, tens of milliseconds at worst. By half a second later it has let go.
            const double ClipRest = .5;

            public Entry(string name) => path = name;

            public void Request()
            {
                using var sample = NpcAssetMetrics.Request.Auto();
#if ENABLE_PROFILER
                NpcAssetMetrics.Pending.Value++;
#endif
                Resources.LoadAsync<T>(path).completed += Complete;
            }

            void Complete(AsyncOperation operation)
            {
                using var sample = NpcAssetMetrics.Ready.Auto();
#if ENABLE_PROFILER
                NpcAssetMetrics.Pending.Value--;
                NpcAssetMetrics.Retained.Value++;
#endif
                value = ((ResourceRequest)operation).asset as T;
                ready = true;
                if (users == 0) Release();
            }

            public void Release()
            {
                // A clip that is already waiting starts its rest again from its last user.
                idleSince = Time.realtimeSinceStartupAsDouble;
                if (!ready || retiring) return;
                if (value is AudioClip clip)
                {
                    retiring = true;
                    _ = ReleaseAfterRest(clip, Application.exitCancellationToken);
                }
                else Unload();
            }

            void Unload()
            {
                using var sample = NpcAssetMetrics.Release.Auto();
                active.Remove(path);
#if ENABLE_PROFILER
                NpcAssetMetrics.Retained.Value--;
#endif
                if (value is AudioClip clip && !clip.preloadAudioData && clip.loadState == AudioDataLoadState.Loaded)
                    clip.UnloadAudioData();
                // Editor review tools also borrow imported assets directly.
                // Never invalidate their references in the Editor.
                if (!Application.isEditor && value != null)
                {
                    // The model importer creates exclusive meshes and a material
                    // per appearance. Texture atlases and shaders are shared.
                    if (value is FieldModel model)
                    {
                        if (model.levels != null)
                            foreach (var mesh in model.levels) if (mesh) Resources.UnloadAsset(mesh);
                        if (model.grips != null)
                            foreach (var grip in model.grips) if (grip) Resources.UnloadAsset(grip);
                        if (model.surface) Resources.UnloadAsset(model.surface);
                    }
                    Resources.UnloadAsset(value);
                }
                value = null;
            }

            async Task ReleaseAfterRest(AudioClip clip, CancellationToken token)
            {
                try
                {
                    // A new user meanwhile keeps the loaded clip. Its own release starts over.
                    while (users == 0 && clip != null && (clip.loadState == AudioDataLoadState.Loading ||
                        Time.realtimeSinceStartupAsDouble < idleSince + ClipRest))
                        await Awaitable.NextFrameAsync(token);
                    retiring = false;
                    if (users == 0) Unload();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { active.Remove(path); }
                catch (Exception error)
                {
                    retiring = false;
                    if (users == 0) active.Remove(path);
                    BlockiverseLog.Error(BlockiverseLogCategory.Assets, $"Could not release {path}.", error, null);
                }
            }
        }

        Entry entry;
        public string Path => entry?.path;
        public bool Ready => entry?.ready == true;
        public T Value => entry?.value;

        public NpcAsset(string path)
        {
            if (active.TryGetValue(path, out entry)) entry.users++;
            else
            {
                entry = new Entry(path) { users = 1 };
                active.Add(path, entry);
                entry.Request();
            }
        }

        public void Dispose()
        {
            if (entry == null) return;
            if (--entry.users == 0) entry.Release();
            entry = null;
        }
    }

    // One read-only direction and timing bank per occupied area. Copy Unity
    // data on the main thread and decode the two tables on a worker. A retired
    // bank has no callback into the current speaker, world or journal.
    internal sealed class NpcSpeechBank : IDisposable
    {
        readonly NpcAsset<TextAsset> performances = new("People/performances");
        readonly NpcAsset<TextAsset> timing = new("People/speech_timing");
        readonly CancellationTokenSource cancellation = new();
        Task decoding;
        public Dictionary<string, (NpcMood, string)> Cues { get; private set; }
        public Dictionary<string, (int Samples, byte[] Track)> Tracks { get; private set; }
        public bool Ready => decoding?.IsCompleted == true;

        public void Poll()
        {
            if (decoding != null || !performances.Ready || !timing.Ready) return;
            var text = performances.Value != null ? performances.Value.text : null;
            var bytes = timing.Value != null ? timing.Value.bytes : null;
            performances.Dispose();
            timing.Dispose();
            decoding = Decode(text, bytes, cancellation.Token);
        }

        async Task Decode(string text, byte[] bytes, CancellationToken token)
        {
            try
            {
                await Task.Run(() =>
                {
                    Cues = ReadDirections(text, token);
                    Tracks = NpcSpeechMotion.ReadRecordings(bytes, token);
                }, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Assets, "Could not read resident speech metadata.", error, null);
            }
        }

        internal static Dictionary<string, (NpcMood, string)> ReadDirections(string text, CancellationToken token = default)
        {
            var cues = new Dictionary<string, (NpcMood, string)>(StringComparer.Ordinal);
            if (text == null) return cues;
            foreach (string row in text.Split('\n'))
            {
                token.ThrowIfCancellationRequested();
                string[] fields = row.TrimEnd('\r').Split(' ');
                if (fields.Length == 3 && Enum.TryParse(fields[1], out NpcMood tone))
                    cues.Add("Speech/" + fields[0], (tone, fields[2]));
            }
            return cues;
        }

        public void Dispose()
        {
            cancellation.Cancel();
            cancellation.Dispose();
            timing.Dispose();
            performances.Dispose();
        }
    }
}
