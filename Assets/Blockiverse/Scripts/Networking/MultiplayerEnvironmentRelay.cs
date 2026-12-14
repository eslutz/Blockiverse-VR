using System;
using Blockiverse.Voxel;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Blockiverse.Networking
{
    // The owning NetworkManager survives a reconnect. NGO replaces its message dispatcher
    // on every start, so subscribe to the lifetime of the client, including a second visit.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkManager))]
    public sealed class MultiplayerEnvironmentRelay : MonoBehaviour
    {
        const string LightningStrikeMessage = "Blockiverse.Environment.LightningStrike";
        const int StrikeBytes = 3 * sizeof(int);

        NetworkManager manager;
        CustomMessagingManager messages;

        public event Action<BlockPosition> LightningStruck;

        void OnEnable()
        {
            manager = GetComponent<NetworkManager>();
            manager.OnClientStarted += RegisterMessageHandler;
            manager.OnClientStopped += OnClientStopped;
            RegisterMessageHandler();
        }

        void OnDisable()
        {
            if (manager != null)
            {
                manager.OnClientStarted -= RegisterMessageHandler;
                manager.OnClientStopped -= OnClientStopped;
            }
            UnregisterMessageHandler();
            manager = null;
        }

        public void BroadcastLightningStrike(BlockPosition strike)
        {
            if (manager == null || !manager.IsServer || !manager.IsListening ||
                manager.ShutdownInProgress || manager.CustomMessagingManager == null)
                return;

            var gate = GetComponent<BlockiverseServerAuthGate>();
            using var writer = new FastBufferWriter(StrikeBytes, Allocator.Temp);
            writer.WriteValueSafe(strike.X);
            writer.WriteValueSafe(strike.Y);
            writer.WriteValueSafe(strike.Z);
            foreach (ulong clientId in manager.ConnectedClientsIds)
            {
                if (clientId == manager.LocalClientId || (gate != null && !gate.IsClientAuthorized(clientId)))
                    continue;

                manager.CustomMessagingManager.SendNamedMessage(LightningStrikeMessage, clientId, writer);
            }
        }

        void RegisterMessageHandler()
        {
            if (!manager.IsClient || manager.IsServer || manager.CustomMessagingManager == null ||
                messages == manager.CustomMessagingManager)
                return;

            UnregisterMessageHandler();
            messages = manager.CustomMessagingManager;
            messages.RegisterNamedMessageHandler(LightningStrikeMessage, HandleLightningStrikeMessage);
        }

        void OnClientStopped(bool wasHost) => UnregisterMessageHandler();

        void UnregisterMessageHandler()
        {
            messages?.UnregisterNamedMessageHandler(LightningStrikeMessage);
            messages = null;
        }

        void HandleLightningStrikeMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (senderClientId != NetworkManager.ServerClientId || !manager.IsConnectedClient || manager.ShutdownInProgress ||
                reader.Length - reader.Position != StrikeBytes || !reader.TryBeginRead(StrikeBytes))
                return;

            reader.ReadValueSafe(out int x);
            reader.ReadValueSafe(out int y);
            reader.ReadValueSafe(out int z);
            LightningStruck?.Invoke(new BlockPosition(x, y, z));
        }
    }
}
