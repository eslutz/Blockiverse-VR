using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Unity.Profiling;

namespace Blockiverse.Persistence
{
    public sealed partial class WorldSaveService
    {
        // All services in this process share slot ownership, including the background writer.
        // Schema v1 readers still see the original directory structure after publication.
        static readonly object SlotGate = new();
        [ThreadStatic] static WorldSaveService writer;
        static readonly string[] Parts = { "dimensions", "players", "registries", "manifest.json" };
        static readonly ProfilerMarker PublishMarker = new("Blockiverse.WorldSave.Publish");
        const string TransactionFolder = ".vxl-transaction";

#if UNITY_EDITOR
        public Action<string> TransactionBoundary { get; set; }
#endif
        [System.Diagnostics.Conditional("UNITY_EDITOR")]
        void Boundary(string operation)
        {
#if UNITY_EDITOR
            TransactionBoundary?.Invoke(operation);
#endif
        }

        static void RejectLink(string path)
        {
            if (IsLink(path)) throw new IOException("Save directories must not contain links.");
        }

        static IEnumerable<string> FilesIn(string path)
        {
            RejectLink(path);
            foreach (var entry in Directory.EnumerateFileSystemEntries(path))
            {
                RejectLink(entry);
                if (Directory.Exists(entry))
                {
                    foreach (var file in FilesIn(entry))
                        yield return file;
                }
                else yield return entry;
            }
        }

        static bool Present(string path) => File.Exists(path) || Directory.Exists(path);

        static void MovePart(string source, string target)
        {
            RejectLink(source);
            if (Directory.Exists(source)) Directory.Move(source, target);
            else File.Move(source, target);
        }

        // Decide under the same lock as publication. Before the first marker is
        // flushed a crash can leave only the root, with or without staging. Only
        // an empty directory may be reused. Send all other data through Load.
        public static bool HasSlotDataAfterRecovery(string path)
        {
            lock (SlotGate)
            {
                RecoverGeneration(path);
                try { RejectLink(path); }
                catch (FileNotFoundException) { return false; }
                catch (DirectoryNotFoundException) { return false; }
                if (File.Exists(path)) return true;
                bool hasData = false;
                foreach (string entry in Directory.EnumerateFileSystemEntries(path))
                {
                    RejectLink(entry);
                    hasData = true;
                }
                return hasData;
            }
        }

        // Recovery never uses paths from a journal. A missing backup means either that
        // component has not moved yet, or that its rollback already completed.
        static void RecoverGeneration(string root, bool discardStaging = false)
        {
            if (!Directory.Exists(root)) return;
            RejectLink(root);
            string tx = Path.Combine(root, TransactionFolder);
            if (!Directory.Exists(tx)) return;
            RejectLink(tx);
            string ready = Path.Combine(tx, "ready");
            if (File.Exists(ready))
            {
                RejectLink(ready);
                string next = Path.Combine(tx, "next");
                string prior = Path.Combine(tx, "prior");
                RejectLink(next);
                RejectLink(prior);
                foreach (string part in Parts)
                {
                    string old = Path.Combine(prior, part);
                    string live = Path.Combine(root, part);
                    string staged = Path.Combine(next, part);
                    // A part already published (including a fresh slot) first goes
                    // back to staging. Crashing between these moves is also safe.
                    if (!Present(staged) && Present(live) &&
                        (Present(old) || File.Exists(old + ".absent")))
                        MovePart(live, staged);
                    if (Present(old)) MovePart(old, live);
                }
                File.Move(ready, Path.Combine(tx, "rolled-back"));
            }
            else if (writer != null && !discardStaging)
                return; // An unpublished writer can re-enter through the picker.
            foreach (string _ in FilesIn(tx)) { } // refuse linked trees before recursive removal
            bool abandoned = File.Exists(Path.Combine(tx, "initial")) && !File.Exists(Path.Combine(tx, "committed"));
            Directory.Delete(tx, recursive: true);
            if (abandoned && Directory.GetFileSystemEntries(root).Length == 0)
                Directory.Delete(root, recursive: false);
        }

        void PublishGeneration(WorldSaveSnapshot snapshot)
        {
            string root = snapshot.Path;
            RecoverGeneration(root, discardStaging: true);
            bool initial = !Directory.Exists(root);
            Directory.CreateDirectory(root);
            if (initial) Boundary("create root");
            string createdAt = GetExistingCreatedAtUtc(root, snapshot.TerrainRevision, out var oldScope);
            string tx = Path.Combine(root, TransactionFolder);
            string next = Path.Combine(tx, "next");
            string prior = Path.Combine(tx, "prior");
            Directory.CreateDirectory(next);
            if (initial)
            {
                Boundary("create staging");
                using (var marker = File.Create(Path.Combine(tx, "initial"))) marker.Flush(true);
                Boundary("initial");
            }
            Directory.CreateDirectory(prior);
            var journal = new StringBuilder().AppendLine(Guid.NewGuid().ToString("N"));
            foreach (string part in Parts)
            {
                string live = Path.Combine(root, part);
                if (!Present(live))
                {
                    using (var marker = File.Create(Path.Combine(prior, part + ".absent"))) marker.Flush(true);
                    Boundary("absent " + part);
                    continue;
                }
                RejectLink(live);
                if (!Directory.Exists(live)) continue;
                string target = Path.Combine(next, part);
                Directory.CreateDirectory(target);
                CopySlotContents(live, target, skipRegions: part == "dimensions");
            }

            // Restore a previously interrupted pre-journal region swap before any new writes.
            string regions = Path.Combine(root, "dimensions", "main", "regions");
            if (!Directory.Exists(regions) && Directory.Exists(regions + ".bak"))
                MovePart(regions + ".bak", regions);

            writer = this;
            try { WriteGeneration(snapshot, next, createdAt, oldScope); }
            finally { writer = null; }
            using var scope = PublishMarker.Auto();
            var digests = new Dictionary<string, string>();
            using var hash = SHA256.Create();
            foreach (string file in FilesIn(next))
            {
                string relative = file.Substring(next.Length + 1);
                using var data = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                data.Flush(true);
                string digest = Convert.ToBase64String(hash.ComputeHash(data));
                digests.Add(relative, digest);
                journal.Append(digest).Append(' ').AppendLine(relative);
                Boundary("flush " + relative);
            }
            string draft = Path.Combine(tx, "draft");
            using (var data = File.Create(draft))
            {
                var bytes = Encoding.UTF8.GetBytes(journal.ToString());
                data.Write(bytes, 0, bytes.Length);
                data.Flush(true);
            }
            Boundary("journal");
            foreach (var pair in digests)
            {
                using var check = File.OpenRead(Path.Combine(next, pair.Key));
                if (Convert.ToBase64String(hash.ComputeHash(check)) != pair.Value)
                    throw new IOException("Staged save failed checksum verification.");
            }

            string ready = Path.Combine(tx, "ready");
            File.Move(draft, ready);
            Boundary("prepared");
            foreach (string part in Parts)
            {
                string live = Path.Combine(root, part);
                if (Present(live))
                {
                    MovePart(live, Path.Combine(prior, part));
                    Boundary("backup " + part);
                }
                MovePart(Path.Combine(next, part), live);
                Boundary("publish " + part);
            }
            File.Move(ready, Path.Combine(tx, "committed"));
            Boundary("committed");
            Directory.Delete(tx, recursive: true);
            Boundary("cleanup");
        }
    }
}
