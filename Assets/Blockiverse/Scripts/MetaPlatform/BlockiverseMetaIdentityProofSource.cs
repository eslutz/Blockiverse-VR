using System;
using Blockiverse.Core;
using Blockiverse.Networking;
using UnityEngine;

namespace Blockiverse.MetaPlatform
{
    /// <summary>
    /// Client half of Meta identity verification: fetches the signed-in account's id and a
    /// one-shot proof nonce (Users.GetUserProof) when a server's join challenge asks for identity.
    /// Registered on <see cref="BlockiverseServerAuthGate.IdentityProofSource"/> at startup;
    /// outside the Quest Android runtime it reports "unavailable" ((0, null)) and the server names
    /// the refusal, rather than the join dying on a timeout.
    /// </summary>
    public sealed class BlockiverseMetaIdentityProofSource : IBlockiverseIdentityProofSource
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Register()
        {
            // The gate never asks for a proof unless the server it is joining demands identity,
            // so registering unconditionally costs nothing on LAN sessions.
            BlockiverseServerAuthGate.IdentityProofSource ??= new BlockiverseMetaIdentityProofSource();
        }

        public void RequestProof(Action<ulong, string> completed)
        {
            if (completed == null)
                throw new ArgumentNullException(nameof(completed));

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!BlockiverseMetaPlatformRuntime.CanUseProfile)
            {
                completed(0, null);
                return;
            }

            void Failed(Exception error)
            {
                BlockiverseLog.Warning(BlockiverseLogCategory.Networking,
                    $"Could not fetch a Meta identity proof ({error.GetType().Name}).");
                completed(0, null);
            }

            try
            {
                var userRequest = Oculus.Platform.Users.GetLoggedInUser();
                if (userRequest == null)
                {
                    completed(0, null);
                    return;
                }

                userRequest.OnComplete(userMessage =>
                {
                    if (userMessage == null || userMessage.IsError || userMessage.Data == null ||
                        userMessage.Data.ID == 0 || !BlockiverseMetaPlatformRuntime.CanUseProfile)
                    {
                        completed(0, null);
                        return;
                    }

                    ulong userId = userMessage.Data.ID;
                    try
                    {
                        var proof = Oculus.Platform.Users.GetUserProof();
                        if (proof == null)
                        {
                            completed(0, null);
                            return;
                        }

                        proof.OnComplete(message =>
                        {
                            if (message == null || message.IsError || message.Data == null ||
                                string.IsNullOrWhiteSpace(message.Data.Value) || !BlockiverseMetaPlatformRuntime.CanUseProfile)
                            {
                                completed(0, null);
                                return;
                            }
                            completed(userId, message.Data.Value);
                        });
                    }
                    catch (Exception error)
                    {
                        Failed(error);
                    }
                });
            }
            catch (Exception error)
            {
                Failed(error);
            }
#else
            completed(0, null);
#endif
        }
    }
}
