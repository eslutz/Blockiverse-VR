using System;
using System.Collections.Generic;
using System.IO;
using Blockiverse.Core;
using UnityEngine;

namespace Blockiverse.Persistence
{
    [Serializable]
    public sealed class BlockiverseServerBookmark
    {
        public string nickname;
        public string address;
        public long lastJoinedUnixSeconds;

        // The join secret for this server, plaintext by decision: it is a room key shared by the
        // whole server, the headset is a single-user device, and encrypting it client-side with a
        // key stored beside it would be obfuscation sold as protection. Empty means none. It is
        // remembered only after the server accepted it, so a typo is never persisted.
        public string secret;

        // Transport security for this server. useTls turns DTLS on; tlsServerName is the
        // certificate name to validate (defaults to the bookmark host when empty). Validation is
        // against the CA bundle shipped in the client build -- UnityTLS has no OS trust store.
        public bool useTls;
        public string tlsServerName;

        // Operator-provided CA certificate (PEM) for servers not using a publicly trusted
        // certificate. Empty means validate against the client's shipped root bundle.
        public string tlsPinnedCaPem;

        public BlockiverseServerBookmark() { }

        public BlockiverseServerBookmark(string nickname, string address, long lastJoinedUnixSeconds)
        {
            this.nickname = nickname;
            this.address = address;
            this.lastJoinedUnixSeconds = lastJoinedUnixSeconds;
        }
    }

    [Serializable]
    sealed class BlockiverseServerBookmarkFile
    {
        public List<BlockiverseServerBookmark> servers = new();
    }

    // Remembered servers, most recently joined first.
    //
    // LAN discovery finds servers on the same subnet; it cannot find one across the internet, which
    // is the case a dedicated server exists for. Without this a player retypes an address with the
    // system keyboard every session, which in a headset is genuinely unpleasant.
    //
    // Written atomically through a temp file, matching how world saves are written: a torn
    // bookmark file after a crash would lose every remembered server at once.
    public static class BlockiverseServerBookmarkStore
    {
        public const int MaxBookmarks = 16;
        const int FileLimitMiB = 1;
        public const string FileName = "servers.json";

        static string ResolvePath() => Path.Combine(BlockiversePlayerStorage.Root, FileName);

        public static IReadOnlyList<BlockiverseServerBookmark> Load() =>
            TryLoad(out var servers) ? servers : Array.Empty<BlockiverseServerBookmark>();

        const string RememberPasswordsKey = "Blockiverse.Multiplayer.RememberRoomPasswords";

        public static bool RememberPasswords => BlockiversePlayerStorage.GetInt(RememberPasswordsKey, 1) == 1;

        // Called after an explicit confirmation. Clear every stored password, including
        // duplicate and older records outside the displayed rows. Preserve endpoint order,
        // certificate pins and nicknames, and leave reconnect identities alone.
        public static bool TrySetRememberPasswords(bool remember)
        {
            if (!remember)
            {
                if (!TryRead(out var raw))
                    return false;

                bool changed = false;
                foreach (var entry in raw)
                {
                    if (entry == null || string.IsNullOrEmpty(entry.secret))
                        continue;
                    entry.secret = string.Empty;
                    changed = true;
                }
                if (changed && !TrySave(raw))
                    return false;
            }

            BlockiversePlayerStorage.SetInt(RememberPasswordsKey, remember ? 1 : 0);
            BlockiversePlayerStorage.Save();
            return true;
        }

        static bool TryLoad(out List<BlockiverseServerBookmark> servers)
        {
            servers = new List<BlockiverseServerBookmark>();
            if (!TryRead(out var raw))
                return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool allowPasswords = RememberPasswords;
            foreach (BlockiverseServerBookmark entry in raw)
            {
                if (entry == null || !BlockiverseServerAddress.TryParse(entry.address, out var address))
                    continue;
                entry.address = address.ToString();
                if (!seen.Add(address.EndpointKey))
                    continue;
                if (!allowPasswords)
                    entry.secret = string.Empty;
                servers.Add(entry);
                if (servers.Count == MaxBookmarks)
                    break;
            }
            return true;
        }

        static bool TryRead(out List<BlockiverseServerBookmark> servers)
        {
            servers = new List<BlockiverseServerBookmark>();
            try
            {
                string path = ResolvePath();
                if (!File.Exists(path))
                    return true;

                string json = BoundedJsonFile.Read(path, FileLimitMiB);
                var file = JsonUtility.FromJson<BlockiverseServerBookmarkFile>(json);
                if (file?.servers == null)
                    return false;
                servers = file.servers;
                return true;
            }
            catch (Exception exception)
            {
                // Parser messages may contain bookmark contents, including room secrets.
                BlockiverseLog.Warning(BlockiverseLogCategory.Persistence,
                    $"Could not read remembered servers ({exception.GetType().Name}).");
                return false;
            }
        }

        public static BlockiverseServerBookmark Find(string address)
        {
            if (!BlockiverseServerAddress.TryParse(address, out var parsed))
                return null;

            foreach (BlockiverseServerBookmark entry in Load())
            {
                if (parsed.Matches(entry.address))
                    return entry;
            }

            return null;
        }

        // Records a successful join. Existing entries for the same address are moved to the front
        // rather than duplicated, so the list reflects recency without growing. Security fields
        // (secret, TLS) survive the move: passing null keeps what the entry already holds, so a
        // re-join keeps the secret only when the transport setting still matches.
        public static void Remember(string address, string nickname = null, string secret = null,
            bool? useTls = null, string tlsServerName = null, string tlsPinnedCaPem = null)
        {
            // A failed read must not turn the next join into a destructive reset.
            if (!BlockiverseServerAddress.TryParse(address, out var parsed) || !TryLoad(out var servers))
                return;

            address = parsed.ToString();
            try
            {
                BlockiverseServerBookmark existing = servers.Find(entry => parsed.Matches(entry.address));
                if (existing != null)
                    servers.Remove(existing);

                var refreshed = new BlockiverseServerBookmark(
                    string.IsNullOrWhiteSpace(nickname) ? (existing?.nickname ?? address) : nickname.Trim(),
                    address,
                    DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                {
                    secret = !RememberPasswords ? string.Empty : secret ?? (existing != null && (!useTls.HasValue || useTls.Value == existing.useTls)
                        ? existing.secret : null) ?? string.Empty,
                    useTls = useTls ?? existing?.useTls ?? false,
                    tlsServerName = tlsServerName ?? existing?.tlsServerName ?? string.Empty,
                    tlsPinnedCaPem = tlsPinnedCaPem ?? existing?.tlsPinnedCaPem ?? string.Empty,
                };
                servers.Insert(0, refreshed);

                if (servers.Count > MaxBookmarks)
                    servers.RemoveRange(MaxBookmarks, servers.Count - MaxBookmarks);

                TrySave(servers);
            }
            catch (Exception exception)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"Could not remember server ({exception.GetType().Name}).");
            }
        }

        public static void Forget(string address)
        {
            if (!BlockiverseServerAddress.TryParse(address, out var parsed) || !TryLoad(out var servers))
                return;
            if (servers.RemoveAll(entry => parsed.Matches(entry.address)) > 0)
            {
                TrySave(servers);
            }
        }

        static bool TrySave(List<BlockiverseServerBookmark> servers)
        {
            string path = ResolvePath();

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
                string json = JsonUtility.ToJson(
                    new BlockiverseServerBookmarkFile { servers = servers }, prettyPrint: true);
                BoundedJsonFile.Write(path, json, FileLimitMiB);
                return true;
            }
            catch (Exception exception)
            {
                BlockiverseLog.Warning(BlockiverseLogCategory.Persistence,
                    $"Could not write remembered servers ({exception.GetType().Name}).");
                return false;
            }
        }
    }
}
