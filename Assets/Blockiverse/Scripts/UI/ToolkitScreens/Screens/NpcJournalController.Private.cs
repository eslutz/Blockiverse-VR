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
        bool visitHidden, pressHeld, restoreCollider;

        void HideVisit(bool hidden)
        {
            if (visitHidden == hidden) return;
            visitHidden = hidden;
            if (hidden) pressHeld = MenuController?.IsUiPressHeld == true;
            if (meetingTitle != null)
                meetingTitle.parent.style.display = hidden ? UnityEngine.UIElements.DisplayStyle.None :
                    new UnityEngine.UIElements.StyleEnum<UnityEngine.UIElements.DisplayStyle>(UnityEngine.UIElements.StyleKeyword.Null);
            if (visitCollider == null) return;
            if (hidden) restoreCollider = visitCollider.enabled;
            visitCollider.enabled = !hidden && restoreCollider;
        }
        string voiceRoute, offlineReason;
        string previousReply;
        double resumeAfter, nextCheck;
        int frameSamples, bufferCursor, checkedActor, heardMs;
        float[] frame;
        NpcSpeechGate gate;
        bool microphoneOpen, interrupted;
        NpcDuplexBuffer duplex;
        SceneBinding<BlockiverseFeedbackSettings> mixBinding;
        BlockiverseFeedbackSettings conversationMix;
        double lastInput;
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject recorder;
        bool nativeEcho;
#endif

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

        bool CanContinue => step != VoiceStep.Off && IsVisible && inPerson && AcceptsInput && voiceActor > 0 && LiveAdult() &&
            invitation != null && page == Page.People && Nearby((NpcKind)index).Id == voiceActor &&
            sync.CanSpeakLocally(voiceActor, (NpcKind)index);

        void AbortTurn()
        {
            if (storyReader != null) StopCoroutine(storyReader);
            storyReader = null;
            pendingStory?.Abort();
            pendingStory?.Dispose();
            pendingStory = null;
        }

        void InterruptReply(double now)
        {
            // Cancel only this answer, never the microphone or the user's pre-roll.
            heardMs = step == VoiceStep.Speaking && previousReply != null && talking != null
                ? talking.PlayedMilliseconds(voiceActor) : 0;
            AbortTurn();
            StopSpeech();
            previousReply = null;
            interrupted = true;
            step = VoiceStep.Recording;
            recordingStarted = now;
            Invalidate();
        }

        bool OpenDuplex()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                recorder = new AndroidJavaObject("dev.blockiverse.pilot.PilotMicrophone");
                nativeEcho = recorder.Call<bool>("hasEchoControl");
                duplex = new NpcDuplexBuffer();
                captureVersion = NpcMemoryBook.Local.Revision;
                lastInput = recordingStarted = Time.realtimeSinceStartupAsDouble;
                step = VoiceStep.Recording;
                Invalidate();
                return true;
            }
            catch (Exception) { StopCapture(); }
#endif
            return false;
        }

        void ListenDuringTurn(double now)
        {
            if (!HasMicrophone() || captureVersion != NpcMemoryBook.Local.Revision ||
                now - lastInput > 1 || (step == VoiceStep.Recording && now - recordingStarted > 25))
            {
                CancelStory();
                return;
            }
            if (step == VoiceStep.Speaking && (talking == null || !talking.ReplyPlaying(voiceActor)))
            {
                step = VoiceStep.Recording;
                recordingStarted = now;
                Invalidate();
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            for (int i = 0; i < 25; i++)
            {
                short[] samples = recorder.Call<short[]>("poll");
                if (samples == null) return;
                lastInput = now;
                string phrase;
                try { phrase = duplex.Push(samples, step == VoiceStep.Speaking, nativeEcho); }
                finally { Array.Clear(samples, 0, samples.Length); }
                if (step is VoiceStep.Sending or VoiceStep.Speaking)
                {
                    if (!duplex.Interrupt) continue; // Too brief to be a deliberate interruption.
                    InterruptReply(now);
                }
                if (phrase == null) continue;
                step = VoiceStep.Sending;
                Invalidate();
                storyReader = StartCoroutine(VoiceRequest(phrase));
                return;
            }
            // A stalled main thread may have lost samples. Never submit a fragment.
            CancelStory();
#endif
        }

        partial void CancelStory()
        {
            if (conversationMix != null) conversationMix.SetLiveDialogue(false);
            HideVisit(false);
            bool hadVoice = step != VoiceStep.Off;
            if (hadVoice && sync != null) sync.StopResidentListening(voiceActor);
            step = VoiceStep.Off;
            AbortTurn();
            interrupted = false;
            heardMs = 0;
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
            HideVisit(true);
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
            // Only show the card when a decision is needed, never for turn progress.
            HideVisit(step is not (VoiceStep.Consent or VoiceStep.Offline or VoiceStep.Complete or VoiceStep.Confirm));
            if (visitHidden) return;
            ResizeVisit(step == VoiceStep.Consent);
            meetingTitle.text = name;
            void Option(string label, Action act) => Choice(meetingActions, label, act);
            switch (step)
            {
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
                        "longer for safety or legal reasons. No audio saved. Enrolled PC review may save encrypted text for seven days. Avoid personal details.\n\n" +
                        "Mic on during Talk. Pause to send. Tap the speaker or walk away to stop. Allow this chat?";
                    Option("I agree", RequestMicrophone);
                    Option("Talk offline", OfflineTalk);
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
            mixBinding.Resolve(this, ref conversationMix);
            if (conversationMix != null) conversationMix.SetLiveDialogue(!trialComplete);
            pendingIntent = SpokenIntent.Neutral;
            step = trialComplete ? VoiceStep.Complete : VoiceStep.Ready;
            resumeAfter = Time.realtimeSinceStartupAsDouble + .10;
            Invalidate();
        }

        void Answered()
        {
            pendingIntent = SpokenIntent.Neutral;
            step = VoiceStep.Speaking;
            if (trialComplete) StopCapture();
            else if (duplex != null && talking != null)
            {
                var reference = talking.SpeechReference(voiceActor, out int rate);
                if (reference == null) StopCapture();
                else
                {
                    duplex.Playback(reference, rate);
                    Array.Clear(reference, 0, reference.Length);
                }
            }
            Invalidate();
        }

        void RequestMicrophone()
        {
            if (!CanContinue || step != VoiceStep.Consent) { CancelStory(); return; }
            step = VoiceStep.Permission;
            permissionStarted = Time.realtimeSinceStartupAsDouble;
            if (HasMicrophone()) { Ready(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            const string asked = "Blockiverse.MicrophoneRequested";
            if (PlayerPrefs.GetInt(asked) != 0) { OfflineTalk(); return; }
            PlayerPrefs.SetInt(asked, 1);
            PlayerPrefs.Save();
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
            if (visitHidden && MenuController != null)
            {
                bool held = MenuController.IsUiPressHeld;
                if (held && !pressHeld && MenuController.PointsAtResident(voiceActor))
                {
                    CancelStory();
                    Leave();
                    return;
                }
                pressHeld = held;
            }
            if (step == VoiceStep.Permission)
            {
                if (HasMicrophone() && Application.isFocused) Ready();
                else if (now - permissionStarted > 30) OfflineTalk();
                return;
            }
            if (step is VoiceStep.Ready or VoiceStep.Recording or VoiceStep.Sending)
                GetPresenter()?.Attend(voiceActor, step == VoiceStep.Recording && (duplex?.Speaking ?? gate?.Speaking) == true,
                    step == VoiceStep.Sending);
            if (duplex != null)
            {
                try { ListenDuringTurn(now); }
                catch (Exception) { OfflineTalk(); }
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
            if (OpenDuplex()) return;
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
                if (gate.Feed(frame))
                {
                    FinishCapture(gate.Start * frameSamples % microphone.samples, gate.Length * frameSamples);
                    return;
                }
            }
        }

        void StopCapture()
        {
            duplex?.Reset();
            duplex = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (recorder != null)
            {
                try { recorder.Call("close"); }
                catch (AndroidJavaException) { /* Disconnected during shutdown. */ }
                recorder.Dispose();
                recorder = null;
            }
#endif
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
                turn.context.interrupted = interrupted;
                turn.context.heardMs = heardMs;
                heardMs = 0;
                interrupted = false;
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
            if (duplex != null && pendingStory.result == UnityWebRequest.Result.Success &&
                pendingStory.responseCode == 204)
            {
                storyReader = null;
                pendingStory.Dispose();
                pendingStory = null;
                recordingStarted = Time.realtimeSinceStartupAsDouble;
                step = VoiceStep.Recording;
                Invalidate();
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
                StopCapture();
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
