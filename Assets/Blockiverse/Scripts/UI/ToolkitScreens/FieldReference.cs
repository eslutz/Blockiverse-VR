using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using UnityEngine;

namespace Blockiverse.UI
{
    // This file contains public field notes only. The Journal adds the local
    // player's own milestones on display, never to the shared search index.
    [Serializable]
    public sealed class FieldReference
    {
        [Serializable]
        public sealed class Entry
        {
            public string slug, title, category, subtitle, body, icon, actor, keywords;
            public string[] related;
            [NonSerialized] internal string search;
            public string Section => category switch
            {
                "People" or "Villagers" => "People",
                "Land animals" or "Water animals" or "Flying animals" or "Hostiles" => "Wildlife",
                "Underwater plants" or "Crops" or "Wild plants" or "Planting stock" => "Plants",
                "Mining" or "Terrain and fluids" => "Mining",
                "Recipes" => "Recipes",
                _ => "Materials"
            };

            public ItemId RecipeOutput
            {
                get
                {
                    const string prefix = "crafting/";
                    if (Section != "Recipes" || slug?.StartsWith(prefix, StringComparison.Ordinal) != true)
                        return ItemId.None;
                    string id = slug.Substring(prefix.Length);
                    return string.IsNullOrWhiteSpace(id) ? ItemId.None : new ItemId(id);
                }
            }

            internal int Match(string[] terms)
            {
                int score = 0;
                foreach (string word in terms)
                {
                    const StringComparison mode = StringComparison.OrdinalIgnoreCase;
                    if (title.StartsWith(word, mode)) score += 10;
                    else if (title.IndexOf(word, mode) >= 0) score += 6;
                    else if (subtitle.IndexOf(word, mode) >= 0 || category.IndexOf(word, mode) >= 0) score += 4;
                    else if (search.IndexOf(word, mode) >= 0) score++;
                    else return -1;
                }
                return score;
            }
        }

        public string registry;
        public Entry[] entries;
        [NonSerialized] Dictionary<string, Entry> bySlug;
        public Entry Find(string slug) => bySlug.TryGetValue(slug, out var page) ? page : null;

        public static FieldReference Load()
        {
            var source = Resources.Load<TextAsset>("People/reference");
            if (source == null) return null;
            var book = JsonUtility.FromJson<FieldReference>(source.text);
            book.bySlug = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var entry in book.entries)
            {
                entry.search = entry.body + " " + entry.keywords + " " + entry.slug.Replace('_', ' ');
                book.bySlug.Add(entry.slug, entry);
            }
            return book;
        }

        // Rank exact titles and professions ahead of incidental mentions.
        public List<Entry> Search(string query, string section)
        {
            var terms = (query ?? "").Trim().Split(new[] { ' ', '\t', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            var results = new List<(Entry page, int score)>();
            foreach (var entry in entries)
            {
                if (section != "All" && section != entry.Section) continue;
                int score = entry.Match(terms);
                if (score >= 0) results.Add((entry, score));
            }
            results.Sort((a, b) =>
            {
                int priority = b.score.CompareTo(a.score);
                if (priority != 0) return priority;
                int name = StringComparer.OrdinalIgnoreCase.Compare(a.page.title, b.page.title);
                return name != 0 ? name : StringComparer.Ordinal.Compare(a.page.slug, b.page.slug);
            });
            return results.ConvertAll(match => match.page);
        }
    }
}
