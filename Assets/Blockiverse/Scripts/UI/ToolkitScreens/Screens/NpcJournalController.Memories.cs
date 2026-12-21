#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    public sealed partial class NpcJournalController
    {
        enum ForgetScope { None, Note, Person, All }
        ForgetScope confirm;
        int noteIndex;
        TextField editNote;
        VisualElement memoryActions;
        bool editing;
        string noteDraft;

        partial void ClearMemoryControls()
        {
            editNote?.RemoveFromHierarchy();
            memoryActions?.RemoveFromHierarchy();
            editNote = null;
            memoryActions = null;
        }

        // Opening the vault can block on the platform keystore. Do it while the
        // journal attaches, not on the first spoken turn or Memories page.
        partial void WarmMemories()
        {
            _ = NpcMemoryBook.Local;
        }

        partial void ResetMemoryView()
        {
            editing = false;
            noteDraft = null;
            noteIndex = -1;
            confirm = ForgetScope.None;
            if (notes != null) notes.scrollOffset = Vector2.zero;
            line = null;
        }

        void FinishEdit(bool success)
        {
            ResetMemoryView();
            if (!success) line = "No change saved. Check the note and storage, then try again.";
        }

        partial void DrawMemories()
        {
            var book = NpcMemoryBook.Local;
            var resident = NpcCatalog.Residents[index];
            var entries = book.Review(resident);
            var spec = NpcCatalog.Get(resident);
            reply.text = line ?? string.Empty;
            portrait.style.display = DisplayStyle.None;
            heading.text = "NPC Memories";
            caption.text = spec.Name + (book.Enabled ? "   •   Remembering" : "   •   Memory off");
            foreach (var person in NpcCatalog.Residents)
            {
                int i = person.ProfileIndex();
                Choice(list, NpcCatalog.Get(person).Name, () =>
                {
                    index = i;
                    ResetMemoryView();
                }, i == index);
            }
            if (confirm != ForgetScope.None)
            {
                body.text = confirm switch
                {
                    ForgetScope.Note => "Forget this note?\n\n" + entries[noteIndex].value,
                    ForgetScope.Person => "Forget all conversation notes for " + spec.Name + "?",
                    _ => "Forget all saved conversation notes for every resident on this headset profile?"
                };
                body.text += "\n\nThis cannot be undone. Quests, rewards and friendships stay as they are.";
                Choice(options, "Forget", () => FinishEdit(confirm switch
                {
                    ForgetScope.Note => book.Forget(resident, noteIndex),
                    ForgetScope.Person => book.Clear(resident),
                    _ => book.ClearAll()
                }));
                Choice(options, "Cancel", ResetMemoryView);
                return;
            }
            if (!book.Available)
            {
                body.text = "The headset can’t read the encrypted notes. No notes will be sent or saved. " +
                    "Try again after unlocking the headset, or reset local storage by forgetting all notes.";
                // Re-read first. Forgetting everything is the last resort, not the only one.
                Choice(options, "Try again", () =>
                {
                    bool loaded = book.Reload();
                    ResetMemoryView();
                    if (!loaded) line = "Still can’t read the notes. Nothing was changed.";
                });
                Choice(options, "Forget all", () => confirm = ForgetScope.All);
                return;
            }
            if (editing && noteIndex >= 0 && noteIndex < entries.Length)
            {
                var entry = entries[noteIndex];
                body.text = "Edit " + entry.kind + " for " + spec.Name +
                    ". Use a short phrase without numbers or personal details.";
                editNote = new TextField { value = noteDraft ?? entry.value, maxLength = entry.kind == "name" ? 25 : 56,
                    name = "bv-memory-edit", multiline = false, autoCorrection = false };
                editNote.AddToClassList("hs-field");
                notes.Add(editNote);
                Choice(options, "Save", () =>
                {
                    string value = editNote.value.Trim();
                    if (!NpcMemory.Valid(entry.kind, value))
                    {
                        noteDraft = value;
                        line = "Use up to seven words, or two for a nickname. Leave out contact details.";
                        return;
                    }
                    FinishEdit(book.Edit(resident, noteIndex, value));
                });
                Choice(options, "Cancel", ResetMemoryView);
                return;
            }

            body.text = book.Enabled
                ? "Only this resident uses these notes. Up to 18 personal notes and six recent discussion topics. Older topics rotate separately. " +
                  "Nicknames stay until changed. Your edits stay until you edit or forget them. " +
                  "Turning memory off pauses saving and sharing for everyone."
                : "New notes and sharing are off for all residents. You can still edit or forget previous notes.";
            if (entries.Length == 0) body.text += "\n\nNo saved notes for " + spec.Name + ".";
            memoryActions = new VisualElement();
            notes.Add(memoryActions);
            for (int i = 0; i < entries.Length; i++)
            {
                int n = i;
                var item = entries[n];
                Choice(memoryActions, (item.kind == "topic" ? "Discussed" : item.kind) + "   ·   " + item.value + (book.IsEdited(resident, n) ? "   (edited)" : ""),
                    () => noteIndex = n, n == noteIndex);
            }
            Choice(tabs, book.Enabled ? "Turn memory off" : "Turn memory on", () => FinishEdit(book.SetEnabled(!book.Enabled)));
            if (noteIndex >= 0 && noteIndex < entries.Length)
            {
                Choice(options, "Edit note", () => { editing = true; notes.scrollOffset = Vector2.zero; line = null; });
                Choice(options, "Forget note", () => confirm = ForgetScope.Note);
            }
            if (entries.Length != 0) Choice(options, "Clear resident", () => confirm = ForgetScope.Person);
            Choice(options, "Forget all", () => confirm = ForgetScope.All);
        }
    }
}
#endif
