using System.Globalization;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.UI.Toolkit;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // The card sits above the optional comfort anchor. The controller ray owns targeting.
    [UiToolkitScreen(MenuActions.GameplayHudScreen, "Assets/Blockiverse/UI/Documents/MiningProgress.uxml",
        400, 112, UiToolkitPlacementProfile.Hud, Panel = Core.HudPanel.Hint,
        HudLocalX = -0.58f, HudLocalY = -0.246f, HudPitchDegrees = 11f, HudYawDegrees = -27f, NonInteractive = true)]
    public sealed class MiningProgressController : UiToolkitScreenController
    {
        VisualElement target;
        Label targetName;
        Label action;
        VisualElement targetIcon;
        VisualElement miningBody;
        Label miningLabel;
        VisualElement miningFill;

        BlockiverseItemIconLibrary icons;
        CreativeInteractionController interaction;
        CreativeWorldManager world;
        WorldSpaceUiPlacementController placement;
        Vector3? ordinaryPosition;
        Quaternion ordinaryRotation;
        IBlockiverseCreativeInputBridge bridge;
        MultiplayerSurvivalSync sync;
        BlockiverseComfortSettings comfort;
        bool swing;
        BlockId? aimedBlock;
        NpcView? aimedNpc;
        ItemId heldItem;
        bool showingTarget;
        int pendingActor;
        BlockPosition? pendingBlock;
        float steadySince;
        int percent = -1;
        float fill;

        public override string ScreenId => MenuActions.GameplayHudScreen;
        public bool IsShowingMiningProgress { get; private set; }

        protected override bool OnAttach(VisualElement root)
        {
            bool ok = true;
            target = Require<VisualElement>(root, "bv-target", ref ok);
            targetName = Require<Label>(root, "bv-target-name", ref ok);
            targetIcon = Require<VisualElement>(root, "bv-target-icon", ref ok);
            action = Require<Label>(root, "bv-target-action", ref ok);
            miningBody = Require<VisualElement>(root, "bv-mining-body", ref ok);
            miningLabel = Require<Label>(root, "bv-mining-label", ref ok);
            miningFill = Require<VisualElement>(root, "bv-mining-fill", ref ok);
            if (ok)
            {
                ClearTarget();
                RefreshProgress();
                Root?.EnableInClassList("mp-mirror", ordinaryPosition.HasValue);
                if (IsVisible)
                    OnShown();
            }
            return ok;
        }

        protected override void OnRegisterCallbacks() { }
        protected override void OnUnregisterCallbacks() { }

        protected override void OnDetach()
        {
            OnHidden();
            target = targetIcon = miningBody = miningFill = null;
            targetName = action = miningLabel = null;
        }

        protected override void OnShown()
        {
            Unsubscribe();
            comfort = FindRigComponent<BlockiverseComfortSettings>();
            bridge = GetComponentInParent<IBlockiverseCreativeInputBridge>(true);
            if (icons == null)
                icons = FindRigComponent<BlockiverseItemIconLibrary>();
            if (interaction == null)
                interaction = FindWorldComponent<CreativeInteractionController>();
            sync = FindNetworkComponent<MultiplayerSurvivalSync>();
            if (world == null)
                world = FindWorldComponent<CreativeWorldManager>();
            if (placement == null)
                TryGetComponent(out placement);
            if (bridge != null)
            {
                bridge.MiningProgressChanged += OnMiningProgressChanged;
                bridge.MiningProgressCleared += OnMiningProgressCleared;
            }
            if (sync != null)
                sync.CommandFeedback += OnHarvestCommandFeedback;
        }

        protected override void OnHidden()
        {
            Unsubscribe();
            MakeRoomForMirror(false);
            IsShowingMiningProgress = false;
            ClearTarget();
        }

        void OnDestroy() => Unsubscribe();

        void Unsubscribe()
        {
            if (bridge != null)
            {
                bridge.MiningProgressChanged -= OnMiningProgressChanged;
                bridge.MiningProgressCleared -= OnMiningProgressCleared;
                bridge = null;
            }
            if (sync != null)
                sync.CommandFeedback -= OnHarvestCommandFeedback;
            sync = null;
        }

        // Keep the reflection visible while the controller points at a block.
        // Move once per activation, using the same scaled inset as the day panel.
        void MakeRoomForMirror(bool active)
        {
            if (active == ordinaryPosition.HasValue || placement == null || !placement.HudPosition.HasValue ||
                active && comfort != null && comfort.HudLayout[HudPanel.Hint].HasValue)
                return;

            if (active)
            {
                ordinaryPosition = placement.HudPosition;
                ordinaryRotation = transform.localRotation;
                placement.SetHudPosition(new Vector3(-.633f, .208f, ordinaryPosition.Value.z));
                transform.localRotation = Quaternion.Euler(-9f, -29f, 0);
            }
            else
            {
                placement.SetHudPosition(ordinaryPosition.Value);
                transform.localRotation = ordinaryRotation;
                ordinaryPosition = null;
            }
            Root?.EnableInClassList("mp-mirror", active);
        }

        void LateUpdate()
        {
            if (!IsVisible || !IsBound)
                return;
            MakeRoomForMirror(world != null && world.Presentation is BlockiverseWorldPresentation presentation &&
                presentation.HasActiveMirror);
            // A passing hand is not an inspection command. Keep resource hints off
            // during ordinary play and wait for a deliberate aim on other actors.
            var pointed = (bridge as INpcPointer)?.PointedNpc;
            int actorId = pointed?.Id ?? 0;
            BlockPosition? cell = actorId == 0 ? bridge?.HarvestTarget : null;
            if (actorId != pendingActor || !System.Nullable.Equals(cell, pendingBlock))
            {
                pendingActor = actorId;
                pendingBlock = cell;
                steadySince = Time.unscaledTime;
                if (!IsShowingMiningProgress && showingTarget) ClearTarget();
            }
            if (!IsShowingMiningProgress && Time.unscaledTime - steadySince < (actorId != 0 ? .24f : .48f))
                return;
            if (!IsShowingMiningProgress && pointed is NpcView npc && sync != null)
            {
                ShowNpc(npc, sync.EquippedItem.ItemId);
                return;
            }
            if (!IsShowingMiningProgress && bridge?.HarvestTarget is BlockPosition bed && sync != null &&
                sync.TryGetBed(bed, out var view))
            {
                ShowBed(view, sync.EquippedItem.ItemId);
                return;
            }
            if (aimedNpc.HasValue || aimedBed.HasValue) ClearTarget();
            if (!IsShowingMiningProgress && (comfort == null || !comfort.SurvivalPointerEnabled))
            {
                if (aimedBlock.HasValue) ClearTarget();
                return;
            }
            if (bridge?.HarvestTarget is not BlockPosition position || sync == null ||
                interaction == null || !interaction.TryGetBlock(position, out BlockId block) ||
                block == BlockRegistry.Air)
            {
                if (aimedBlock.HasValue)
                    ClearTarget();
                return;
            }

            // Crossing another cell of the same material does not require a new
            // harvest calculation, string formatting, or an icon lookup.
            ItemId hand = sync.EquippedItem.ItemId;
            bool useSwing = comfort != null && comfort.MiningMethod == SurvivalMiningMethod.Swing;
            if (aimedBlock == block && heldItem == hand && swing == useSwing)
                return;
            swing = useSwing;
            aimedBlock = block;
            heldItem = hand;
            sync.TryPreviewMining(position, out BlockHarvestResult preview);
            ShowTarget(preview);
        }

        GardenView? aimedBed;

        void ShowBed(GardenView view, ItemId hand)
        {
            if (aimedBed.HasValue && aimedBed.Value.Equals(view) && heldItem == hand) return;
            aimedBed = view;
            aimedNpc = null;
            aimedBlock = null;
            heldItem = hand;
            showingTarget = true;
            targetIcon.style.display = DisplayStyle.None;
            var d = GardenCatalog.Get(view.Kind);
            string name = ItemRegistry.Default.Get(d.Stock).Name;
            targetName.text = name;
            action.text = view.Dormant ? "Restore still water" :
                view.Kind == GardenKind.RouteBoard && view.Destination > 0 ?
                    NpcCatalog.Get(NpcCatalog.Residents[view.Destination - 1]).Name + " · Use to change" :
                d.Decoration ? "Use a mallet to retrieve" :
                view.Stage < GardenCatalog.Mature ? (view.Compost ? "Composted" : "Growing · Use compost") :
                d.Tool == HarvestToolKind.Hand ? "Use to gather" :
                "Use " + (d.Tier == 3 ? "Bronze " : d.Tier == 2 ? "Flint " : "") + d.Tool;
            ApplyDisplay();
        }

        void ShowNpc(NpcView npc, ItemId hand)
        {
            if (aimedNpc is NpcView old && old.Id == npc.Id && old.Kind == npc.Kind &&
                old.Hp == npc.Hp && old.Action == npc.Action && hand == heldItem) return;
            aimedBlock = null;
            aimedBed = null;
            aimedNpc = npc;
            heldItem = hand;
            showingTarget = true;
            var spec = NpcCatalog.Get(npc.Kind);
            targetIcon.style.display = DisplayStyle.None;
            targetName.text = npc.Kind.Hostile() ? $"{spec.Name}   {npc.Hp}/{spec.Health}" : spec.Name;
            action.text = npc.Kind.Named() ? "Trigger to talk" : npc.Kind.Domestic() ? "Trigger for care" :
                npc.Kind.Animal() ? "Trigger to observe" : npc.Action switch
                {
                    NpcAction.Recoil or NpcAction.Retreat or NpcAction.Cower => "Retreating",
                    NpcAction.Telegraph => "Move or raise a light",
                    _ => FieldGear.Power(hand) > 0 ? "Trigger to strike" : "Raise a light"
                };
            ApplyDisplay();
        }

        public void ShowTarget(BlockHarvestResult preview)
        {
            if (!IsBound || !preview.Succeeded ||
                !BlockRegistry.Default.TryGet(preview.BlockId, out BlockDefinition definition))
            {
                showingTarget = false;
                ApplyDisplay();
                return;
            }

            showingTarget = true;
            targetName.text = definition.Name;
            Sprite sprite = null;
            if (icons != null && (preview.Drop.IsEmpty || !icons.TryGetIcon(preview.Drop.ItemId, out sprite)))
                icons.TryGetIconById(definition.CanonicalId, out sprite);
            targetIcon.style.display = sprite == null ? DisplayStyle.None : DisplayStyle.Flex;
            targetIcon.style.backgroundImage = sprite != null
                ? new StyleBackground(sprite) : new StyleBackground(StyleKeyword.None);
            bool noYield = definition.Category == BlockCategory.Resource && definition.HarvestTierMin > 0 &&
                preview.Drops.Count == 0;
            if (noYield)
                action.text = preview.EffectiveTool == HarvestToolKind.Pickaxe
                    ? UiText.Format("ui.journal.pickaxe", definition.HarvestTierMin)
                    : UiText.Get("ui.journal.no_drop");
            else if (swing)
                action.text = UiText.Get("ui.mining.prompt");
            else
            {
                float seconds = preview.WorkRequired / (float)MiningFormula.TicksPerSecond;
                action.text = UiText.Format("ui.journal.mine", seconds.ToString("0.0", CultureInfo.InvariantCulture));
            }
            ApplyDisplay();
        }

        public void ClearTarget()
        {
            aimedBlock = null;
            aimedNpc = null;
            aimedBed = null;
            showingTarget = false;
            ApplyDisplay();
        }

        public void OnMiningProgressChanged(BlockPosition position, float elapsedSeconds, float requiredSeconds)
        {
            fill = requiredSeconds > 0 ? Mathf.Clamp01(elapsedSeconds / requiredSeconds) * 100f : 100f;
            int next = Mathf.RoundToInt(fill);
            bool changed = !IsShowingMiningProgress || percent != next;
            if (!IsShowingMiningProgress)
            {
                IsShowingMiningProgress = true;
                ApplyDisplay();
            }
            percent = next;
            if (changed)
                RefreshProgress();
        }

        public void OnMiningProgressCleared()
        {
            IsShowingMiningProgress = false;
            ApplyDisplay();
        }

        public void OnHarvestCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            if (result.CommandKind == SurvivalCommandKind.HarvestResource && !result.Accepted &&
                !result.PendingHostValidation && !result.IsDuplicate)
                OnMiningProgressCleared();
        }

        void RefreshProgress()
        {
            if (!IsShowingMiningProgress || miningLabel == null || miningFill == null)
                return;
            miningLabel.text = UiText.Format("ui.status.survival.mining_progress", percent);
            miningFill.style.width = Length.Percent(fill);
        }

        void ApplyDisplay()
        {
            if (target == null || targetName == null || action == null || targetIcon == null || miningBody == null)
                return;
            target.style.display = showingTarget || IsShowingMiningProgress ? DisplayStyle.Flex : DisplayStyle.None;
            targetName.style.display = showingTarget ? DisplayStyle.Flex : DisplayStyle.None;
            if (!showingTarget)
                targetIcon.style.display = DisplayStyle.None;
            action.style.display = showingTarget && !IsShowingMiningProgress ? DisplayStyle.Flex : DisplayStyle.None;
            miningBody.style.display = IsShowingMiningProgress ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
