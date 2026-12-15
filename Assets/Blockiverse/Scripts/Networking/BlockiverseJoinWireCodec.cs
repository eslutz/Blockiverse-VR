using Unity.Netcode;

namespace Blockiverse.Networking
{
    /// <summary>The bounded, length-prefixed messages exchanged before world access.</summary>
    public static class BlockiverseJoinWireCodec
    {
        public const int SecretRequired = 1 << 0;
        public const int IdentityRequired = 1 << 1;
        public const int MaxIdentityNonceChars = 256;
        public const int ChallengeBytes = sizeof(int) * 2 + BlockiverseServerAuthProtocol.NonceBytes;
        public const int MaxResponseBytes = sizeof(int) + BlockiverseServerAuthProtocol.ResponseBytes +
            sizeof(bool) + sizeof(ulong) + sizeof(int) + MaxIdentityNonceChars * sizeof(char);

        public static bool TryReadChallenge(FastBufferReader reader, out int flags, out byte[] nonce)
        {
            flags = 0;
            nonce = null;
            if (reader.Length - reader.Position != ChallengeBytes)
                return false;
            reader.ReadValueSafe(out flags);
            reader.ReadValueSafe(out int length);
            if (flags == 0 || (flags & ~(SecretRequired | IdentityRequired)) != 0 ||
                length != BlockiverseServerAuthProtocol.NonceBytes)
                return false;

            nonce = new byte[length];
            reader.ReadBytesSafe(ref nonce, length);
            return true;
        }

        public static bool TryReadResponse(
            FastBufferReader reader, out byte[] response, out ulong metaUserId, out string proofNonce)
        {
            response = null;
            metaUserId = 0;
            proofNonce = null;
            if (reader.Length - reader.Position > MaxResponseBytes || !reader.TryBeginRead(sizeof(int)))
                return false;

            reader.ReadValueSafe(out int length);
            if ((length != 0 && length != BlockiverseServerAuthProtocol.ResponseBytes) ||
                !reader.TryBeginRead(length + sizeof(bool)))
                return false;
            if (length != 0)
            {
                response = new byte[length];
                reader.ReadBytesSafe(ref response, length);
            }
            reader.ReadByteSafe(out byte hasProof);
            if (hasProof == 0)
                return reader.Position == reader.Length;
            if (hasProof != 1 || !reader.TryBeginRead(sizeof(ulong)))
                return false;

            reader.ReadValueSafe(out metaUserId);
            return metaUserId != 0 &&
                   SurvivalSyncWireCodec.TryReadBoundedNetworkString(ref reader, MaxIdentityNonceChars, out proofNonce) &&
                   !string.IsNullOrWhiteSpace(proofNonce) && reader.Position == reader.Length;
        }
    }
}
