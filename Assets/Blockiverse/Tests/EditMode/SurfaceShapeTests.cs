using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class SurfaceShapeTests
    {
        [Test]
        public void GlassUsesTransparentTrianglesAndKeepsTheSameContactSurface()
        {
            var registry = B.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 6401);
            world.SetBlock(new BlockPosition(4, 2, 4), B.ClearpaneGlass, trackChange: false);
            ChunkMeshData single = ChunkMeshBuilder.Build(world, registry, default);
            Assert.That(single.GlassTriangleCount, Is.EqualTo(12));
            for (int face = 0; face < 6; ++face)
                CollectionAssert.AreEquivalent(new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one },
                    single.Uvs.Skip(4 * face).Take(4), "A pane must have a full bevel on each face.");
            Assert.That(single.TriangleCount + single.CutoutTriangleCount, Is.Zero);
            Assert.That(registry.Get(B.ClearpaneGlass).HasGroundCollider, Is.True);
            world.SetBlock(new BlockPosition(5, 2, 4), B.ClearpaneGlass, trackChange: false);
            ChunkMeshData pair = ChunkMeshBuilder.Build(world, registry, default);
            Assert.That(pair.GlassTriangleCount, Is.EqualTo(20), "No seam inside a connected run.");
            world.SetBlock(new BlockPosition(4, 2, 5), B.Graystone, trackChange: false);
            ChunkMeshData backed = ChunkMeshBuilder.Build(world, registry, default);
            Assert.That(backed.TriangleCount, Is.EqualTo(12), "The backing must remain visible through glass.");
            Assert.That(backed.GlassTriangleCount, Is.EqualTo(18));
        }

        [Test]
        public void FindsLieOnTheSurfaceAndDoNotBecomeOneMetreCubes()
        {
            var registry = B.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 6401);
            foreach (var id in new[] { B.ResinKnot, B.SurfacePebbles, B.FlintyShingle,
                B.BrightsaltCrust, B.ShellgritBed, B.Bedroll, B.ToolRack, B.PrepBoard,
                B.BuildTable, B.MendBench, B.BellowsForge })
            for (int x = 4; x < 8; x++)
            {
                var cell = new BlockPosition(x, 2, 4);
                world.SetBlock(cell, id, trackChange: false);
                ChunkMeshData mesh = ChunkMeshBuilder.Build(world, registry, default);
                Assert.That(mesh.TriangleCount, Is.GreaterThan(12), id.ToString());
                Assert.That(registry.Get(id).OccludesFaces, Is.False, id.ToString());
                float high = mesh.Vertices.Max(v => v.y);
                if (!registry.Get(id).IsSolid)
                    Assert.That(high, Is.LessThan(2.5f), id.ToString());
                Assert.That(mesh.Vertices.Min(v => v.y), Is.EqualTo(2f).Within(.0001f), id.ToString());
                Assert.That(mesh.Vertices.All(v => v.x >= x && v.x <= x + 1 && v.y <= 3f &&
                    v.z >= 4f && v.z <= 5f), Is.True, id.ToString());
                for (int i = 0; i < mesh.Triangles.Count; i += 3)
                {
                    Vector3 a = mesh.Vertices[mesh.Triangles[i]];
                    Vector3 b = mesh.Vertices[mesh.Triangles[i + 1]];
                    Vector3 c = mesh.Vertices[mesh.Triangles[i + 2]];
                    Assert.That(Vector3.Cross(b - a, c - a).sqrMagnitude, Is.GreaterThan(1e-11f), id.ToString());
                }
                world.SetBlock(cell, B.Air, trackChange: false);
            }
        }
    }
}
