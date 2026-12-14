#if UNITY_EDITOR || (UNITY_ANDROID && BLOCKIVERSE_QUEST_INVITES)
using System;
using Blockiverse.Networking;
using Oculus.Platform;
using UnityEngine;

namespace Blockiverse.MetaPlatform
{
    sealed class QuestInvitePlatform : IQuestInvitePlatform
    {
        QuestInvites target;
        bool registered;
        bool foregroundReceived;
        int retries;
        double retryAt;
        int revision;

#if UNITY_ANDROID && !UNITY_EDITOR && BLOCKIVERSE_QUEST_INVITES
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install() => QuestInvites.Platform = new QuestInvitePlatform();
#endif
        public bool Eligible => BlockiverseMetaPlatformRuntime.CanUseProfile &&
            UnityEngine.Application.internetReachability != NetworkReachability.NotReachable;

        public void Poll(QuestInvites invites)
        {
            target = invites;
            if (retries > 0 && Time.realtimeSinceStartupAsDouble >= retryAt) TryClear();
            if (registered) return;
            registered = true;
            try
            {
                GroupPresence.SetJoinIntentReceivedNotificationCallback(message =>
                {
                    if (message == null || message.IsError || message.Data == null) return;
                    foregroundReceived = true;
                    target.Receive(message.Data.DestinationApiName, message.Data.LobbySessionId,
                        Time.realtimeSinceStartupAsDouble);
                });
                GroupPresence.SetLeaveIntentReceivedNotificationCallback(message =>
                {
                    if (message == null || message.IsError || message.Data == null ||
                        message.Data.DestinationApiName != QuestInvites.Destination) return;
                    if (target.Lobby == message.Data.LobbySessionId) target.Stop();
                    if (target.Pending == message.Data.LobbySessionId) target.Dismiss();
                });
                ApplicationLifecycle.GetLaunchDetailsRequest()?.OnComplete(message =>
                {
                    if (foregroundReceived || message == null || message.IsError || message.Data == null) return;
                    target.Receive(message.Data.DestinationApiName, message.Data.LobbySessionID,
                        Time.realtimeSinceStartupAsDouble);
                });
            }
            catch (Exception) { Debug.LogWarning("Quest invite notifications unavailable. LAN remains available."); }
        }

        public void Publish(string lobby, Action<bool> complete)
        {
            retries = 0;
            revision++;
            Run(() =>
            {
                var options = new GroupPresenceOptions();
                options.SetDestinationApiName(QuestInvites.Destination);
                options.SetLobbySessionId(lobby);
                options.SetIsJoinable(true);
                return GroupPresence.Set(options);
            }, complete);
        }

        public void Panel(Action<bool> complete) =>
            Run(() => GroupPresence.LaunchInvitePanel(new InviteOptions()), complete);

        public void Clear()
        {
            revision++;
            retries = 3;
            TryClear();
        }

        void TryClear()
        {
            int current = revision;
            int remaining = retries - 1;
            retries = 0;
            Run(GroupPresence.Clear, ok =>
            {
                if (ok || revision != current) return;
                retries = remaining;
                retryAt = Time.realtimeSinceStartupAsDouble + 5;
            });
        }

        static void Run(Func<Request> start, Action<bool> complete)
        {
            try
            {
                var request = start();
                if (request != null)
                {
                    request.OnComplete(message => complete(message != null && !message.IsError));
                    return;
                }
            }
            catch (Exception) { Debug.LogWarning("Quest invitation unavailable. Use LAN multiplayer."); }
            complete(false);
        }
    }
}
#endif
