using System;
using Blockiverse.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using NUnit.Framework;

namespace Blockiverse.Tests.Networking.EditMode
{
    public sealed class BlockiverseServerAuthProtocolEditModeTests
    {
        [Test]
        public void StarterEnrollmentUsesVerifiedAccountOrAllowlistedGuidOnly()
        {
            var target = new GameObject("Starter enrollment");
            try
            {
                var gate = target.AddComponent<BlockiverseServerAuthGate>();
                var first = Guid.NewGuid().ToString("N");
                var other = Guid.NewGuid().ToString("N");
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic;
                var type = gate.GetType();
                var clients = (System.Collections.Generic.HashSet<ulong>)type.GetField("authorizedClientIds", flags).GetValue(gate);
                var accounts = (System.Collections.Generic.Dictionary<ulong, ulong>)type.GetField("metaUserIdByClientId", flags).GetValue(gate);
                string Key(ulong client, string id) => (string)type.GetMethod("StarterPrincipal", flags)
                    .Invoke(gate, new object[] { client, id });
                gate.ConfigurePlayerAccess(_ => true);
                clients.Add(1);
                Assert.That(Key(1, first), Is.Null);
                gate.ConfigurePlayerAccess(id => id.Equals(first, StringComparison.OrdinalIgnoreCase), true);
                Assert.That(Key(2, first), Is.Null);
                Assert.That(Key(1, other), Is.Null);
                Assert.That(Key(1, first), Is.EqualTo("enrolled:" + first));
                Assert.That(Key(1, first.ToUpperInvariant()), Is.EqualTo(Key(1, first)));
                gate.ConfigurePlayerAccess(_ => true);
                clients.Add(2);
                accounts[1] = accounts[2] = 123;
                Assert.That(Key(1, first), Is.EqualTo("meta:123"));
                Assert.That(Key(2, other), Is.EqualTo(Key(1, first)));
                var world = new Blockiverse.Voxel.VoxelWorld(new Blockiverse.Voxel.WorldBounds(16,16,16), 8, 1);
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(world, new Blockiverse.Survival.Inventory(), Key(1, first)));
                Assert.That(MultiplayerSurvivalSync.GrantStarterKit(world, new Blockiverse.Survival.Inventory(), Key(2, other)), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(target); }
        }

        [Test]
        public void IncompleteRequiredGateConfigurationIsRejected()
        {
            var target = new GameObject("Admission");
            try
            {
                var gate = target.AddComponent<BlockiverseServerAuthGate>();
                Assert.Throws<ArgumentException>(() => gate.ConfigureServer(" ", true));
                Assert.Throws<ArgumentNullException>(() => gate.ConfigureIdentityRequirement(true, null));
                Assert.Throws<ArgumentOutOfRangeException>(() => gate.ConfigureServer("", false, float.NaN));
                Assert.Throws<ArgumentNullException>(() => gate.ConfigurePlayerAccess(null));
                gate.ConfigurePlayerAccess(_ => true);
                Assert.That(gate.IsClientAuthorized(1), Is.False, "Admission waits for the player's hello.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
            }
        }

        [Test]
        public void EveryTruncatedChallengeAndResponseIsRejectedWithoutReadingPastTheEnd()
        {
            using var challenge = new FastBufferWriter(BlockiverseJoinWireCodec.ChallengeBytes, Allocator.Temp);
            challenge.WriteValueSafe(BlockiverseJoinWireCodec.SecretRequired | BlockiverseJoinWireCodec.IdentityRequired);
            challenge.WriteValueSafe(BlockiverseServerAuthProtocol.NonceBytes);
            challenge.WriteBytesSafe(BlockiverseServerAuthProtocol.CreateNonce());
            using var response = new FastBufferWriter(BlockiverseJoinWireCodec.MaxResponseBytes, Allocator.Temp);
            response.WriteValueSafe(BlockiverseServerAuthProtocol.ResponseBytes);
            response.WriteBytesSafe(new byte[BlockiverseServerAuthProtocol.ResponseBytes]);
            response.WriteValueSafe(true);
            response.WriteValueSafe(42UL);
            response.WriteValueSafe(new string('n', BlockiverseJoinWireCodec.MaxIdentityNonceChars));
            Assert.That(response.Length, Is.EqualTo(BlockiverseJoinWireCodec.MaxResponseBytes));
            using var valid = new FastBufferReader(response, Allocator.Temp);
            Assert.That(BlockiverseJoinWireCodec.TryReadResponse(valid, out _, out ulong id, out string proof), Is.True);
            Assert.That(id, Is.EqualTo(42UL));
            Assert.That(proof.Length, Is.EqualTo(BlockiverseJoinWireCodec.MaxIdentityNonceChars));

            byte[] challengeBytes = challenge.ToArray();
            byte[] responseBytes = response.ToArray();
            for (int i = 1; i < challengeBytes.Length; ++i)
            {
                using var part = new FastBufferReader(challengeBytes, Allocator.Temp, i);
                Assert.That(BlockiverseJoinWireCodec.TryReadChallenge(part, out _, out _), Is.False);
            }
            for (int i = 1; i < responseBytes.Length; ++i)
            {
                using var part = new FastBufferReader(responseBytes, Allocator.Temp, i);
                Assert.That(BlockiverseJoinWireCodec.TryReadResponse(part, out _, out _, out _), Is.False);
            }
        }

        [TestCase(-1)]
        [TestCase(int.MaxValue)]
        [TestCase(257)]
        public void IdentityProofLengthIsBoundedBeforeAllocation(int length)
        {
            using var response = new FastBufferWriter(32, Allocator.Temp);
            response.WriteValueSafe(0);
            response.WriteValueSafe(true);
            response.WriteValueSafe(42UL);
            response.WriteValueSafe(length);
            using var reader = new FastBufferReader(response, Allocator.Temp);
            Assert.That(BlockiverseJoinWireCodec.TryReadResponse(reader, out _, out _, out _), Is.False);
        }

        [Test]
        public void CorrectSecretVerifies()
        {
            byte[] nonce = BlockiverseServerAuthProtocol.CreateNonce();
            byte[] response = BlockiverseServerAuthProtocol.ComputeResponse("room-key", nonce, 7);

            Assert.That(BlockiverseServerAuthProtocol.VerifyResponse("room-key", nonce, 7, response), Is.True);
        }

        [Test]
        public void WrongSecretIsRejected()
        {
            byte[] nonce = BlockiverseServerAuthProtocol.CreateNonce();
            byte[] response = BlockiverseServerAuthProtocol.ComputeResponse("wrong", nonce, 7);

            Assert.That(BlockiverseServerAuthProtocol.VerifyResponse("room-key", nonce, 7, response), Is.False);
        }

        [Test]
        public void ResponseIsBoundToTheNonce()
        {
            // The property that kills replay: a response captured from one connection is worthless
            // on another, because the server picked a fresh nonce.
            byte[] firstNonce = BlockiverseServerAuthProtocol.CreateNonce();
            byte[] secondNonce = BlockiverseServerAuthProtocol.CreateNonce();
            byte[] replayed = BlockiverseServerAuthProtocol.ComputeResponse("room-key", firstNonce, 7);

            Assert.That(BlockiverseServerAuthProtocol.VerifyResponse("room-key", secondNonce, 7, replayed), Is.False);
        }

        [Test]
        public void ResponseIsBoundToTheClientId()
        {
            // Two clients handed the same nonce (a server bug this guards against becoming
            // exploitable) still cannot present each other's answers.
            byte[] nonce = BlockiverseServerAuthProtocol.CreateNonce();
            byte[] othersResponse = BlockiverseServerAuthProtocol.ComputeResponse("room-key", nonce, 8);

            Assert.That(BlockiverseServerAuthProtocol.VerifyResponse("room-key", nonce, 7, othersResponse), Is.False);
        }

        [Test]
        public void NoncesAreUnique()
        {
            Assert.That(BlockiverseServerAuthProtocol.CreateNonce(), Is.Not.EqualTo(BlockiverseServerAuthProtocol.CreateNonce()));
        }

        [Test]
        public void MissingInputsNeverVerify()
        {
            byte[] nonce = BlockiverseServerAuthProtocol.CreateNonce();

            Assert.That(BlockiverseServerAuthProtocol.ComputeResponse(null, nonce, 1), Is.Null);
            Assert.That(BlockiverseServerAuthProtocol.ComputeResponse(string.Empty, nonce, 1), Is.Null);
            Assert.That(BlockiverseServerAuthProtocol.ComputeResponse("secret", null, 1), Is.Null);
            Assert.That(BlockiverseServerAuthProtocol.ComputeResponse("secret", new byte[4], 1), Is.Null);
            Assert.That(BlockiverseServerAuthProtocol.VerifyResponse("secret", nonce, 1, null), Is.False);
            Assert.That(BlockiverseServerAuthProtocol.VerifyResponse(null, nonce, 1, new byte[32]), Is.False);
        }
    }
}
