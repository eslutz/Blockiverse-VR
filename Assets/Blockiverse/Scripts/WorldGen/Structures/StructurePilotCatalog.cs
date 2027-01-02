using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    /// <summary>Validates the four authored pilot sources as an explicit set.</summary>
    public static class StructurePilotCatalog
    {
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static IReadOnlyList<StructureTemplate> Load(string directory, BlockRegistry registry)
        {
            if (registry == null) throw new ArgumentNullException(nameof(registry));
            return Array.AsReadOnly(new[]
            {
                LoadOne(directory, registry, "cottage",
                    ("door.public", 1), ("door.interior", 1), ("bed.resident", 2), ("seat.dining", 2)),
                LoadOne(directory, registry, "bakery_workshop",
                    ("door.public", 2), ("door.interior", 1), ("bed.resident", 2), ("seat.dining", 2),
                    ("work", 1), ("hearth", 1), ("storage", 1)),
                LoadOne(directory, registry, "wickkeeper_lodge",
                    ("door.public", 4), ("door.interior", 1), ("bed.resident", 4), ("seat.dining", 3),
                    ("work", 1), ("hearth", 1), ("quest.light", 3)),
                LoadOne(directory, registry, "copper_kettle_inn",
                    ("door.public", 6), ("door.interior", 3), ("bed.resident", 3), ("bed.guest", 1),
                    ("seat.dining", 8), ("work", 2),
                    ("hearth", 1), ("storage", 2), ("route.landing", 2), ("quest.window", 3))
            });
        }

        static StructureTemplate LoadOne(string directory, BlockRegistry registry, string key,
            params (string role, int minimum)[] requirements)
        {
            string name = key + ".bvstructure";
            using var reader = new BinaryReader(File.OpenRead(Path.Combine(directory, name)));
            byte[] bytes = reader.ReadBytes(StructureTemplateCompiler.MaximumSourceBytes + 1);
            if (bytes.Length > StructureTemplateCompiler.MaximumSourceBytes)
                throw new InvalidDataException($"{name} exceeds the structure source limit.");

            StructureTemplate template;
            try
            {
                string source = Utf8.GetString(bytes);
                template = StructureTemplateCompiler.Compile(source.TrimStart('\uFEFF'), registry);
            }
            catch (Exception error) when (error is InvalidDataException or ArgumentException or FormatException)
            {
                throw new InvalidDataException($"{name}: {error.Message}", error);
            }

            if (!string.Equals(template.TemplateId, "official." + key, StringComparison.Ordinal))
                throw new InvalidDataException($"{name} has an unexpected template ID.");

            foreach (var rotation in template.Rotations)
                ValidateRoles(template.TemplateId, rotation, requirements);
            return template;
        }

        static void ValidateRoles(string templateId, StructureTemplateRotation rotation,
            (string role, int minimum)[] requirements)
        {
            var targetsByRole = new Dictionary<string, HashSet<BlockPosition>>(StringComparer.Ordinal);
            foreach (var marker in rotation.Markers)
            {
                if (!targetsByRole.TryGetValue(marker.Role, out var targets))
                {
                    targets = new HashSet<BlockPosition>();
                    targetsByRole.Add(marker.Role, targets);
                }
                if (!targets.Add(marker.Position))
                    throw new InvalidDataException($"{templateId} at {rotation.Degrees}° binds {marker.Role} twice at {marker.Position}.");
            }

            foreach (var (role, minimum) in requirements)
                if (!targetsByRole.TryGetValue(role, out var targets) || targets.Count < minimum)
                    throw new InvalidDataException($"{templateId} at {rotation.Degrees}° needs {minimum} distinct {role} markers.");
        }
    }
}
