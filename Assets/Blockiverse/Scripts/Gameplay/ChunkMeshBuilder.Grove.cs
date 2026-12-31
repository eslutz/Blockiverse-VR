using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public static partial class ChunkMeshBuilder
    {
        // Wild Grove models share a palette and use their own submesh. Reuse
        // the original pack's target, including its height for small seedlings.
        static void AddPlant(Buffers buffers, PlantModel model, BlockPosition position, BlockRenderShape shape, Color light)
        {
            bool decal = shape == BlockRenderShape.Decal;
            uint h = PlacePlantTarget(buffers.FoliageTargets, position, decal, out var foot, out _);
            float size = ((h >> 10) & 255u) / 255f;
            // Ground cover fills the cell and must line up with its neighbours.
            float turn = decal ? (h & 3u) * (Mathf.PI / 2f) : (h & 1023u) / 1024f * (2f * Mathf.PI);
            float tall = decal ? 1f : Mathf.Lerp(.8f, 1f, size);
            float wide = decal ? 1f : Mathf.Lerp(.9f, 1f, size);

            float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn);
            int first = buffers.FoliageVertices.Count;
            var vertices = model.Vertices;
            var normals = model.Normals;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i], n = normals[i];
                buffers.FoliageVertices.Add(new Vector3(
                    foot.x + (p.x * cos + p.z * sin) * wide,
                    foot.y + p.y * tall,
                    foot.z + (p.z * cos - p.x * sin) * wide));
                buffers.FoliageNormals.Add(new Vector3(n.x * cos + n.z * sin, n.y, n.z * cos - n.x * sin));
                buffers.FoliageUvs.Add(model.Uvs[i]);
                buffers.FoliageColors.Add(light);
            }
            var indices = model.Indices;
            for (int i = 0; i < indices.Length; i++)
                (i < model.CoreCount ? buffers.PlantTriangles : buffers.PlantDetail).Add(first + indices[i]);
        }
    }
}
