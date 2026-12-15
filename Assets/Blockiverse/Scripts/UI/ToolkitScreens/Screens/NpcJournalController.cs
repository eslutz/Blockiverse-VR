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
            public int age, height;
        }

        [Serializable]
        public sealed class Bond
        {
            public int a, b;
            public string title, text;
        }

        [Serializable]
        public sealed class Story { public string title, description; }

        public Bio[] people;
        public Bond[] links;
        public Story joint;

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
        enum Page { People, Wildlife, Tasks, Gear }
        Page page;
        int index, focus, nearbyId;
        long observed;
        byte nearbyFlags;
        bool connections, dirty;
        string line;
        NpcGuide guide;
        MultiplayerSurvivalSync sync;
        CreativeWorldManager world;
        Button close, up, down;
        VisualElement tabs, options, pages;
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
            if (found)
            {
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
            if (IsVisible) OnShown();
        }

        protected override void OnUnregisterCallbacks()
        {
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
        }

        void Close(ClickEvent evt)
        {
            if (!AcceptsInput) return;
            PlayUiFeedback(BlockiverseAudioCue.UiCancel);
            MenuController?.ClosePeopleScreen();
        }

        void ScrollUp(ClickEvent evt) => Scroll(-1);
        void ScrollDown(ClickEvent evt) => Scroll(1);

        void Scroll(int direction)
        {
            if (!AcceptsInput) return;
            PlayUiFeedback(BlockiverseAudioCue.UiPage);
            float height = Mathf.Max(60, notes.contentViewport.layout.height - 38);
            notes.scrollOffset += new Vector2(0, height * direction);
        }

        protected override void OnShown()
        {
            Unbind();
            sync = FindNetworkComponent<MultiplayerSurvivalSync>();
            world = FindWorldComponent<CreativeWorldManager>();
            if (sync != null)
            {
                sync.NpcFeedback += Feedback;
                sync.JournalChanged += Invalidate;
                sync.LocalInventoryChanged += Invalidate;
                sync.AdultBanterAvailable = LiveAdult();
            }
            notes.scrollOffset = list.scrollOffset = Vector2.zero;
            focus = MenuController != null ? MenuController.FocusedNpcId : 0;
            page = Page.People;
            index = 0;
            connections = false;
            line = null;
            if (focus != 0 && sync != null)
            {
                foreach (var view in sync.VisibleNpcs)
                {
                    if (view.Id != focus) continue;
                    index = (int)view.Kind;
                    if (view.Kind.Animal()) page = Page.Wildlife;
                    else if (view.Kind.Named()) sync.TryInteractNpc(focus, NpcRequest.Talk);
                    break;
                }
            }
            Draw();
        }

        bool LiveAdult()
        {
            if (MenuController == null || MenuController.InMultiplayerGameplay) return false;
            var state = BlockiverseUserAgeCategoryService.Current;
            return BlockiverseMetaPlatformRuntime.IsEntitled && state.Source == BlockiverseUserAgeCategorySource.LiveApi &&
                state.Category == BlockiverseUserAgeCategory.Adult;
        }

        protected override void OnHidden() => Unbind();

        // These hooks compile away in ordinary players. A private tester build
        // may request one optional line of flavor text from the Connections page.
        partial void CancelStory();
        partial void OfferStory(int actor, NpcGuide.Bio person);

        void Unbind()
        {
            CancelStory();
            if (sync != null)
            {
                sync.NpcFeedback -= Feedback;
                sync.JournalChanged -= Invalidate;
                sync.LocalInventoryChanged -= Invalidate;
                sync.AdultBanterAvailable = false;
            }
            sync = null;
        }

        void Invalidate() => dirty = true;
        void Feedback(NpcResult result) { line = result.Line; Invalidate(); }

        void Update()
        {
            if (!IsVisible) return;
            if (sync != null && sync.AdultBanterAvailable != LiveAdult())
            {
                sync.AdultBanterAvailable = LiveAdult();
                if (!sync.AdultBanterAvailable)
                {
                    CancelStory();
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
            if (dirty) Draw();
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
            tabs?.Clear();
            list?.Clear();
            options?.Clear();
        }

        void Choice(VisualElement parent, string text, Action choose, bool selected = false)
        {
            var b = new Button { text = text, name = "bv-npc-option-" + events.Count };
            b.AddToClassList("hs-button");
            b.EnableInClassList("hs-button--selected", selected);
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
            if (next != page) list.scrollOffset = Vector2.zero;
            page = next;
            index = entry;
            connections = false;
            focus = 0;
            line = null;
            notes.scrollOffset = Vector2.zero;
        }

        void Send(int actor, NpcRequest request)
        {
            if (sync == null) return;
            sync.AdultBanterAvailable = LiveAdult();
            line = "Waiting for a reply…";
            if (!sync.TryInteractNpc(actor, request) && line == "Waiting for a reply…") line = "Move closer and try again.";
        }

        void Command(string title, int actor, NpcRequest request) => Choice(options, title, () => Send(actor, request));

        void Draw()
        {
            if (tabs == null || guide == null) return;
            observed = sync?.ActorSample ?? -1;
            dirty = false;
            ClearActions();
            Choice(tabs, "People", () => Select(Page.People, 0), page == Page.People);
            Choice(tabs, "Wildlife", () => Select(Page.Wildlife, (int)NpcKind.Tuftback), page == Page.Wildlife);
            Choice(tabs, "Tasks", () => Select(Page.Tasks, 0), page == Page.Tasks);
            Choice(tabs, "Gear", () => Select(Page.Gear, 0), page == Page.Gear);
            portrait.image = null;
            portrait.style.display = DisplayStyle.None;
            reply.text = line ?? string.Empty;
            switch (page)
            {
                case Page.People: People(); break;
                case Page.Wildlife: Wildlife(); break;
                case Page.Tasks: Tasks(); break;
                case Page.Gear: Gear(); break;
            }
        }

        NpcView Nearby(NpcKind kind)
        {
            if (sync == null || world == null) return default;
            var camera = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            if (camera == null) return default;
            float best = 3.5f * 3.5f;
            NpcView nearest = default;
            foreach (var a in sync.VisibleNpcs)
            {
                if (a.Kind != kind || (focus != 0 && a.Id != focus)) continue;
                float d = (new Vector3(a.Feet.X + .5f, a.Feet.Y + 1, a.Feet.Z + .5f) - camera.transform.position).sqrMagnitude;
                if (d >= best) continue;
                nearest = a;
                best = d;
            }
            return nearest;
        }

        string Direction(BlockPosition place)
        {
            var camera = world != null ? BlockiverseWorldPresentation.ResolveLocalViewer(world) : null;
            if (camera == null) return place.ToString();
            var vector = new Vector3(place.X + .5f, place.Y, place.Z + .5f) - camera.transform.position;
            var forward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
            int distance = Mathf.RoundToInt(vector.magnitude);
            vector.y = 0;
            if (vector.sqrMagnitude < 4)
            {
                float height = place.Y + 1 - camera.transform.position.y;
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
            string site = NpcSimulation.DailySite(kind, world?.WorldTimeClock?.NormalizedTime ?? .25f);
            if (world?.Sites == null || !world.Sites.TryFind(site, out var feet)) return guide.people[(int)kind].location;
            string name = site switch
            {
                WorldSites.Shelter => "Wickkeeper camp",
                WorldSites.Village => "Mossroot Village",
                WorldSites.Kiln => "Kiln survey camp",
                _ => "Glassway Market"
            };
            return name + "   •   " + Direction(feet);
        }

        void People()
        {
            if (index > (int)NpcKind.Salvager) index = 0;
            for (int i = 0; i < NpcCatalog.PeopleCount; i++)
            {
                int k = i;
                Choice(list, Record.Knows((NpcKind)i) ? guide.people[i].name : guide.people[i].role,
                    () => Select(Page.People, k), i == index);
            }
            for (int i = (int)NpcKind.Caretaker; i <= (int)NpcKind.Salvager; i++)
            {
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
                    _ => "The crew with the expedition packs watches the ruined yard for Iri. If Kate asks after them, look near the broken chimney."
                };
                body.text += "\n\nThese neighbors go about their work. They don’t offer conversations or trades.";
                return;
            }
            var data = guide.people[index];
            var kind = (NpcKind)index;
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
                NpcCatalog.Trust(Record.trust[index]) + "\n" + Where(kind);
            portrait.image = Resources.Load<Texture2D>("People/" + data.id);
            portrait.style.display = DisplayStyle.Flex;
            if (connections)
            {
                var description = new StringBuilder();
                foreach (var bond in guide.links)
                {
                    if (bond.a != index && bond.b != index) continue;
                    int other = bond.a == index ? bond.b : bond.a;
                    if (!Record.Knows((NpcKind)other)) continue;
                    description.Append(guide.people[other].name).Append("  ·  ").Append(bond.title)
                        .Append("\n").Append(bond.text).Append("\n\n");
                }
                body.text = description.Length == 0 ? "Meet more people to reveal their connections." : description.ToString();
            }
            else body.text = data.bio + "\n\n" + data.look + "\n\n" + data.schedule + "\n\n" +
                data.service + "\n\n" + data.tip + "\n\nGoal   " + data.wish;
            Choice(options, connections ? "Biography" : "Connections", () =>
            {
                CancelStory();
                connections = !connections;
                notes.scrollOffset = Vector2.zero;
            });
            Choice(options, "Story", () => Select(Page.Tasks, index));
            if (near.Id == 0) return;
            int id = near.Id;
            if (connections)
            {
                OfferStory(id, data);
                return;
            }
            Command("Talk", id, NpcRequest.Talk);
            if (!Record.Done((NpcQuest)index))
                Command(Record.Started((NpcQuest)index) ? "Turn in" : "Accept task", id, NpcRequest.Quest);
            Command(NpcSimulation.Offer(kind), id, NpcRequest.Trade);
            if (kind == NpcKind.Bram) Command("Mend held item", id, NpcRequest.Mend);
            if ((kind == NpcKind.Clara || kind == NpcKind.Della) && Record.Done(NpcQuest.Home) &&
                Record.Done(NpcQuest.Light) && !Record.Done(NpcQuest.Lanterns))
                Command("Garden walk", id, NpcRequest.Together);
            if (kind == NpcKind.Kate)
            {
                Command(near.Mine ? "End trip" : "Invite Kate", id, near.Mine ? NpcRequest.Dismiss : NpcRequest.Invite);
                if (LiveAdult())
                {
                    if (Record.banter == BanterChoice.Neutral) Command("Flirt back", id, NpcRequest.Flirt);
                    if (Record.banter != BanterChoice.Friendly) Command("Keep it friendly", id, NpcRequest.Friendly);
                    if (Record.banter != BanterChoice.Neutral) Command("Neutral", id, NpcRequest.Neutral);
                }
            }
        }

        void Wildlife()
        {
            for (int i = (int)NpcKind.Tuftback; i < NpcCatalog.SpeciesCount; i++)
            {
                int k = i;
                var entry = (NpcKind)i;
                Choice(list, Record.Knows(entry) ? NpcCatalog.Get(entry).Name : entry.Hostile() ? "Night sign " + (i - 12) :
                    "Tracks " + (i - 8), () => Select(Page.Wildlife, k), i == index);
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
            for (int i = 0; i <= (int)NpcQuest.Lanterns; i++)
            {
                int k = i;
                string label = i == (int)NpcQuest.Lanterns ? "Garden walk" :
                    Record.Knows((NpcKind)i) ? guide.people[i].name : guide.people[i].role;
                Choice(list, label, () => Select(Page.Tasks, k), i == index);
            }
            var quest = (NpcQuest)index;
            bool joint = quest == NpcQuest.Lanterns;
            bool known = joint ? Record.Done(NpcQuest.Light) && Record.Done(NpcQuest.Home) : Record.Knows((NpcKind)index);
            if (!known)
            {
                heading.text = "A story to discover";
                caption.text = joint ? "Mossroot Village" : guide.people[index].location;
                body.text = joint ? "Finish both partners’ stories first." : "Meet this person to learn about their story.";
                return;
            }
            heading.text = NpcCatalog.QuestTitle(quest);
            caption.text = Record.Done(quest) ? "COMPLETE" : Record.Achieved(quest) ? "RETURN TO YOUR FRIEND" :
                Record.Started(quest) ? "IN PROGRESS" : "SPEAK TO " + (joint ? "CLARA OR DELLA" : guide.people[index].name.ToUpperInvariant());
            string text = joint ? guide.joint.description : guide.people[index].objective + "\n\nReward  ·  " + guide.people[index].reward;
            if (Record.Started(quest) && !Record.Done(quest) && world?.Sites != null)
            {
                if (Record.Achieved(quest) && !joint)
                {
                    var resident = (NpcKind)index;
                    text = "Return to " + guide.people[index].name + ".\n" + Where(resident) + "\n\n" + text;
                    var near = Nearby(resident);
                    if (near.Id != 0) Command("Turn in", near.Id, NpcRequest.Quest);
                    Choice(options, guide.people[index].name, () => Select(Page.People, index));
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
                            text += "\nLight " + (i + 1) + "  ·  " + (NpcSimulation.MarkerLit(world.World, marker) ? "Lit" :
                                Direction(marker));
                        }
                    }
                    if (quest == NpcQuest.Beneath && sync != null && sync.SurveyPoint != default)
                        text += "\nSurvey point   " + Direction(sync.SurveyPoint);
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
                    () => Send(slot, NpcRequest.EquipGuard), Record.bodySlot == slot);
            }
            if (!any) caption.text = "No guard in your pack";
            if (Record.bodySlot >= 0) Command("Remove guard", -1, NpcRequest.EquipGuard);
        }
    }
}
