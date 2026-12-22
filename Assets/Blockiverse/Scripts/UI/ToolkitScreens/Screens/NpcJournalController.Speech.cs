using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        int pendingSpeaker;
        NpcWorldPresenter talking;

        void StopSpeech()
        {
            pendingSpeaker = 0;
            if (talking != null) talking.StopLine();
            talking = null;
        }

        NpcWorldPresenter GetPresenter() =>
            world != null && world.Presentation is BlockiverseWorldPresentation visuals && visuals != null
                ? visuals.GetComponent<NpcWorldPresenter>() : null;

        // Both the local Connections tab and the optional pilot select
        // the same reviewed line. No quest, social event or memory is created.
        bool PlayAccount(int id, NpcKind speaker, NpcKind subject, out string words)
        {
            words = null;
            if (!inPerson || page != Page.People || (NpcKind)index != speaker || id != focus ||
                !CanReach(Nearby(speaker))) return false;
            var account = guide.Account(Record, speaker, subject);
            var presenter = GetPresenter();
            if (string.IsNullOrEmpty(account) || presenter == null) return false;
            StopSpeech();
            if (!presenter.PlayLine(id, speaker, account, Record.Feelings(speaker).mood, "nod")) return false;
            talking = presenter;
            words = account;
            return true;
        }

        void PlayAuthored(NpcResult result)
        {
            var kind = (NpcKind)index;
            if (!inPerson || page != Page.People || !kind.Named() || focus != result.Actor ||
                !CanReach(Nearby(kind))) return;
            var presenter = GetPresenter();
            if (presenter == null) return;
            NpcMood mood = Record.Feelings(kind).mood;
            string gesture = mood switch
            {
                NpcMood.Delighted or NpcMood.Playful => "smile",
                NpcMood.Grateful => "nod",
                NpcMood.Uneasy or NpcMood.Reflective => "consider",
                NpcMood.Hurt or NpcMood.Angry => "still",
                _ => result.Accepted ? "nod" : "shrug"
            };
            if (presenter.PlayLine(result.Actor, kind, result.Spoken, mood, gesture)) talking = presenter;
        }

#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
        bool SpeakGenerated(int actor, NpcKind kind, NpcTurnReply answer)
        {
            StopSpeech();
            var presenter = GetPresenter();
            if (presenter == null || Nearby(kind).Id != actor) return false;
            NpcMood mood = NpcWorldPresenter.VoiceMood(answer.Emotion);
            var clip = AudioClip.Create("Private reply", answer.Samples.Length, 1, NpcTurnReply.Frequency, false);
            bool written = clip != null && clip.SetData(answer.Samples, 0);
            var motion = written ? new NpcSpeechMotion(answer.Samples, answer.Mouth) : null;
            System.Array.Clear(answer.Samples, 0, answer.Samples.Length);
            if (!written || !presenter.PlayLine(actor, kind, answer.Line, mood, answer.Gesture, clip, motion))
            {
                if (clip != null) Destroy(clip);
                return false;
            }
            talking = presenter;
            return true;
        }
#endif
    }
}
