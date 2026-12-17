#if UNITY_EDITOR || ((DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE) || BLOCKIVERSE_ALPHA_DIALOGUE)
using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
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
        // Public verifier only. The per-profile capability stays out of the player build.
        const string AlphaVerifier = "c6555c001a1c80752e751312dba0c1661c6ebf7a683d04a6526655d7c3e1a017";

        public bool MatchesAlpha(string verifier)
        {
            if (!Valid || endpoint != "https://127.0.0.1:8746/v1/talk" || string.IsNullOrEmpty(certificateSha256))
                return false;
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(Encoding.ASCII.GetBytes(
                invite + ":" + certificateSha256))).Replace("-", "").ToLowerInvariant();
            return digest == verifier;
        }

        public static NpcStoryInvite ReadAlpha()
        {
#if UNITY_ANDROID && !UNITY_EDITOR && BLOCKIVERSE_ALPHA_DIALOGUE
            if (Application.identifier != "dev.ericslutz.blockiversevr" ||
                !BlockiverseMetaSocialPolicy.IsEntitledAdult) return null;
            try
            {
                var file = new FileInfo(Path.Combine(Application.persistentDataPath, ".npc-alpha.json"));
                if (!file.Exists || file.Length > 1024) return null;
                var config = JsonUtility.FromJson<NpcStoryInvite>(File.ReadAllText(file.FullName));
                return config?.MatchesAlpha(AlphaVerifier) == true ? config : null;
            }
            catch (Exception) { return null; }
#else
            return null;
#endif
        }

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
        double resumeAfter, nextCheck;
        int frameSamples, bufferCursor, checkedActor;
        float[] frame;
        NpcSpeechGate gate;
        bool microphoneOpen;

        bool trialComplete;
        int voiceActor, captureVersion;
        NpcStoryInvite invitation;
        UnityWebRequest pendingStory;
        Coroutine storyReader;
        AudioClip microphone;
        double recordingStarted, permissionStarted;
        SpokenIntent pendingIntent;

#if UNITY_EDITOR
        Func<AudioClip> testClip;
        NpcStoryInvite testInvite;

        // The fixture is installed only in the isolated PlayMode test runner.
        // No actual microphone, stored profile or platform override in players.
        public void SetSyntheticCaptureForTests(NpcStoryInvite invite, Func<AudioClip> source)
        {
            if (BlockiversePlayerStorage.Root == Application.persistentDataPath ||
                invite?.Valid != true || string.IsNullOrEmpty(invite.certificateSha256) || source == null)
                throw new InvalidOperationException("Expected a scoped test profile and pinned synthetic input.");
            testInvite = invite;
            testClip = source;
        }
#endif

        NpcStoryInvite ReadInvitation()
        {
#if UNITY_EDITOR
            if (testClip != null) return testInvite;
#endif
#if BLOCKIVERSE_ALPHA_DIALOGUE
            return NpcStoryInvite.ReadAlpha();
#else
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
                if (config?.Valid == true) return config;
            }
            catch (Exception) { /* Unprovisioned or unavailable. Stay offline. */ }
#endif
            return null;
#endif
        }

        bool CanContinue => step != VoiceStep.Off && IsVisible && inPerson && AcceptsInput && voiceActor > 0 && LiveAdult() &&
            invitation != null && page == Page.People && Nearby((NpcKind)index).Id == voiceActor &&
            sync.CanSpeakLocally(voiceActor, (NpcKind)index);

        partial void CancelStory()
        {
            bool hadVoice = step != VoiceStep.Off;
            step = VoiceStep.Off;
            if (storyReader != null) StopCoroutine(storyReader);
            storyReader = null;
            pendingStory?.Abort();
            pendingStory?.Dispose();
            pendingStory = null;
            StopCapture();
            invitation = null;
            voiceRoute = offlineReason = null;
            previousReply = null;
            resumeAfter = 0;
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

        partial void BeginTalk(int actor, ref bool handled)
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
                return pendingStory.SendWebRequest();
            }
            finally { Array.Clear(payload, 0, payload.Length); }
        }

        // Only the invite goes to the PC during this check. No microphone,
        // notes, resident, account or upstream call until the player opts in.
        IEnumerator CheckRelay()
        {
            yield return null;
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
                    _ => "The pilot PC is unavailable. Check the relay and USB connection, then choose Talk again."
                };
            }
            Invalidate();
        }

        partial void VoiceOptions(ref bool drawn)
        {
            if (step == VoiceStep.Off) return;
            drawn = true;
            var kind = (NpcKind)index;
            string name = guide.people[kind.ProfileIndex()].name;
            ResizeVisit(step == VoiceStep.Consent);
            meetingTitle.text = name;
            void Option(string label, Action act) => Choice(meetingActions, label, act);
            switch (step)
            {
                case VoiceStep.Checking:
                    meetingText.text = "Connecting to the pilot PC. Mic off.";
                    Option("Talk offline", OfflineTalk);
                    break;
                case VoiceStep.Offline:
                    meetingText.text = offlineReason;
                    Option("Talk offline", OfflineTalk);
                    break;
                case VoiceStep.Consent:
                    meetingTitle.text = name + "   ·   Private chat with an AI voice";
                    meetingText.text = "OpenAI sharing is ON. Data may be used to train models. " +
                        (voiceRoute == "local_audio" ? "Your PC handles speech and voice locally. "
                            : "Your PC sends up to 12 seconds of audio to OpenAI per turn. ") +
                        "OpenAI receives your words, game context and enabled notes. Abuse logs may last up to 30 days, " +
                        "longer for safety or legal reasons. The game saves no audio or transcripts. Avoid personal details.\n\n" +
                        "The mic listens between replies and sends when you pause. Leave to stop. Allow for this chat?";
                    Option("I agree", RequestMicrophone);
                    Option("Talk offline", OfflineTalk);
                    break;
                case VoiceStep.Permission:
                    meetingText.text = "Waiting for microphone permission. Mic off.";
                    break;
                case VoiceStep.Ready:
                    meetingText.text = "Getting ready…";
                    break;
                case VoiceStep.Recording:
                    Root.AddToClassList("npc-listening");
                    meetingText.text = gate?.Speaking == true ? "Hearing you   ·   Pause to send" : "Listening   ·   Speak naturally";
                    break;
                case VoiceStep.Sending:
                    meetingText.text = "Thinking…   ·   Mic off";
                    break;
                case VoiceStep.Speaking:
                    meetingText.text = "Speaking   ·   Mic off";
                    break;
                case VoiceStep.Complete:
                    meetingText.text = "Last live turn used. Recorded dialogue is still available.";
                    Option("Talk offline", OfflineTalk);
                    break;
                case VoiceStep.Confirm:
                    meetingText.text = pendingIntent == SpokenIntent.BrokenCommitment ?
                        "Did you mean to break your promise?" : "Did you mean that as an insult?";
                    Option("I meant it", () =>
                    {
                        if (!CanContinue) { CancelStory(); return; }
                        sync.RespondLocally(voiceActor, kind, pendingIntent, true, true);
                        Answered();
                    });
                    Option("Misheard me", Answered);
                    break;
            }
            Option("Leave", Leave);
        }

        void OfflineTalk()
        {
            int id = voiceActor;
            CancelStory();
            if (id != 0 && page == Page.People && Nearby((NpcKind)index).Id == id) Send(id, NpcRequest.Talk);
        }

        void Ready()
        {
            pendingIntent = SpokenIntent.Neutral;
            step = trialComplete ? VoiceStep.Complete : VoiceStep.Ready;
            resumeAfter = Time.realtimeSinceStartupAsDouble + .16;
            Invalidate();
        }

        void Answered()
        {
            pendingIntent = SpokenIntent.Neutral;
            step = VoiceStep.Speaking;
            Invalidate();
        }

        void RequestMicrophone()
        {
            if (!CanContinue || step != VoiceStep.Consent) { CancelStory(); return; }
            step = VoiceStep.Permission;
            permissionStarted = Time.realtimeSinceStartupAsDouble;
            if (HasMicrophone()) { Ready(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            var callbacks = new UnityEngine.Android.PermissionCallbacks();
            int actor = voiceActor;
            var original = invitation;
            void Refused(string _)
            {
                if (step == VoiceStep.Permission && actor == voiceActor && original == invitation) OfflineTalk();
            }
            callbacks.PermissionDenied += Refused;
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.Microphone, callbacks);
#else
            Application.RequestUserAuthorization(UserAuthorization.Microphone);
#endif
        }

        bool HasMicrophone()
        {
#if UNITY_EDITOR
            if (testClip != null) return true;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
            return Application.HasUserAuthorization(UserAuthorization.Microphone);
#endif
        }

        partial void VoiceUpdate()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (inPerson && LiveAdult() && (focus != checkedActor || now >= nextCheck))
            {
                checkedActor = focus;
                nextCheck = now + .35;
#if BLOCKIVERSE_ALPHA_DIALOGUE
                if (ReadInvitation() == null)
                {
                    if (step != VoiceStep.Off) CancelStory();
                    return;
                }
#endif
                if (!sync.KeepResidentListening(focus, (NpcKind)index) && step != VoiceStep.Off)
                {
                    CancelStory();
                    return;
                }
            }
            if (step == VoiceStep.Off) return;
            if (!CanContinue) { CancelStory(); return; }
            if (step == VoiceStep.Permission)
            {
                if (HasMicrophone() && Application.isFocused) Ready();
                else if (now - permissionStarted > 30) OfflineTalk();
                return;
            }
            if (step == VoiceStep.Speaking)
            {
                if (talking == null || !talking.ReplyPlaying(voiceActor)) Ready();
                return;
            }
            if (step is not (VoiceStep.Ready or VoiceStep.Recording)) return;
            if (!HasMicrophone()) { CancelStory(); return; }
            if (step == VoiceStep.Ready)
            {
                if (now >= resumeAfter && !trialComplete) StartCapture();
                return;
            }
            if (now - recordingStarted > 25 || captureVersion != NpcMemoryBook.Local.Revision)
            {
                // Silence, lost input and changed consent never leave a hot mic.
                CancelStory();
                return;
            }
            try { PollSpeech(now); }
            catch (Exception) { OfflineTalk(); }
        }

        void StartCapture()
        {
            StopSpeech();
            try
            {
#if UNITY_EDITOR
                if (testClip != null) microphone = testClip();
                else
#endif
                {
                    if (Microphone.devices.Length == 0 || Microphone.IsRecording(null)) { OfflineTalk(); return; }
                    Microphone.GetDeviceCaps(null, out int min, out int max);
                    int rate = Math.Max(min, NpcTurn.Frequency);
                    if (rate > 96000 || (max > 0 && rate > max)) { OfflineTalk(); return; }
                    microphone = Microphone.Start(null, true, NpcTurn.Seconds + 1, rate);
                    microphoneOpen = microphone != null;
                }
                if (microphone == null || microphone.frequency < NpcTurn.Frequency || microphone.frequency > 96000 ||
                    microphone.channels < 1 || microphone.channels > 2)
                {
                    OfflineTalk();
                    return;
                }
                frameSamples = microphone.frequency / NpcSpeechGate.FramesPerSecond;
                frame = new float[frameSamples * microphone.channels];
                gate = new NpcSpeechGate();
                bufferCursor = 0;
                step = VoiceStep.Recording;
                captureVersion = NpcMemoryBook.Local.Revision;
                recordingStarted = Time.realtimeSinceStartupAsDouble;
                Invalidate();
            }
            catch (Exception) { OfflineTalk(); }
        }

        void PollSpeech(double now)
        {
#if UNITY_EDITOR
            if (testClip != null)
            {
                // The offline fixture verifies the exact byte sequence, including
                // its known leading/trailing silence. Exercise the same gate first.
                while (bufferCursor + frameSamples <= microphone.samples)
                {
                    if (!microphone.GetData(frame, bufferCursor)) { CancelStory(); return; }
                    bufferCursor += frameSamples;
                    if (gate.Feed(frame)) break;
                }
                for (int i = 0; gate.Length == 0 && i < 30; i++) gate.Advance(0);
                if (gate.Length != 0) FinishCapture(0, microphone.samples);
                else CancelStory();
                return;
            }
#endif
            int cursor = Microphone.GetPosition(null);
            if (cursor < 0 || now - recordingStarted > 1 &&
                (!Microphone.IsRecording(null) || cursor == 0 && gate.Processed == 0))
            {
                CancelStory();
                return;
            }
            int available = (cursor - bufferCursor + microphone.samples) % microphone.samples;
            // A long stall may have discarded part of an utterance. Do not send a fragment.
            if (available > microphone.frequency) { CancelStory(); return; }
            while (available >= frameSamples)
            {
                if (!microphone.GetData(frame, bufferCursor)) { CancelStory(); return; }
                bufferCursor = (bufferCursor + frameSamples) % microphone.samples;
                available -= frameSamples;
                bool speaking = gate.Speaking;
                if (gate.Feed(frame))
                {
                    FinishCapture(gate.Start * frameSamples % microphone.samples, gate.Length * frameSamples);
                    return;
                }
                if (speaking != gate.Speaking) Invalidate();
            }
        }

        void StopCapture()
        {
            if (microphoneOpen)
            {
                try { Microphone.End(null); }
                catch (Exception) { /* The device may already have been removed. */ }
                microphoneOpen = false;
            }
            if (microphone != null) Destroy(microphone);
            microphone = null;
            if (frame != null) Array.Clear(frame, 0, frame.Length);
            frame = null;
            gate = null;
        }

        void FinishCapture(int offset, int count)
        {
            string audio = null;
            try
            {
                if (count > 0 && count <= NpcTurn.Seconds * microphone.frequency)
                {
                    var samples = new float[count * microphone.channels];
                    try
                    {
                        if (microphone.GetData(samples, offset))
                            audio = NpcTurn.EncodeSamples(samples, microphone.frequency, microphone.channels);
                    }
                    finally { Array.Clear(samples, 0, samples.Length); }
                }
            }
            catch (Exception) { audio = null; }
            finally { StopCapture(); }
            if (audio == null || !CanContinue || captureVersion != NpcMemoryBook.Local.Revision)
            {
                CancelStory();
                return;
            }
            step = VoiceStep.Sending;
            Invalidate();
            storyReader = StartCoroutine(VoiceRequest(audio));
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
        }

        string ConversationSite(NpcKind resident)
        {
            if (world?.Sites == null) return "on_the_road";
            var feet = Nearby(resident).Feet;
            int best = 14 * 14;
            string site = "on_the_road";
            foreach (string name in new[] { WorldSites.Inn, WorldSites.Landing, WorldSites.Dock, WorldSites.SurveyCellar,
                WorldSites.Village, WorldSites.Market, WorldSites.Shelter, WorldSites.Kiln })
            {
                if (!world.Sites.TryFind(name, out var p)) continue;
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
            storyReader = null;
            if (!CanContinue || !HasMicrophone() || captureVersion != NpcMemoryBook.Local.Revision)
            {
                CancelStory();
                yield break;
            }
            NpcTurnReply answer = null;
            if (pendingStory.result == UnityWebRequest.Result.Success && pendingStory.responseCode == 200 &&
                pendingStory.downloadedBytes <= NpcTurnReply.MaxPayload)
            {
                NpcTurnReply.TryRead(result.Json, kind, out answer);
                string next = pendingStory.GetResponseHeader("X-Blockiverse-Next");
                // Fail closed on a missing or unknown continuation signal.
                trialComplete = next != "ready";
            }
            if (!operation.isDone) pendingStory.Abort();
            pendingStory.Dispose();
            pendingStory = null;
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
            }
        }
    }
}
#endif
