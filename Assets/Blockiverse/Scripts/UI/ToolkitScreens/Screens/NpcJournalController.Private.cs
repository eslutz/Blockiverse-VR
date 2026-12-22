#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.Networking;

namespace Blockiverse.UI
{
    // A tester invite is scoped to the optional relay. It is never a provider key.
    [Serializable]
    public sealed class NpcStoryInvite
    {
        public string endpoint;
        public string invite;
        public string certificateSha256;

        public string TalkEndpoint => new Uri(new Uri(endpoint), "/v1/talk").AbsoluteUri;
        public string StatusEndpoint => new Uri(new Uri(endpoint), "/v1/status").AbsoluteUri;
        public bool Valid => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && LocalRelay(uri) && string.IsNullOrEmpty(uri.UserInfo) &&
            (uri.AbsolutePath == "/v1/story" || uri.AbsolutePath == "/v1/talk") && uri.Fragment == "" && uri.Query == "" &&
            (string.IsNullOrEmpty(certificateSha256) || uri.Host == "127.0.0.1" &&
                Regex.IsMatch(certificateSha256, @"\A[0-9a-f]{64}\z")) &&
            !string.IsNullOrEmpty(invite) && Regex.IsMatch(invite, @"\Abv_[a-zA-Z0-9_-]{32,64}\z");

        // Provision local HTTPS names or SANs for private addresses. The .invalid
        // namespace is reserved for the offline fixture and can never be routed.
        static bool LocalRelay(Uri uri)
        {
            if (uri.IsLoopback) return true;
            if (uri.HostNameType == UriHostNameType.Dns)
                return uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) ||
                    uri.Host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase) ||
                    uri.Host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase);
            if (!System.Net.IPAddress.TryParse(uri.DnsSafeHost, out var address)) return false;
            var ip = address.GetAddressBytes();
            if (ip.Length == 16) return (ip[0] & 0xfe) == 0xfc;
            return ip.Length == 4 && (ip[0] == 10 || ip[0] == 192 && ip[1] == 168 ||
                ip[0] == 172 && ip[1] >= 16 && ip[1] <= 31);
        }
    }

    [Serializable]
    public sealed class NpcStoryReply
    {
        public string line;
        public string emotion;
        public bool Valid => !string.IsNullOrWhiteSpace(line) && line.Length <= 124 &&
            emotion is "warm" or "thoughtful" or "amused" &&
            Regex.IsMatch(line, @"\A[A-Za-z][A-Za-z ,’'—-]*[A-Za-z’'][.!?…]\z");
    }

    public sealed partial class NpcJournalController
    {
        // The USB pilot trusts only the exact leaf provisioned with its local configuration.
        sealed class UsbRelayCertificate : CertificateHandler
        {
            readonly string fingerprint;

            public UsbRelayCertificate(string fingerprint) => this.fingerprint = fingerprint;

            protected override bool ValidateCertificate(byte[] data)
            {
                try
                {
                    using var certificate = new X509Certificate2(data);
                    using var sha256 = SHA256.Create();
                    var now = DateTime.UtcNow;
                    return now >= certificate.NotBefore.ToUniversalTime() &&
                        now <= certificate.NotAfter.ToUniversalTime() &&
                        string.Equals(BitConverter.ToString(sha256.ComputeHash(certificate.RawData)).Replace("-", ""),
                            fingerprint, StringComparison.OrdinalIgnoreCase);
                }
                catch (CryptographicException) { return false; }
            }
        }

        enum VoiceStep { Off, Checking, Offline, Consent, Permission, Ready, Recording, Sending, Speaking, Confirm, Complete }
        [Serializable]
        sealed class RelayStatus
        {
            public string mode = "", state = "";
        }
        VoiceStep step;
        string voiceRoute, offlineReason;
        string previousReply;
        double nextCheck;
        int checkedActor;
        bool trialComplete;
        int voiceActor, captureVersion;
        NpcStoryInvite invitation;
        UnityWebRequest pendingStory;
        Coroutine storyReader;
        SpokenIntent pendingIntent;

#if UNITY_EDITOR
        Func<AudioClip> testClip;
        NpcStoryInvite testInvite;
        bool syntheticReady;
        public int SyntheticSubmissions { get; private set; }

        // Isolated controller tests exercise permission, recording and release with no relay.
        public void RehearseVoiceForTests(NpcStoryInvite invite, Func<AudioClip> input, bool granted)
        {
            SetSyntheticCaptureForTests(invite, input);
            syntheticReady = true;
            if (!granted) testClip = null;
            if (inPerson) ConsentChanged();
        }

        // The fixture is installed only in the isolated PlayMode test runner.
        // No actual microphone, stored profile or platform override in players.
        public void SetSyntheticCaptureForTests(NpcStoryInvite invite, Func<AudioClip> source)
        {
            if (BlockiversePlayerStorage.Root == Application.persistentDataPath ||
                invite?.Valid != true || string.IsNullOrEmpty(invite.certificateSha256) || source == null)
                throw new InvalidOperationException("Expected a scoped test profile and pinned synthetic input.");
            testInvite = invite;
            testClip = source;
            syntheticReady = false;
            if (inPerson) { ConsentChanged(); Invalidate(); }
        }
#endif

        NpcStoryInvite ReadInvitation()
        {
#if UNITY_EDITOR
            if (testInvite != null) return testInvite;
#endif
#if BLOCKIVERSE_PRIVATE_DIALOGUE
            if (!Debug.isDebugBuild) return null;
            try
            {
                string folder = BlockiversePlayerStorage.Root;
#if UNITY_ANDROID && !UNITY_EDITOR
                // Provision with adb run-as. Neither shared external storage
                // nor a backup of the player's worlds should carry an invite.
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var noBackup = activity.Call<AndroidJavaObject>("getNoBackupFilesDir");
                folder = noBackup.Call<string>("getAbsolutePath");
#endif
                var file = new FileInfo(Path.Combine(folder, "story-invite.json"));
                if (!file.Exists || file.Length > 1024) return null;
                var config = JsonUtility.FromJson<NpcStoryInvite>(File.ReadAllText(file.FullName));
                if (config?.Valid == true && config.endpoint == "https://127.0.0.1:8746/v1/talk" &&
                    !string.IsNullOrEmpty(config.certificateSha256)) return config;
            }
            catch (Exception) { /* Unprovisioned or unavailable. Stay offline. */ }
#endif
            return null;
        }

        bool VoiceProvisioned() => ReadInvitation() != null;

        bool CanContinue => step != VoiceStep.Off && IsVisible && inPerson &&
            (AcceptsInput || step == VoiceStep.Permission && permissionPending) && voiceActor > 0 && LiveAdult() &&
            invitation != null && page == Page.People && CanReach(Nearby((NpcKind)index)) &&
            sync.CanSpeakLocally(voiceActor, (NpcKind)index);

        void AbortTurn()
        {
            if (storyReader != null) StopCoroutine(storyReader);
            storyReader = null;
            pendingStory?.Abort();
            pendingStory?.Dispose();
            pendingStory = null;
        }

        partial void CancelStory()
        {
            if (conversationMix != null) conversationMix.SetLiveDialogue(false);
            bool hadVoice = step != VoiceStep.Off;
            if (hadVoice && sync != null) sync.StopResidentListening(voiceActor);
            step = VoiceStep.Off;
            AbortTurn();
            StopCapture();
            invitation = null;
            voiceRoute = offlineReason = null;
            previousReply = null;
            checkedActor = 0;
            trialComplete = false;
            voiceActor = 0;
            pendingIntent = SpokenIntent.Neutral;
            if (hadVoice)
            {
                StopSpeech();
                line = null;
                Invalidate();
            }
        }

        void OnApplicationPause(bool paused)
        {
            if (paused && step != VoiceStep.Permission) CancelStory();
        }

        void OnApplicationFocus(bool focusNow)
        {
            if (!focusNow && step != VoiceStep.Permission) CancelStory();
        }

        void BeginTalk(int actor, ref bool handled)
        {
            if (!LiveAdult() || !sync.CanSpeakLocally(actor, (NpcKind)index)) return;
            var invite = ReadInvitation();
            if (invite == null) return;
            handled = true;
            CancelStory();
            StopSpeech();
            voiceActor = actor;
            invitation = invite;
            line = null;
            step = VoiceStep.Checking;
            Invalidate();
            notes.scrollOffset = Vector2.zero;
            storyReader = StartCoroutine(CheckRelay());
        }

        UnityWebRequestAsyncOperation PostToRelay(string url, byte[] payload, int timeout, BoundedVoiceDownload result)
        {
            try
            {
                pendingStory = new UnityWebRequest(url, "POST", result, new UploadHandlerRaw(payload))
                    { timeout = timeout, redirectLimit = 0 };
                if (!string.IsNullOrEmpty(invitation.certificateSha256))
                    pendingStory.certificateHandler = new UsbRelayCertificate(invitation.certificateSha256);
                pendingStory.SetRequestHeader("Content-Type", "application/json");
                pendingStory.SetRequestHeader("Authorization", "Bearer " + invitation.invite);
                if (voiceRoute != null) pendingStory.SetRequestHeader("X-Blockiverse-Route", voiceRoute);
                if (url == invitation.TalkEndpoint) pendingStory.SetRequestHeader("X-Blockiverse-Captions", "player");
                return pendingStory.SendWebRequest();
            }
            finally { Array.Clear(payload, 0, payload.Length); }
        }

        // Only the invite goes to the PC during this check. No microphone,
        // notes, resident, account or upstream call until the player opts in.
        IEnumerator CheckRelay()
        {
            yield return null;
#if UNITY_EDITOR
            if (syntheticReady)
            {
                storyReader = null;
                voiceRoute = "turn";
                step = VoiceStep.Consent;
                Invalidate();
                yield break;
            }
#endif
            if (!CanContinue) { storyReader = null; CancelStory(); yield break; }
            var data = new BoundedVoiceDownload(256);
            UnityWebRequestAsyncOperation check = null;
            try { check = PostToRelay(invitation.StatusEndpoint, Encoding.UTF8.GetBytes("{}"), 5, data); }
            catch (Exception) { /* Display the offline choice. */ }
            if (check != null) yield return check;
            storyReader = null;
            RelayStatus status = null;
            try
            {
                if (pendingStory?.result == UnityWebRequest.Result.Success && pendingStory.responseCode == 200)
                    status = JsonUtility.FromJson<RelayStatus>(data.Json);
            }
            catch (Exception) { /* Invalid capability reply. */ }
            if (pendingStory == null) data.Dispose();
            pendingStory?.Dispose();
            pendingStory = null;
            if (!CanContinue) { CancelStory(); yield break; }
            if (status?.state == "ready" && status.mode is "turn" or "local_voice" or "local_audio")
            {
                voiceRoute = status.mode;
                step = VoiceStep.Consent;
            }
            else
            {
                step = VoiceStep.Offline;
                offlineReason = status?.state switch
                {
                    "spent" => "No live turns remain for this pilot. Recorded conversations are still available.",
                    _ => "The pilot PC is unavailable. Check the relay and USB connection, then choose Speak again."
                };
            }
            Invalidate();
        }

        partial void VoiceUpdate()
        {
            if (step == VoiceStep.Off) return;
            if (!CanContinue) { CancelStory(); return; }
            double now = Time.realtimeSinceStartupAsDouble;
            if (voiceActor != checkedActor || now >= nextCheck)
            {
                checkedActor = voiceActor;
                nextCheck = now + .35;
                if (!sync.KeepResidentListening(voiceActor, (NpcKind)index))
                {
                    CancelStory();
                    return;
                }
            }
            UpdateHold(now);
        }

        void DrawVoiceSetup()
        {
            if (step != VoiceStep.Consent) return;
            Note("OpenAI sharing is ON. Data may be used to train models. " +
                (voiceRoute == "local_audio" ? "Your PC handles speech and voice locally. "
                : "Your PC sends up to 12 seconds of audio to OpenAI per turn. ") +
                "OpenAI receives your words, game context and enabled notes. Abuse logs may last 30 days or longer. " +
                "No audio saved. Enrolled PC review may save encrypted text for seven days. Avoid personal details. " +
                "Hold Speak to record. Release to send. Allow this chat?");
            Option("I agree", RequestMicrophone);
        }

        void ConsentAccepted() => captureVersion = NpcMemoryBook.Local.Revision;

        bool FinishReply() => true;

        void ConfirmHearing(bool accepted)
        {
            if (!CanContinue) { CancelStory(); return; }
            if (accepted) sync.RespondLocally(voiceActor, (NpcKind)index, pendingIntent, true, true);
            Answered();
        }

        void OfflineTalk()
        {
            CancelStory();
            line = "Voice unavailable. Try a recorded question.";
        }

        sealed class BoundedVoiceDownload : DownloadHandlerScript
        {
            readonly byte[] bytes;
            int size;
            bool failed;
            public BoundedVoiceDownload(int limit = NpcTurnReply.MaxPayload) : base(new byte[Math.Min(32768, limit)])
                => bytes = new byte[limit];
            protected override bool ReceiveData(byte[] data, int length)
            {
                if (failed || data == null || length < 0 || length > data.Length || length > bytes.Length - size)
                {
                    failed = true;
                    return false;
                }
                Buffer.BlockCopy(data, 0, bytes, size, length);
                size += length;
                return true;
            }
            public string Json => failed ? null : Encoding.UTF8.GetString(bytes, 0, size);

            // Decode once and scrub the received bytes, so the reply is not held twice
            // for the rest of the turn. Call only after the request has finished.
            public string TakeJson()
            {
                string json = Json;
                Array.Clear(bytes, 0, size);
                size = 0;
                failed = true;
                return json;
            }
        }

        // Runs on a worker thread: the reply can carry about a megabyte of audio. TryRead
        // is plain managed code with no Unity calls, and nothing else touches the buffer
        // once the request is done.
        static NpcTurnReply DecodeReply(BoundedVoiceDownload download, NpcKind kind) =>
            NpcTurnReply.TryRead(download.TakeJson(), kind, out var reply) ? reply : null;

        static readonly string[] ConversationSites =
        {
            WorldSites.Inn, WorldSites.Landing, WorldSites.Dock, WorldSites.SurveyCellar,
            WorldSites.Village, WorldSites.Market, WorldSites.Shelter, WorldSites.Kiln, WorldSites.Reedwater
        };

        string ConversationSite(NpcKind resident) =>
            ConversationSiteAt(world?.Sites, Nearby(resident).Feet);

        public static string ConversationSiteAt(WorldSites sites, Blockiverse.Voxel.BlockPosition feet)
        {
            if (sites == null) return "on_the_road";
            int best = 14 * 14;
            string site = "on_the_road";
            foreach (string name in ConversationSites)
            {
                if (!sites.TryFind(name, out var p)) continue;
                int x = feet.X - p.X, y = feet.Y - p.Y, z = feet.Z - p.Z;
                int distance = x * x + y * y + z * z;
                if (distance >= best) continue;
                best = distance;
                site = name;
            }
            return site;
        }

        IEnumerator VoiceRequest(string audio)
        {
            yield return null;
            if (!CanContinue || !HasMicrophone() || captureVersion != NpcMemoryBook.Local.Revision)
            {
                storyReader = null;
                CancelStory();
                yield break;
            }
            var kind = (NpcKind)index;
#if UNITY_EDITOR
            if (syntheticReady)
            {
                storyReader = null;
                SyntheticSubmissions++;
                Heard("How is the camp today?");
                step = VoiceStep.Speaking;
                Invalidate();
                yield break;
            }
#endif
            var result = new BoundedVoiceDownload();
            UnityWebRequestAsyncOperation operation = null;
            try
            {
                var turn = new NpcTurn
                {
                    character = NpcCatalog.Get(kind).Id, audio = audio,
                    context = NpcTurnContext.Create(kind, Record, NpcMemoryBook.Local, sync.ConversationDay,
                        ConversationSite(kind), WorldConstants.IsNight(world.WorldTimeClock?.NormalizedTime ?? .25f),
                        sync.ConversationStorm)
                };
                turn.context.lastReply = previousReply ?? string.Empty;
                byte[] payload = Encoding.UTF8.GetBytes(JsonUtility.ToJson(turn));
                audio = null;
                turn.audio = null;
                operation = PostToRelay(invitation.TalkEndpoint, payload, 50, result);
            }
            catch (Exception) { /* The journal remains available offline. */ }
            if (operation == null)
            {
                if (pendingStory == null) result.Dispose();
                storyReader = null;
                OfflineTalk();
                yield break;
            }
            double deadline = Time.realtimeSinceStartupAsDouble + 50;
            while (!operation.isDone && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            if (!CanContinue || !HasMicrophone() || captureVersion != NpcMemoryBook.Local.Revision)
            {
                storyReader = null;
                CancelStory();
                yield break;
            }
            Task<NpcTurnReply> decoding = null;
            if (pendingStory.result == UnityWebRequest.Result.Success && pendingStory.responseCode == 200 &&
                pendingStory.downloadedBytes <= NpcTurnReply.MaxPayload)
            {
                decoding = Task.Run(() => DecodeReply(result, kind));
                string next = pendingStory.GetResponseHeader("X-Blockiverse-Next");
                // Fail closed on a missing or unknown continuation signal.
                trialComplete = next != "ready";
            }
            if (!operation.isDone) pendingStory.Abort();
            pendingStory.Dispose();
            pendingStory = null;
            NpcTurnReply answer = null;
            if (decoding != null)
            {
                // storyReader is still set, so an interruption or a closed journal stops
                // this turn while it decodes, exactly as it does while the request is in flight.
                while (!decoding.IsCompleted) yield return null;
                answer = decoding.Status == TaskStatus.RanToCompletion ? decoding.Result : null;
                if (decoding.IsFaulted) _ = decoding.Exception; // Observed: a bad reply falls back offline.
            }
            storyReader = null;
            if (decoding != null && (!CanContinue || !HasMicrophone() || captureVersion != NpcMemoryBook.Local.Revision))
            {
                CancelStory();
                yield break;
            }
            Heard(answer?.Heard);
            if (answer?.About is NpcKind subject)
            {
                previousReply = null;
                if (PlayAccount(voiceActor, kind, subject, out _)) Answered();
                else OfflineTalk();
                yield break;
            }
            if (answer == null || !SpeakGenerated(voiceActor, kind, answer))
            {
                OfflineTalk();
                yield break;
            }

            previousReply = answer.Line;
            Answered();
            if (answer.NeedsConfirmation)
            {
                step = VoiceStep.Confirm;
                pendingIntent = answer.Intent;
            }
            else
            {
                if (answer.Clear && answer.Intent != SpokenIntent.Neutral)
                    sync.RespondLocally(voiceActor, kind, answer.Intent, true, false);
                if (answer.MemoryKind != "none")
                    NpcMemoryBook.Local.Remember(kind, answer.MemoryKind, answer.MemoryValue);
                captureVersion = NpcMemoryBook.Local.Revision;
            }
        }
    }
}
#endif
