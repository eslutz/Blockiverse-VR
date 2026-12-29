using System.Collections.Generic;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // The cutout shader draws both sides of a plant, but raycasts see only the front of
    // each triangle. Use one closed, inset target per plant so the ray works from every
    // direction, including straight down. These faces never enter the render stream.
    internal sealed class FoliageTargetGeometry
    {
        readonly List<Vector3> vertices = new();
        readonly List<int> indices = new();

        public IReadOnlyList<Vector3> Vertices => vertices;
        public IReadOnlyList<int> Indices => indices;

        public void Clear()
        {
            vertices.Clear();
            indices.Clear();
        }

        public void AddPlant(Vector3 baseCentre, float height)
        {
            // The visual centre can shift by 0.12 m. The interaction volume must stay
            // inside the owning voxel even when the tips extend into the next cell.
            const float radius = 0.375f;
            int first = vertices.Count;
            AddCorners(baseCentre, radius);
            AddCorners(baseCentre + Vector3.up * height, radius);
            AddQuad(first, first + 1, first + 2, first + 3);
            AddQuad(first + 4, first + 7, first + 6, first + 5);
            for (int side = 0; side < 4; side++)
            {
                int a = first + side;
                int b = first + (side + 1) % 4;
                AddQuad(a, a + 4, b + 4, b);
            }
        }

        public void AddDecal(Vector3 centre)
        {
            int first = vertices.Count;
            AddCorners(centre, 0.5f);
            AddQuad(first, first + 3, first + 2, first + 1);
        }

        void AddCorners(Vector3 centre, float radius)
        {
            vertices.Add(centre + new Vector3(-radius, 0, -radius));
            vertices.Add(centre + new Vector3( radius, 0, -radius));
            vertices.Add(centre + new Vector3( radius, 0,  radius));
            vertices.Add(centre + new Vector3(-radius, 0,  radius));
        }

        void AddQuad(int a, int b, int c, int d)
        {
            indices.Add(a);
            indices.Add(b);
            indices.Add(c);
            indices.Add(a);
            indices.Add(c);
            indices.Add(d);
        }

        public void Fill(Mesh target)
        {
            target.Clear();
            target.SetVertices(vertices);
            target.SetTriangles(indices, 0);
        }
    }
}
