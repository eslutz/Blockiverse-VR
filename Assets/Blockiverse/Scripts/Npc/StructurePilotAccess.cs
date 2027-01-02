using System;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Npc
{
    /// <summary>Checks the finished development world with the resident step rules before it is shown.</summary>
    public static class StructurePilotAccess
    {
        static readonly BlockPosition Up = new BlockPosition(0, 1, 0);
        static readonly BlockPosition[] Sides =
            { new BlockPosition(0, 0, 1), new BlockPosition(1, 0, 0), new BlockPosition(0, 0, -1), new BlockPosition(-1, 0, 0) };

        public static void Validate(VoxelWorld world, BlockRegistry registry, WorldSites sites)
        {
            var nav = new NpcNavigation(world, registry) { CanOpenEntrance = sites.IsPublicEntrance };
            foreach (var lot in sites.Templates)
            {
                if (!sites.TryFind(lot.TownId, out var square))
                    throw Invalid(lot, $"missing town {lot.TownId}");
                bool WithinTown(BlockPosition p) =>
                    Math.Abs(p.X - square.X) <= 22 && Math.Abs(p.Z - square.Z) <= 22 &&
                    Math.Abs(p.Y - square.Y) <= 16;
                var paths = Reachable(nav, square, WithinTown);
                var doors = new List<StructureTemplateMarker>();
                foreach (var marker in lot.Markers)
                {
                    if (marker.Approach is { } stand && (!nav.Walkable(stand) || !paths.Contains(stand)))
                        throw Invalid(lot, $"no usable two-way route to {marker.Id} at {stand} from {square}");
                    switch (marker.Role)
                    {
                        case "door.public":
                        case "door.interior":
                            if (marker.Approach is not { } outside || marker.Facing is not { } normal ||
                                !nav.Step(outside, -normal.X, -normal.Z, out var inside) || inside != marker.Position ||
                                !nav.Step(inside, normal.X, normal.Z, out var exit) || exit != outside)
                                throw Invalid(lot, $"threshold {marker.Id} cannot be crossed both ways");
                            if (marker.Role == "door.public")
                                doors.Add(marker);
                            else if (!nav.Step(inside, -normal.X, -normal.Z, out var room) || room != BedroomSide(marker) ||
                                !nav.Step(room, normal.X, normal.Z, out var threshold) || threshold != inside)
                                throw Invalid(lot, $"bedroom side of {marker.Id} is blocked");
                            break;
                        case "bed.resident":
                        case "bed.guest":
                            if (!Furniture.TryUsableWoodenBed(world, marker.Position, out var foot) ||
                                !Supported(marker.Position) || !Supported(foot))
                                throw Invalid(lot, $"bed {marker.Id} needs both supported halves and clear headroom");
                            break;
                        case "seat.dining":
                            if (!RestPlace.Usable(world, marker.Position, false) || !Supported(marker.Position))
                                throw Invalid(lot, $"seat {marker.Id} needs a supported seat with clear headroom");
                            break;
                        case "hearth":
                            VerifyHearth(lot, world, marker);
                            break;
                    }
                }

                foreach (var first in doors)
                foreach (var second in doors)
                {
                    var normal = first.Facing.Value;
                    var other = second.Facing.Value;
                    if (normal.X != -other.X || normal.Z != -other.Z) continue;
                    // Parallel lanes have their own checks. Restrict the path to the
                    // inside of the thresholds so walking around the roof cannot pass.
                    int Cross(BlockPosition p) => normal.X == 0 ? p.X : p.Z;
                    int Along(BlockPosition p) => normal.X == 0 ? p.Z : p.X;
                    if (Cross(first.Position) != Cross(second.Position)) continue;
                    bool Lane(BlockPosition p) =>
                        Math.Abs(Cross(p) - Cross(first.Position)) <= 1 &&
                        Along(p) >= Math.Min(Along(first.Position), Along(second.Position)) &&
                        Along(p) <= Math.Max(Along(first.Position), Along(second.Position)) &&
                        p.Y == first.Position.Y;
                    if (!Reachable(nav, first.Position, Lane).Contains(second.Position))
                        throw Invalid(lot, $"passage {first.Id} to {second.Id} is blocked");
                }
                VerifySleepingRooms(lot, world, registry);
            }

            bool Supported(BlockPosition p)
            {
                var below = new BlockPosition(p.X, p.Y - 1, p.Z);
                return world.Contains(below) && Furniture.CanStandOn(registry.Get(world.GetBlock(below)));
            }
        }

        static HashSet<BlockPosition> Reachable(NpcNavigation nav, BlockPosition start, Func<BlockPosition, bool> within)
        {
            var seen = new HashSet<BlockPosition> { start };
            var pending = new Queue<BlockPosition>();
            pending.Enqueue(start);
            while (pending.TryDequeue(out var cell))
                foreach (var side in Sides)
                    if (nav.Step(cell, side.X, side.Z, out var next) && within(next) &&
                        nav.Step(next, -side.X, -side.Z, out var back) && back == cell && seen.Add(next))
                        pending.Enqueue(next);
            return seen;
        }

        static void VerifyHearth(SettlementTemplatePlacement lot, VoxelWorld world, StructureTemplateMarker marker)
        {
            var section = HearthLayout.Describe(world, marker.Position);
            if (section.Piece != HearthPiece.RaisedBase)
                throw Invalid(lot, $"hearth {marker.Id} has no connected chimney");
            var exit = section.Stack + Up;
            while (world.Bounds.Contains(exit) && world.GetBlock(exit) == B.Chimney) exit += Up;
            for (var p = exit; world.Bounds.Contains(p); p += Up)
                if (world.GetBlock(p) != B.Air)
                    throw Invalid(lot, $"the chimney at {marker.Id} is covered at {p}");
        }

        static BlockPosition BedroomSide(StructureTemplateMarker door)
        {
            var p = door.Position;
            var direction = door.Facing.Value;
            return new BlockPosition(p.X - direction.X, p.Y, p.Z - direction.Z);
        }

        static void VerifySleepingRooms(SettlementTemplatePlacement lot, VoxelWorld world, BlockRegistry registry)
        {
            // Inspect the finished building without letting hillside or basement fill close a gap.
            var size = lot.Design.Size;
            var cells = lot.Design.Cells.ToDictionary(cell => cell.Position,
                cell => world.GetBlock(lot.Anchor + cell.Position));
            var directions = new[] { Sides[0], Sides[1], Sides[2], Sides[3], Up, new BlockPosition(0, -1, 0) };
            var exterior = Flood(new BlockPosition(-1, -1, -1));
            var doors = lot.Design.Markers.Where(marker => marker.Role == "door.interior").ToArray();
            var beds = lot.Design.Markers.Where(marker => marker.Role is "bed.resident" or "bed.guest").ToArray();
            foreach (var bed in beds)
            {
                var head = bed.Position + Up;
                if (exterior.Contains(head))
                    throw Invalid(lot, $"the room at {bed.Id} opens to the exterior");

                var room = Flood(head);
                if (!doors.Any(door => room.Contains(BedroomSide(door) + Up) &&
                                      !room.Contains(door.Approach.Value + Up)))
                    throw Invalid(lot, $"the room at {bed.Id} can be entered around its bedroom door");
                if (bed.Role == "bed.guest" &&
                    beds.Any(other => other.Role == "bed.resident" && room.Contains(other.Position + Up)))
                    throw Invalid(lot, $"the room at {bed.Id} opens into resident lodging");
            }

            HashSet<BlockPosition> Flood(BlockPosition origin)
            {
                var adjacent = new HashSet<BlockPosition> { origin };
                var pending = new Queue<BlockPosition>();
                pending.Enqueue(origin);
                while (pending.TryDequeue(out var at))
                    foreach (var direction in directions)
                    {
                        var p = at + direction;
                        if (p.X < -1 || p.X > size.X || p.Y < -1 || p.Y > size.Y || p.Z < -1 || p.Z > size.Z)
                            continue;
                        if (cells.TryGetValue(p, out var block) && SeparatesRoom(block)) continue;
                        if (adjacent.Add(p)) pending.Enqueue(p);
                    }
                return adjacent;
            }

            // Close the door for the test. Furniture cannot substitute for a section of wall.
            bool SeparatesRoom(BlockId block) => Furniture.IsDoor(block) ||
                registry.Get(block).HasGroundCollider && !Furniture.IsWoodwork(block) &&
                !FurnitureGeometry.HasParts(block) && !LightSources.IsFixture(block) &&
                block != B.StorageCrate && block != B.PantryJar && registry.Get(block).Category != BlockCategory.Station;
        }

        static InvalidOperationException Invalid(SettlementTemplatePlacement lot, string reason) =>
            new InvalidOperationException($"Structure pilot {lot.TemplateId}: {reason}.");
    }
}
