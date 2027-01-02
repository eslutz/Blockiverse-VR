using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    public sealed class StructureTemplate
    {
        public string TemplateId { get; }
        public int TemplateRevision { get; }
        public IReadOnlyList<string> TerrainStrategies { get; }
        public IReadOnlyList<StructureTemplateRotation> Rotations { get; }

        internal StructureTemplate(string templateId, int templateRevision,
            string[] terrainStrategies, StructureTemplateRotation[] rotations)
        {
            TemplateId = templateId;
            TemplateRevision = templateRevision;
            TerrainStrategies = Array.AsReadOnly(terrainStrategies);
            Rotations = Array.AsReadOnly(rotations);
        }

        public StructureTemplateRotation GetRotation(int degrees)
        {
            foreach (var rotation in Rotations)
                if (rotation.Degrees == degrees) return rotation;
            throw new ArgumentOutOfRangeException(nameof(degrees), "This template does not permit that turn.");
        }
    }

    public sealed class StructureTemplateRotation
    {
        public int Degrees { get; }
        public BlockPosition Size { get; }
        public int GroundY { get; }
        public IReadOnlyList<BlockPosition> Footprint { get; }
        public IReadOnlyList<StructureTemplateCell> Cells { get; }
        public IReadOnlyList<StructureTemplateMarker> Markers { get; }

        internal StructureTemplateRotation(int degrees, BlockPosition size, int groundY,
            BlockPosition[] footprint, StructureTemplateCell[] cells, StructureTemplateMarker[] markers)
        {
            Degrees = degrees;
            Size = size;
            GroundY = groundY;
            Footprint = Array.AsReadOnly(footprint);
            Cells = Array.AsReadOnly(cells);
            Markers = Array.AsReadOnly(markers);
        }
    }

    public readonly struct StructureTemplateCell
    {
        public BlockPosition Position { get; }
        public BlockId Block { get; }
        public int State { get; }
        public bool Clear => Block == BlockRegistry.Air;

        internal StructureTemplateCell(BlockPosition position, BlockId block, int state)
        {
            Position = position;
            Block = block;
            State = state;
        }
    }

    public readonly struct StructureTemplateMarker
    {
        public string Id { get; }
        public string Role { get; }
        public BlockPosition Position { get; }
        public BlockPosition? Facing { get; }
        public BlockPosition? Approach { get; }

        internal StructureTemplateMarker(string id, string role, BlockPosition position,
            BlockPosition? facing, BlockPosition? approach)
        {
            Id = id;
            Role = role;
            Position = position;
            Facing = facing;
            Approach = approach;
        }
    }
}
