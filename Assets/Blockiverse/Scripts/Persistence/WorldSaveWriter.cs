using System;
using System.Threading.Tasks;
using Snapshot = Blockiverse.Persistence.WorldSaveService.WorldSaveSnapshot;

namespace Blockiverse.Persistence
{
    /// <summary>
    /// One writer per world owner. Snapshots are captured on the game thread. While the disk is
    /// busy a newer snapshot of the same slot subsumes any still waiting to be written.
    /// The completion covers the newest request, including a Menu opened during autosave.
    /// </summary>
    public sealed class WorldSaveWriter
    {
        readonly object gate = new();
        readonly Action<Snapshot> write;
        Task<DateTime> running;
        string path;
        Snapshot pending;

        public WorldSaveWriter() : this(snapshot => new WorldSaveService().Save(snapshot)) { }

        public WorldSaveWriter(Action<Snapshot> write) =>
            this.write = write ?? throw new ArgumentNullException(nameof(write));

        public Task<DateTime> Enqueue(Snapshot snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
            lock (gate)
            {
                if (running != null)
                {
                    if (!string.Equals(path, snapshot.Path, StringComparison.Ordinal))
                        throw new InvalidOperationException("Drain the previous slot before switching worlds.");
                    pending = snapshot;
                    return running;
                }
                path = snapshot.Path;
                return running = Task.Run(() => Flush(snapshot));
            }
        }

        DateTime Flush(Snapshot current)
        {
            while (true)
            {
                try
                {
                    write(current);
                }
                catch
                {
                    lock (gate)
                    {
                        // A newer full snapshot can recover a failed write. Never acknowledge
                        // success if writing the newest state failed.
                        if (pending == null)
                        {
                            running = null;
                            throw;
                        }
                    }
                }

                lock (gate)
                {
                    if (pending == null)
                    {
                        running = null;
                        return DateTime.Now;
                    }
                    current = pending;
                    pending = null;
                }
            }
        }
    }
}
