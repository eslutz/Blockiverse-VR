using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Voxel;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    public sealed class SettlementTemplatePlacement
    {
        readonly Dictionary<string, StructureTemplateMarker> byId;

        internal SettlementTemplatePlacement(string templateId, string townId, BlockPosition anchor,
            StructureTemplateRotation design)
        {
            TemplateId = templateId;
            TownId = townId;
            Anchor = anchor;
            Design = design;
            var markers = design.Markers.Select(marker => new StructureTemplateMarker(marker.Id,
                marker.Role, anchor + marker.Position, marker.Facing,
                marker.Approach is { } approach ? anchor + approach : null)).ToArray();
            Markers = Array.AsReadOnly(markers);
            byId = markers.ToDictionary(marker => marker.Id, StringComparer.Ordinal);
        }

        public string TemplateId { get; }
        public string TownId { get; }
        public BlockPosition Anchor { get; }
        public StructureTemplateRotation Design { get; }
        public IReadOnlyList<StructureTemplateMarker> Markers { get; }
        public bool TryMarker(string id, out StructureTemplateMarker marker) => byId.TryGetValue(id, out marker);

        public bool ContainsColumn(int x, int z) =>
            x >= Anchor.X && x < Anchor.X + Design.Size.X && z >= Anchor.Z && z < Anchor.Z + Design.Size.Z;
    }

    internal sealed class SettlementTemplatePilot
    {
        internal const string Cottage = "official.cottage", Bakery = "official.bakery_workshop",
            Lodge = "official.wickkeeper_lodge", Inn = "official.copper_kettle_inn";
        static readonly BlockPosition Up = new BlockPosition(0, 1, 0);
        readonly BlockRegistry registry;
        readonly Dictionary<string, StructureTemplate> designs;

        internal SettlementTemplatePilot(BlockRegistry registry, IReadOnlyList<StructureTemplate> catalog)
        {
            this.registry = registry;
            designs = catalog.ToDictionary(design => design.TemplateId, StringComparer.Ordinal);
            foreach (string id in new[] { Cottage, Bakery, Lodge, Inn })
                if (!designs.ContainsKey(id)) throw new ArgumentException($"Missing pilot template {id}.", nameof(catalog));
        }

        internal static string DesignFor(SettlementBuilding building)
        {
            if (building == SettlementBuilding.Lodge) return Lodge;
            if (building == SettlementBuilding.Bakery) return Bakery;
            if (building == SettlementBuilding.Inn) return Inn;
            return building.Site == WorldSites.Market && building.Kind == SettlementBuilding.Structure.House &&
                building.X == -2 ? Cottage : null;
        }

        static BlockPosition OffsetFor(string id) => id switch
        {
            Lodge => new BlockPosition(-7, 0, -4),
            Bakery => new BlockPosition(-11, 0, -11),
            Inn => new BlockPosition(-6, 0, 7),
            Cottage => new BlockPosition(-4, 0, -15),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        static BlockPosition AnchorFor(string id, StructureTemplateRotation design, BlockPosition townFeet)
        {
            var offset = OffsetFor(id);
            return townFeet + new BlockPosition(offset.X, -2 - design.GroundY, offset.Z);
        }

        internal bool CanExcavateMarket(VoxelWorld world, WorldSites sites, BlockPosition townFeet)
        {
            var design = designs[Inn].GetRotation(0);
            var anchor = AnchorFor(Inn, design, townFeet);
            foreach (var cell in design.Cells)
            {
                if (cell.Position.Y > design.GroundY) continue;
                var at = anchor + cell.Position;
                if (!world.Bounds.Contains(at)) return false;
                // The existing market pad fills its footing before the cellar is stamped.
                int footing = SettlementLayout.FoundationY(sites.SurfaceY(at.X, at.Z), townFeet.Y - 1);
                if (at.Y < footing && Protected(world.GetBlock(at))) return false;
            }
            return true;
        }

        internal void Place(string id, VoxelWorld world, WorldSites sites, string town, BlockPosition townFeet)
        {
            var template = designs[id];
            int turn = id == Cottage && (DeterministicHash.Hash(world.Seed, townFeet.X, townFeet.Y, townFeet.Z, 7637) & 1) != 0 &&
                template.Rotations.Any(rotation => rotation.Degrees == 180) ? 180 : 0;
            var design = template.GetRotation(turn);
            int bearing = townFeet.Y - 2;
            var anchor = AnchorFor(id, design, townFeet);
            var placement = new SettlementTemplatePlacement(id, town, anchor, design);

            // The town planner supplies an existing graded pad. Cut the top pad cell
            // beneath the authored floor and let the inn's explicit volume carve its cellar.
            var floorOrigin = new BlockPosition(anchor.X, 0, anchor.Z);
            var cover = new StructureGradeLimits(1, 1, 1, design.Footprint.Count);
            bool MayChange(BlockPosition p) => !Protected(world.GetBlock(p));
            StructureBearingColumn? Pad(int x, int z)
            {
                var support = new BlockPosition(x, bearing, z);
                var surface = support + Up;
                if (!world.Bounds.Contains(support) || !world.Bounds.Contains(surface) ||
                    !registry.Get(world.GetBlock(support)).SupportsWalking) return null;
                var top = world.GetBlock(surface);
                if (FluidBlocks.IsFluid(top)) return new StructureBearingColumn(surface.Y, true);
                return registry.Get(top).SupportsWalking ? new StructureBearingColumn(surface.Y, false) :
                    top == B.Air ? new StructureBearingColumn(support.Y, false) : null;
            }
            if (!StructureGradePlanner.TryPlan(world.Bounds, floorOrigin, design.Footprint, bearing, cover,
                Pad, MayChange, out var grade, out var failure))
                throw Invalid(id, $"cannot grade the building pad ({failure.Reason} at {failure.Position})");

            foreach (var cell in design.Cells)
            {
                var at = anchor + cell.Position;
                if (!world.Bounds.Contains(at) || !MayChange(at))
                    throw Invalid(id, $"the authored volume conflicts with a protected cell at {at}");
            }
            foreach (var marker in placement.Markers)
                if (!world.Bounds.Contains(marker.Position) ||
                    marker.Approach is { } approach && !world.Bounds.Contains(approach + Up))
                    throw Invalid(id, $"marker {marker.Id} reaches outside the core");

            // Everything is still staged in the new world. The caller publishes it only
            // after all four lots and their final routes pass.
            foreach (var cut in grade.Cuts) world.SetBlock(cut, B.Air, false);
            foreach (var fill in grade.Fills) world.SetBlock(fill, B.CutstoneBlock, false);
            foreach (var cell in design.Cells)
            {
                // New settlement hearths receive their normal starting fuel from generation.
                int state = cell.Block == B.Fireplace ? FireplaceFuel.FullState : cell.State;
                world.SetBlock(anchor + cell.Position, cell.Block, false, state);
            }
            foreach (var marker in placement.Markers)
                if (marker.Role is "door.public" or "door.interior")
                {
                    sites.AddEntrance(marker.Position);
                    // The legacy frame cache only stores north/south-facing doors.
                    // Other orientations use the authored jambs and paired leaves.
                    var hinge = Furniture.DoorHinge(world, registry, marker.Position);
                    if (marker.Facing is { Z: not 0 } outward && hinge.X != 0)
                        world.RegisterDoorFrame(marker.Position, hinge.X > 0, outward.Z > 0);
                }
            sites.AddTemplate(placement);
        }

        bool Protected(BlockId block) => FluidBlocks.IsFluid(block) ||
            registry.Get(block).Category == BlockCategory.Resource;

        internal void ValidateFinal(VoxelWorld world, WorldSites sites)
        {
            foreach (string id in designs.Keys)
            {
                if (!sites.TryTemplate(id, out var placement)) throw Invalid(id, "no town lot was found");
                foreach (var cell in placement.Design.Cells)
                {
                    var at = placement.Anchor + cell.Position;
                    BlockId actual = world.GetBlock(at);
                    if (actual != cell.Block ||
                        BlockState.Directional(cell.Block) &&
                        (world.GetBlockState(at) & BlockState.StairMask) != cell.State)
                        throw Invalid(id, $"the finished town changed {registry.Get(cell.Block).CanonicalId} " +
                            $"at {cell.Position} (world {at}) to {registry.Get(actual).CanonicalId}");
                }
            }
            SettlementFurnishings.ValidatePilotBindings(world, sites, registry);
        }

        static InvalidOperationException Invalid(string id, string reason) =>
            new InvalidOperationException($"Structure pilot {id}: {reason}.");
    }
}
