using System;
using System.Linq;
using Blockiverse.UI;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SaveListModelEditModeTests
    {
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(200)]
        public void MostRecentFirstAndSelectionSurvivesRefreshBySlot(int count)
        {
            var epoch = new DateTime(2026, 1, 1);
            var entries = Enumerable.Range(0, count).Select(i =>
                new WorldSaveSummary("Home", "33", "survival", "normal", 1,
                    epoch.AddDays(i), epoch, i + ".vxlworld")).ToArray();
            var model = new SaveListModel();
            model.SetSaves(entries);
            Assert.That(model.VisibleSaves.Count, Is.EqualTo(count));
            Assert.That(model.Select(-1), Is.False);
            Assert.That(model.Select(count), Is.False);
            if (count == 0)
            {
                Assert.That(model.SelectedSave, Is.Null);
                return;
            }
            Assert.That(model.SelectedSave?.SlotId, Is.EqualTo(entries.Last().SlotId));
            Assert.That(model.Select(entries.First()), Is.True);
            model.SetSaves(entries.Reverse());
            Assert.That(model.SelectedSave?.SlotId, Is.EqualTo("0.vxlworld"));
            Assert.That(model.SelectedIndex, Is.EqualTo(count - 1));
            model.SetSaves(entries.Skip(1));
            Assert.That(model.SelectedSave?.SlotId, Is.EqualTo(count == 1 ? null : entries.Last().SlotId));
        }
    }
}
