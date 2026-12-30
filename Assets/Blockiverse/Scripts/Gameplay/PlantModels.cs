using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    /// <summary>One plant at one stage of growth, as plain arrays that a worker thread may read.</summary>
    public sealed class PlantModel
    {
        public readonly string Id;
        public readonly Vector3[] Vertices, Normals;
        // Places in the shared palette texture, and the same colours for meshes painted per vertex.
        public readonly Vector2[] Uvs;
        public readonly Color32[] Colors;
        // The first CoreCount indices draw the plant on their own. The rest are fine parts for close by.
        public readonly ushort[] Indices;
        public readonly int CoreCount;
        public readonly float Height;

        internal PlantModel(string id, BinaryReader r)
        {
            Id = id;
            int count = r.ReadInt32(), core = r.ReadInt32(), detail = r.ReadInt32();
            if (count < 3 || count > ushort.MaxValue || core < 1 || detail < 0 || core + detail > ushort.MaxValue)
                throw new InvalidDataException($"Invalid plant model counts: {id}.");
            Vertices = new Vector3[count];
            Normals = new Vector3[count];
            Uvs = new Vector2[count];
            Colors = new Color32[count];
            for (int i = 0; i < count; i++)
            {
                Vertices[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                Normals[i] = new Vector3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()).normalized;
                Uvs[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                Colors[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), 255);
                Height = Mathf.Max(Height, Vertices[i].y);
            }
            CoreCount = core * 3;
            Indices = new ushort[(core + detail) * 3];
            for (int i = 0; i < Indices.Length; i++)
                if ((Indices[i] = r.ReadUInt16()) >= count) throw new InvalidDataException($"Invalid plant model index: {id}.");
        }
    }

    /// <summary>
    /// Every plant in the world, garden beds included. The sources are the OBJ files in Art/Models/Flora.
    /// scripts/art/flora/build.py packs them into the file read here, because chunks are meshed on worker
    /// threads, where Unity assets cannot be opened.
    /// </summary>
    public static class PlantModels
    {
        public const string PackedPath = "Flora/flora_models";
        public const string PalettePath = "Flora/flora_palette";
        public const int GardenStages = 4;
        const uint Magic = 0x31465642; // BVF1

        static volatile Dictionary<string, PlantModel> byId;
        static PlantModel[] byBlock, garden;
        static Texture2D palette;

        public static IReadOnlyCollection<PlantModel> All { get { EnsureLoaded(); return byId.Values; } }

        /// <summary>Call on the main thread before meshing anywhere else.</summary>
        public static void EnsureLoaded()
        {
            if (byId != null) return;
            var asset = Resources.Load<TextAsset>(PackedPath);
            if (asset == null) throw new InvalidOperationException($"Missing Resources/{PackedPath}. Run scripts/art/flora/build.py.");
            Load(asset.bytes);
            Resources.UnloadAsset(asset);
        }

        public static void Load(byte[] packed)
        {
            using var reader = new BinaryReader(new MemoryStream(packed), Encoding.UTF8);
            if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Expected BVF1 plant models.");
            int count = reader.ReadInt32();
            var models = new Dictionary<string, PlantModel>(count, StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                string id = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte()));
                models.Add(id, new PlantModel(id, reader));
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Extra data after the last plant model.");

            int last = 0;
            foreach (var block in BlockRegistry.Default.All) last = Math.Max(last, block.Id.Value);
            var blocks = new PlantModel[last + 1];
            foreach (var block in BlockRegistry.Default.All)
                if (IsPlant(block)) models.TryGetValue(block.CanonicalId, out blocks[block.Id.Value]);

            var kinds = (GardenKind[])Enum.GetValues(typeof(GardenKind));
            var beds = new PlantModel[(int)kinds[^1] * GardenStages + GardenStages];
            foreach (var kind in kinds)
                for (int stage = 0; stage < GardenStages; stage++)
                    models.TryGetValue(GardenId(kind, stage), out beds[(int)kind * GardenStages + stage]);
            byBlock = blocks;
            garden = beds;
            byId = models;
        }

        public static bool IsPlant(BlockDefinition block) =>
            block.RenderShape is BlockRenderShape.Cross or BlockRenderShape.Decal && !ChunkMeshBuilder.HasFixtureMesh(block.Id);

        public static PlantModel For(BlockId block) =>
            block.Value >= 0 && block.Value < byBlock.Length ? byBlock[block.Value] : null;

        /// <summary>Null for deposits, lamps and other things in a bed that are not plants.</summary>
        public static PlantModel ForGarden(GardenKind kind, int stage)
        {
            EnsureLoaded();
            int at = (int)kind * GardenStages + Mathf.Clamp(stage, 0, GardenStages - 1);
            return at < garden.Length ? garden[at] : null;
        }

        public static string GardenId(GardenKind kind, int stage)
        {
            var name = new StringBuilder("garden");
            foreach (char c in kind.ToString())
            {
                if (char.IsUpper(c)) name.Append('_');
                name.Append(char.ToLowerInvariant(c));
            }
            return name.Append("_s").Append(stage).ToString();
        }

        public static Texture2D Palette
        {
            get
            {
                if (palette == null) palette = Resources.Load<Texture2D>(PalettePath);
                if (palette == null) throw new InvalidOperationException($"Missing Resources/{PalettePath}. Run scripts/art/flora/build.py.");
                return palette;
            }
        }
    }
}
