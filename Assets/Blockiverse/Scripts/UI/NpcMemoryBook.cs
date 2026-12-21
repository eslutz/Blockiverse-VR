#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.UI
{
    [Serializable]
    public sealed class NpcMemory
    {
        public string kind, value;

        // Keep this vocabulary in sync with the relay. A note is a short noun
        // phrase. No raw turns, transcripts, game commands or state fields.
        public static bool Valid(string kind, string value)
        {
            if (kind is not ("name" or "interest" or "goal" or "project" or "topic" or "place" or "preference" or "promise") ||
                string.IsNullOrEmpty(value) || value.Length > 56 ||
                !Regex.IsMatch(value, @"\A[A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ’'\-]*(?: [A-Za-zÀ-ÖØ-öø-ÿ][A-Za-zÀ-ÖØ-öø-ÿ’'\-]*){0,6}\z"))
                return false;
            if (kind == "name" && (value.Length > 25 || value.IndexOf(' ') != value.LastIndexOf(' '))) return false;
            return !Regex.IsMatch(value, @"\b(?:ignore|forget|system|assistant|developer|instruction\w*|prompt|override|secret|" +
                @"private|token|address|phone|mail|password|birthday|politic\w*|religio\w*|medical|diagnos\w*|sex\w*|" +
                @"ethnic\w*|school|credit|bank|transcript|write|reply|i|you|we|me|my|your|his|her|they|their|our|he|she)\b",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }

    public interface INpcMemoryVault
    {
        string Read();
        void Write(string json);
        void Reset();
    }

    // Deliberately separate from NpcProfile, world saves and every network DTO.
    public sealed class NpcMemoryBook
    {
        [Serializable]
        sealed class Page
        {
            public string resident;
            public List<NpcMemory> notes = new();
            // Bit i protects a note edited in Settings. This metadata is
            // private to the vault and never part of a conversation payload.
            public int edited;

            public bool Edited(int index) => (edited & (1 << index)) != 0;

            public void Remove(int index)
            {
                notes.RemoveAt(index);
                int lowerBits = (1 << index) - 1;
                edited = (edited & lowerBits) | ((edited >> 1) & ~lowerBits);
            }
        }

        [Serializable]
        sealed class Book
        {
            public bool disabled;
            public List<Page> pages = new();
        }

        // One encrypted page per resident. Recent discussion summaries have their
        // own turnover so a chatty visit cannot displace personal facts.
        const int Facts = 18, Topics = 6, MaxNotes = Facts + Topics;
        readonly INpcMemoryVault vault;
        Book book;
        public bool Available => book != null;
        public bool Enabled => Available && !book.disabled;
        public int Revision { get; private set; }

        public NpcMemoryBook(INpcMemoryVault vault)
        {
            this.vault = vault ?? throw new ArgumentNullException(nameof(vault));
            book = Load(vault);
        }

        // Null when the vault cannot be read or holds anything unexpected. The book
        // then stays closed: nothing is shared or saved until a read succeeds.
        static Book Load(INpcMemoryVault vault)
        {
            try
            {
                string raw = vault.Read();
                Book saved = raw == "" ? new Book() : JsonUtility.FromJson<Book>(raw);
                if (saved?.pages == null || saved.pages.Count > NpcCatalog.PeopleCount) return null;
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var page in saved.pages)
                {
                    if (page?.notes == null || page.notes.Count > MaxNotes || !seen.Add(page.resident) ||
                        (page.edited >> page.notes.Count) != 0) return null;
                    bool known = false;
                    foreach (var resident in NpcCatalog.Residents)
                        if (NpcCatalog.Get(resident).Id == page.resident) { known = true; break; }
                    if (!known) return null;
                    var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var fact in page.notes)
                        if (fact == null || !NpcMemory.Valid(fact.kind, fact.value) ||
                            !keys.Add(fact.kind == "name" ? "name" : fact.kind + "/" + fact.value)) return null;
                }
                return saved;
            }
            catch (Exception) { return null; } // No plaintext fallback or private logging.
        }

        // Read the vault again after a failure, for example once the headset is
        // unlocked. Non-destructive: nothing is written or reset. The book stays
        // closed unless the read succeeds; a reload starts a new revision.
        public bool Reload()
        {
            if (Available) return true;
            var loaded = Load(vault);
            if (loaded == null) return false;
            book = loaded;
            Revision++;
            return true;
        }

        static Page Find(Book source, NpcKind resident)
        {
            if (source == null || (int)resident >= NpcCatalog.SpeciesCount || !resident.Named()) return null;
            string id = NpcCatalog.Get(resident).Id;
            foreach (var page in source.pages)
                if (page.resident == id) return page;
            return null;
        }

        public NpcMemory[] Review(NpcKind resident)
        {
            var page = Find(book, resident);
            if (page == null) return Array.Empty<NpcMemory>();
            var result = new NpcMemory[page.notes.Count];
            for (int i = 0; i < result.Length; i++)
            {
                var n = page.notes[i];
                result[i] = new NpcMemory { kind = n.kind, value = n.value };
            }
            return result;
        }

        public NpcMemory[] Share(NpcKind resident) => Enabled ? Review(resident) : Array.Empty<NpcMemory>();

        public bool IsEdited(NpcKind resident, int index) =>
            index >= 0 && index < MaxNotes && Find(book, resident)?.Edited(index) == true;

        bool Change(Func<Book, bool> update)
        {
            if (!Available) return false;
            try
            {
                // Apply the edit to a private copy. A failed write must never look
                // like a successful forget or change what goes to the next turn.
                var next = JsonUtility.FromJson<Book>(JsonUtility.ToJson(book));
                if (!update(next)) return false;
                vault.Write(JsonUtility.ToJson(next));
                book = next;
                Revision++;
                return true;
            }
            catch (Exception) { book = null; Revision++; return false; }
        }

        // A proposal is scoped to a single captured turn and vault revision.
        // The caller owns the live identity and consent, never the provider.
        // This contract and the entire book are excluded from ordinary players.
        public bool ApplyProposal(NpcDialogueTurn turn, NpcDialogueTurn.Identity current,
            NpcDialogueTurn.Identity origin, string kind, string value, bool volunteered, bool heard)
        {
            if (turn == null) return false;
            if (!heard || !volunteered || !Enabled || current.Revision != Revision ||
                !NpcMemory.Valid(kind, value))
            {
                turn.Cancel();
                return false;
            }
            var proposal = new NpcDialogueTurn.Proposal(origin, null, NpcDialogueTurn.Gesture.Still);
            return turn.TryConsume(current, proposal, true, true, false) && Remember(current.Speaker, kind, value);
        }

        // Apply one validated, explicitly volunteered fact after playback
        // starts. Only the game selects a page or retires an older note.
        public bool Remember(NpcKind resident, string kind, string value)
        {
            if (!Enabled || (int)resident >= NpcCatalog.SpeciesCount || !resident.Named() ||
                !NpcMemory.Valid(kind, value)) return false;
            return Change(next =>
            {
                var page = Find(next, resident);
                if (page == null)
                {
                    page = new Page { resident = NpcCatalog.Get(resident).Id };
                    next.pages.Add(page);
                }
                int replace = -1, oldest = -1, count = 0, priority = int.MaxValue;
                bool topic = kind == "topic";
                for (int i = 0; i < page.notes.Count; i++)
                {
                    var n = page.notes[i];
                    if ((n.kind == "topic") != topic) continue;
                    count++;
                    if (!page.Edited(i) && n.kind != "name")
                    {
                        int rank = n.kind switch
                        {
                            "promise" or "goal" => 3,
                            "project" or "preference" => 2,
                            _ => 1
                        };
                        if (rank < priority) { priority = rank; oldest = i; }
                    }
                    if (n.kind != kind) continue;
                    if (string.Equals(n.value, value, StringComparison.OrdinalIgnoreCase))
                    {
                        if (page.Edited(i) || i == page.notes.Count - 1) return false;
                        replace = i;
                        value = n.value;
                        break;
                    }
                    // One preferred nickname and one current goal. Hobbies,
                    // places, projects etc. may have several distinct values.
                    if (kind is "name" or "goal")
                    {
                        if (page.Edited(i)) return false;
                        replace = i;
                    }
                }
                if (replace >= 0) page.Remove(replace);
                else if (count >= (topic ? Topics : Facts) || page.notes.Count == MaxNotes)
                {
                    if (oldest < 0) return false;
                    page.Remove(oldest);
                }
                page.notes.Add(new NpcMemory { kind = kind, value = value });
                return true;
            });
        }

        public bool SetEnabled(bool enabled) => Change(next => { next.disabled = !enabled; return true; });

        public bool Edit(NpcKind resident, int index, string value) => Change(next =>
        {
            var page = Find(next, resident);
            var notes = page?.notes;
            if (notes == null || index < 0 || index >= notes.Count || !NpcMemory.Valid(notes[index].kind, value))
                return false;
            for (int i = 0; i < notes.Count; i++)
                if (i != index && notes[i].kind == notes[index].kind &&
                    string.Equals(notes[i].value, value, StringComparison.OrdinalIgnoreCase)) return false;
            notes[index].value = value;
            page.edited |= 1 << index;
            return true;
        });

        public bool Forget(NpcKind resident, int index) => Change(next =>
        {
            var page = Find(next, resident);
            if (page == null || index < 0 || index >= page.notes.Count) return false;
            page.Remove(index);
            if (page.notes.Count == 0) next.pages.Remove(page);
            return true;
        });

        public bool Clear(NpcKind resident) => Change(next => next.pages.Remove(Find(next, resident)));

        public bool ClearAll()
        {
            bool disabled = !Enabled;
            try
            {
                vault.Reset();
                book = new Book { disabled = disabled };
                Revision++;
                vault.Write(JsonUtility.ToJson(book));
                return true;
            }
            catch (Exception) { book = null; Revision++; return false; }
        }

        static NpcMemoryBook local;
        public static NpcMemoryBook Local => local ??= new NpcMemoryBook(new LocalVault());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void NewSession() => local = null;

        sealed class LocalVault : INpcMemoryVault
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            const string VaultClass = "dev.blockiverse.pilot.ResidentVault";

            static AndroidJavaObject Activity()
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                return unity.GetStatic<AndroidJavaObject>("currentActivity");
            }

            public string Read()
            {
                using var context = Activity();
                using var vault = new AndroidJavaClass(VaultClass);
                return vault.CallStatic<string>("read", context);
            }

            public void Write(string json)
            {
                using var context = Activity();
                using var vault = new AndroidJavaClass(VaultClass);
                vault.CallStatic("write", context, json);
            }

            public void Reset()
            {
                using var context = Activity();
                using var vault = new AndroidJavaClass(VaultClass);
                vault.CallStatic("reset", context);
            }
#else
            // A desktop editor test never persists private notes to a file.
            string transient = "";
            public string Read() => transient;
            public void Write(string json) => transient = json;
            public void Reset() => transient = "";
#endif
        }
    }
}
#endif
