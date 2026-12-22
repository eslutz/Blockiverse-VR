using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using Blockiverse.Persistence;
using Unity.Profiling;

namespace Blockiverse.Networking
{
    // Unity drives this iterator. Only preparation runs on the worker. Both adoption and
    // failure handling resume on the main thread, including a failure in a previous writer.
    public sealed class WorldTransitionCoordinator
    {
        static readonly ProfilerMarker PrepareMarker = new("Blockiverse.WorldTransition.Prepare");
        static readonly ProfilerMarker AdoptMarker = new("Blockiverse.WorldTransition.Adopt");

        CancellationTokenSource active;
        public bool Busy => active != null;

        public void Cancel()
        {
            var previous = active;
            active = null;
            previous?.Cancel();
        }

        public IEnumerator Run<T>(Task writer, Func<CancellationToken, T> prepare, Action<T> adopt,
            Action<Exception> failure)
        {
            Cancel();
            using var lifetime = new CancellationTokenSource();
            active = lifetime;
            CancellationToken token = lifetime.Token;
            try
            {
                // Give the loading screen a rendered frame even on a warm cache.
                yield return null;
                if (token.IsCancellationRequested)
                    yield break;
                Task<T> work = Task.Run(async () =>
                {
                    if (writer != null)
                        await writer.ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    using var scope = PrepareMarker.Auto();
                    return prepare(token);
                }, token);
                // Unity may destroy the coroutine owner before the worker completes.
                _ = work.ContinueWith(failed => { _ = failed.Exception; }, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                while (!work.IsCompleted && !token.IsCancellationRequested)
                    yield return null;
                if (token.IsCancellationRequested)
                    yield break;
                try
                {
                    T ready = work.GetAwaiter().GetResult();
                    using var scope = AdoptMarker.Auto();
                    adopt(ready);
                }
                catch (Exception error)
                {
                    failure(error);
                }
            }
            finally
            {
                if (ReferenceEquals(active, lifetime))
                    active = null;
            }
        }
    }

    public readonly struct PreparedWorld
    {
        public readonly string Path;
        public readonly WorldLoadResult Save;
        public readonly GeneratedCreativeWorld Generated;

        public PreparedWorld(string path, GeneratedCreativeWorld generated, WorldLoadResult save = null)
        {
            Path = path;
            Generated = generated;
            Save = save;
        }

        public static PreparedWorld Load(string path, CancellationToken token)
        {
            WorldLoadResult save = new WorldSaveService().Load(path);
            token.ThrowIfCancellationRequested();
            return new PreparedWorld(path, save.Success ? WorldSaveGeneration.Regenerate(save.Data) : default, save);
        }
    }
}
