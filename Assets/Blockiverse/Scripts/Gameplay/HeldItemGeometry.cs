using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Bake one bit per texel in the editor. The headset never needs a readable copy of
    // an icon texture, a GPU readback, or a separate prefab for a food or crafting item.
    public static class HeldItemGeometry
    {
        public const int Size = 64;
        public const int MaskBytes = Size * Size / 8;
        const float IconWidth = 0.18f;
        const float HalfThickness = 0.013f;
        const float BlockWidth = 0.14f;
        // Grip space only. The same mesh is used by world drops and inventory previews.
        const float PalmBlockWidth = .066f;
        public const float TorchLength = .42f;
        public const float LanternHeight = .32f;
        public static readonly float GroveTorchLength = LightSources.Torch.Height;
        const float TorchGripOffset = .22f;
        public const float GroveLanternHeight = LanternHeight;
        public const float LanternHandleHeight = GroveLanternHeight * (7.5f / 16f);
        public static float HandleOffset(bool grove) => grove ? LanternHandleHeight : LanternHeight * (7.5f / 16f);

        // The same centred 14 cm mesh also serves drops. Only the object in the
        // grip receives the physical size, so stacked pickups remain compact.
        public static float GripScale(BlockId id, bool grove = true) => id == BlockRegistry.Glowwick
            ? (grove ? GroveTorchLength : TorchLength) / BlockWidth
            : LightSources.Get(id).Portable ? LanternHeight / BlockWidth : 1f;

        public static Vector3 LightSocket(Transform model, BlockId id)
        {
            // Match MultiplayerSurvivalSync.TryObserve. The model's up axis
            // follows grip forward on a torch and grip up on a lantern.
            // Recover the grip before applying the pack-independent offset.
            float handle = id == BlockRegistry.Glowwick ? -TorchGripOffset : 7.5f / 16f;
            Vector3 grip = model.TransformPoint(Vector3.up * (BlockWidth * handle));
            return grip + model.up * LightSources.GripOffset(id);
        }
        // Voxel Lit uses vertex blue for self illumination. Keep a small, local
        // readability floor on the handheld mesh without lighting the world around it.
        public const float HandheldLight = 0.12f;

        // Prefabs are authored upright with +Y along the handle. Unity's converted
        // OpenXR grip points +Z through the thumb, independent of the aiming ray.
        // Keep broad heads across the hand. On the other imports, -X is the
        // working side and faces away from the wrist (grip -Y).
        public static Quaternion ToolGripRotation(string canonicalId)
        {
            bool broad = ItemRegistry.Default.TryGetByCanonicalId(canonicalId, out var item)
                && (item.ToolClass == HarvestToolKind.Spade || item.ToolClass == HarvestToolKind.Tiller);
            return Quaternion.LookRotation(broad ? Vector3.down : Vector3.right, Vector3.forward);
        }

        // Socket and bite are model-local. Placement, hand labels and the
        // gesture all follow this same point even as a tracked grip rolls.
        public readonly struct Grip
        {
            public readonly Vector3 Socket;
            public readonly Vector3? Bite;
            public readonly Pose Local;
            public readonly float Scale;
            public Grip(Vector3 socket, Vector3 fingers, Quaternion rotation, float scale, Vector3? bite = null)
            {
                Socket = socket;
                Bite = bite;
                Scale = scale;
                Local = new Pose(fingers - rotation * (socket * scale), rotation);
            }
        }

        public static float FingerCurl(string id) => FingerCurl(id, out _);

        public static float FingerCurl(string id, out bool block)
        {
            block = false;
            if (string.IsNullOrEmpty(id) || !ItemRegistry.Default.TryGetByCanonicalId(id, out var item)) return 0;
            // Fixed fixtures can be held as construction items. They use a
            // narrow grip even though only portable fixtures cast light.
            if (item.BlockId.HasValue && LightSources.IsFixture(item.BlockId.Value)) return .9f;
            block = UsesBlockGeometry(item);
            return block ? .70f : ConsumableEffects.IsFood(item.Id) ? .61f : .84f;
        }

        public static Grip GripFor(string id, bool left, Bounds bounds, bool prefab, float artworkScale = 1f, bool grove = true)
        {
            if (prefab) return new Grip(default, default, ToolGripRotation(id), 1f);
            if (id == "glowwick")
                return new Grip(Vector3.down * (BlockWidth * TorchGripOffset), default, ToolGripRotation(id), GripScale(BlockRegistry.Glowwick, grove));
            if (id is "lantern" or "everlight_lantern")
                // Orient the bail across the palm once. Local and remote hand
                // anchors then carry the entire pose through pitch and roll.
                return new Grip(Vector3.up * (BlockWidth * 7.5f / 16f), default,
                    Quaternion.Euler(0f, 90f, 0f), GripScale(BlockRegistry.Lantern, grove));

            ItemRegistry.Default.TryGetByCanonicalId(id, out var item);
            bool block = item != null && UsesBlockGeometry(item);
            float side = left ? -1 : 1;
            // Keep a cube centred in the closed grasp. Account for the sprite fallback's
            // own units without resizing a mesh that already fits inside the palm.
            if (block)
            {
                Vector3 size = bounds.size;
                float extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                float scale = extent > 0 ? Mathf.Min(artworkScale, PalmBlockWidth / extent) : artworkScale;
                return new Grip(bounds.center, new Vector3(-side * .006f, 0f, .004f),
                    Quaternion.identity, scale);
            }
            var socket = bounds.center - Vector3.up * (bounds.extents.y * .38f);
            var fingers = new Vector3(-side * .009f, .008f, .030f);
            Vector3? bite = item != null && ConsumableEffects.IsFood(item.Id)
                ? bounds.center + Vector3.up * (bounds.extents.y * .54f) : null;
            var rotation = Quaternion.Euler(18f, side * 30f, 0f);
            return new Grip(socket, fingers, rotation, artworkScale, bite);
        }

        public static bool UsesBlockGeometry(ItemDefinition item)
        {
            if (!item.BlockId.HasValue)
                return false;
            BlockDefinition block = BlockRegistry.Default.Get(item.BlockId.Value);
            return item.CanonicalId == block.CanonicalId && block.Category != BlockCategory.Resource;
        }

        public static byte[] BakeMask(Color32[] pixels)
        {
            if (pixels.Length != Size * Size)
                throw new ArgumentException("Inventory art must be 64 by 64 pixels.", nameof(pixels));

            var mask = new byte[MaskBytes];
            for (int i = 0; i < pixels.Length; i++)
                if (pixels[i].a >= 128)
                    mask[i >> 3] |= (byte)(1 << (i & 7));
            return mask;
        }

        internal static Mesh BuildBlock(BlockId id, out bool cutout, bool wetWick = false, bool grove = true, bool empty = false) =>
            BuildCatalogBlock(id, out cutout, out _, wetWick, grove, empty);

        // Read the material choice from the emitted triangles. Grove plants use
        // palette UVs, while the same block in an older pack samples the atlas.
        internal static Mesh BuildCatalogBlock(BlockId id, out bool cutout, out bool plant,
            bool wetWick = false, bool grove = true, bool empty = false)
        {
            var world = new VoxelWorld(new WorldBounds(4, 4, 4), 4, 1);
            world.ApplyPlayerEdit(new BlockChange(new BlockPosition(1, 1, 1), BlockRegistry.Air, id), false);
            if (empty && id == BlockRegistry.Lantern)
                world.SetBlockState(new BlockPosition(1, 1, 1), LanternFuel.Capacity);
            // Reuse the placed torch's unlit vertex colors and charred wrapping.
            // Water is emitted in a separate mesh, which we discard below.
            if (wetWick && id == BlockRegistry.Glowwick)
                world.SetBlock(new BlockPosition(1, 2, 1), BlockRegistry.Freshwater, false);
            ChunkMeshData solid = ChunkMeshBuilder.Build(world, BlockRegistry.Default, default, out _, out var foliage,
                combineFixtureVisuals: true, grovePlants: grove);
            ChunkMeshData data = solid.Vertices.Count != 0 ? solid : foliage;
            plant = data.PlantTriangleCount != 0;
            cutout = !plant && (data == foliage || data.CutoutTriangleCount != 0);
            if (data.Vertices.Count == 0)
                return null;

            var mesh = new Mesh();
            var bounds = new Bounds(data.Vertices[0], Vector3.zero);
            foreach (Vector3 point in data.Vertices)
                bounds.Encapsulate(point);

            // The grip and light socket assume the full normalized length for both packs.
            float scale = BlockWidth / (ChunkMeshBuilder.PortableLight(id) ? bounds.size.y :
                Mathf.Max(0.5f, bounds.size.x, bounds.size.y, bounds.size.z));
            for (int i = 0; i < data.Vertices.Count; i++)
            {
                data.Vertices[i] = (data.Vertices[i] - bounds.center) * scale;
                Color light = data.Colors[i];
                float shade = data.Normals != null && data.Normals.Count == data.Vertices.Count
                    ? 0.85f + 0.15f * data.Normals[i].y
                    : 1f;
                light.b = Mathf.Max(light.b, HandheldLight * shade);
                data.Colors[i] = light;
            }

            VoxelWorldRenderer.FillMesh(mesh, data);
            return mesh;
        }

        // The front and back retain the authored cutout. Edge quads sample the adjacent
        // opaque pixel, including holes in handles, so the object has depth from either hand.
        internal static Mesh BuildIcon(byte[] mask)
        {
            var vertices = new List<Vector3>(1024);
            var uvs = new List<Vector2>(1024);
            var triangles = new List<int>(1536);
            var colors = new List<Color>(1024);

            bool Opaque(int x, int y)
            {
                int i = y * Size + x;
                return x >= 0 && x < Size && y >= 0 && y < Size && (mask[i >> 3] & (1 << (i & 7))) != 0;
            }

            void Point(int x, int y, float z, Vector2 uv)
            {
                vertices.Add(new Vector3(((float)x / Size - 0.5f) * IconWidth,
                    ((float)y / Size - 0.5f) * IconWidth, z));
                uvs.Add(uv);
                colors.Add(new Color(1f, 1f, HandheldLight, 1f));
            }

            void Quad()
            {
                int i = vertices.Count - 4;
                triangles.Add(i);
                triangles.Add(i + 1);
                triangles.Add(i + 2);
                triangles.Add(i);
                triangles.Add(i + 2);
                triangles.Add(i + 3);
            }

            void Side(int x, int y, int endX, int endY, Vector2 uv)
            {
                Point(x, y, -HalfThickness, uv);
                Point(endX, endY, -HalfThickness, uv);
                Point(endX, endY, HalfThickness, uv);
                Point(x, y, HalfThickness, uv);
                Quad();
            }

            Point(0, 0, -HalfThickness, Vector2.zero);
            Point(0, Size, -HalfThickness, Vector2.up);
            Point(Size, Size, -HalfThickness, Vector2.one);
            Point(Size, 0, -HalfThickness, Vector2.right);
            Quad();
            Point(0, 0, HalfThickness, Vector2.zero);
            Point(Size, 0, HalfThickness, Vector2.right);
            Point(Size, Size, HalfThickness, Vector2.one);
            Point(0, Size, HalfThickness, Vector2.up);
            Quad();

            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                if (!Opaque(x, y))
                    continue;
                Vector2 uv = new((x + 0.5f) / Size, (y + 0.5f) / Size);
                if (!Opaque(x, y - 1)) Side(x, y, x + 1, y, uv);
                if (!Opaque(x + 1, y)) Side(x + 1, y, x + 1, y + 1, uv);
                if (!Opaque(x, y + 1)) Side(x + 1, y + 1, x, y + 1, uv);
                if (!Opaque(x - 1, y)) Side(x, y + 1, x, y, uv);
            }

            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
