using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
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
            if (id <= 0 || page != Page.People || (NpcKind)index != speaker) return false;
            var near = Nearby(speaker);
            if (near.Id != id) return false;
            var account = guide.Account(Record, speaker, subject);
            var presenter = GetPresenter();
            var viewer = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            if (string.IsNullOrEmpty(account) || presenter == null || viewer == null || world.World == null) return false;
            var eye = viewer.transform.position;
            var from = new BlockPosition(Mathf.FloorToInt(eye.x), Mathf.FloorToInt(eye.y), Mathf.FloorToInt(eye.z));
            var to = NpcNavigation.Offset(near.Feet, 0, 1, 0);
            if (NpcNavigation.Distance2(from, to) > NpcCatalog.Reach * NpcCatalog.Reach ||
                !NpcNavigation.Clear(world.World, world.Registry, from, to)) return false;
            StopSpeech();
            if (!presenter.PlayLine(id, speaker, account, Record.Feelings(speaker).mood, "nod")) return false;
            talking = presenter;
            words = account;
            return true;
        }

        void PlayAuthored(NpcResult result)
        {
            // A hand-in on Tasks still belongs to the nearby resident. Never
            // interpret a quest ID or an equipment slot as an actor kind.
            NpcKind? speaker = page switch
            {
                Page.People => (NpcKind)index,
                Page.Tasks => NpcCatalog.StoryOwner((NpcQuest)index),
                _ => null
            };
            if (speaker is not NpcKind kind || !kind.Named() || Nearby(kind).Id != result.Actor) return;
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
            if (presenter.PlayLine(result.Actor, kind, result.Line, mood, gesture)) talking = presenter;
        }

#if UNITY_EDITOR || ((DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE) || BLOCKIVERSE_ALPHA_DIALOGUE)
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
