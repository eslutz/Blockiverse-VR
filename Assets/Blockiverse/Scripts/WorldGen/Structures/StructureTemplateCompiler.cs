using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Blockiverse.Voxel;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.WorldGen
{
    /// <summary>Compiles bounded pilot source into immutable, engine-free placement data.</summary>
    public static class StructureTemplateCompiler
    {
        public const int MaximumSourceBytes = 1024 * 1024;
        public const int MaximumVolume = 65536;

        const int MaximumAxis = 128;
        const int MaximumMarkers = 256;
        const int MarkerMargin = 4;

        static readonly BlockPosition[] CardinalNeighbors =
        {
            new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1)
        };

        public static StructureTemplate Compile(string json, BlockRegistry registry)
        {
            if (registry == null) throw new ArgumentNullException(nameof(registry));
            if (string.IsNullOrEmpty(json) || json.Length > MaximumSourceBytes ||
                Encoding.UTF8.GetByteCount(json) > MaximumSourceBytes)
                throw new FormatException("Structure source is empty or exceeds its byte budget.");

            var source = ReadSource(json);
            RejectUnknownFields(source, "formatVersion", "templateId", "templateRevision", "size",
                "groundY", "rotations", "terrainStrategies", "footprint", "cells", "markers");
            if (Integer(source["formatVersion"]) != 1)
                throw Invalid(source, "unsupported format version");
            string id = Identifier(source["templateId"]);
            if (!id.Contains('.'))
                throw Invalid(source["templateId"], "template ID must include a namespace");
            int revision = Integer(source["templateRevision"]);
            if (revision < 1)
                throw Invalid(source["templateRevision"], "revision must be positive");

            var size = Vector(source["size"]);
            if (size.X < 1 || size.X > MaximumAxis || size.Y < 1 || size.Y > MaximumAxis ||
                size.Z < 1 || size.Z > MaximumAxis || size.X * size.Y * size.Z > MaximumVolume)
                throw Invalid(source["size"], "volume exceeds the pilot bounds");
            int ground = Integer(source["groundY"]);
            if (ground < -1 || ground >= size.Y)
                throw Invalid(source["groundY"], "ground datum lies outside the allowed vertical range");

            var turns = ReadArray(source["rotations"], 4).Select(Integer).ToArray();
            if (turns.Length == 0 || turns.Distinct().Count() != turns.Length ||
                turns.Any(degrees => degrees < 0 || degrees > 270 || degrees % 90 != 0))
                throw Invalid(source["rotations"], "expected unique quarter turns");
            var strategies = ReadArray(source["terrainStrategies"], 7).Select(Identifier).ToArray();
            if (strategies.Length == 0 || strategies.Distinct().Count() != strategies.Length ||
                strategies.Any(strategy => strategy is not ("snap_to_surface" or "level" or
                    "raised_foundation" or "terrace" or "stilts" or "embed" or "span")))
                throw Invalid(source["terrainStrategies"], "unknown or repeated terrain strategy");

            var footprint = ReadFootprint(source["footprint"], size);
            var cells = ReadCells(source["cells"], size, registry);
            ValidateAssemblies(cells);
            var markers = ReadMarkers(source["markers"], size, cells, registry);
            return new StructureTemplate(id, revision, strategies,
                turns.OrderBy(turn => turn).Select(turn =>
                    Rotate(turn, size, ground, footprint, cells.Values, markers)).ToArray());
        }

        static JObject ReadSource(string json)
        {
            try
            {
                using var text = new StringReader(json);
                using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 12 };
                var source = JObject.Load(reader, new JsonLoadSettings
                    { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                if (reader.Read())
                    throw new FormatException("Expected a single structure record.");
                return source;
            }
            catch (JsonException exception)
            {
                throw new FormatException("Invalid structure JSON.", exception);
            }
        }

        static HashSet<BlockPosition> ReadFootprint(JToken token, BlockPosition size)
        {
            var footprint = new HashSet<BlockPosition>();
            foreach (var value in ReadArray(token, size.X * size.Z))
            {
                var column = ReadArray(value, 2);
                if (column.Count != 2)
                    throw Invalid(value, "expected an XZ column");
                var position = new BlockPosition(Integer(column[0]), 0, Integer(column[1]));
                if (!Inside(position, size) || !footprint.Add(position))
                    throw Invalid(value, "duplicate or out-of-bounds footprint column");
            }
            if (footprint.Count == 0)
                throw Invalid(token, "expected at least one bearing column");
            return footprint;
        }

        static Dictionary<BlockPosition, StructureTemplateCell> ReadCells(JToken token, BlockPosition size, BlockRegistry registry)
        {
            var cells = new Dictionary<BlockPosition, StructureTemplateCell>();
            foreach (var entry in ReadArray(token, size.X * size.Y * size.Z))
            {
                var spec = ReadObject(entry);
                RejectUnknownFields(spec, "position", "extent", "op", "block", "state");
                var position = Vector(spec["position"]);
                var extent = spec["extent"] == null ? new BlockPosition(1, 1, 1) : Vector(spec["extent"]);
                if (!Inside(position, size) || extent.X < 1 || extent.X > size.X - position.X ||
                    extent.Y < 1 || extent.Y > size.Y - position.Y || extent.Z < 1 || extent.Z > size.Z - position.Z)
                    throw Invalid(entry, "cell run exceeds the structure volume");

                BlockId block = B.Air;
                int state = BlockState.Default;
                switch (ReadString(spec["op"]))
                {
                    case "CLEAR":
                        if (spec["block"] != null || spec["state"] != null)
                            throw Invalid(entry, "CLEAR cannot contain a block or state");
                        break;
                    case "PLACE":
                        string name = Identifier(spec["block"]);
                        if (!registry.TryGetByCanonicalId(name, out var definition) || definition.CanonicalId != name ||
                            definition.Id == B.Air || definition.Category == BlockCategory.Fluid || Furniture.IsOpen(definition.Id))
                            throw Invalid(spec["block"], "expected a canonical placeable block without live fluid or open-door state");
                        block = definition.Id;
                        state = spec["state"] == null ? BlockState.Default : Integer(spec["state"]);
                        if (state != BlockState.Default && (!BlockState.Directional(block) || (state & ~BlockState.StairMask) != 0))
                            throw Invalid(spec["state"], "unsupported template block state");
                        break;
                    default:
                        throw Invalid(spec["op"], "expected explicit PLACE or CLEAR");
                }

                for (int z = position.Z; z < position.Z + extent.Z; z++)
                for (int y = position.Y; y < position.Y + extent.Y; y++)
                for (int x = position.X; x < position.X + extent.X; x++)
                {
                    var cell = new BlockPosition(x, y, z);
                    if (!cells.TryAdd(cell, new StructureTemplateCell(cell, block, state)))
                        throw Invalid(entry, $"conflicting operations at {cell}");
                }
            }
            if (!cells.Values.Any(cell => !cell.Clear))
                throw Invalid(token, "expected at least one placed block");
            return cells;
        }

        static void ValidateAssemblies(Dictionary<BlockPosition, StructureTemplateCell> cells)
        {
            foreach (var cell in cells.Values)
            {
                if (Furniture.TryPartner(cell.Position, cell.Block, out var partner, out var expected, cell.State) &&
                    (!cells.TryGetValue(partner, out var other) || other.Block != expected ||
                     Furniture.IsBed(cell.Block) && other.State != cell.State))
                    throw new FormatException($"Block at {cell.Position} is missing its partner at {partner}.");
                if (cell.Block != B.Bedroll) continue;
                var leg = Furniture.SleepFoot(cell.Position, cell.Block, cell.State);
                if (BlockAt(cells, leg) != B.Air || BlockAt(cells, leg + new BlockPosition(0, 1, 0)) != B.Air)
                    throw new FormatException($"Bedroll at {cell.Position} has obstructed leg space at {leg}.");
            }
        }

        static List<StructureTemplateMarker> ReadMarkers(JToken token, BlockPosition size,
            Dictionary<BlockPosition, StructureTemplateCell> cells, BlockRegistry registry)
        {
            var markers = new List<StructureTemplateMarker>();
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in ReadArray(token, MaximumMarkers))
            {
                var spec = ReadObject(entry);
                RejectUnknownFields(spec, "id", "role", "position", "facing", "approach");
                string id = Identifier(spec["id"]), role = Identifier(spec["role"]);
                if (!ids.Add(id))
                    throw Invalid(spec["id"], "duplicate marker ID");
                var position = Vector(spec["position"]);
                BlockPosition? facing = OptionalVector(spec["facing"]);
                BlockPosition? approach = OptionalVector(spec["approach"]);
                if (!Inside(position, size, MarkerMargin) ||
                    (approach is { } route && !Inside(route, size, MarkerMargin)))
                    throw Invalid(entry, "marker or approach exceeds the allowed margin");
                if (facing is { } direction && !CardinalNeighbors.Contains(direction))
                    throw Invalid(spec["facing"], "expected a horizontal unit direction");
                if (!ValidMarker(role, position, cells, registry))
                    throw Invalid(entry, $"marker {id} does not target a feature supported by role {role}");
                if (role is "door.public" or "door.interior" or "bed.resident" or "bed.guest" or "work" or "seat.dining")
                {
                    if (approach is not { } standing)
                        throw Invalid(entry, $"marker {id} needs an approach");
                    if (BlocksApproach(standing) || BlocksApproach(standing + new BlockPosition(0, 1, 0)))
                        throw Invalid(entry, $"marker {id} has an obstructed approach at {standing}");
                    var offset = new BlockPosition(standing.X - position.X, standing.Y - position.Y, standing.Z - position.Z);
                    if (!CardinalNeighbors.Contains(offset))
                        throw Invalid(entry, $"marker {id} needs an adjacent approach");
                }
                markers.Add(new StructureTemplateMarker(id, role, position, facing, approach));
            }
            return markers;

            bool BlocksApproach(BlockPosition position)
            {
                var block = BlockAt(cells, position);
                return block == B.Campfire || registry.Get(block).HasGroundCollider;
            }
        }

        static bool ValidMarker(string role, BlockPosition position, Dictionary<BlockPosition, StructureTemplateCell> cells,
            BlockRegistry registry)
        {
            var block = BlockAt(cells, position);
            return role switch
            {
                "door.public" or "door.interior" => block == B.Doorleaf,
                "bed.resident" or "bed.guest" => block == B.WoodenBed,
                "work" => registry.Get(block).Category == BlockCategory.Station,
                "storage" => block == B.StorageCrate || block == B.PantryJar || block == B.ReedBasket ||
                    block == B.PondBasket || block == B.ToolRack || block == B.Shelf,
                "light" => LightSources.Get(block).Level > 0,
                "hearth" => block == B.Fireplace || block == B.Campfire,
                "furniture" => Furniture.IsSeat(block) || Furniture.IsSurface(block),
                "seat.dining" => Furniture.IsSeat(block) &&
                    CardinalNeighbors.Any(direction => BlockAt(cells, position + direction) == B.Table),
                "quest.light" or "route.landing" => block == B.Air,
                "quest.window" => block == B.Air &&
                    CardinalNeighbors.Any(direction => BlockAt(cells, position + direction) == B.ClearpaneGlass),
                _ => false
            };
        }

        static BlockId BlockAt(Dictionary<BlockPosition, StructureTemplateCell> cells, BlockPosition position) =>
            cells.TryGetValue(position, out var cell) ? cell.Block : B.Air;

        static StructureTemplateRotation Rotate(int degrees, BlockPosition size, int ground,
            IEnumerable<BlockPosition> footprint, IEnumerable<StructureTemplateCell> cells,
            IEnumerable<StructureTemplateMarker> markers)
        {
            BlockPosition Position(BlockPosition p) => degrees switch
            {
                90 => new BlockPosition(p.Z, p.Y, size.X - 1 - p.X),
                180 => new BlockPosition(size.X - 1 - p.X, p.Y, size.Z - 1 - p.Z),
                270 => new BlockPosition(size.Z - 1 - p.Z, p.Y, p.X),
                _ => p
            };
            BlockPosition? Direction(BlockPosition? vector)
            {
                if (vector is not { } v) return null;
                return degrees switch
                {
                    90 => new BlockPosition(v.Z, v.Y, -v.X),
                    180 => new BlockPosition(-v.X, v.Y, -v.Z),
                    270 => new BlockPosition(-v.Z, v.Y, v.X),
                    _ => v
                };
            }
            int State(StructureTemplateCell cell) => BlockState.Directional(cell.Block)
                ? (cell.State + degrees / 45) & BlockState.StairMask
                : cell.State;

            var rotatedSize = degrees is 90 or 270 ? new BlockPosition(size.Z, size.Y, size.X) : size;
            return new StructureTemplateRotation(degrees, rotatedSize, ground,
                footprint.Select(Position).OrderBy(p => p.Z).ThenBy(p => p.X).ToArray(),
                cells.Select(cell => new StructureTemplateCell(Position(cell.Position), cell.Block, State(cell)))
                    .OrderBy(cell => cell.Position.Z).ThenBy(cell => cell.Position.Y).ThenBy(cell => cell.Position.X).ToArray(),
                markers.OrderBy(marker => marker.Id, StringComparer.Ordinal)
                    .Select(marker => new StructureTemplateMarker(marker.Id, marker.Role, Position(marker.Position),
                        Direction(marker.Facing), marker.Approach is { } approach ? Position(approach) : null)).ToArray());
        }

        static bool Inside(BlockPosition p, BlockPosition size, int margin = 0) =>
            p.X >= -margin && p.X < size.X + margin && p.Y >= -margin && p.Y < size.Y + margin &&
            p.Z >= -margin && p.Z < size.Z + margin;

        static BlockPosition Vector(JToken token)
        {
            var values = ReadArray(token, 3);
            if (values.Count != 3) throw Invalid(token, "expected three coordinates");
            return new BlockPosition(Integer(values[0]), Integer(values[1]), Integer(values[2]));
        }

        static BlockPosition? OptionalVector(JToken token) => token == null ? null : Vector(token);

        static JArray ReadArray(JToken token, int max) =>
            token is JArray values && values.Count <= max ? values : throw Invalid(token, "expected a bounded array");

        static JObject ReadObject(JToken token) => token as JObject ?? throw Invalid(token, "expected an object");

        static int Integer(JToken token) => token?.Type == JTokenType.Integer &&
            int.TryParse(token.ToString(Formatting.None), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
            ? number : throw Invalid(token, "expected a 32-bit integer");

        static string ReadString(JToken token) =>
            token?.Type == JTokenType.String ? token.Value<string>() : throw Invalid(token, "expected a string");

        static string Identifier(JToken token)
        {
            string id = ReadString(token);
            if (id.Length == 0 || id.Length > 96 || id.Split('.').Any(part => part.Length == 0) ||
                id.Any(c => c is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '.')))
                throw Invalid(token, "expected a canonical identifier");
            return id;
        }

        static void RejectUnknownFields(JObject source, params string[] allowed)
        {
            foreach (var property in source.Properties())
                if (System.Array.IndexOf(allowed, property.Name) < 0)
                    throw Invalid(property, "unknown structure field");
        }

        static FormatException Invalid(JToken token, string reason) =>
            new FormatException($"Invalid structure source at {token?.Path ?? "(missing field)"}: {reason}.");
    }
}
