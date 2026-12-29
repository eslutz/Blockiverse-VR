using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.UIElements;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.UI
{
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/MiningProgress.uxml",
        420, 300, UiToolkitPlacementProfile.Target, NonInteractive = true)]
    public class MiningProgressController : UiToolkitScreenController
    {
        public const float Dwell = .15f;
        public override string ScreenId => MenuActions.GameplayHudScreen;
        public virtual Role Hand => Role.Right;
        public bool IsShowingMiningProgress { get; private set; }
        public bool IsShowingTarget { get; private set; }

        VisualElement box, verbs, trigger, grip, progress, ring;
        Label title, use, take, reason, percent, instruction;
        Lesson? teaching;
        InteractionAim previous;
        WorldSpaceUiPlacementController placement;
        float since;
        int painted = -1;
        bool refresh;
        string panel;
        bool visiting;
        UIDocument heldHint, sourceDocument;
        Label heldText;

        protected override bool OnAttach(VisualElement root)
        {
            bool found = true;
            box = Require<VisualElement>(root, "bv-target", ref found);
            instruction = Require<Label>(root, "bv-coaching", ref found);
            title = Require<Label>(root, "bv-target-name", ref found);
            verbs = Require<VisualElement>(root, "bv-target-action", ref found);
            trigger = Require<VisualElement>(root, "bv-trigger", ref found);
            grip = Require<VisualElement>(root, "bv-grip", ref found);
            use = Require<Label>(root, "bv-use", ref found);
            take = Require<Label>(root, "bv-take", ref found);
            reason = Require<Label>(root, "bv-reason", ref found);
            progress = Require<VisualElement>(root, "bv-mining-body", ref found);
            ring = Require<VisualElement>(root, "bv-mining-ring", ref found);
            percent = Require<Label>(root, "bv-mining-label", ref found);
            TryGetComponent(out placement);
            Clear();
            return found;
        }

        protected override void OnRegisterCallbacks()
        {
            if (ring != null) ring.generateVisualContent += PaintRing;
        }

        protected override void OnUnregisterCallbacks()
        {
            if (ring != null) ring.generateVisualContent -= PaintRing;
        }

        protected override void OnHidden()
        {
            Clear();
            HideHeldHint();
        }

        protected override void OnDetach()
        {
            Clear();
            if (heldHint != null) Destroy(heldHint.gameObject);
            heldHint = null;
            heldText = null;
            box = verbs = trigger = grip = progress = ring = null;
            title = use = take = reason = percent = instruction = null;
        }

        void Clear()
        {
            previous = default;
            IsShowingMiningProgress = IsShowingTarget = false;
            if (box != null) box.style.display = DisplayStyle.None;
            painted = -1;
            refresh = true;
        }

        protected void LateUpdate()
        {
            if (!IsVisible || !IsBound || placement == null || Host?.PointerSource == null)
            {
                HideHeldHint();
                return;
            }
            var source = Host.PointerSource;
            var aim = source.ReadAim(Hand);
            PresentHeldHint(aim.FoodContact);
            var other = source.ReadAim(ControllerScheme.Opposite(Hand));
            Present(aim, other, Time.unscaledTime, MenuController?.Router?.ActiveScreen.ScreenId,
                MenuController != null && MenuController.VisitActive);
        }

        void HideHeldHint()
        {
            if (heldText?.parent != null) heldText.parent.style.display = DisplayStyle.None;
        }

        // A passive world-space label needs its own transform because the
        // target may be several metres away. Reuse the existing panel, styles
        // and hand lifecycle. No collider, ray, input callbacks or screen.
        void PresentHeldHint(Vector3? point)
        {
            if (!point.HasValue)
            {
                HideHeldHint();
                return;
            }
            if (sourceDocument == null) sourceDocument = GetComponent<UIDocument>();
            if (heldHint == null)
            {
                var view = new GameObject("Held food hint") { layer = gameObject.layer };
                view.SetActive(false);
                view.transform.SetParent(transform.parent, false);
                heldHint = view.AddComponent<UIDocument>();
                heldHint.panelSettings = sourceDocument.panelSettings;
                heldHint.worldSpaceSizeMode = WorldSpaceSizeMode.Fixed;
                heldHint.worldSpaceSize = new Vector2(420, 60);
                heldHint.pivotReferenceSize = PivotReferenceSize.Layout;
                heldHint.pivot = Pivot.Center;
                view.SetActive(true);
            }
            var root = heldHint.rootVisualElement;
            if (root == null) return;
            if (heldText == null || heldText.parent != root)
            {
                var sheets = sourceDocument.rootVisualElement.styleSheets;
                for (int i = 0; i < sheets.count; i++) root.styleSheets.Add(sheets[i]);
                root.pickingMode = PickingMode.Ignore;
                root.AddToClassList("mp-target");
                heldText = new Label { name = "bv-held-food", pickingMode = PickingMode.Ignore };
                heldText.AddToClassList("mp-small");
                root.Add(heldText);
                HideHeldHint();
            }
            float alpha = placement.PlaceHeldHint(heldHint.transform, point.Value);
            if (alpha <= 0) { HideHeldHint(); return; }
            if (root.style.display.value != DisplayStyle.Flex)
            {
                heldText.text = UiText.Get("ui.held.food", ("action", UiText.Get(ControllerScheme.Trigger.LabelKey)));
                root.style.display = DisplayStyle.Flex;
            }
            root.style.opacity = alpha;
        }

        internal void Present(in InteractionAim aim, in InteractionAim other, float now,
            string activePanel = null, bool inVisit = false)
        {
            bool shared = aim.SameTarget(other);
            var coach = MenuController?.Controls?.Coach;
            Lesson? next = coach != null && coach.Target == Hand ? coach.Showing : null;
            bool mine = aim.Contact.HasValue;
            bool foodOnly = aim.Decision.Trigger == UseVerb.Eat && !aim.HitPoint.HasValue &&
                aim.Decision.Grip == TakeVerb.None;
            if (!aim.Visible || foodOnly || shared && (mine == other.Contact.HasValue ? Hand == Role.Left : !mine) ||
                !next.HasValue && AimText.Plain(aim) && InteractionLearning.Quiet)
            {
                if (previous.Visible) Clear();
                return;
            }

            // Air prompts have no cell, but should not restart their timer every frame.
            bool stable = previous.Visible && (aim.SameTarget(previous) ||
                !aim.HitPoint.HasValue && !previous.HitPoint.HasValue &&
                !previous.Contact.HasValue && previous.Context.Held.ItemId == aim.Context.Held.ItemId);
            if (!stable)
            {
                Clear();
                since = now;
            }
            ref readonly var c = ref aim.Context;
            ref readonly var old = ref previous.Context;
            refresh |= previous.Response != aim.Response || teaching != next ||
                panel != activePanel || visiting != inVisit || IsShowingMiningProgress != mine ||
                previous.Tool != aim.Tool || previous.Decision.Trigger != aim.Decision.Trigger || previous.Decision.Grip != aim.Decision.Grip ||
                previous.Decision.Hint != aim.Decision.Hint || c.SelectedBlock != old.SelectedBlock ||
                c.Held.ItemId != old.Held.ItemId || c.Actor?.Hp != old.Actor?.Hp ||
                c.Block == BlockRegistry.Lantern && LanternFuel.Percent(c.GroundState) != LanternFuel.Percent(old.GroundState) ||
                c.Garden?.Destination != old.Garden?.Destination || c.Garden?.Kind != old.Garden?.Kind ||
                c.Solid != old.Solid || c.Resting != old.Resting || c.Rest != old.Rest || previous.Pickup != aim.Pickup;
            previous = aim;
            panel = activePanel;
            visiting = inVisit;
            if (now - since < Dwell && !mine) return;
            if (placement == null || !placement.PlaceTarget(aim.Point))
            {
                Clear();
                return;
            }

            Root.EnableInClassList("mp-above", Hand == Role.Left && other.Visible && !shared);
            if (refresh)
            {
                refresh = false;
                IsShowingTarget = true;
                IsShowingMiningProgress = mine;
                box.style.display = DisplayStyle.Flex;
                teaching = next;
                box.EnableInClassList("mp-teaching", teaching.HasValue && !mine);
                if (teaching.HasValue && !mine)
                    instruction.text = CoachingText.For(teaching, FindRigComponent<BlockiverseComfortSettings>());
                Title(AimText.Target(aim, panel, visiting));
                Show(verbs, !mine);
                Show(progress, mine);
                if (!mine) Describe(aim);
            }
            if (!mine) return;
            int value = Mathf.RoundToInt(Mathf.Clamp01(aim.Progress) * 100);
            if (painted == value) return;
            painted = value;
            percent.text = UiText.Get("ui.aim.percent", ("amount", value));
            ring.MarkDirtyRepaint();
        }

        static void Show(VisualElement node, bool visible) =>
            node.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        void Title(string text)
        {
            title.text = text;
            title.EnableInClassList("mp-compact", text.Length > 20);
            title.EnableInClassList("mp-small", text.Length > 29);
        }

        void Describe(in InteractionAim aim)
        {
            var response = aim.Response;
            if (string.IsNullOrEmpty(response) && aim.Decision.Trigger is UseVerb.Sit or UseVerb.Sleep &&
                aim.Context.Rest != RestOutcome.Available)
                response = AimText.Rest(new RestNotice(aim.Context.Rest, aim.Context.Target));
            if (!string.IsNullOrEmpty(response))
            {
                Show(trigger, false);
                Show(grip, false);
                Show(reason, true);
                reason.text = response;
                reason.EnableInClassList("mp-small", reason.text.Length > 22);
                return;
            }
            string a = AimText.Use(aim);
            string b = AimText.Take(aim);
            bool none = a.Length + b.Length == 0 && aim.Decision.Trigger != UseVerb.Eat;
            Show(trigger, a.Length > 0);
            Show(grip, b.Length > 0);
            Show(reason, none);
            reason.text = none ? AimText.Reason(aim) : string.Empty;
            reason.EnableInClassList("mp-small", reason.text.Length > 22);

            // Keep both button silhouettes. Drop the text next to a glyph before
            // truncating the actual verb or the selected material.
            bool spell = a.Length + b.Length <= (a.Length > 0 && b.Length > 0 ? 9 : 15);
            use.text = spell && a.Length > 0 ? UiText.Get("ui.aim.use",
                ("action", UiText.Get(ControllerScheme.Trigger.LabelKey)), ("name", a)) : a;
            take.text = spell && b.Length > 0 ? UiText.Get("ui.aim.use",
                ("action", UiText.Get(ControllerScheme.Grip.LabelKey)), ("name", b)) : b;
            bool compact = use.text.Length + take.text.Length > 17;
            use.EnableInClassList("mp-small", compact);
            take.EnableInClassList("mp-small", compact);
        }

        void PaintRing(MeshGenerationContext context)
        {
            var pen = context.painter2D;
            pen.lineWidth = 6f;
            pen.lineCap = LineCap.Round;
            pen.strokeColor = new Color32(80, 102, 96, 255);
            pen.BeginPath();
            pen.Arc(ring.contentRect.center, 18f, Angle.Degrees(0), Angle.Degrees(360));
            pen.Stroke();
            if (painted <= 0) return;
            pen.strokeColor = new Color32(159, 238, 197, 255);
            pen.BeginPath();
            pen.Arc(ring.contentRect.center, 18f, Angle.Degrees(-90), Angle.Degrees(-90 + painted * 3.6f));
            pen.Stroke();
        }
    }
}
