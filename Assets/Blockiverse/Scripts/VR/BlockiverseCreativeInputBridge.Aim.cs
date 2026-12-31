using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Role = Blockiverse.Core.BlockiverseControllerRole;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        NpcWorldPresenter population;
        SceneBinding<NpcWorldPresenter> populationBinding;

        sealed partial class Hand
        {
            public readonly Role Role;
            public XRRayInteractor Ray;
            public InteractionAim Aim;
            public BlockiverseRayDefaults.PointerHit PanelHit;
            public bool Ready;
            public FoodApproach Approach;
            public int HeldSlot;
            public int StairFacing;
            public ulong InventoryRevision;
            public readonly PointerReticle Reticle = new();
            BlockId cachedBlock;
            ItemId cachedItem;
            BlockHarvestResult cachedHarvest;
            string dropName;
            ItemId dropItem;

            public Hand(Role role) => Role = role;
            public Transform Origin => Ray.rayOriginTransform != null ? Ray.rayOriginTransform : Ray.transform;

            public void Reset()
            {
                Aim = default;
                PanelHit = default;
                Approach = default;
                Ready = false;
                cachedHarvest = default;
                Reticle.Hide();
            }

            public void Attach(XRRayInteractor ray)
            {
                if (ReferenceEquals(Ray, ray)) return;
                Release();
                Ray = ray;
#if UNITY_EDITOR || DEBUG
                ObserveHover(true);
#endif
            }

            public void Release()
            {
                Reset();
                Reticle.Dispose();
#if UNITY_EDITOR || DEBUG
                ObserveHover(false);
#endif
                Ray = null;
            }

            public ItemId DropItem(string name)
            {
                if (dropName != name)
                {
                    dropName = name;
                    dropItem = new ItemId(name);
                }
                return dropItem;
            }

            public BlockHarvestResult Harvest(MultiplayerSurvivalSync sync, BlockPosition cell, BlockId block)
            {
                // Allowing ground drops makes the preview independent of bag capacity.
                // Reuse it while block type and tool match, never for a host command.
                var item = sync.EquippedItem.ItemId;
                if (!cachedHarvest.Succeeded || cachedBlock != block || cachedItem != item)
                {
                    cachedBlock = block;
                    cachedItem = item;
                    sync.TryPreviewMining(cell, out cachedHarvest);
                }
                return cachedHarvest;
            }
        }

        void ReadHand(Hand hand, Transform head, IReadOnlyList<GroundItemView> items)
        {
            var role = hand.Role;
            hand.Attach(RayFor(role));
            var ray = hand.Ray;
            hand.Aim = default;
            hand.PanelHit = default;
            hand.Ready = false;
            if (ray == null || !ray.isActiveAndEnabled || inputRig == null ||
                !inputRig.CanPoint(role)) return;
            var path = new Ray(hand.Origin.position, hand.Origin.forward);
            ref var aim = ref hand.Aim;
            ref var c = ref aim.Context;
            var sample = BlockiverseRayDefaults.ReadHit(ray);
            var trace = new BlockiverseRayDefaults.PointerTrace(path, ray.maxRaycastDistance, sample);
            c.PanelOpen = inputRig.PanelOwnsInput || !BlockiverseRuntimeState.AllowWorldInput;
            c.OverUi = sample.OnPanel;
            if (c.PanelOpen || c.OverUi)
            {
                aim.Visible = c.PanelOpen && !c.OverUi && inputRig.BeltAvailable;
            }
            else if (inputRig.CanInteract(role) && interactionController != null &&
                (!syncBinding.HasBound || survivalSync != null))
            {
                hand.Ready = true;
                ResolveTargets(hand, head, items, sample, ref trace);
            }

            aim.HitPoint = trace.Point;
            if (c.OverUi)
            {
                hand.PanelHit = sample;
                aim.HitPoint = sample.TryPanelPoint(ray, out var current) ? current : null;
            }
            aim.Point = aim.HitPoint ?? path.GetPoint(1f);
            aim.Decision = UseVerbResolver.Resolve(c);
            if (!hand.Ready) return;
            if (c.PathPreview && (aim.Decision.HasGhost || aim.Decision.Trigger == UseVerb.ApplyTool ||
                aim.Decision.Hint == UseHint.CannotPlace))
            {
                c.Placement = c.Target;
                aim.Ghost = c.Block;
            }
            else if (!aim.Decision.HasGhost && aim.Decision.Hint != UseHint.CannotPlace)
                aim.Ghost = null;
            aim.Visible |= aim.Decision.Trigger != UseVerb.None || aim.Decision.Hint != UseHint.None;
            inputRig.ReadWorldButtons(role, sample, out bool use, out bool take);
            if (!use && !take) return;
            inputRig.PressingHand = role;
            try
            {
                if (use)
                {
                    OnUse(hand);
#if UNITY_EDITOR || DEBUG
                    hand.Used = true;
#endif
                }
                if (take && inputRig.CanInteract(role))
                {
                    OnTake(hand);
#if UNITY_EDITOR || DEBUG
                    hand.Took = true;
#endif
                }
            }
            finally { inputRig.PressingHand = null; }
        }

        void ResolveTargets(Hand hand, Transform head, IReadOnlyList<GroundItemView> items,
            in BlockiverseRayDefaults.PointerHit sample, ref BlockiverseRayDefaults.PointerTrace trace)
        {
            var role = hand.Role;
            ref var aim = ref hand.Aim;
            ref var c = ref aim.Context;
            var path = trace.Path;
            bool hit = sample.Found;
            var first = sample.Contact;
            bool survival = SurvivalInteractionActive;
            NpcView? actor = null;
            UseVerb site = UseVerb.None;
            BlockPosition marker = default;
            if (survival)
            {
                if (hit && first.collider.TryGetComponent<NpcContactBody>(out var body) && body.View.Id != 0)
                {
                    actor = body.View;
                }
                else if (FindNpc(survivalSync.VisibleNpcs, path, trace.Range, false, out var npc, out var npcPoint, true) &&
                         trace.Consider(npcPoint))
                {
                    actor = npc;
                }
                else if (population != null && population.TryAimAtSite(path, trace.Range, out site, out marker, out var point))
                {
                    trace.Consider(point);
                }
            }

            bool fluid = hit && first.collider.gameObject.layer == BlockiverseProject.FluidLayerIndex;
            RaycastHit solid = first;
            bool solidHit = hit && (!fluid || Physics.Raycast(path, out solid, hand.Ray.maxRaycastDistance,
                BlockiverseProject.InteractionLayerMask | BlockiverseProject.PassableLayerMask, QueryTriggerInteraction.Ignore));
            BlockPosition block = default;
            bool hasSolid = !actor.HasValue && solidHit && TryCell(solid, out block);
            bool useSurface = fluid && survival && survivalSync.EquippedItemTargetsFluid;
            var useHit = useSurface ? first : solid;
            BlockPosition target = block;
            bool hasUse = useSurface ? TryCell(first, out target) : hasSolid;
            if (actor.HasValue || site != UseVerb.None) hasUse = false;
            aim.Normal = useHit.normal;
            if (hasUse && fluid && !useSurface) trace.FollowSurface(useHit);
            // The same resolved cell and facing drive the preview and transaction.
            var selected = survival ? survivalSync.EquippedPlacementBlock : interactionController.SelectedBlock;
            bool stair = selected.HasValue && BlockState.Directional(selected.Value);
            if (stair)
                hand.StairFacing = BlockState.StairFacing(path.direction.x, path.direction.z, hand.StairFacing);
            int placementState = stair ? hand.StairFacing : 0;
            var placement = hasUse ? interactionController.ResolveStairPlacement(target, aim.Normal,
                selected ?? BlockRegistry.Air, ref placementState) : default;
            aim.PlacementState = placementState;
            if (survival)
            {
                hand.HeldSlot = survivalSync.HandSlot(role == Role.Left);
                hand.InventoryRevision = survivalSync.LocalInventory.Revision;
                c = survivalSync.DescribeUse(hasUse ? target : null, placement, actor, role == Role.Left);
                if (actor.HasValue) c.OutsideReach |= trace.Range > NpcCatalog.Reach;
                if (site != UseVerb.None)
                {
                    c.Target = marker;
                    c.Site = site;
                    c.OutsideReach = !survivalSync.TryGetLocalFeet(out var feet) || !NpcReach.Within(feet, marker);
                }
                c.Mining = mining && role == miningHand;
                if (!c.Mining && !(tunnelling && role == miningHand) && items != null && items.Count > 0 && head != null &&
                    inputRig.AnchorFor(role) is { IsTracked: true } anchor)
                {
                    var drop = BlockiverseGroundItemPresenter.FindTarget(items, head.position, anchor.transform.position,
                        path, trace.Range, directOnly: false, presenter: groundPresenter);
                    if (drop.Id != 0)
                    {
                        c.Drop = drop.Id;
                        aim.Pickup = hand.DropItem(drop.ItemId);
                        aim.PickupOrigin = drop.Position;
                        trace.Consider(drop.Position, BlockiverseGroundItemPresenter.AimRadius);
                    }
                }
                if (fluid && !useSurface && TryCell(first, out var water) &&
                    interactionController.TryGetBlock(water, out var surface))
                    c.WaterInFront = FluidBlocks.IsFreshwater(surface);
            }
            else
            {
                c.Creative = true;
                aim.Tool = interactionController.ArmedTool;
                c.Armed = aim.Tool != CreativeTool.None;
                c.PathPreview = hasUse && (int)aim.Tool >= (int)CreativeTool.DirtPath;
                if (c.PathPreview)
                    c.CanSurface = interactionController.CanSurface(target, aim.Tool) &&
                        CreativeInteractionController.IsBlockWithinInteractionReach(path.origin, target);
                c.SelectedBlock = interactionController.SelectedBlock;
                c.Target = target;
                c.Placement = placement;
                if (hasUse && interactionController.TryGetBlock(target, out var aimed)) c.Block = aimed;
            }

            if (hasSolid && interactionController.TryGetBlock(block, out var id) &&
                id != BlockRegistry.Air && !FluidBlocks.IsFluid(id))
            {
                c.TakeTarget = block;
                c.Solid = id;
                if (survival)
                {
                    aim.Harvest = hand.Harvest(survivalSync, block, id);
                    c.CannotMine = !aim.Harvest.Succeeded;
                }
            }
            BlockId? ghost = c.SelectedBlock;
            if (survival && BlockUseRules.CanPour(c.Held.ItemId, true, out var fluidId)) ghost = fluidId;
            if (hasUse && ghost.HasValue)
            {
                c.CanPlace = (c.Creative || c.CanPlace) && ghost.Value != BlockRegistry.Air &&
                    CreativeInteractionController.IsBlockWithinInteractionReach(path.origin, placement) &&
                    interactionController.CanPlaceBlock(placement, ghost.Value, aim.PlacementState);
            }
            aim.Ghost = ghost;
            aim.Visible = hasUse || actor.HasValue || site != UseVerb.None || c.Drop != 0 ||
                c.Mining || c.Resting;
        }

        static bool TryCell(RaycastHit hit, out BlockPosition cell)
        {
            cell = default;
            if (hit.collider == null) return false;
            var chunk = hit.collider.GetComponentInParent<VoxelChunkTarget>();
            return chunk != null && chunk.TryGetHitBlock(hit, out cell);
        }
    }
}
