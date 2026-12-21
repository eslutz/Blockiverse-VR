using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        NpcKnowledge knowledge;
        string lastStory;
        bool asking;
        int storyPage;
        System.Guid visitIdentity;
        long selection, journalRevision;
        NpcDialogueTurn pendingQuestion;
        NpcKind questionSpeaker;

        NpcDialogueTurn.Identity CurrentQuestion(NpcKind speaker) =>
            new(Application.identifier, Record.key ?? "local", visitIdentity, focus, speaker,
                selection, journalRevision);

        bool TopicsAvailable(NpcKind kind)
        {
            if (!new NpcKnowledge.Context(kind, Record).Allows("met")) return false;
            if (knowledge == null)
            {
                var source = Resources.Load<TextAsset>("People/stories");
                if (source != null) knowledge = JsonUtility.FromJson<NpcKnowledge>(source.text);
            }
            return knowledge?.version == NpcKnowledge.Version;
        }

        NpcKnowledge.Context StoryContext(NpcKind kind, NpcView near)
        {
            bool night = WorldConstants.IsNight(world.WorldTimeClock?.NormalizedTime ?? .25f);
            var weather = world.TryEvaluateEnvironment(near.Feet, out var now)
                ? now.Precipitation : PrecipitationKind.None;
            return new NpcKnowledge.Context(kind, Record, night, weather, lastStory);
        }

        void DrawQuestions(NpcKind kind, NpcView near)
        {
            ResizeVisit(true);
            // A redraw keeps the open turn. Only an answer, a cancellation or a new
            // speaker starts another, so a refresh cannot invalidate the buttons.
            if (pendingQuestion == null || pendingQuestion.Finished || questionSpeaker != kind)
            {
                pendingQuestion?.Cancel();
                selection++;
                questionSpeaker = kind;
                pendingQuestion = new NpcDialogueTurn(CurrentQuestion(kind));
            }
            var target = CurrentQuestion(kind);
            var choices = knowledge.Choices(StoryContext(kind, near)).ToList();
            // Three replies above three navigation buttons. Keep follow-ups next to
            // the original question so the continuation is visible straight away.
            const int perPage = 3;
            int pages = Mathf.Max(1, (choices.Count + perPage - 1) / perPage);
            storyPage = Mathf.Min(storyPage, pages - 1);
            meetingTitle.text += $"    {storyPage + 1} / {pages}";
            meetingText.text = line ?? (choices.Count == 0 ? "Let’s talk another time." : "What would you like to ask about?");
            for (int i = storyPage * perPage; i < Mathf.Min(choices.Count, (storyPage + 1) * perPage); ++i)
            {
                var item = choices[i];
                Choice(meetingActions, Question(item.scene), () => AskStory(kind,
                    new NpcDialogueTurn.Proposal(target, item.id, NpcDialogueTurn.Gesture.Nod)));
            }
            if (pages > 1) Choice(meetingActions, "More topics", () => storyPage = (storyPage + 1) % pages);
            Choice(meetingActions, "Back", () =>
            {
                StopSpeech();
                line = lastStory = null;
                asking = false;
            });
            Choice(meetingActions, "Leave", Leave);
        }

        void AskStory(NpcKind kind, NpcDialogueTurn.Proposal question)
        {
            if (!asking || !inPerson || !IsVisible || (NpcKind)index != kind) return;
            StopSpeech();
            var near = Nearby(kind);
            var viewer = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            line = "Move closer and try again.";
            if (near.Id <= 0 || near.Id != focus || viewer == null || world.World == null) return;
            var eye = viewer.transform.position;
            var from = new BlockPosition(Mathf.FloorToInt(eye.x), Mathf.FloorToInt(eye.y), Mathf.FloorToInt(eye.z));
            var to = NpcNavigation.Offset(near.InteractionCell, 0, 1, 0);
            if (NpcNavigation.Distance2(from, to) > NpcCatalog.Reach * NpcCatalog.Reach ||
                !NpcNavigation.Clear(world.World, world.Registry, from, to)) return;

            // Re-query at selection time. No trade, quest, relationship or other RPC.
            var selected = pendingQuestion.Read(CurrentQuestion(kind), question, knowledge, StoryContext(kind, near));
            if (selected == null) { line = "Let’s talk about something else."; return; }
            var presenter = GetPresenter();
            if (presenter != null && presenter.PlayLine(focus, kind, selected.text, Record.Feelings(kind).mood, "nod"))
            {
                talking = presenter;
                line = "";
            }
            else
            {
#if UNITY_EDITOR || DEBUG
                line = selected.text;
#else
                line = "Let’s talk another time.";
                return;
#endif
            }
            lastStory = selected.id;
            if (selected.scene == "history") storyPage = 1;
        }

        static string Question(string scene) => scene switch
        {
            "light" => "Light and danger",
            "work" => "Your work",
            "history" => "Your past",
            "followup" => "Tell me more",
            "limits" => "Who could help?",
            "task" => "The task",
            "aftermath" => "What changed?",
            "welcome" => "Catching up",
            "rain" => "The rain",
            "night" => "After dark",
            "winter" => "The snow",
            "repair" => "Making it right",
            "partner" => "Your first walk",
            "rumor" => "Old tunnels?",
            _ => "Local stories"
        };
    }
}
