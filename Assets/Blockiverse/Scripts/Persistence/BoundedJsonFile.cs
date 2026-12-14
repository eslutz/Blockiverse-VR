using System;
using System.IO;
using System.Text;

namespace Blockiverse.Persistence
{
    // Apply the limit to the same handle we read. Writers use unique siblings
    // so interrupted saves and other writers cannot share a staging file.
    internal static class BoundedJsonFile
    {
        public static string Read(string path, int limitMiB)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > limitMiB * 1024 * 1024)
                throw new IOException($"JSON file exceeds {limitMiB} MiB.");
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        public static void Write(string path, string json, int limitMiB)
        {
            if (Encoding.UTF8.GetByteCount(json) > limitMiB * 1024 * 1024)
                throw new IOException($"JSON file exceeds {limitMiB} MiB.");
            string tempPath = Path.Combine(Path.GetDirectoryName(path), Guid.NewGuid().ToString("N") + ".tmp");
            // Only clean up a file that this invocation actually created.
            var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            try
            {
                using (stream)
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(json);

                ReplaceWithTempFile(tempPath, path);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        static void ReplaceWithTempFile(string tempPath, string path)
        {
            if (!File.Exists(path))
            {
                File.Move(tempPath, path);
                return;
            }

            try
            {
                File.Replace(tempPath, path, null);
                return;
            }
            catch (Exception exception) when (exception is IOException || exception is PlatformNotSupportedException)
            {
                // Some mobile filesystems only support moving to a vacant path.
                // Keep the original until the replacement is in place.
                if (!File.Exists(tempPath) || !File.Exists(path))
                    throw;
            }

            string backupPath = tempPath + ".bak";
            File.Move(path, backupPath);
            try
            {
                File.Move(tempPath, path);
            }
            catch
            {
                File.Move(backupPath, path);
                throw;
            }
            File.Delete(backupPath);
        }
    }
}
