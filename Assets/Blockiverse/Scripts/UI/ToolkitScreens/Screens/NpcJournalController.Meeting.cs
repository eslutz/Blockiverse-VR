using System.Collections.Generic;
using Blockiverse.Npc;
using Blockiverse.Survival;
using UnityEngine;
using UnityEngine.UIElements;
using Group = Blockiverse.Npc.VisitSection;
using R = Blockiverse.Npc.NpcRequest;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        Label meetingTitle, meetingStatus, meetingText;
        VisualElement meetingPanel, meetingActions;
        ScrollView meetingRows;
        readonly List<NpcMenuItem> menu = new();
        readonly List<NpcMenuItem> live = new();
        Group visitSection;
        bool inPerson, withinReach;
        ItemId offeredItem;
        WorldSpaceUiPlacementController visitPlacement;

        void StartMeeting(int id)
        {
            focus = id;
            inPerson = true;
            visitIdentity = System.Guid.NewGuid();
            lastStory = null;
            ShowSection(Group.Offers);
            visitPlacement = GetComponent<WorldSpaceUiPlacementController>();
            Root.AddToClassList("npc-meeting");
            SetInputSurface(meetingPanel);
            // One reading pose for the entire conversation. Paging never tracks the head.
            if (visitPlacement != null) visitPlacement.PlaceConversation(true);
            if (((NpcKind)index).Named()) VisitOpened(id);
        }

        void RestoreJournal()
        {
            if (!inPerson) return;
            inPerson = false;
            pendingQuestion?.Cancel();
            visitIdentity = System.Guid.Empty;
            Root?.RemoveFromClassList("npc-meeting");
            Root?.RemoveFromClassList("npc-listening");
            SetInputSurface(null);
            if (visitPlacement != null) visitPlacement.SetReadingDistance(true);
        }

        // Leave closes the local card. NpcRequest.Leave is a different, confirmed action.
        void Leave() => MenuController?.ClosePeopleScreen();

        bool CanReach(in NpcView near) => near.Id != 0 && near.Id == focus &&
            sync != null && world != null && sync.TryGetLocalFeet(out var feet) &&
            NpcReach.CanInteract(world.World, world.Registry, feet, near.InteractionCell);

        bool RefreshMeetingTarget()
        {
            var near = Nearby((NpcKind)index);
            if (near.Id != focus)
            {
                Leave();
                return false;
            }
            if (near.Kind.Named() && AcceptsInput) GetPresenter()?.Attend(focus, false, false);
            dirty |= near.Flags != nearbyFlags || withinReach != CanReach(near) ||
                offeredItem != sync.EquippedItem.ItemId;
            return true;
        }

        void BuildRows(in NpcView near, List<NpcMenuItem> rows)
        {
            var kind = near.Kind;
            if (kind.Named())
                NpcMenu.Resident(kind, Record, LiveAdult(), near.Mine, sync.EquippedItem.ItemId, rows);
            else
                NpcMenu.Care(near, sync.LocalInventory?.CountOf(NpcCatalog.Food(kind)) > 0, rows);
        }

        void ShowSection(Group next)
        {
            visitSection = next;
            pendingQuestion?.Cancel();
            line = null;
            storyPage = 0;
            meetingRows.scrollOffset = Vector2.zero;
            Invalidate();
        }

        bool HasRows(Group group)
        {
            foreach (var entry in menu)
                if (entry.Section == group) return true;
            return false;
        }

        void Navigate(VisualElement parent, string title, Group group)
        {
            var button = Choice(parent, title, () => ShowSection(group));
            button.name = "bv-section-" + group;
        }

        void Note(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var note = rows.Next<Label>(meetingRows);
            note.pickingMode = PickingMode.Ignore;
            note.enableRichText = false;
            note.text = text;
            note.AddToClassList("npc-note");
        }

        void DrawMeeting()
        {
            var kind = (NpcKind)index;
            var near = Nearby(kind);
            if (near.Id != focus) { Leave(); return; }
            nearbyId = near.Id;
            nearbyFlags = near.Flags;
            offeredItem = sync.EquippedItem.ItemId;
            withinReach = CanReach(near);
            BuildRows(near, menu);
            if (visitSection >= Group.Kindness && !HasRows(visitSection)) visitSection = Group.More;
            var person = kind.Named() ? guide.people[kind.ProfileIndex()] : null;
            string title = person == null ? NpcCatalog.Get(kind).Name : person.name + " · " + person.role;
            meetingTitle.text = visitSection == Group.Offers ? title :
                (person?.name ?? title) + " · " + SectionName(visitSection);
            meetingStatus.text = !withinReach ? "Move closer" : VisitStatus(near);
            meetingText.text = "";
            if (line != null)
                meetingText.text = talking != null && ReferenceEquals(line, replyText) ? replyDetail ?? "" : line;
            meetingText.style.display = string.IsNullOrEmpty(meetingText.text) ? DisplayStyle.None : DisplayStyle.Flex;
            bool handled = false;
            if (person != null) VoiceOptions(ref handled);
            if (!handled)
            {
                if (visitSection == Group.Talk)
                    DrawQuestions(kind, near);
                else
                {
                    foreach (var item in menu)
                        if (item.Section == visitSection) Offer(kind, item);
                    if (visitSection == Group.More && person != null)
                    {
                        foreach (var group in VisitGroups)
                            if (HasRows(group)) Navigate(meetingRows, SectionName(group), group);
                    }
                    if (visitSection >= Group.Kindness) Note(SectionNotes(kind, visitSection));
                    if (visitSection == Group.Offers && person == null && !HasRows(Group.Offers))
                        Note(CareNotes(near));
                }
                if (visitSection == Group.Offers)
                {
                    if (person != null) Navigate(meetingActions, "Talk", Group.Talk);
                    if (person != null || HasRows(Group.More)) Navigate(meetingActions, "More", Group.More);
                }
                else Navigate(meetingActions, "Back", visitSection >= Group.Kindness ? Group.More : Group.Offers);
            }
            Choice(meetingActions, "Leave", Leave).name = "bv-visit-leave";
        }

        void Offer(NpcKind kind, NpcMenuItem row)
        {
            string title = ActionTitle(kind, row.Request);
            var token = visitIdentity;
            int roster = Record.proposed, consent = Record.consent;
            void Submit()
            {
                if (!inPerson || token != visitIdentity || sync == null || !IsVisible) return;
                var near = Nearby(kind);
                if (!CanReach(near)) { line = "Move closer."; Invalidate(); return; }
                BuildRows(near, live);
                foreach (var item in live)
                {
                    if (item.Section != row.Section || item.Request != row.Request || row.Confirm != item.Confirm) continue;
                    if (row.Section == Group.Plans && (roster != Record.proposed || consent != Record.consent)) break;
                    if (ActionTitle(kind, row.Request) != title) break;
                    Send(focus, row.Request);
                    Invalidate();
                    return;
                }
                line = "That choice has changed. Take another look.";
                Invalidate();
            }

            var button = Choice(meetingRows, withinReach ? title : "Move closer", () =>
            {
                if (!withinReach || awaitingReply) return;
                if (row.Confirm)
                    MenuController?.RequestConfirm(Confirmation(kind, row.Request, title), title, "Cancel",
                        accepted => { if (accepted) Submit(); });
                else Submit();
            });
            button.name = "bv-offer-" + row.Request;
            button.SetEnabled(withinReach && !awaitingReply);
        }
    }
}
