using System;
using System.Collections.Generic;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.MetaPlatform;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    [Serializable]
    public sealed class NpcGuide
    {
        [Serializable]
        public sealed class Bio
        {
            public string id, name, gender, role, location, quote, bio, look, schedule, service, quest, objective, reward, tip, wish;
            public string voice, delivery, personality;
            public int age, height;
        }

        [Serializable]
        public sealed class Bond
        {
            public int a, b;
            public string title, text, fromA, fromB;
        }

        [Serializable]
        public sealed class Story { public string title, description; }

        public Bio[] people;
        public Bond[] links;
        public Story joint;

        public string Account(NpcProfile journal, NpcKind speaker, NpcKind subject)
        {
            if (speaker == subject || !speaker.Named() || !subject.Named() ||
                !journal.Knows(speaker) || !journal.Knows(subject) ||
                journal.Feelings(speaker).Standing == Blockiverse.Npc.Bond.Hostile) return null;
            int from = speaker.ProfileIndex(), to = subject.ProfileIndex();
            foreach (var bond in links)
            {
                if (bond.a == from && bond.b == to) return bond.fromA;
                if (bond.b == from && bond.a == to) return bond.fromB;
            }
            return null;
        }

        public static NpcGuide Load()
        {
            var text = Resources.Load<TextAsset>("People/guide");
            return text == null ? null : JsonUtility.FromJson<NpcGuide>(text.text);
        }
    }

    [UiToolkitScreen(MenuActions.PeopleScreen, "Assets/Blockiverse/UI/Documents/NpcJournal.uxml",
        1100, 780, UiToolkitPlacementProfile.Menu)]
    public sealed partial class NpcJournalController : UiToolkitScreenController
    {
        enum Page { People, Wildlife, Tasks, Memories, Guide }
        Page page;
        readonly Dictionary<Page, (int Index, bool Bonds, int Connection, Vector2 List, Vector2 Notes)> bookmarks = new();
        int index, focus, nearbyId;
        long observed;
        byte nearbyFlags;
        bool connections, dirty;
        int connectionPage;
        string line;
        // The last reply's journal text and its spoken part. The meeting card shows only what was said.
        string replyText, replyDetail;
        NpcGuide guide;
        MultiplayerSurvivalSync sync;
        CreativeWorldManager world;
        Button close;
        VisualElement options;
        ToggleButtonGroup tabs;
        // Styles attached to the rows built at runtime inside bv-npc-list.
        const string PagerClass = "npc-pager";
        const string SearchResultClass = "npc-search-result";
        ScrollView list, notes;
        Label heading, caption, body, reply;
        Image portrait;
        readonly UiRowBuilder rows = new();
        readonly List<(Button, EventCallback<ClickEvent>)> events = new();
        readonly NpcProfile unknown = new();
        bool StoryEnabled => world == null || world.World?.CreationOptions.StoryEnabled != false;
        NpcProfile Record => sync?.Journal ?? unknown;
        public override string ScreenId => MenuActions.PeopleScreen;

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            meetingTitle = Require<Label>(root, "bv-visit-title", ref found);
            meetingText = Require<Label>(root, "bv-visit-text", ref found);
            meetingActions = Require<VisualElement>(root, "bv-visit-actions", ref found);
            Require<VisualElement>(root, "bv-visit", ref found);
            meetingRows = Require<ScrollView>(root, "bv-visit-rows", ref found);
            meetingStatus = Require<Label>(root, "bv-visit-status", ref found);
            if (meetingText != null) meetingText.enableRichText = false;
            close = Require<Button>(root, "bv-close", ref found);
            tabs = Require<ToggleButtonGroup>(root, "bv-npc-tabs", ref found);
            list = Require<ScrollView>(root, "bv-npc-list", ref found);
            notes = Require<ScrollView>(root, "bv-npc-notes", ref found);
            heading = Require<Label>(root, "bv-npc-heading", ref found);
            caption = Require<Label>(root, "bv-npc-subtitle", ref found);
            portrait = Require<Image>(root, "bv-npc-art", ref found);
            body = Require<Label>(root, "bv-npc-body", ref found);
            reply = Require<Label>(root, "bv-npc-reply", ref found);
            options = Require<VisualElement>(root, "bv-npc-actions", ref found);
            guideRow = Require<VisualElement>(root, "bv-field-search", ref found);
            searchBox = Require<TextField>(root, "bv-field-query", ref found);
            categories = Require<VisualElement>(root, "bv-field-categories", ref found);
            if (found)
            {
                searchBox.textEdition.placeholder = "Search guide";
                portrait.scaleMode = ScaleMode.ScaleToFit;
                notes.verticalScrollerVisibility = ScrollerVisibility.Auto;
                reply.enableRichText = false;
                guide ??= NpcGuide.Load();
                WarmMemories();
            }
            return found && guide?.people?.Length == NpcCatalog.PeopleCount;
        }

        protected override void OnRegisterCallbacks()
        {
            close?.RegisterCallback<ClickEvent>(Close);
            searchBox?.RegisterValueChangedCallback(SearchChanged);
            if (IsVisible) OnShown();
        }

        protected override void OnUnregisterCallbacks()
        {
            searchBox?.UnregisterValueChangedCallback(SearchChanged);
            close?.UnregisterCallback<ClickEvent>(Close);
            Unbind();
            ClearActions();
        }

        protected override void OnDetach()
        {
            close = null;
            tabs = null;
            options = null;
            list = notes = null;
            heading = caption = body = reply = null;
            portrait = null;
            searchBox = null;
            guideRow = categories = null;
            guideIcons = null;
            meetingActions = null;
            meetingStatus = meetingTitle = meetingText = null;
            meetingRows = null;
        }

        void Close(ClickEvent evt)
        {
            if (!AcceptsInput) return;
            PlayUiFeedback(BlockiverseAudioCue.UiCancel);
            MenuController?.ClosePeopleScreen();
        }

        const string BookmarkKey = "Blockiverse.Journal.LastPage";
        bool readingJournal;

        // Only save published identifiers. Visits, private notes and search text never become bookmarks.
        void SaveBookmark()
        {
            if (!readingJournal) return;
            readingJournal = false;
            string bookmark = page switch
            {
                Page.Guide when matches != null && (uint)index < matches.Count => "Guide/" + matches[index].slug,
                Page.Tasks => "Tasks/" + (NpcQuest)index,
                Page.People when connections => "Connections/" + NpcCatalog.Get((NpcKind)index).Id,
                Page.People or Page.Wildlife => "Profile/" + NpcCatalog.Get((NpcKind)index).Id,
                _ => null
            };
            if (bookmark == null || bookmark == BlockiversePlayerStorage.GetString(BookmarkKey)) return;
            BlockiversePlayerStorage.SetString(BookmarkKey, bookmark);
            BlockiversePlayerStorage.Save();
        }

        void OpenBookmark()
        {
            readingJournal = true;
            connectionPage = 0;
            string saved = BlockiversePlayerStorage.GetString(BookmarkKey);
            if (string.IsNullOrEmpty(saved)) return;
            if (saved.StartsWith("Guide/", StringComparison.Ordinal))
            {
                OpenGuide();
                string slug = saved.Substring("Guide/".Length);
                int found = matches?.FindIndex(entry => entry.slug == slug) ?? -1;
                if (found >= 0) ShowResult(found);
                return;
            }
            for (int i = 0; i < NpcCatalog.QuestCount; ++i)
                if (saved == "Tasks/" + (NpcQuest)i)
                {
                    Select(Page.Tasks, i);
                    return;
                }
            for (int i = 0; i < NpcCatalog.SpeciesCount; ++i)
            {
                var kind = (NpcKind)i;
                string id = NpcCatalog.Get(kind).Id;
                bool bonds = saved == "Connections/" + id && kind.Named();
                if (!bonds && saved != "Profile/" + id) continue;
                if (kind.Named() || kind.Worker()) Select(Page.People, i);
                else if (kind.Animal() || kind.Hostile()) Select(Page.Wildlife, i);
                connections = bonds;
                return;
            }
        }

        protected override void OnShown()
        {
            Unbind();
            bookmarks.Clear();
            // Wildlife and a vanished focus can also open the unpaused People route.
#if DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE
            if (MenuController != null && MenuController.ViewingNpcMemories)
            {
                page = Page.Memories;
                index = 0;
                line = null;
                ResetMemoryView();
                Draw();
                return;
            }
#endif
            sync = FindNetworkComponent<MultiplayerSurvivalSync>();
            world = FindWorldComponent<CreativeWorldManager>();
            if (sync != null)
            {
                sync.NpcFeedback += Feedback;
                sync.JournalChanged += JournalUpdated;
                sync.LocalInventoryChanged += Invalidate;
                wasAdultSolo = LiveAdult();
            }
            notes.scrollOffset = list.scrollOffset = Vector2.zero;
            focus = MenuController != null ? MenuController.FocusedNpcId : 0;
            page = Page.People;
            index = (int)NpcCatalog.Residents[0];
            connections = false;
            line = replyText = replyDetail = null;
            if (focus != 0)
            {
                // Losing the target during the hand-off must not open a different screen.
                if (sync != null)
                {
                    foreach (var view in sync.VisibleNpcs)
                    {
                        if (view.Id != focus || !(view.Kind.Named() || view.Kind.Domestic())) continue;
                        if (Nearby(view.Kind).Id != focus) break;
                        index = (int)view.Kind;
                        if (view.Kind.Domestic()) page = Page.Wildlife;
                        StartMeeting(focus);
                        // A player can check a promise or the task without breaking a request for space.
                        if (view.Kind.Named() && !Record.Feelings(view.Kind).givingSpace && CanReach(view))
                            Send(focus, NpcRequest.Talk);
                        break;
                    }
                }
                if (!inPerson)
                {
                    MenuController?.ClosePeopleScreen();
                    return;
                }
            }
            else OpenBookmark();
            Draw();
        }

        bool wasAdultSolo;
        bool LiveAdult() => sync != null && MenuController != null &&
            !MenuController.InMultiplayerGameplay && sync.AdultSoloAvailable;

        protected override void OnHidden() => Unbind();

        // The private pilot and its settings compile away in ordinary players.
        partial void DrawMemories();
        partial void ResetMemoryView();
        partial void WarmMemories();
        partial void ClearMemoryControls();
        partial void CancelStory();
        partial void VoiceOptions(ref bool drawn);
        partial void VisitOpened(int id);
        partial void ConsentChanged();
        partial void VoiceControlsReleased();
        partial void VoiceUpdate();


        void Unbind()
        {
            SaveBookmark();
            CancelStory();
            StopSpeech();
            awaitingReply = false;
            RestoreJournal();
            if (sync != null)
            {
                sync.NpcFeedback -= Feedback;
                sync.JournalChanged -= JournalUpdated;
                sync.LocalInventoryChanged -= Invalidate;
            }
            sync = null;
        }

        void JournalUpdated()
        {
            journalRevision++;
            pendingQuestion?.Cancel();
            Invalidate();
        }

        void Invalidate() => dirty = true;
        void Feedback(NpcResult result)
        {
            if (!inPerson || !awaitingReply || result.Actor != pendingSpeaker) return;
            awaitingReply = false;
            line = replyText = result.Text;
            replyDetail = result.Detail;
            if (result.Actor > 0 && ((NpcKind)index).Named())
            {
                PlayAuthored(result);
                pendingSpeaker = 0;
            }
            Invalidate();
        }

        void Update()
        {
            if (!IsVisible) return;
            VoiceUpdate();
#if DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE
            if (page == Page.Memories && MenuController?.CanViewNpcMemories() != true)
            {
                Leave();
                return;
            }
#endif
            if (sync != null && wasAdultSolo != LiveAdult())
            {
                wasAdultSolo = LiveAdult();
                if (!wasAdultSolo)
                {
                    CancelStory();
                    StopSpeech();
                    line = replyText = replyDetail = null;
                    awaitingReply = false;
                    if (visitSection is VisitSection.Feelings or VisitSection.Plans) ShowSection(VisitSection.Offers);
                }
                ConsentChanged();
                dirty = true;
            }
            if (inPerson)
            {
                if (!RefreshMeetingTarget()) return;
                // A cancelled or missing asset can fail after PlayLine accepted
                // the request. Restore the full written response on the card.
                if (talking != null && talking.SpeechUnavailable)
                {
                    talking = null;
                    dirty = true;
                }
            }
            else if (!dirty && sync != null && sync.ActorSample != observed && (page == Page.People || page == Page.Wildlife))
            {
                observed = sync.ActorSample;
                var near = Nearby((NpcKind)index);
                dirty = near.Id != nearbyId || near.Flags != nearbyFlags;
            }
            if (!dirty && page == Page.Guide && GuideRecipeChanged()) dirty = true;
            if (!dirty && DirectionStale()) dirty = true;
            if (awaitingReply && Time.unscaledTime > replyDeadline)
            {
                awaitingReply = false;
                line = "No reply. Try again.";
                dirty = true;
            }
            // Rebuilding the buttons under a held trigger loses the click. Wait for release.
            bool pressing = MenuController?.IsUiPressHeld == true;
#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
            pressing |= hold?.Holding == true;
#endif
            if (dirty && !pressing && (!inPerson || AcceptsInput)) Draw();
        }

        void ReleaseCallbacks()
        {
            VoiceControlsReleased();
            foreach (var (button, callback) in events) button.UnregisterCallback(callback);
            events.Clear();
            ClearMemoryControls();
        }

        void ClearActions()
        {
            ReleaseCallbacks();
            rows.Clear();
        }

        Button Choice(VisualElement parent, string text, Action choose, bool selected = false,
            BlockiverseAudioCue? cue = null)
        {
            var b = rows.Next<Button>(parent, text);
            b.text = text;
            b.name = "bv-npc-option-" + events.Count;
            b.SetEnabled(true);
            b.AddToClassList("hs-button");
            b.EnableInClassList("hs-button--selected", selected);
            b.EnableInClassList("npc-entry", parent == list && !selected);
            b.RemoveFromClassList(SearchResultClass);
            EventCallback<ClickEvent> callback = _ =>
            {
                if (AcceptsInput)
                {
                    PlayUiFeedback(cue ?? (parent == options ? BlockiverseAudioCue.UiSelect : BlockiverseAudioCue.UiPage));
                    choose();
                    dirty = true;
                }
            };
            events.Add((b, callback));
            b.RegisterCallback(callback);
            return b;
        }

        // Keep selection, search results and scroll offsets while switching
        // tabs. An explicit search, list choice or link still opens its own entry.
        void SwitchTab(Page next, int first = 0)
        {
            if (page == next) return;
            bookmarks[page] = (index, connections, connectionPage, list.scrollOffset, notes.scrollOffset);
            if (!bookmarks.TryGetValue(next, out var saved))
            {
                if (next == Page.Guide) OpenGuide();
                else Select(next, first);
                return;
            }
            Select(next, saved.Index);
            connections = saved.Bonds;
            connectionPage = saved.Connection;
            notes.schedule.Execute(() =>
            {
                if (page != next || !IsVisible || index != saved.Index ||
                    !bookmarks.ContainsKey(next)) return;
                list.scrollOffset = saved.List;
                notes.scrollOffset = saved.Notes;
            });
        }

        void Select(Page next, int entry)
        {
            CancelStory();
            StopSpeech();
            if (next != page) list.scrollOffset = Vector2.zero;
            page = next;
            index = entry;
            connections = false;
            focus = 0;
            line = null;
            notes.scrollOffset = Vector2.zero;
        }

        const float ReplyTimeout = 3;
        bool awaitingReply;
        float replyDeadline;

        void Send(int target, NpcRequest request)
        {
            if (sync == null || !inPerson || target != focus || awaitingReply) return;
            wasAdultSolo = LiveAdult();
            StopSpeech();
            pendingSpeaker = target;
            line = "Waiting for a reply…";
            awaitingReply = true;
            replyDeadline = Time.unscaledTime + ReplyTimeout;
            if (!sync.TryInteractNpc(target, request) && awaitingReply)
            {
                awaitingReply = false;
                line = "Move closer and try again.";
            }
        }

        void Draw()
        {
            showsDirection = false;
            if (tabs == null || guide == null) return;
            observed = sync?.ActorSample ?? -1;
            dirty = false;
            ReleaseCallbacks();
            rows.Begin();
            try { DrawPage(); }
            finally { rows.End(); }
            options?.EnableInClassList("npc-services", options.childCount != 0 && page != Page.Memories);
        }

        void DrawPage()
        {
            guideRow.style.display = page == Page.Guide ? DisplayStyle.Flex : DisplayStyle.None;
            if (inPerson)
            {
                DrawMeeting();
                return;
            }
            portrait.sprite = null;
            portrait.tintColor = Color.white;
#if DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE
            if (page == Page.Memories)
            {
                if (MenuController == null || !MenuController.CanViewNpcMemories())
                {
                    Leave();
                    return;
                }
                reply.style.display = DisplayStyle.Flex;
                DrawMemories();
                return;
            }
#endif
            if (!StoryEnabled && page == Page.Tasks) page = Page.People;
            Choice(tabs, "People", () => SwitchTab(Page.People, (int)NpcCatalog.Residents[0]), page == Page.People);
            Choice(tabs, "Wildlife", () => SwitchTab(Page.Wildlife, (int)NpcKind.Tuftback), page == Page.Wildlife);
            if (StoryEnabled) Choice(tabs, "Tasks", () => SwitchTab(Page.Tasks), page == Page.Tasks);
            Choice(tabs, "Guide", () => SwitchTab(Page.Guide), page == Page.Guide);
            int tab = page switch { Page.People => 0, Page.Wildlife => 1, Page.Tasks => 2, _ => StoryEnabled ? 3 : 2 };
            tabs.SetValueWithoutNotify(new ToggleButtonGroupState(1UL << tab, StoryEnabled ? 4 : 3));
            portrait.image = null;
            portrait.style.display = DisplayStyle.None;
            reply.text = line ?? string.Empty;
            switch (page)
            {
                case Page.People: People(); break;
                case Page.Wildlife: Wildlife(); break;
                case Page.Tasks: Tasks(); break;
                case Page.Guide: DrawGuide(); break;
            }
            reply.style.display = string.IsNullOrWhiteSpace(reply.text) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        NpcView Nearby(NpcKind kind)
        {
            if (sync == null || world == null || !sync.TryGetLocalFeet(out var feet)) return default;
            int best = int.MaxValue;
            NpcView nearest = default;
            foreach (var a in sync.VisibleNpcs)
            {
                if (a.Kind != kind || (focus != 0 && a.Id != focus)) continue;
                var cell = a.InteractionCell;
                int d = NpcNavigation.Distance2(feet, cell);
                if (d >= best) continue;
                bool eligible = inPerson && a.Id == focus
                    ? NpcReach.CanRemain(world.World, world.Registry, feet, cell)
                    : NpcReach.CanInteract(world.World, world.Registry, feet, cell);
                if (!eligible) continue;
                nearest = a;
                best = d;
            }
            return nearest;
        }

        // Head-relative hints go stale as the player turns or walks. Draw records the
        // view they were written for; Update redraws once that changes enough to matter.
        bool showsDirection;
        int directionHeading = int.MinValue;
        Vector3Int directionCell;

        string Direction(BlockPosition place)
        {
            var camera = world != null ? BlockiverseWorldPresentation.ResolveLocalViewer(world) : null;
            if (camera == null) return place.ToString();
            showsDirection = true;
            directionHeading = DirectionHeading(camera.transform.forward);
            directionCell = Vector3Int.FloorToInt(camera.transform.position);
            return DescribeDirection(camera.transform.position, camera.transform.forward, place);
        }

        static int DirectionHeading(Vector3 forward) =>
            Mathf.RoundToInt(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg / 15f);

        bool DirectionStale()
        {
            if (!showsDirection) return false;
            var camera = world != null ? BlockiverseWorldPresentation.ResolveLocalViewer(world) : null;
            return camera != null && (DirectionHeading(camera.transform.forward) != directionHeading ||
                Vector3Int.FloorToInt(camera.transform.position) != directionCell);
        }

        public static string DescribeDirection(Vector3 eye, Vector3 look, BlockPosition place)
        {
            var vector = new Vector3(place.X + .5f, place.Y, place.Z + .5f) - eye;
            var forward = Vector3.ProjectOnPlane(look, Vector3.up);
            int distance = Mathf.RoundToInt(vector.magnitude);
            vector.y = 0;
            if (vector.sqrMagnitude < 4)
            {
                float height = place.Y + 1 - eye.y;
                return (Mathf.Abs(height) < 2 ? "Here" : Mathf.RoundToInt(Mathf.Abs(height)) +
                    (height > 0 ? " blocks above" : " blocks below")) + "  " + place;
            }
            float angle = Vector3.SignedAngle(forward, vector, Vector3.up);
            string relative = Mathf.Abs(angle) > 145 ? "behind" : Mathf.Abs(angle) < 30 ? "ahead" :
                (Mathf.Abs(angle) > 105 ? "back " : Mathf.Abs(angle) < 70 ? "ahead " : "") + (angle > 0 ? "right" : "left");
            return distance + " blocks " + relative + "  " + place;
        }

        string Where(NpcKind kind)
        {
            if (Record.Knows(kind) && sync != null)
            {
                var views = sync.VisibleNpcs;
                for (int i = 0; i < views.Count; i++)
                    if (views[i].Kind == kind) return "Current position   •   " + Direction(views[i].Feet);
            }
            var sites = world?.Sites;
            bool harbour = sites != null && sites.HasTown(WorldSites.Reedwater);
            string site = NpcWhereabouts.DailySite(kind, world?.WorldTimeClock?.NormalizedTime ?? .25f, harbour,
                world?.WorldTimeClock?.TotalElapsedTicks ?? 0, world?.WorldTimeClock?.Calendar ?? Blockiverse.Voxel.WorldCalendar.Dawn);
            if (sites == null || !sites.TryFind(site, out var feet)) return guide.people[kind.ProfileIndex()].location;
            string name = site switch
            {
                WorldSites.Inn => "Copper Kettle Inn",
                WorldSites.Dock => "Glassway dock",
                WorldSites.Landing => harbour ? "Reedwater pier" : "Mossroot landing",
                _ => WorldSites.TownName(sites.TownOf(site))
            };
            return name + "   •   " + Direction(feet);
        }

        void Connections(NpcKind speaker)
        {
            const int perPage = 3;
            var visible = new List<NpcGuide.Bond>();
            int slot = speaker.ProfileIndex();
            foreach (var bond in guide.links)
            {
                if (bond.a != slot && bond.b != slot) continue;
                int other = bond.a == slot ? bond.b : bond.a;
                if (Record.Knows(NpcCatalog.Residents[other])) visible.Add(bond);
            }
            if (visible.Count == 0)
            {
                body.text = "Meet more people to reveal their connections.";
                return;
            }
            int pages = (visible.Count + perPage - 1) / perPage;
            connectionPage %= pages;
            if (pages > 1) Choice(options, $"More  {connectionPage + 1}/{pages}", () =>
            {
                StopSpeech();
                line = null;
                connectionPage = (connectionPage + 1) % pages;
                notes.scrollOffset = Vector2.zero;
            });
            var description = new StringBuilder();
            int start = connectionPage * perPage;
            for (int i = start; i < Math.Min(visible.Count, start + perPage); i++)
            {
                var bond = visible[i];
                int other = bond.a == slot ? bond.b : bond.a;
                string name = guide.people[other].name;
                if (i > start) description.Append("\n\n");
                description.Append(name).Append("  ·  ").Append(bond.title).Append("\n").Append(bond.text);
            }
            body.text = description.ToString();
        }

        void People()
        {
            if (!((NpcKind)index).Named() && !((NpcKind)index).Worker()) index = (int)NpcCatalog.Residents[0];
            if (!StoryEnabled && !((NpcKind)index).Worker()) index = (int)NpcKind.Lamptender;
            foreach (var person in NpcCatalog.Residents)
            {
                if (!StoryEnabled) break;
                int k = (int)person;
                var bio = guide.people[person.ProfileIndex()];
                Choice(list, Record.Knows(person) ? bio.name : bio.role,
                    () => Select(Page.People, k), k == index);
            }
            for (int i = 0; i < NpcCatalog.SpeciesCount; i++)
            {
                if (!((NpcKind)i).Worker()) continue;
                int k = i;
                Choice(list, NpcCatalog.Get((NpcKind)i).Name + "s", () => Select(Page.People, k), i == index);
            }
            if (((NpcKind)index).Worker())
            {
                var worker = NpcCatalog.Get((NpcKind)index);
                heading.text = worker.Name + "s";
                caption.text = worker.Habitat;
                portrait.image = Resources.Load<Texture2D>("Bestiary/" + worker.Id);
                portrait.style.display = DisplayStyle.Flex;
                body.text = (NpcKind)index switch
                {
                    NpcKind.Caretaker => "Look for straw hats and baskets between the village gardens. Caretakers check the planting beds by day and head for the houses at night.",
                    NpcKind.Artisan => "The aprons and rolled sleeves at Glassway belong to the artisans. They move between workbenches and stalls until it’s time to close.",
                    NpcKind.Salvager when StoryEnabled => "The crew with the expedition packs watches the ruined yard for Iri. If Kate asks after them, look near the broken chimney.",
                    _ => worker.Description
                };
                body.text += "\n\nThese neighbors go about their work. They don’t offer conversations or trades.";
                return;
            }
            var kind = (NpcKind)index;
            int slot = kind.ProfileIndex();
            var data = guide.people[slot];
            var near = Nearby(kind);
            nearbyId = near.Id;
            nearbyFlags = near.Flags;
            if (!Record.Knows(kind) && near.Id == 0)
            {
                heading.text = data.role;
                caption.text = Where(kind);
                body.text = "Walk up to the " + data.role.ToLowerInvariant() + " and point at them to meet them.\n\n" + data.look +
                    (kind == NpcKind.Kate ? "\n\nTry the route between camp, Mossroot and Glassway." : "");
                return;
            }
            heading.text = data.name + "  ·  " + data.role;
            caption.text = data.gender + "   •   Age " + data.age + "   •   " + data.height + " cm   •   " +
                Record.Feelings(kind).Description + "\n" + Where(kind);
            portrait.image = Resources.Load<Texture2D>("People/" + data.id);
            portrait.style.display = DisplayStyle.Flex;
            Choice(options, connections ? "Biography" : "Connections", () =>
            {
                CancelStory();
                StopSpeech();
                line = null;
                connections = !connections;
                connectionPage = 0;
                notes.scrollOffset = Vector2.zero;
            });
            var story = ResidentProfile.For(kind).Quest;
            Choice(options, "Story", () => Select(Page.Tasks, (int)story));
            if (connections)
            {
                Connections(kind);
                return;
            }
            body.text = data.bio + "\n\n" + data.look + "\n\n" + data.schedule + "\n\n" +
                data.service + "\n\n" + data.tip + "\n\nGoal   " + data.wish;
            body.text = RelationshipNotes(kind) + "\n\n" + body.text;
        }

        void Wildlife()
        {
            int night = 0, tracks = 0;
            for (int i = 0; i < NpcCatalog.SpeciesCount; i++)
            {
                if (!((NpcKind)i).Animal() && !((NpcKind)i).Hostile()) continue;
                int k = i;
                var entry = (NpcKind)i;
                string clue = entry.Hostile() ? "Night sign " + ++night : "Tracks " + ++tracks;
                Choice(list, Record.Knows(entry) ? NpcCatalog.Get(entry).Name : clue, () => Select(Page.Wildlife, k), i == index);
            }
            var kind = (NpcKind)index;
            var data = NpcCatalog.Get(kind);
            var near = Nearby(kind);
            nearbyId = near.Id;
            nearbyFlags = near.Flags;
            bool seen = Record.Knows(kind) || near.Id != 0;
            heading.text = seen ? data.Name : "Undiscovered";
            caption.text = data.Habitat;
            body.text = seen ? data.Description : "Approach quietly and observe to record this species.";
            if (seen)
            {
                portrait.image = Resources.Load<Texture2D>("Bestiary/" + data.Id);
                portrait.style.display = DisplayStyle.Flex;
            }
            if (kind.Hostile())
            {
                if (seen) caption.text += "   •   " + data.Health + " health   •   " + data.Damage + " damage";
                body.text += "\n\nKeep light between you and the dark. A creature in bright light will break off and search for shade. Give it room to go.";
                return;
            }
            if (!kind.Domestic() || near.Id == 0) return;
            if (near.Young) body.text += "\n\nThis one is still growing.";
            if (near.Tamed && !near.Mine) { body.text += "\n\nCared for by another player."; return; }
            body.text += near.Fed ? "\n\nFed today. Visit again after dawn." :
                "\n\nFeed with " + ItemName(NpcCatalog.Food(kind)) + " on two different days to earn trust.";
            if (near.Tamed) body.text += near.Following ? " Following you." : " In your care.";
        }

        void Tasks()
        {
            for (int i = 0; i < NpcCatalog.QuestCount; i++)
            {
                int k = i;
                string label = "Garden walk";
                if (NpcCatalog.StoryOwner((NpcQuest)i) is NpcKind owner)
                {
                    var profile = guide.people[owner.ProfileIndex()];
                    label = Record.Knows(owner) ? profile.name : profile.role;
                }
                Choice(list, label, () => Select(Page.Tasks, k), i == index);
            }
            var quest = (NpcQuest)index;
            var author = NpcCatalog.StoryOwner(quest);
            bool joint = !author.HasValue;
            var resident = author.GetValueOrDefault();
            var person = joint ? null : guide.people[resident.ProfileIndex()];
            bool known = joint ? Record.Done(NpcQuest.Light) && Record.Done(NpcQuest.Home) : Record.Knows(resident);
            if (!known)
            {
                heading.text = "A story to discover";
                caption.text = joint ? "Mossroot Village" : person.location;
                body.text = joint ? "Finish both partners’ stories first." : "Meet this person to learn about their story.";
                return;
            }
            heading.text = NpcCatalog.QuestTitle(quest);
            caption.text = Record.Done(quest) ? "COMPLETE" : Record.Achieved(quest) ? "RETURN TO YOUR FRIEND" :
                Record.Started(quest) ? "IN PROGRESS" : "SPEAK TO " + (joint ? "CLARA OR DELLA" : person.name.ToUpperInvariant());
            string text = joint ? guide.joint.description : person.objective + "\n\nReward  ·  " + person.reward;
            if (Record.Started(quest) && !Record.Done(quest) && world?.Sites != null)
            {
                if (Record.Achieved(quest) && !joint)
                {
                    text = "Return to " + person.name + ".\n" + Where(resident) + "\n\n" + text;
                    Choice(options, person.name, () => Select(Page.People, (int)resident));
                }
                else if (world.Sites.TryFind(NpcQuestMarkers.Destination(quest), out var center))
                {
                    text += "\n\nDestination  ·  " + Direction(center);
                    if (NpcQuestMarkers.HasLightPath(quest))
                    {
                        text += "\nPlace a light below each gold diamond.";
                        for (int i = 0; i < NpcSimulation.LightPathCount; i++)
                        {
                            var marker = NpcQuestMarkers.Marker(center, quest, i);
                            text += "\nLight " + (i + 1) + "  ·  " + (NpcQuestMarkers.MarkerLit(world.World, marker, quest == NpcQuest.Windows ? 0 : 1) ? "Lit" :
                                Direction(marker));
                        }
                    }
                    if (quest == NpcQuest.Beneath && sync != null && sync.SurveyPoint != default)
                        text += "\nSurvey point   " + Direction(sync.SurveyPoint);
                    if (quest == NpcQuest.EmptyTable) text += "\nPoint at the marked pack and press Trigger to recover it.";
                    if (quest == NpcQuest.Passage && (Record.trailProgress & 2) == 0)
                        text += "\nPoint at the dry exit with a Stout Pole in your Pack and press Trigger.";
                    if (quest == NpcQuest.Forge && !Record.Achieved(quest))
                    {
                        text += "\nHearth   " + NpcNavigation.Offset(center, 0, 0, -2);
                        text += "\nBring four fired bricks and press Trigger at the marked hearth.";
                    }
                }
            }
            if (Record.AwardPending)
                text += Record.award == StoryAward.Everlight
                    ? "\n\nAll stories complete. Collect your Everlight Lantern from Nell."
                    : "\n\nAll stories complete. Collect your Lumen Lantern from Nell.";
            body.text = text;
        }

    }
}
