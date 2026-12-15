using System;
using System.Security.Cryptography;
using System.Text;

namespace Blockiverse.Networking
{
    /// <summary>
    /// HMAC signing shared by the connection-approval payload and the LAN discovery beacon.
    /// Both authenticate the same thing — "this peer knows the session's join code" — so they
    /// share one implementation rather than two copies of the same crypto.
    /// </summary>
    public static class BlockiverseLanPayloadSigning
    {
        static readonly UTF8Encoding StrictUtf8 = new(false, true);

        // Replacement characters would verify different wire bytes as the same text.
        internal static bool TryDecode(byte[] payload, out string text)
        {
            try
            {
                text = StrictUtf8.GetString(payload);
                return true;
            }
            catch (DecoderFallbackException)
            {
                text = null;
                return false;
            }
        }

        public static byte[] ComputeSignature(string body, string joinCode)
        {
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(joinCode ?? string.Empty));
            return hmac.ComputeHash(Encoding.UTF8.GetBytes(body ?? string.Empty));
        }

        public static string ComputeSignatureBase64(string body, string joinCode) =>
            Convert.ToBase64String(ComputeSignature(body, joinCode));

        /// <summary>
        /// Compare all bytes of equal-length signatures without an early exit.
        /// </summary>
        public static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
                return false;

            int difference = 0;
            for (int index = 0; index < left.Length; index++)
                difference |= left[index] ^ right[index];

            return difference == 0;
        }

        public static bool VerifySignatureBase64(string body, string joinCode, string signatureBase64)
        {
            // SHA-256 produces exactly 44 base64 characters. Match the canonical
            // encoding so whitespace, missing padding and alternate spellings fail.
            if (signatureBase64 == null || signatureBase64.Length != 44)
                return false;

            string expected = ComputeSignatureBase64(body, joinCode);
            return FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signatureBase64));
        }
    }
}
