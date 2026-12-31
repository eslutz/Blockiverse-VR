using System;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode.Toolkit
{
    public sealed class WristMenuEditModeTests
    {
        [Test]
        public void RebuildingTheDocumentReappliesTheCollapsedState()
        {
            var owner = new GameObject("Wrist");
            try
            {
                var box = owner.AddComponent<BoxCollider>();
                var sheet = owner.AddComponent<HotbarStripController>();
                var attr = (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(
                    typeof(HotbarStripController), typeof(UiToolkitScreenAttribute));
                var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(attr.DocumentAssetPath);
                for (int pass = 0; pass < 2; pass++)
                {
                    var root = tree.Instantiate();
                    sheet.AttachForTest(root);
                    sheet.SetVisible(true, true);
                    Assert.That(sheet.IsBound, Is.True);
                    Assert.That(root.Q("bv-wrist").ClassListContains("hb-closed"), Is.True);
                    Assert.That(root.Q("bv-status-band").pickingMode, Is.EqualTo(PickingMode.Ignore));
                    var frames = root.Query<VisualElement>(className: "bv-input-surface").ToList();
                    Assert.That(frames.Select(frame => frame.name),
                        Is.EquivalentTo(new[] { "bv-wrist-launch", "bv-tiles", "bv-hotbar-strip" }),
                        "Status and the floating item name must be outside the interactive groups.");
                    Assert.That(root.Q<Button>("bv-wrist-launch").ClassListContains("hb-closed"), Is.True);
                    Assert.That(box.enabled, Is.False);
                    Assert.That(sheet.IsWristMenuOpen, Is.False);
                    for (int i = 0; i < 3; i++)
                        Assert.That(root.Q<Button>("bv-tile-" + i), Is.Not.Null);
                    for (int i = 0; i < HotbarStripController.SlotCount; i++)
                        Assert.That(root.Q("bv-hotbar-slot-" + i), Is.Not.Null);
                    sheet.SetVisible(false, false);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }

        [TestCase(false, true)]
        [TestCase(false, false)]
        [TestCase(true, false)]
        public void MenuIsAPoseFreeFallback(bool creative, bool hasJournal)
        {
            string[] buttons = MenuActions.PauseMenu(creative, creative: creative, hasJournal: hasJournal)
                .Select(row => row.ActionId).ToArray();
            Assert.That(buttons[0], Is.EqualTo(MenuActions.PauseResume));
            Assert.That(buttons, Does.Contain(MenuActions.MenuPack));
            Assert.That(buttons.Contains(MenuActions.MenuJournal), Is.EqualTo(!creative && hasJournal));
            Assert.That(buttons.Contains(MenuActions.PauseCreativeTools), Is.EqualTo(creative));
            Assert.That(buttons, Does.Contain(MenuActions.SettingsOpenControls));
            Assert.That(buttons, Does.Not.Contain("pause.save_game"));
            Assert.That(buttons.Distinct().Count(), Is.EqualTo(buttons.Length));
        }
    }
}
