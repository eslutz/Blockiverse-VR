using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.UIElements;
using Topic = Blockiverse.Npc.NpcMenuTopic;

namespace Blockiverse.UI
{
    // Keep the NPC, not a full book, in front of the player. Reuse the journal's
    // single focus owner, authority checks, speech cleanup and interaction callbacks.
    public sealed partial class NpcJournalController
    {
        Label meetingTitle, meetingText;
        VisualElement meetingActions;
        bool inPerson, expanded, positioned;
        BoxCollider visitCollider;
        Vector3 fullSize;
        int? journalLayer;

        void UseVisitLayer()
        {
            journalLayer ??= gameObject.layer;
            gameObject.layer = Blockiverse.Core.BlockiverseProject.ConversationLayerIndex;
        }
        WorldSpaceUiPlacementController visitPlacement;

        void StartMeeting(int id)
        {
            if (inPerson) return;
            focus = id;
            inPerson = true;
            UseVisitLayer();
            asking = false;
            visitIdentity = System.Guid.NewGuid();
            lastStory = null;
            topic = Topic.Main;
            connections = false;
            visitPlacement = GetComponent<WorldSpaceUiPlacementController>();
            visitCollider = GetComponent<BoxCollider>();
            if (visitCollider != null) fullSize = visitCollider.size;
            Root.AddToClassList("npc-meeting");
            var router = MenuController?.Router;
            if (router != null && router.ActiveScreen.PauseGame)
                router.ReplaceScreen(new ScreenRoute(MenuActions.PeopleScreen));
            Invalidate();
        }

        void StartVoice(int id)
        {
            StartMeeting(id);
            bool handled = false;
            BeginTalk(id, ref handled);
            if (!handled) Send(id, NpcRequest.Talk);
        }

        void ResizeVisit(bool large)
        {
            if (positioned && expanded == large) return;
            positioned = true;
            expanded = large;
            Root.EnableInClassList("npc-reading", large);
            if (visitCollider != null)
                visitCollider.size = new Vector3(large ? 7.8f : 6.8f, large ? 4.3f : 1.88f, fullSize.z);
            if (visitPlacement != null) visitPlacement.PlaceConversation(large);
        }

        void RestoreJournal()
        {
            if (journalLayer.HasValue) gameObject.layer = journalLayer.Value;
            journalLayer = null;
            if (!inPerson) return;
            inPerson = positioned = false;
            pendingQuestion?.Cancel();
            visitIdentity = System.Guid.Empty;
            Root?.RemoveFromClassList("npc-meeting");
            Root?.RemoveFromClassList("npc-reading");
            Root?.RemoveFromClassList("npc-listening");
            Root?.RemoveFromClassList("npc-asking");
            if (visitCollider != null) visitCollider.size = fullSize;
            if (visitPlacement != null) visitPlacement.SetReadingDistance(true);
        }

        void OpenBook()
        {
            CancelStory();
            RestoreJournal();
            if (visitPlacement != null) visitPlacement.Recenter();
            var router = MenuController?.Router;
            if (router != null && !router.ActiveScreen.PauseGame)
                router.ReplaceScreen(new ScreenRoute(MenuActions.PeopleScreen, pauseGame: true));
            notes.scrollOffset = Vector2.zero;
            Invalidate();
        }

        void Leave() => MenuController?.ClosePeopleScreen();

        void DrawMeeting()
        {
            var kind = (NpcKind)index;
            var person = guide.people[kind.ProfileIndex()];
            var near = Nearby(kind);
            nearbyId = near.Id;
            nearbyFlags = near.Flags;
            meetingTitle.text = person.name + "   ·   " + person.role;
            meetingText.text = "";
            Root.RemoveFromClassList("npc-listening");
            Root.EnableInClassList("npc-asking", asking);
            if (asking)
            {
                DrawQuestions(kind, near);
                return;
            }
            bool drawn = false;
            VoiceOptions(ref drawn);
            if (drawn) return;
            ResizeVisit(false);
            if (talking == null && !string.IsNullOrEmpty(line))
                meetingText.text = ReferenceEquals(line, replyText) ? replySpoken ?? string.Empty : line;
            Choice(meetingActions, "Talk", () => StartVoice(focus), true);
            if (TopicsAvailable(kind))
                Choice(meetingActions, "Ask", () =>
                {
                    StopSpeech();
                    asking = true;
                    storyPage = 0;
                    line = null;
                });
            Choice(meetingActions, "Journal", OpenBook);
            Choice(meetingActions, "Leave", Leave);
        }
    }
}
