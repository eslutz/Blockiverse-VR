using System;
using System.Collections.Generic;
using System.IO;
using Blockiverse.Core;

namespace Blockiverse.Server
{
    // Allowlist and banlist, backed by plain text files an operator can edit with any editor.
    //
    // One line per player identifier, '#' for comments. Files are re-read on change rather than
    // cached forever, so editing the banlist does not require a restart.
    //
    // These are the only moderation surface the server has. There is no reporting, no chat
    // filtering, and no automatic abuse detection -- documented rather than implied.
    public sealed class BlockiverseServerAccessControl
    {
        readonly BlockiverseServerOptions options;
        HashSet<string> allowed = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> banned = new(StringComparer.OrdinalIgnoreCase);
        DateTime allowlistStamp;
        DateTime banlistStamp;

        public BlockiverseServerAccessControl(BlockiverseServerOptions options)
        {
            this.options = options;
            Reload();
        }

        public bool HasAllowlist => !string.IsNullOrEmpty(options.AllowlistPath);

        // A player may join when they are not banned, and either there is no allowlist or they are
        // on it. Checked in that order so a ban always wins over an allowlist entry.
        public bool IsAllowed(string playerId)
        {
            if (!Reload())
                return false;

            if (string.IsNullOrEmpty(playerId))
                return !HasAllowlist;

            if (banned.Contains(playerId))
                return false;

            return !HasAllowlist || allowed.Contains(playerId);
        }

        /// <summary>
        /// Ban check alone, without the allowlist: used for "meta:&lt;userId&gt;" identity bans,
        /// where an operator's player-GUID allowlist must not implicitly lock out every verified
        /// account that is not ALSO listed by GUID.
        /// </summary>
        public bool IsBanned(string playerId)
        {
            return !Reload() || (!string.IsNullOrEmpty(playerId) && banned.Contains(playerId));
        }

        public string Ban(string playerId) => ChangeBan(playerId, true);
        public string Unban(string playerId) => ChangeBan(playerId, false);

        string ChangeBan(string playerId, bool ban)
        {
            if (string.IsNullOrWhiteSpace(playerId) || playerId.Contains('\n') ||
                playerId.Contains('\r') || playerId.TrimStart().StartsWith("#", StringComparison.Ordinal))
                return ban ? "usage: ban <playerId>" : "usage: unban <playerId>";

            string path = options.BanlistPath;
            if (string.IsNullOrEmpty(path))
                return "no security.banlist_path is configured";

            // Re-read before changing the file, including recent manual edits. Commit the
            // in-memory decision only after the replacement has succeeded.
            playerId = playerId.Trim();
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                var lines = new List<string>();
                var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(path))
                {
                    foreach (string raw in File.ReadLines(path))
                    {
                        string value = raw.Trim();
                        if (value.Length == 0 || value.StartsWith("#", StringComparison.Ordinal))
                            lines.Add(raw);
                        else if (!string.Equals(value, playerId, StringComparison.OrdinalIgnoreCase) && next.Add(value))
                            lines.Add(raw);
                    }
                }
                if (ban)
                {
                    lines.Add(playerId);
                    next.Add(playerId);
                }

                File.WriteAllLines(temporary, lines);
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);

                banned = next;
                banlistStamp = default;
                return ban ? $"banned {playerId}" : $"unbanned {playerId}";
            }
            catch (Exception error) when (IsStorageError(error))
            {
                return $"could not write the ban list ({error.GetType().Name})";
            }
            finally
            {
                try
                {
                    if (File.Exists(temporary))
                        File.Delete(temporary);
                }
                catch (Exception error) when (IsStorageError(error))
                {
                    BlockiverseLog.Warning(BlockiverseLogCategory.Networking, "Could not clean up a temporary ban list.");
                }
            }
        }

        bool Reload() =>
            ReloadInto(options.AllowlistPath, ref allowed, ref allowlistStamp) &&
            ReloadInto(options.BanlistPath, ref banned, ref banlistStamp);

        static bool IsStorageError(Exception error) => error is IOException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or System.Security.SecurityException;

        static bool ReloadInto(string path, ref HashSet<string> target, ref DateTime stamp)
        {
            if (string.IsNullOrEmpty(path))
                return true;
            try
            {
                // File.Exists also returns false on permission errors. Distinguish those from
                // a missing file, and never clear the live rules before the read completes.
                File.GetAttributes(path);
                DateTime written = File.GetLastWriteTimeUtc(path);
                if (written == stamp)
                    return true;

                var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string raw in File.ReadLines(path))
                {
                    string line = raw.Trim();
                    if (line.Length > 0 && !line.StartsWith("#", StringComparison.Ordinal))
                        next.Add(line);
                }
                stamp = written;
                target = next;
                return true;
            }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                stamp = default;
                target.Clear();
                return true;
            }
            catch (Exception error) when (IsStorageError(error))
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Networking,
                    $"Could not read an access list ({error.GetType().Name}). Refusing joins until it is readable.");
                return false;
            }
        }
    }
}
