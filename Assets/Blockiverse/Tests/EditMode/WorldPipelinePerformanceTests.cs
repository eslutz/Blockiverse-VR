using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.PerformanceTesting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.EditMode
{
    // Isolate geometry transfer, excluding shading and collision in both paths.
    // This is a lower bound for a job-based port. Source data is already native.
    public sealed class WorldPipelinePerformanceTests
    {
        struct CopyGeometry : IJob
        {
            [ReadOnly] public NativeArray<Vector3> Positions;
            [ReadOnly] public NativeArray<int> Indices;
            public Mesh.MeshData Destination;

            public void Execute()
            {
                Destination.GetVertexData<Vector3>().CopyFrom(Positions);
                Destination.GetIndexData<int>().CopyFrom(Indices);
            }
        }

        [Test, Performance]
        public void CompareChunkGeometryTransfer()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 42);
            for (int x = 0; x < 16; x++)
            for (int z = 0; z < 16; z++)
            for (int y = 0; y <= (x + z) % 8; y++)
                world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, false);
            var data = ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(0, 0, 0));
            var mesh = new Mesh { indexFormat = IndexFormat.UInt32 };
            using var positions = new NativeArray<Vector3>(data.Vertices.ToArray(), Allocator.TempJob);
            using var indices = new NativeArray<int>(data.Triangles.ToArray(), Allocator.TempJob);
            try
            {
                Measure.Method(() =>
                {
                    mesh.Clear();
                    mesh.SetVertices(data.Vertices);
                    mesh.SetTriangles(data.Triangles, 0);
                }).SampleGroup("Pooled lists").WarmupCount(4).MeasurementCount(16).IterationsPerMeasurement(1).Run();
                var expected = mesh.bounds;
                var attributes = new[] { new VertexAttributeDescriptor(VertexAttribute.Position) };
                Measure.Method(() =>
                {
                    var buffer = Mesh.AllocateWritableMeshData(1);
                    var target = buffer[0];
                    target.SetVertexBufferParams(positions.Length, attributes);
                    target.SetIndexBufferParams(indices.Length, IndexFormat.UInt32);
                    new CopyGeometry { Positions = positions, Indices = indices, Destination = target }.Schedule().Complete();
                    target.subMeshCount = 1;
                    target.SetSubMesh(0, new SubMeshDescriptor(0, indices.Length));
                    Mesh.ApplyAndDisposeWritableMeshData(buffer, mesh);
                    mesh.RecalculateBounds();
                }).SampleGroup("Writable MeshData with immediate job fence").WarmupCount(4)
                    .MeasurementCount(16).IterationsPerMeasurement(1).Run();
                Assert.That(mesh.bounds, Is.EqualTo(expected));
                Assert.That(mesh.vertexCount, Is.EqualTo(data.Vertices.Count));
                Assert.That(mesh.triangles, Is.EqualTo(data.Triangles));
            }
            finally { Object.DestroyImmediate(mesh); }
        }
    }
}
