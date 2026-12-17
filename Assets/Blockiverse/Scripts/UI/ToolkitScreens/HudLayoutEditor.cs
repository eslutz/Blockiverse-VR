using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    /// <summary>Temporary grip targets on the actual HUD documents, including normally hidden ones.</summary>
    internal sealed class HudLayoutEditor
    {
        sealed class Target
        {
            public WorldSpaceUiPlacementController Panel;
            public Label Handle;
            public Pose? Draft;

            public Pose Pose => Draft ?? Panel.DefaultPose;
            public void Place() => Panel.transform.SetLocalPositionAndRotation(Pose.position, Pose.rotation);
        }

        readonly List<Target> targets = new();
        readonly HudLayout layout;
        readonly Transform head;
        readonly ComfortSettingsScreenController screen;
        readonly BoxCollider toolbar;
        readonly Vector3 oldSize;
        readonly Pose original;
        readonly WorldSpaceUiPlacementController placement;
        readonly BlockiversePanelPlacementMode mode;
        Target held;
        Pose grab, initial;
        float distance;
        bool wasPressed = true;

        public HudLayoutEditor(ComfortSettingsScreenController owner, BlockiverseComfortSettings settings)
        {
            screen = owner;
            layout = settings.HudLayout;
            foreach (var (_, controller) in owner.Host.Screens)
            {
                if (!controller.TryGetComponent(out WorldSpaceUiPlacementController panel) ||
                    panel.Panel == HudPanel.None || controller.Root?.parent == null) continue;
                head = controller.transform.parent;
                var label = new Label(UiText.Get(Key(panel.Panel))) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("hud-grab");
                if (settings.DarkJournal) label.AddToClassList("journal-dark");
                controller.Root.parent.Add(label);
                targets.Add(new Target { Panel = panel, Handle = label, Draft = layout[panel.Panel] });
            }
            original = new Pose(screen.transform.position, screen.transform.rotation);
            placement = screen.GetComponent<WorldSpaceUiPlacementController>();
            if (placement != null)
            {
                mode = placement.PlacementMode;
                placement.SetPlacementMode(BlockiversePanelPlacementMode.RecenterOnShow);
            }
            toolbar = screen.GetComponent<BoxCollider>();
            if (toolbar != null)
            {
                oldSize = toolbar.size;
                toolbar.size = new Vector3(6.6f, 1.68f, toolbar.size.z);
            }
            screen.Root.AddToClassList("hud-arranging");
        }

        static string Key(HudPanel panel) => panel switch
        {
            HudPanel.Clock => "ui.layout.clock",
            HudPanel.Vitals => "ui.layout.vitals",
            HudPanel.Belt => "ui.layout.belt",
            HudPanel.Hint => "ui.layout.hint",
            HudPanel.Pin => "ui.layout.pin",
            _ => "ui.layout.notice"
        };

        public void Reset()
        {
            held = null;
            foreach (var target in targets)
            {
                target.Draft = null;
                target.Place();
            }
        }

        public void Finish(bool save)
        {
            foreach (var target in targets)
            {
                target.Handle.RemoveFromHierarchy();
                if (target.Panel == null) continue;
                if (save) layout[target.Panel.Panel] = target.Draft;
                target.Panel.RestoreHudPose();
            }
            screen.Root?.RemoveFromClassList("hud-arranging");
            if (toolbar != null) toolbar.size = oldSize;
            if (placement != null) placement.SetPlacementMode(mode);
            screen.transform.SetPositionAndRotation(original.position, original.rotation);
        }

        public void Update(IHudGrabSource input)
        {
            if (head == null) return;
            screen.transform.SetPositionAndRotation(head.TransformPoint(new Vector3(0, .125f, 1.02f)),
                head.rotation * Quaternion.Euler(-7f, 0, 0));
            if (input == null || !input.TryGetHudPointer(out Pose world, out bool grip))
            {
                held = null;
                wasPressed = true;
                Highlight(null);
                return;
            }
            var aim = new Pose(head.InverseTransformPoint(world.position), Quaternion.Inverse(head.rotation) * world.rotation);
            if (!grip) held = null;
            Target hovered = held;
            if (held == null)
            {
                float nearest = float.MaxValue;
                foreach (var target in targets)
                {
                    Vector2 size = target.Panel.PanelSize * (.01f * target.Panel.transform.localScale.x);
                    if (!HudLayout.TryHit(target.Pose, size, aim, out float reach) || reach >= nearest)
                        continue;
                    hovered = target;
                    nearest = reach;
                }
                if (hovered != null && grip && !wasPressed)
                {
                    held = hovered;
                    grab = aim;
                    initial = held.Pose;
                    distance = nearest;
                }
            }
            else
            {
                held.Draft = HudLayout.Drag(initial, grab, aim, distance);
                held.Place();
            }
            Highlight(hovered);
            wasPressed = grip;
        }

        void Highlight(Target hovered)
        {
            foreach (var target in targets)
            {
                target.Handle.EnableInClassList("hud-grab--focus", target == hovered);
                target.Handle.EnableInClassList("hud-grab--held", target == held);
            }
        }
    }
}
