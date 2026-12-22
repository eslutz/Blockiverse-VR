using System;
using System.Collections.Generic;
using System.Linq;

namespace Blockiverse.UI
{
    // A summary row for the Load World list (voxel_survival_menus §6.4). A DTO populated from save
    // manifests; slot identity survives list refreshes and virtualization.
    public readonly struct WorldSaveSummary
    {
        public WorldSaveSummary(string name, string seed, string gameMode, string difficulty, int dayCount, DateTime lastPlayedUtc, DateTime createdUtc, string slotId = null, bool requiresNewWorld = false)
        {
            Name = name ?? string.Empty;
            Seed = seed ?? string.Empty;
            GameMode = gameMode ?? string.Empty;
            Difficulty = difficulty ?? string.Empty;
            DayCount = dayCount;
            LastPlayedUtc = lastPlayedUtc;
            CreatedUtc = createdUtc;
            SlotId = slotId;
            RequiresNewWorld = requiresNewWorld;
        }

        public string Name { get; }
        public string Seed { get; }
        public string GameMode { get; }
        public string Difficulty { get; }
        public int DayCount { get; }
        public DateTime LastPlayedUtc { get; }
        public DateTime CreatedUtc { get; }

        // A folder name from save enumeration, never a user-supplied file path.
        public string SlotId { get; }
        public bool RequiresNewWorld { get; }

        internal bool SameWorld(WorldSaveSummary other) =>
            Name == other.Name && Seed == other.Seed && CreatedUtc.Ticks == other.CreatedUtc.Ticks;

        internal (string slot, string name, string seed, long created) Identity => (SlotId, Name, Seed, CreatedUtc.Ticks);

        internal bool SameSlot(WorldSaveSummary other) => Identity == other.Identity;
    }

    public sealed class SaveListModel
    {
        internal List<WorldSaveSummary> Items { get; private set; } = new();
        public IReadOnlyList<WorldSaveSummary> VisibleSaves => Items;
        public int SelectedIndex { get; private set; } = -1;
        public WorldSaveSummary? SelectedSave => SelectedIndex < 0 ? null : Items[SelectedIndex];

        public void SetSaves(IEnumerable<WorldSaveSummary> saves)
        {
            var previous = SelectedSave;
            // Stable ties retain enumeration order, including copies of the same world.
            Items = saves?.OrderByDescending(save => save.LastPlayedUtc).ToList() ?? new();
            SelectedIndex = Items.Count == 0 ? -1 : 0;
            if (previous.HasValue) Select(previous.Value);
        }

        public bool Select(WorldSaveSummary save) => Select(Items.FindIndex(entry => entry.SameSlot(save)));

        public bool Select(int index)
        {
            if (index < 0 || index >= Items.Count) return false;
            SelectedIndex = index;
            return true;
        }
    }
}
