using System.Linq;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    public sealed class CaptionRollTests
    {
        [Test]
        public void RollKeepsOneReadingLineAndBothEndsOfEverySentence()
        {
            const string words = "A torch by the path will help the travelers find their way. " +
                "After the rain, meet the others near the kiln yard. " +
                "Take the long bridge and bring two pieces of glass.";
            var roll = new CaptionRoll("Nell Alder", words);
            var first = roll.At(0f).Split('\n');
            Assert.That(first[0], Does.StartWith("Nell Alder · "));
            Assert.That(first.Length, Is.EqualTo(2));
            string text = first[0] + " " + first[1];
            for (int tick = 1; tick <= 100; tick++)
            {
                var next = roll.At(.01f * tick).Split('\n');
                Assert.That(next.Length, Is.EqualTo(2));
                Assert.That(next.All(line => line.Length <= 32), Is.True);
                if (next[0] == first[0]) continue;
                Assert.That(next[0], Is.EqualTo(first[1]));
                text += " " + next[1];
                first = next;
            }
            Assert.That(text, Is.EqualTo("Nell Alder · " + words));
        }

        [Test]
        public void LongWordsAndLineBreaksCannotEscapeTheSurface()
        {
            var roll = new CaptionRoll("You", "\r\n" + new string('x', 71) + "   End.");
            Assert.That(roll.At(0), Is.EqualTo("You ·\n" + new string('x', 32)));
            Assert.That(roll.At(1), Is.EqualTo(new string('x', 32) + "\nxxxxxxx End."));
            Assert.That(new CaptionRoll("You", "").At(0), Is.Empty);
        }

        [TestCase(0)]
        [TestCase(50)]
        [TestCase(75)]
        [TestCase(100)]
        [TestCase(150)]
        [TestCase(200)]
        public void SpeechAndTheRecordingIndicatorAreIndependentOfWarnings(int scale)
        {
            var root = UnityEditor.AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(
                "Assets/Blockiverse/UI/Documents/StatusToast.uxml").CloneTree();
            var go = new GameObject("Caption sample");
            try
            {
                var screen = go.AddComponent<StatusToastController>();
                screen.AttachForTest(root);
                screen.SetRecording(true);
                screen.ShowWords("Nell · Still here.", scale);
                screen.ShowTimedStatus("Pack full", StatusToastController.StatusSeverity.Critical);
                Assert.That(screen.CurrentStatusText, Is.EqualTo("Pack full"));
                Assert.That(screen.CurrentCaption, Is.EqualTo(scale == 0 ? "" : "Nell · Still here."));
                if (scale != 0)
                    Assert.That(root.Q<Label>("bv-words").style.fontSize.value.value, Is.EqualTo(scale * .26f).Within(.01f));
                var icon = root.Q<JournalSymbol>("bv-microphone");
                Assert.That(icon.pickingMode, Is.EqualTo(PickingMode.Ignore));
                Assert.That(icon.style.display.value, Is.EqualTo(DisplayStyle.Flex));
                screen.ClearVoice();
                Assert.That(icon.style.display.value, Is.EqualTo(DisplayStyle.None));
                screen.ShowWords("", scale);
                Assert.That(root.Q("bv-caption").style.display.value, Is.EqualTo(DisplayStyle.None));
                Assert.That(screen.CurrentStatusText, Is.EqualTo("Pack full"));
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
