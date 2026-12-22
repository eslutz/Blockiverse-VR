using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        const int ResultsPerPage = 6;
        static readonly string[] Sections = { "All", "People", "Wildlife", "Plants", "Mining", "Materials", "Recipes" };
        FieldReference book;
        TextField searchBox;
        VisualElement guideRow, categories;
        BlockiverseItemIconLibrary guideIcons;
        string section = "All";
        List<FieldReference.Entry> matches;
        readonly Stack<(List<FieldReference.Entry> hits, int selected)> previous = new();

        void OpenGuide()
        {
            Select(Page.Guide, 0);
            book ??= FieldReference.Load();
            if (guideIcons == null) guideIcons = FindRigComponent<BlockiverseItemIconLibrary>();
            searchBox.SetValueWithoutNotify("");
            Filter("All");
        }

        void SearchChanged(ChangeEvent<string> value)
        {
            if (!AcceptsInput || page != Page.Guide) return;
            Filter(section);
        }

        void Filter(string shelf)
        {
            section = shelf;
            previous.Clear();
            matches = book?.Search(searchBox.value, section);
            ShowResult(0);
        }

        void ShowResult(int selected)
        {
            if (index / ResultsPerPage != selected / ResultsPerPage)
                list.scrollOffset = Vector2.zero;
            notes.scrollOffset = Vector2.zero;
            index = selected;
            dirty = true;
        }

        void Related(FieldReference.Entry entry)
        {
            var next = new List<FieldReference.Entry>();
            foreach (var path in entry.related)
                if (book.Find(path) is { } linked) next.Add(linked);
            if (next.Count == 0) return;
            if (previous.Count >= 24) previous.Clear();
            previous.Push((matches, index));
            matches = next;
            ShowResult(0);
        }

        void Back()
        {
            var prior = previous.Pop();
            matches = prior.hits;
            ShowResult(prior.selected);
        }

        CraftingRecipe guideRecipe;
        (CraftingStation Nearby, SmeltingStationModel Model, int Version) guideContext;
        float nextGuideScan;
        int guideRevision;

        bool GuideRecipeChanged()
        {
            if (guideRecipe == null || sync == null ||
                guideRevision == sync.StationRevision && Time.unscaledTime < nextGuideScan) return false;
            guideRevision = sync.StationRevision;
            nextGuideScan = Time.unscaledTime + CraftingScreenController.StationScanIntervalSeconds;
            return guideContext != sync.RecipeContext(guideRecipe);
        }

        void DrawGuide()
        {
            guideRecipe = null;
            foreach (var label in Sections)
                Choice(categories, label, () => Filter(label), previous.Count == 0 && section == label);
            reply.text = "";
            if (matches == null || matches.Count == 0)
            {
                heading.text = "No matching pages";
                caption.text = section;
                body.text = book == null ? "The field notes could not be loaded." :
                    "Try part of a name, an ingredient, a place or a job. Choose All to search every chapter.";
                Choice(options, "Reset search", OpenGuide);
                return;
            }

            int slice = index / ResultsPerPage;
            int count = (matches.Count + ResultsPerPage - 1) / ResultsPerPage;
            var pager = rows.Next<VisualElement>(list);
            pager.AddToClassList(PagerClass);
            Choice(pager, "‹", () => ShowResult((slice - 1) * ResultsPerPage));
            pager[0].SetEnabled(slice > 0);
            var current = rows.Next<Label>(pager);
            current.text = $"{slice + 1} / {count}";
            current.pickingMode = PickingMode.Ignore;
            current.AddToClassList("hs-secondary");
            Choice(pager, "›", () => ShowResult((slice + 1) * ResultsPerPage));
            pager[2].SetEnabled(slice + 1 < count);
            for (int i = slice * ResultsPerPage; i < Mathf.Min(matches.Count, (slice + 1) * ResultsPerPage); i++)
            {
                int choice = i;
                var entry = matches[i];
                bool duplicate = (i > 0 && entry.title == matches[i-1].title) ||
                    (i+1 < matches.Count && entry.title == matches[i+1].title);
                string title = duplicate && entry.Section == "Recipes" ? entry.title + " · Recipe" : entry.title;
                Choice(list, title, () => ShowResult(choice), i == index).AddToClassList(SearchResultClass);
            }
            var active = matches[index];
            heading.text = active.title;
            caption.text = active.category == active.subtitle ? active.category : active.category + " · " + active.subtitle;
            body.text = active.body;
            if (previous.Count != 0) Choice(options, "Back", Back);
            if (active.related.Length > 0) Choice(options, "Related", () => Related(active));
            var output = active.RecipeOutput;
            if (!output.IsNone && sync != null && sync.RecipePin is { } pin && sync.LocalInventory != null)
            {
                if (CraftingRecipeBook.Default.TryGetByOutput(output, out var recipe))
                {
                    var context = sync.RecipeContext(recipe);
                    guideRecipe = recipe;
                    guideContext = context;
                    body.text += "\n" + HotbarStripController.PinSummary(sync.LocalInventory, recipe,
                        ItemRegistry.Default, context.Nearby, context.Model);
                }
                bool pinned = pin.PinnedOutputId == output;
                Choice(options, UiText.Get(pinned ? "ui.journal.unpin" : "ui.journal.pin"),
                    () => pin.TryToggleRecipe(output), pinned,
                    pinned ? BlockiverseAudioCue.UiUnpin : BlockiverseAudioCue.UiPin);
            }
            if (!string.IsNullOrEmpty(active.actor)) ShowSubject(active.actor);
            else if (!string.IsNullOrEmpty(active.icon) && guideIcons != null)
            {
                var art = guideIcons.ResolveArtwork(active.icon);
                if (art.Sprite != null)
                {
                    portrait.sprite = art.Sprite;
                    portrait.tintColor = art.Tint;
                    portrait.style.display = DisplayStyle.Flex;
                }
            }
            if (previous.Count > 0 || searchBox.value.Length > 0) Choice(options, "Clear", OpenGuide);
        }

        void ShowSubject(string id)
        {
            for (int i = 0; i < NpcCatalog.SpeciesCount; ++i)
            {
                var kind = (NpcKind)i;
                if (NpcCatalog.Get(kind).Id != id) continue;
                var art = Resources.Load<Texture2D>((kind.Named() ? "People/" : "Bestiary/") + id);
                if (art != null)
                {
                    portrait.image = art;
                    portrait.style.display = DisplayStyle.Flex;
                }
                if (kind.Named())
                {
                    int slot = kind.ProfileIndex();
                    var quest = ResidentProfile.For(kind).Quest;
                    if (Record.Knows(kind))
                    {
                        var state = Record.Feelings(kind);
                        string story = Record.Done(quest) ? "Completed" : Record.Started(quest) ? "In progress" : "Available";
                        body.text = state.Description + "\n" + guide.people[slot].quest + " · " + story + "\n\n" + body.text;
                    }
                    Choice(options, "Biography", () => Select(Page.People, (int)kind));
                }
                return;
            }
        }
    }
}
