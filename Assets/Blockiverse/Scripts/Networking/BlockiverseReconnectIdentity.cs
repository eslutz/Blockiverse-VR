using System;
using System.Security.Cryptography;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Persistence;

namespace Blockiverse.Networking
{
    /// <summary>
    /// The GUID is a public identifier for server access lists. The bearer credential is
    /// different for each destination. Never send the local key or write it to a host save.
    /// </summary>
    public static class BlockiverseReconnectIdentity
    {
        const string PlayerId = "Blockiverse.PlayerGuid";
        const string LegacySecret = "Blockiverse.PlayerSecret";
        const string RootKey = "Blockiverse.ReconnectKey.v2";
        const string LegacyEndpoints = "Blockiverse.LegacyEndpoints.v1";

        static bool Valid(string value) => Guid.TryParseExact(value, "N", out Guid id) && id != Guid.Empty;

        internal static string LocalPlayerId => ReadPlayerId(out _);

        static string ReadPlayerId(out bool knownPlayer)
        {
            string id = BlockiversePlayerStorage.GetString(PlayerId);
            knownPlayer = Valid(id);
            if (!knownPlayer)
            {
                id = Guid.NewGuid().ToString("N");
                BlockiversePlayerStorage.SetString(PlayerId, id);
                BlockiversePlayerStorage.DeleteKey(LegacyEndpoints);
            }
            return id;
        }

        public static (string playerId, string secret) ForServer(string host, ushort port, bool encrypted)
        {
            string scope = Scope(host, port, encrypted);
            string id = ReadPlayerId(out bool knownPlayer);
            string stored = BlockiversePlayerStorage.GetString(RootKey);
            byte[] key;
            if (string.IsNullOrEmpty(stored))
            {
                key = new byte[32];
                using (var rng = RandomNumberGenerator.Create())
                    rng.GetBytes(key);

                // Freeze the pre-upgrade list once, before adding any new bookmarks.
                // Upgrading must not send the previous shared credential to a new host.
                var endpoints = new StringBuilder();
                if (knownPlayer && !BlockiversePlayerStorage.HasKey(LegacyEndpoints) &&
                    Valid(BlockiversePlayerStorage.GetString(LegacySecret)))
                {
                    foreach (var bookmark in BlockiverseServerBookmarkStore.Load())
                    {
                        if (BlockiverseServerAddress.TryParse(bookmark.address, out var address))
                            endpoints.Append(ScopeHash(Scope(address.Host, address.Port, bookmark.useTls))).Append(',');
                    }
                }
                BlockiversePlayerStorage.SetString(LegacyEndpoints, endpoints.ToString());
                BlockiversePlayerStorage.SetString(RootKey, Convert.ToBase64String(key));
            }
            else
            {
                key = Convert.FromBase64String(stored);
                if (key.Length != 32)
                    throw new FormatException("Invalid reconnect key.");
            }

            if (!knownPlayer || string.IsNullOrEmpty(stored))
                BlockiversePlayerStorage.Save();

            string legacy = BlockiversePlayerStorage.GetString(LegacyEndpoints);
            if (knownPlayer && legacy.Length != 0 && legacy.Contains(ScopeHash(scope) + ","))
            {
                string previous = BlockiversePlayerStorage.GetString(LegacySecret);
                if (Valid(previous))
                    return (id, previous);
            }

            using var hmac = new HMACSHA256(key);
            byte[] token = hmac.ComputeHash(Encoding.UTF8.GetBytes("blockiverse-inventory-v2/" + scope));
            return (id, BitConverter.ToString(token, 0, 16).Replace("-", "").ToLowerInvariant());
        }

        internal static string Scope(string host, ushort port, bool encrypted)
        {
            if (string.IsNullOrWhiteSpace(host) || port == 0)
                throw new ArgumentException("A reconnect credential needs a destination.");
            var destination = new BlockiverseServerAddress(host.Trim(), port, hasExplicitPort: true);
            return (encrypted ? "tls/" : "plain/") + destination.EndpointKey;
        }

        static string ScopeHash(string value)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
        }
    }
}
