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
        enum Page { People, Wildlife, Tasks, Gear, Memories, Guide }
        Page page;
        int index, focus, nearbyId;
        long observed;
        byte nearbyFlags;
        bool connections, dirty;
        int connectionPage;
        string line;
        NpcGuide guide;
        MultiplayerSurvivalSync sync;
        CreativeWorldManager world;
        Button close, up, down;
        VisualElement tabs, options, pages;
        // Styles attached to the rows built at runtime inside bv-npc-list.
        const string PagerClass = "npc-pager";
        const string SearchResultClass = "npc-search-result";
        ScrollView list, notes;
        Label heading, caption, body, reply;
        Image portrait;
        readonly List<(Button, EventCallback<ClickEvent>)> events = new();
        readonly NpcProfile unknown = new();
        NpcProfile Record => sync?.Journal ?? unknown;
        public override string ScreenId => MenuActions.PeopleScreen;

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            meetingTitle = Require<Label>(root, "bv-visit-title", ref found);
            meetingText = Require<Label>(root, "bv-visit-text", ref found);
            meetingActions = Require<VisualElement>(root, "bv-visit-actions", ref found);
            if (meetingText != null) meetingText.enableRichText = false;
            close = Require<Button>(root, "bv-close", ref found);
            pages = Require<VisualElement>(root, "bv-npc-pages", ref found);
            up = Require<Button>(root, "bv-npc-up", ref found);
            down = Require<Button>(root, "bv-npc-down", ref found);
            tabs = Require<VisualElement>(root, "bv-npc-tabs", ref found);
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
                notes.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                reply.enableRichText = false;
                guide ??= NpcGuide.Load();
            }
            return found && guide?.people?.Length == NpcCatalog.PeopleCount;
        }

        protected override void OnRegisterCallbacks()
        {
            close?.RegisterCallback<ClickEvent>(Close);
            up?.RegisterCallback<ClickEvent>(ScrollUp);
            down?.RegisterCallback<ClickEvent>(ScrollDown);
            searchBox?.RegisterValueChangedCallback(SearchChanged);
            notes?.parent.RegisterCallback<GeometryChangedEvent>(FitReadingLines);
            if (IsVisible) OnShown();
        }

        protected override void OnUnregisterCallbacks()
        {
            searchBox?.UnregisterValueChangedCallback(SearchChanged);
            notes?.parent.UnregisterCallback<GeometryChangedEvent>(FitReadingLines);
            close?.UnregisterCallback<ClickEvent>(Close);
            up?.UnregisterCallback<ClickEvent>(ScrollUp);
            down?.UnregisterCallback<ClickEvent>(ScrollDown);
            Unbind();
            ClearActions();
        }

        protected override void OnDetach()
        {
            close = up = down = null;
            tabs = options = pages = null;
            list = notes = null;
            heading = caption = body = reply = null;
            portrait = null;
            searchBox = null;
            guideRow = categories = null;
            guideIcons = null;
        }

        void Close(ClickEvent evt)
        {
            if (!AcceptsInput) return;
            PlayUiFeedback(BlockiverseAudioCue.UiCancel);
            MenuController?.ClosePeopleScreen();
        }

        void ScrollUp(ClickEvent evt) => Scroll(-1);
        void ScrollDown(ClickEvent evt) => Scroll(1);

        float lineHeight;

        // A changing number of services can leave part of a line under the action row.
        // Page by whole lines, keeping one familiar line when turning the page.
        void FitReadingLines(GeometryChangedEvent change)
        {
            if (body == null || notes == null || change.newRect.height < 50f) return;
            float Height(string sample) => body.MeasureTextSize(sample, 0, VisualElement.MeasureMode.Undefined,
                0, VisualElement.MeasureMode.Undefined).y;
            float glyphs = Height("Ag");
            lineHeight = (Height("Ag\nAg\nAg\nAg\nAg") - glyphs) / 4f;
            var style = body.resolvedStyle;
            float first = glyphs + style.marginTop + style.marginBottom + style.paddingTop + style.paddingBottom;
            if (!(lineHeight > 5f)) return;
            float lines = Mathf.Floor((change.newRect.height - first) / lineHeight);
            notes.style.height = Mathf.Ceil(first + Mathf.Max(0, lines) * lineHeight);
        }

        void Scroll(int direction)
        {
            if (!AcceptsInput) return;
            PlayUiFeedback(BlockiverseAudioCue.UiPage);
            float step = lineHeight > 5f ? lineHeight : 30f;
            int count = Mathf.Max(1, Mathf.RoundToInt(notes.contentViewport.layout.height / step) - 1);
            float row = Mathf.Round(notes.scrollOffset.y / step);
            notes.scrollOffset = new Vector2(0, (row + count * direction) * step);
        }

        protected override void OnShown()
        {
            Unbind();
            // Wildlife and a vanished focus can also open the unpaused People route.
            if (MenuController?.Router?.ActiveScreen.PauseGame == false) UseVisitLayer();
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
            topic = Topic.Main;
            connections = false;
            line = null;
            if (focus != 0 && sync != null)
            {
                foreach (var view in sync.VisibleNpcs)
                {
                    if (view.Id != focus) continue;
                    index = (int)view.Kind;
                    if (view.Kind.Animal()) page = Page.Wildlife;
                    else if (view.Kind.Named() && Nearby(view.Kind).Id == focus)
                    {
                        StartMeeting(focus);
                        Send(focus, NpcRequest.Talk);
                    }
                    break;
                }
            }
            Draw();
        }

        bool wasAdultSolo;
        bool LiveAdult() => sync != null && MenuController != null &&
            !MenuController.InMultiplayerGameplay && sync.AdultSoloAvailable;

        protected override void OnHidden() => Unbind();

        // The private pilot and its settings compile away in ordinary players.
        partial void DrawMemories();
        partial void ResetMemoryView();
        partial void ClearMemoryControls();
        partial void CancelStory();
        partial void BeginTalk(int actor, ref bool handled);
        partial void VoiceOptions(ref bool drawn);
        partial void VoiceUpdate();


        void Unbind()
        {
            CancelStory();
            StopSpeech();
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
            if (result.Actor != 0 && result.Actor != pendingSpeaker) return;
            awaitingReply = false;
            line = result.Line;
            if (result.Actor > 0)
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
            if (sync != null && wasAdultSolo != LiveAdult())
            {
                wasAdultSolo = LiveAdult();
                if (!wasAdultSolo)
                {
                    CancelStory();
                    StopSpeech();
                    line = null;
                }
                dirty = true;
            }
            if (!dirty && sync != null && sync.ActorSample != observed && (page == Page.People || page == Page.Wildlife))
            {
                observed = sync.ActorSample;
                var near = Nearby((NpcKind)index);
                dirty = near.Id != nearbyId || near.Flags != nearbyFlags;
            }
            if (inPerson && Nearby((NpcKind)index).Id != focus)
            {
                MenuController?.ClosePeopleScreen();
                return;
            }
            if (!dirty && DirectionStale()) dirty = true;
            if (awaitingReply && Time.unscaledTime > replyDeadline)
            {
                awaitingReply = false;
                line = "No reply. Try again.";
                dirty = true;
            }
            // Rebuilding the buttons under a held trigger loses the click. Wait for release.
            if (dirty && MenuController?.IsUiPressHeld != true) Draw();
            if (inPerson) return;
            if (notes == null) return;
            float rest = notes.contentContainer.layout.height - notes.contentViewport.layout.height;
            var show = rest > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            if (pages.style.display.value != show || pages.style.display.keyword == StyleKeyword.Null)
                pages.style.display = show;
            if (rest > 1)
            {
                up.SetEnabled(notes.scrollOffset.y > 1);
                down.SetEnabled(notes.scrollOffset.y < rest - 1);
            }
        }

        void ClearActions()
        {
            foreach (var (button, callback) in events) button.UnregisterCallback(callback);
            events.Clear();
            ClearMemoryControls();
            categories?.Clear();
            tabs?.Clear();
            list?.Clear();
            options?.Clear();
            meetingActions?.Clear();
        }

        void Choice(VisualElement parent, string text, Action choose, bool selected = false)
        {
            var b = new Button { text = text, name = "bv-npc-option-" + events.Count };
            b.AddToClassList("hs-button");
            b.EnableInClassList("hs-button--selected", selected);
            if (parent == list && !selected) b.AddToClassList("npc-entry");
            EventCallback<ClickEvent> callback = _ =>
            {
                if (AcceptsInput)
                {
                    PlayUiFeedback(parent == options ? BlockiverseAudioCue.UiSelect : BlockiverseAudioCue.UiPage);
                    choose();
                    dirty = true;
                }
            };
            events.Add((b, callback));
            b.RegisterCallback(callback);
            parent.Add(b);
        }

        void Select(Page next, int entry)
        {
            CancelStory();
            StopSpeech();
            if (next != page) list.scrollOffset = Vector2.zero;
            page = next;
            index = entry;
            topic = Topic.Main;
            connections = false;
            focus = 0;
            line = null;
            notes.scrollOffset = Vector2.zero;
        }

        const float ReplyTimeout = 3;
        bool awaitingReply;
        float replyDeadline;

        void Send(int actor, NpcRequest request) => Send(actor, request, actor);

        // Guard requests carry an inventory slot in the actor field. Keep it out of
        // pendingSpeaker, so a resident whose id equals the slot is never matched.
        void SendGear(int slot) => Send(slot, NpcRequest.EquipGuard, 0);

        void Send(int target, NpcRequest request, int speaker)
        {
            if (sync == null) return;
            wasAdultSolo = LiveAdult();
            StopSpeech();
            pendingSpeaker = speaker;
            line = "Waiting for a reply…";
            awaitingReply = true;
            replyDeadline = Time.unscaledTime + ReplyTimeout;
            if (!sync.TryInteractNpc(target, request) && awaitingReply)
            {
                awaitingReply = false;
                line = "Move closer and try again.";
            }
        }

        void Command(string title, int actor, NpcRequest request) => Choice(options, title, () => Send(actor, request));

        void Draw()
        {
            showsDirection = false;
            if (tabs == null || guide == null) return;
            observed = sync?.ActorSample ?? -1;
            dirty = false;
            ClearActions();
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
                reply.style.display = DisplayStyle.Flex;
                options.RemoveFromClassList("npc-services");
                DrawMemories();
                return;
            }
#endif
            Choice(tabs, "People", () => Select(Page.People, (int)NpcCatalog.Residents[0]), page == Page.People);
            Choice(tabs, "Wildlife", () => Select(Page.Wildlife, (int)NpcKind.Tuftback), page == Page.Wildlife);
            Choice(tabs, "Tasks", () => Select(Page.Tasks, 0), page == Page.Tasks);
            Choice(tabs, "Gear", () => Select(Page.Gear, 0), page == Page.Gear);
            Choice(tabs, "Guide", OpenGuide, page == Page.Guide);
            portrait.image = null;
            portrait.style.display = DisplayStyle.None;
            reply.text = line ?? string.Empty;
            switch (page)
            {
                case Page.People: People(); break;
                case Page.Wildlife: Wildlife(); break;
                case Page.Tasks: Tasks(); break;
                case Page.Gear: Gear(); break;
                case Page.Guide: DrawGuide(); break;
            }
            reply.style.display = string.IsNullOrWhiteSpace(reply.text) ? DisplayStyle.None : DisplayStyle.Flex;
            options.EnableInClassList("npc-services", options.childCount != 0);
        }

        NpcView Nearby(NpcKind kind)
        {
            if (sync == null || world == null) return default;
            var camera = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            if (camera == null) return default;
            // Open within reach, stay open a little farther, so the card does not
            // close on the next frame after a selection at the edge of the ray.
            float radius = focus != 0 ? NpcCatalog.PresenceRadius : NpcCatalog.Reach + .5f;
            float best = radius * radius;
            NpcView nearest = default;
            foreach (var a in sync.VisibleNpcs)
            {
                if (a.Kind != kind || (focus != 0 && a.Id != focus)) continue;
                var cell = a.InteractionCell;
                float d = (new Vector3(cell.X + .5f, cell.Y + 1, cell.Z + .5f) - camera.transform.position).sqrMagnitude;
                if (d >= best) continue;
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
            string site = NpcSimulation.DailySite(kind, world?.WorldTimeClock?.NormalizedTime ?? .25f, harbour,
                world?.WorldTimeClock?.TotalElapsedTicks ?? 0);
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

        void Connections(NpcKind speaker, int actor)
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
                var subject = NpcCatalog.Residents[other];
                string name = guide.people[other].name;
                if (i > start) description.Append("\n\n");
                description.Append(name).Append("  ·  ").Append(bond.title).Append("\n").Append(bond.text);
                if (actor == 0 || string.IsNullOrEmpty(guide.Account(Record, speaker, subject))) continue;
                Choice(options, "Ask about " + name.Split(' ')[0], () =>
                {
                    if (!PlayAccount(actor, speaker, subject, out line)) line = "Move closer and try again.";
                });
            }
            body.text = description.ToString();
        }

        void People()
        {
            if (!((NpcKind)index).Named() && !((NpcKind)index).Worker()) index = (int)NpcCatalog.Residents[0];
            foreach (var person in NpcCatalog.Residents)
            {
                int k = (int)person;
                var bio = guide.people[person.ProfileIndex()];
                Choice(list, Record.Knows(person) ? bio.name : bio.role,
                    () => Select(Page.People, k), k == index);
                if (focus != 0 && k == index)
                {
                    var current = list.contentContainer[list.childCount - 1];
                    current.schedule.Execute(() =>
                    {
                        if (current.panel != null && IsVisible && !inPerson) list.ScrollTo(current);
                    });
                }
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
                    NpcKind.Salvager => "The crew with the expedition packs watches the ruined yard for Iri. If Kate asks after them, look near the broken chimney.",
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
            if (near.Id != 0 && topic != Topic.Main)
            {
                Relationship(kind, near.Id);
                return;
            }
            if (!connections && near.Id != 0)
            {
                Choice(options, "Talk", () => StartVoice(near.Id), true);
                Go("Friendship", Topic.Friendship);
            }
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
                Connections(kind, near.Id);
                return;
            }
            body.text = data.bio + "\n\n" + data.look + "\n\n" + data.schedule + "\n\n" +
                data.service + "\n\n" + data.tip + "\n\nGoal   " + data.wish;
            VisitActions(kind, near.Id);
            if (near.Id == 0) return;
            int id = near.Id;
            if (kind == NpcKind.Mara) Command("Rumors", id, NpcRequest.Rumor);
            if (kind is NpcKind.Mara or NpcKind.Owen)
                Command(NpcSimulation.InnBundle(kind, Record).Label, id,
                    kind == NpcKind.Mara ? NpcRequest.Supper : NpcRequest.Provisions);
            if (kind == NpcKind.Owen && Record.Done(NpcQuest.Windows))
                Command(Record.stayingAtInn ? "Check out" : "Stay at inn", id,
                    Record.stayingAtInn ? NpcRequest.CheckOut : NpcRequest.RestAtInn);
            if (!Record.Done(story))
                Command(Record.Started(story) ? "Turn in" : "Accept task", id, NpcRequest.Quest);
            Command(NpcSimulation.Offer(kind, Record), id, NpcRequest.Trade);
            if (kind == NpcKind.Bram) Command("Mend held item", id, NpcRequest.Mend);
            if ((kind == NpcKind.Clara || kind == NpcKind.Della) && Record.Done(NpcQuest.Home) &&
                Record.Done(NpcQuest.Light) && !Record.Done(NpcQuest.Lanterns))
                Command("Garden walk", id, NpcRequest.Together);
            if (kind == NpcKind.Kate)
            {
                Command(near.Mine ? "End trip" : "Invite Kate", id, near.Mine ? NpcRequest.Dismiss : NpcRequest.Invite);
            }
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
            if (!near.Fed) Command(kind == NpcKind.Tuftback ? "Feed grain" : "Feed berries", near.Id, NpcRequest.Feed);
            else body.text += "\n\nFed today. Visit again after dawn.";
            if (!near.Tamed) return;
            Command("Follow", near.Id, NpcRequest.Follow);
            Command("Stay", near.Id, NpcRequest.Stay);
            Command("Set home", near.Id, NpcRequest.Home);
            if (near.Ready) Command("Collect", near.Id, NpcRequest.Collect);
            if (near.Fed && !near.Young) Command("Pair", near.Id, NpcRequest.Pair);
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
                    var near = Nearby(resident);
                    if (near.Id != 0) Command("Turn in", near.Id, NpcRequest.Quest);
                    Choice(options, person.name, () => Select(Page.People, (int)resident));
                }
                else if (world.Sites.TryFind(NpcSimulation.Destination(quest), out var center))
                {
                    text += "\n\nDestination  ·  " + Direction(center);
                    if (NpcSimulation.HasLightPath(quest))
                    {
                        text += "\nPlace a light below each gold diamond.";
                        for (int i = 0; i < NpcSimulation.LightPathCount; i++)
                        {
                            var marker = NpcSimulation.Marker(center, quest, i);
                            text += "\nLight " + (i + 1) + "  ·  " + (NpcSimulation.MarkerLit(world.World, marker, quest == NpcQuest.Windows ? 0 : 1) ? "Lit" :
                                Direction(marker));
                        }
                    }
                    if (quest == NpcQuest.Beneath && sync != null && sync.SurveyPoint != default)
                        text += "\nSurvey point   " + Direction(sync.SurveyPoint);
                    if (quest == NpcQuest.EmptyTable) Command("Recover pack", 0, NpcRequest.Table);
                    if (quest == NpcQuest.Passage && (Record.trailProgress & 2) == 0)
                        Command("Mark exit", 0, NpcRequest.MarkExit);
                    if (quest == NpcQuest.Forge && !Record.Achieved(quest))
                    {
                        text += "\nHearth   " + NpcNavigation.Offset(center, 0, 0, -2);
                        Command("Restore hearth", 0, NpcRequest.Restore);
                    }
                }
            }
            body.text = text;
        }

        void Gear()
        {
            heading.text = "Field gear";
            caption.text = "STRIKERS   •   BODY GUARD";
            body.text = "Craft Reedwood gear at a build table. Bronze and Deepsteel use the bellows forge. Repair worn gear with Bram or at a mend bench.\n\n" +
                "Select a striker in your hotbar. Point and press the trigger, or make contact in Swing mode. Only hostile creatures can be targeted.\n\n" +
                "Choose a guard on the left. It stays in your pack and protects you while you carry a light.";
            if (sync == null) return;
            var bag = sync.LocalInventory;
            if (bag == null) return;
            bool any = false;
            for (int i = 0; i < bag.SlotCount; i++)
            {
                var stack = bag.GetSlot(i);
                int guard = FieldGear.GuardPercent(stack.ItemId);
                if (guard == 0) continue;
                int slot = i;
                any = true;
                Choice(list, ItemRegistry.Default.Get(stack.ItemId).Name + "\n" + guard + "%  ·  " + stack.Durability,
                    () => SendGear(slot), Record.bodySlot == slot);
            }
            if (!any) caption.text = "No guard in your pack";
            if (Record.bodySlot >= 0) Choice(options, "Remove guard", () => SendGear(-1));
        }
    }
}
