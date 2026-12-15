using System;
using System.Collections.Generic;

namespace Blockiverse.Networking
{
    public interface IQuestInvitePlatform
    {
        bool Eligible { get; }
        void Poll(QuestInvites target);
        void Publish(string lobby, Action<bool> complete);
        void Panel(Action<bool> complete);
        void Clear();
    }

    // All SDK callbacks and LAN updates run on the Unity thread.
    public sealed class QuestInvites
    {
        public const string Destination = "blockiverse_coop";
        public static IQuestInvitePlatform Platform { get; set; }
        public string Lobby { get; private set; }
        public bool CanHost { get; private set; }
        public bool Busy { get; private set; }
        public string Pending { get; private set; }
        public bool Failed { get; private set; }
        bool suspended;
        string last;
        double receivedAt;
        double expires, deadline;
        int generation;

        public static bool Valid(string value) =>
            value != null && value.Length == 32 && Guid.TryParseExact(value, "N", out var id)
            && id != Guid.Empty && value == id.ToString("N");

        public void Receive(string destination, string lobby, double now)
        {
            if (suspended || Platform?.Eligible != true || destination != Destination ||
                !Valid(lobby) || lobby == Lobby || (lobby == last &&
                (now - receivedAt < 5 || (Pending != null && now < expires)))) return;
            receivedAt = now;
            last = Pending = lobby;
            expires = now + 90;
        }

        public void Dismiss() => Pending = null;

        public int Match(IReadOnlyList<BlockiverseDiscoveredSession> sessions, double now)
        {
            if (Pending == null || suspended || now >= expires || Platform?.Eligible != true) return -1;
            int match = -1;
            for (int i = 0; i < sessions.Count; i++)
            {
                if (sessions[i].Lobby != Pending) continue;
                if (match >= 0 || !sessions[i].HasRoom) return -1;
                match = i;
            }
            return match;
        }

        public void Tick(bool room, double now)
        {
            if (suspended || Platform?.Eligible != true)
            {
                Disable();
                return;
            }
            Platform.Poll(this);
            if (now >= expires) Dismiss();
            if (Pending == null && now - receivedAt >= 5) last = null;
            CanHost = room;
            if (!room || (Busy && now >= deadline))
            {
                Failed = room && Busy;
                Stop();
            }
        }

        public void Invite(double now)
        {
            if (!CanHost || Busy || suspended || Platform?.Eligible != true) return;
            Failed = false;
            Busy = true;
            deadline = now + 30;
            int request = ++generation;
            string reference = Lobby ?? Guid.NewGuid().ToString("N");
            Platform.Publish(reference, ok =>
            {
                if (request != generation)
                {
                    if (ok && Lobby == null && !Busy) Platform?.Clear();
                    return;
                }
                if (!ok || Platform?.Eligible != true)
                {
                    Failed = true;
                    Stop();
                    return;
                }
                Lobby = reference;
                Platform.Panel(success =>
                {
                    if (generation != request) return;
                    Busy = false;
                    if (!success)
                    {
                        Failed = true;
                        Stop();
                    }
                });
            });
        }

        public void Stop()
        {
            if (Lobby == null && !Busy) return;
            generation++;
            Lobby = null;
            Busy = false;
            Platform?.Clear();
        }

        public void Suspend(bool paused)
        {
            suspended = paused;
            if (paused) Disable();
        }

        public void Disable()
        {
            CanHost = false;
            last = null;
            Dismiss();
            Stop();
        }
    }
}
