using System;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.UI;
using NUnit.Framework;
using UnityEditor;

namespace Blockiverse.Tests.EditMode.Toolkit
{
    public sealed class HudPanelOverlapEditModeTests
    {
        [Test]
        public void TheOnlyHeadRelativeDisplayIsPassiveDiagnostics()
        {
            var panels = TypeCache.GetTypesWithAttribute<UiToolkitScreenAttribute>()
                .Select(type => (type, panel: (UiToolkitScreenAttribute)Attribute.GetCustomAttribute(
                    type, typeof(UiToolkitScreenAttribute))))
                .Where(item => item.panel != null).ToArray();

            var head = panels.Where(item => item.panel.PlacementProfile == UiToolkitPlacementProfile.Hud)
                .Select(item => item.type).ToArray();
            Assert.That(head, Is.EqualTo(new[] { typeof(GameplayDebugController) }));
            foreach (var (_, panel) in panels)
            {
                if (panel.PlacementProfile is UiToolkitPlacementProfile.Hud or
                    UiToolkitPlacementProfile.Caption or UiToolkitPlacementProfile.Target)
                {
                    Assert.That(panel.NonInteractive, Is.True, panel.PanelName);
                    Assert.That(panel.InputHeightPixels, Is.Zero, panel.PanelName);
                }
            }
            Assert.That(panels.Count(p => p.panel.PlacementProfile == UiToolkitPlacementProfile.Caption), Is.EqualTo(1));
            Assert.That(panels.Count(p => p.panel.PlacementProfile == UiToolkitPlacementProfile.Target), Is.EqualTo(2));

            var wrist = panels.Single(p => p.panel.PlacementProfile == UiToolkitPlacementProfile.Wrist);
            Assert.That(wrist.type, Is.EqualTo(typeof(HotbarStripController)));
            Assert.That(wrist.panel.PassiveTopPixels, Is.EqualTo(140), "Status band");
            Assert.That(wrist.panel.InputHeightPixels * .001f, Is.EqualTo(WristLauncher.ActionHeight).Within(.001f));
            Assert.That(wrist.panel.InputHeightPixels, Is.GreaterThan(0));
        }
    }
}
