using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        NpcKnowledge knowledge;
        string lastStory;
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
            foreach (var row in menu)
                if (row.Request == NpcRequest.Talk) Offer(kind, row);
            if (pendingQuestion == null || pendingQuestion.Finished || questionSpeaker != kind)
            {
                pendingQuestion?.Cancel();
                selection++;
                questionSpeaker = kind;
                pendingQuestion = new NpcDialogueTurn(CurrentQuestion(kind));
            }
            var target = CurrentQuestion(kind);
            var questions = new List<(string title, System.Action ask)>();
            if (TopicsAvailable(kind))
                foreach (var item in knowledge.Choices(StoryContext(kind, near)))
                {
                    var proposal = new NpcDialogueTurn.Proposal(target, item.id, NpcDialogueTurn.Gesture.Nod);
                    questions.Add((Question(item.scene), () => AskStory(kind, proposal)));
                }
            foreach (var subject in NpcCatalog.Residents)
            {
                if (string.IsNullOrEmpty(guide.Account(Record, kind, subject))) continue;
                var name = guide.people[subject.ProfileIndex()].name.Split(' ')[0];
                questions.Add(("Ask about " + name, () =>
                {
                    if (!PlayAccount(focus, kind, subject, out _)) line = "Move closer and try again.";
                    else line = null;
                }));
            }
            const int perPage = 3;
            int pages = Mathf.Max(1, (questions.Count + perPage - 1) / perPage);
            storyPage = Mathf.Min(storyPage, pages - 1);
            if (pages > 1) meetingTitle.text += $" · {storyPage + 1} / {pages}";
            for (int i = storyPage * perPage; i < Mathf.Min(questions.Count, (storyPage + 1) * perPage); ++i)
            {
                var choice = questions[i];
                Choice(meetingRows, withinReach ? choice.title : "Move closer", choice.ask)
                    .SetEnabled(withinReach && !awaitingReply);
            }
            if (pages > 1) Choice(meetingActions, "More topics", () =>
            {
                storyPage = (storyPage + 1) % pages;
                meetingRows.scrollOffset = Vector2.zero;
            });
        }

        void AskStory(NpcKind kind, NpcDialogueTurn.Proposal question)
        {
            if (visitSection != VisitSection.Talk || !inPerson || !IsVisible || (NpcKind)index != kind) return;
            StopSpeech();
            var near = Nearby(kind);
            line = "Move closer and try again.";
            if (!CanReach(near)) return;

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
