#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using System;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        NpcHoldRecording recording;
        UiHoldPress hold;
        Button speak;
        string cappedAudio, heard;
        bool muted, invited;
        bool permissionPending;
        double permissionStarted;
        SceneBinding<BlockiverseFeedbackSettings> mixBinding;
        BlockiverseFeedbackSettings conversationMix;

        partial void VisitOpened(int id)
        {
            muted = false;
            invited = LiveAdult() && VoiceProvisioned();
        }

        partial void ConsentChanged()
        {
            invited = inPerson && LiveAdult() && VoiceProvisioned();
        }

        bool CanSpeak => invited && !awaitingReply && LiveAdult() &&
            CanReach(Nearby((NpcKind)index)) && sync.CanSpeakLocally(focus, (NpcKind)index);

        void OpenVoice()
        {
            if (step != VoiceStep.Off || !CanSpeak) return;
            muted = false;
            meetingRows.scrollOffset = Vector2.zero;
            bool opened = false;
            BeginTalk(focus, ref opened);
            if (!opened) line = "Voice unavailable. You can still use Talk.";
        }

        void ReturnToTalk()
        {
            CancelStory();
            ShowSection(VisitSection.Talk);
        }

        void Mute()
        {
            CancelStory();
            muted = true;
            line = "Microphone muted.";
        }

        void Option(string label, Action act) => Choice(meetingActions, label, act);

        partial void VoiceOptions(ref bool drawn)
        {
            if (step == VoiceStep.Off)
            {
                if (visitSection == VisitSection.Offers && CanSpeak)
                    Option(muted ? "Unmute" : "Speak", OpenVoice);
                return;
            }
            drawn = true;
            string name = guide.people[((NpcKind)index).ProfileIndex()].name;
            meetingTitle.text = name + " · Voice";
            meetingText.style.display = DisplayStyle.None;
            meetingStatus.text = step switch
            {
                VoiceStep.Ready => "Hold Speak to talk. Release to send.",
                VoiceStep.Recording => "Listening…",
                VoiceStep.Sending => "Thinking…",
                VoiceStep.Speaking => "Speaking",
                VoiceStep.Permission => "Waiting for microphone permission…",
                VoiceStep.Checking => "Checking voice…",
                VoiceStep.Offline => "Voice unavailable",
                VoiceStep.Complete => "The pilot has no live turns left.",
                VoiceStep.Confirm => "Check what I heard",
                _ => "Microphone off"
            };
            if (step is VoiceStep.Ready or VoiceStep.Recording or VoiceStep.Sending or VoiceStep.Speaking)
            {
                if (!string.IsNullOrEmpty(heard)) Note("You · " + heard);
                if (step == VoiceStep.Ready)
                {
                    Note("Up to 12 seconds per hold. Move off Speak to cancel.");
                    speak = rows.Next<Button>(meetingActions, "bv-hold-to-talk");
                    speak.text = "Speak";
                    speak.name = "bv-hold-to-talk";
                    speak.AddToClassList("hs-button");
                    hold = new UiHoldPress(speak, MenuController.Controls, StartCapture, ReleaseCapture);
                }
                else Choice(meetingActions, "Speak", () => { }).SetEnabled(false);
                Option("Mute", Mute);
                Option("Talk", ReturnToTalk);
            }
            else if (step == VoiceStep.Confirm)
            {
                if (!string.IsNullOrEmpty(heard)) Note("You · " + heard);
                Note(pendingIntent == SpokenIntent.BrokenCommitment ?
                    "Did you mean to break your promise?" : "Did you mean that as an insult?");
                Option("Yes", () => ConfirmHearing(true));
                Option("No", () => ConfirmHearing(false));
                Option("Mute", Mute);
            }
            else
            {
                if (step == VoiceStep.Checking) Choice(meetingActions, "Speak", () => { }).SetEnabled(false);
                if (step == VoiceStep.Offline) Note(offlineReason);
                else if (step == VoiceStep.Complete) Note("Recorded dialogue is still available.");
                else DrawVoiceSetup();
                Option("Talk offline", ReturnToTalk);
            }
        }

        partial void VoiceControlsReleased()
        {
            hold?.Dispose();
            hold = null;
            speak = null;
        }

        void Ready()
        {
            SetPermissionPending(false);
            mixBinding.Resolve(this, ref conversationMix);
            if (conversationMix != null) conversationMix.SetLiveDialogue(!trialComplete);
            pendingIntent = SpokenIntent.Neutral;
            step = trialComplete ? VoiceStep.Complete : VoiceStep.Ready;
            Invalidate();
        }

        void Answered()
        {
            pendingIntent = SpokenIntent.Neutral;
            step = VoiceStep.Speaking;
            Invalidate();
        }

        void Heard(string words)
        {
            if (string.IsNullOrWhiteSpace(words)) return;
            heard = words;
            Host?.Captions?.ShowTranscript(words);
        }

        void SetPermissionPending(bool active)
        {
            if (permissionPending == active) return;
            permissionPending = active;
            if (MenuController != null) MenuController.PermissionDialogOpen = active;
        }

        void RequestMicrophone()
        {
            if (step != VoiceStep.Consent || !CanContinue) { CancelStory(); return; }
            ConsentAccepted();
            step = VoiceStep.Permission;
            permissionStarted = Time.realtimeSinceStartupAsDouble;
            if (HasMicrophone()) { Ready(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            const string asked = "Blockiverse.MicrophoneRequested";
            if (BlockiversePlayerStorage.GetInt(asked) != 0) { PermissionDenied(); return; }
            BlockiversePlayerStorage.SetInt(asked, 1);
            BlockiversePlayerStorage.Save();
            SetPermissionPending(true);
            var callbacks = new UnityEngine.Android.PermissionCallbacks();
            Guid visit = visitIdentity;
            var original = invitation;
            callbacks.PermissionDenied += _ =>
            {
                if (step == VoiceStep.Permission && visit == visitIdentity && original == invitation)
                    PermissionDenied();
            };
            try
            {
                UnityEngine.Android.Permission.RequestUserPermission(
                    UnityEngine.Android.Permission.Microphone, callbacks);
            }
            catch (Exception) { PermissionDenied(); }
#else
            PermissionDenied();
#endif
        }

        void PermissionDenied()
        {
            CancelStory();
            line = "Microphone off. Use Talk or allow access in headset settings.";
        }

        bool HasMicrophone()
        {
#if UNITY_EDITOR
            return testClip != null;
#elif UNITY_ANDROID
            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
            return false;
#endif
        }

        void StartCapture()
        {
            if (step != VoiceStep.Ready || !CanContinue || !HasMicrophone() || muted || trialComplete)
            {
                hold?.Abort();
                return;
            }
            try
            {
                StopSpeech();
                Host?.Captions?.ClearVoice();
                heard = null;
                captureVersion = NpcMemoryBook.Local.Revision;
#if UNITY_EDITOR
                recording = new NpcHoldRecording(testClip);
#else
                recording = new NpcHoldRecording();
#endif
                step = VoiceStep.Recording;
                meetingStatus.text = "Listening…";
                meetingRows.Clear();
                Root.AddToClassList("npc-listening");
                speak.text = "Listening…";
                Host?.Captions?.SetRecording(true);
                PlayUiFeedback(BlockiverseAudioCue.ListenStart);
            }
            catch (Exception) { CancelStory(); }
        }

        string EndRecording(bool keep)
        {
            var source = recording;
            recording = null;
            if (source == null) return null;
            try { return keep ? source.Finish() : null; }
            catch (Exception) { return null; }
            finally
            {
                source.Dispose();
                Host?.Captions?.SetRecording(false);
                Root?.RemoveFromClassList("npc-listening");
                PlayUiFeedback(BlockiverseAudioCue.ListenStop);
            }
        }

        void StopCapture()
        {
            SetPermissionPending(false);
            hold?.Abort();
            cappedAudio = heard = null;
            EndRecording(false);
            Host?.Captions?.ClearVoice();
        }

        void ReleaseCapture(bool commit)
        {
            if (step != VoiceStep.Recording) return;
            bool send = commit && CanContinue && HasMicrophone() &&
                captureVersion == NpcMemoryBook.Local.Revision;
            string audio = cappedAudio ?? EndRecording(send);
            cappedAudio = null;
            if (!CanContinue) { CancelStory(); return; }
            if (!send || audio == null)
            {
                Ready();
                return;
            }
            step = VoiceStep.Sending;
            meetingStatus.text = "Thinking…";
            Invalidate();
            storyReader = StartCoroutine(VoiceRequest(audio));
        }

        void UpdateHold(double now)
        {
            if (step == VoiceStep.Permission)
            {
                if (HasMicrophone() && Application.isFocused) Ready();
                else if (now - permissionStarted > 30) PermissionDenied();
                return;
            }
            if (step is VoiceStep.Ready or VoiceStep.Recording or VoiceStep.Sending or VoiceStep.Speaking or VoiceStep.Confirm)
            {
                if (!HasMicrophone() || captureVersion != NpcMemoryBook.Local.Revision) { CancelStory(); return; }
            }
            if (step == VoiceStep.Speaking)
            {
                if ((talking == null || !talking.ReplyPlaying(voiceActor)) && FinishReply()) Ready();
                return;
            }
            hold?.Tick();
            GetPresenter()?.Attend(voiceActor, recording != null, step == VoiceStep.Sending);
            if (recording == null) return;
            try
            {
                if (!recording.Full(now)) return;
                cappedAudio = EndRecording(true);
                if (cappedAudio == null) { hold?.Abort(); return; }
                speak.text = "Release";
                meetingStatus.text = "12 seconds · Release to send";
            }
            catch (Exception) { CancelStory(); }
        }
    }
}
#endif
