using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class ChunkSightlinesEditModeTests
    {
        static readonly BlockRegistry Registry = BlockRegistry.Default;

        static ChunkSightlines Link(VoxelWorld world)
        {
            var lines = new ChunkSightlines(world.Bounds.Height, 16);
            for (int y = 0; y < world.Bounds.Height / 16; y++)
            for (int z = 0; z < world.Bounds.Depth / 16; z++)
            for (int x = 0; x < world.Bounds.Width / 16; x++)
            {
                var chunk = new ChunkCoordinate(x, y, z);
                lines.Set(chunk, lines.Openings(world, Registry, chunk));
            }
            return lines;
        }

        static void Fill(VoxelWorld world, Vector3Int from, Vector3Int to, BlockId block)
        {
            for (int y = from.y; y <= to.y; y++)
            for (int z = from.z; z <= to.z; z++)
            for (int x = from.x; x <= to.x; x++)
                world.SetBlock(new BlockPosition(x, y, z), block);
        }

        // March random rays cell by cell. Every solid block they strike must lie in a reached chunk.
        [TestCase(1, .35)]
        [TestCase(2, .62)]
        [TestCase(3, .74)]
        [TestCase(4, .86)]
        public void NoSightLineEndsInAChunkTheWalkLeftOut(int seed, double fill)
        {
            var world = new VoxelWorld(new WorldBounds(96, 64, 96), 16, 6401);
            var random = new System.Random(seed);
            // Coarse lumps give rooms, corridors and closed pockets across chunk borders.
            for (int y = 0; y < 64; y += 4)
            for (int z = 0; z < 96; z += 4)
            for (int x = 0; x < 96; x += 4)
                if (random.NextDouble() < fill)
                    Fill(world, new Vector3Int(x, y, z), new Vector3Int(x + 3, y + 3, z + 3),
                        random.Next(9) == 0 ? BlockRegistry.ClearpaneGlass : BlockRegistry.Graystone);
            var lines = Link(world);
            const int views = 24, chunks = 6 * 4 * 6;
            int hits = 0, missed = 0, hidden = 0;
            for (int view = 0; view < views; view++)
            {
                var eye = new Vector3((float)random.NextDouble() * 96, (float)random.NextDouble() * 64, (float)random.NextDouble() * 96);
                // Straddle a chunk border on every fourth view.
                if (view % 4 == 0) eye.x = Mathf.Clamp(Mathf.Round(eye.x / 16), 1, 5) * 16;
                Fill(world, Vector3Int.FloorToInt(eye), Vector3Int.FloorToInt(eye), BlockRegistry.Air);
                lines.Set(At(eye), lines.Openings(world, Registry, At(eye)));
                lines.Walk(eye);
                for (int y = 0; y < 4; y++) for (int z = 0; z < 6; z++) for (int x = 0; x < 6; x++)
                    if (!lines.Reached(new ChunkCoordinate(x, y, z))) hidden++;
                for (int ray = 0; ray < 1500; ray++)
                {
                    // Each eye of a stereo pair must be covered by one walk.
                    var from = eye + Vector3.right * (ray % 3 - 1) * .032f;
                    var step = Random(random) * .05f;
                    for (int i = 0; i < 2600; i++)
                    {
                        from += step;
                        var cell = Vector3Int.FloorToInt(from);
                        var block = new BlockPosition(cell.x, cell.y, cell.z);
                        if (!world.Contains(block)) break;
                        if (!Registry.Get(world.GetBlock(block)).OccludesFaces) continue;
                        hits++;
                        if (!lines.Reached(At(from))) missed++;
                        break;
                    }
                }
            }
            Assert.That(hits, Is.GreaterThan(20000));
            Assert.That(missed, Is.Zero);
            if (seed == 4) Assert.That(hidden, Is.GreaterThan(views * chunks / 3), "The walk must also leave buried chunks out.");

            static ChunkCoordinate At(Vector3 p) =>
                new(Mathf.FloorToInt(p.x / 16), Mathf.FloorToInt(p.y / 16), Mathf.FloorToInt(p.z / 16));
            static Vector3 Random(System.Random random)
            {
                while (true)
                {
                    var v = new Vector3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble()) * 2 - Vector3.one;
                    if (v.sqrMagnitude is > .01f and <= 1) return v.normalized;
                }
            }
        }

        [Test]
        public void ACaveBehindRockStaysHiddenUntilATunnelReachesIt()
        {
            var world = new VoxelWorld(new WorldBounds(80, 64, 48), 16, 6401);
            Fill(world, Vector3Int.zero, new Vector3Int(79, 31, 47), BlockRegistry.Graystone);
            Fill(world, new Vector3Int(50, 4, 18), new Vector3Int(60, 10, 28), BlockRegistry.Air);
            var lines = Link(world);
            var eye = new Vector3(8, 40, 24);
            var cave = new ChunkCoordinate(3, 0, 1);
            lines.Walk(eye);
            Assert.That(lines.Reached(cave), Is.False);
            Assert.That(lines.Reached(new ChunkCoordinate(3, 1, 1)), Is.True, "The rock surface itself is in view.");

            Fill(world, new Vector3Int(55, 11, 20), new Vector3Int(55, 31, 20), BlockRegistry.Air);
            Assert.That(lines.Set(new ChunkCoordinate(3, 1, 1), lines.Openings(world, Registry, new ChunkCoordinate(3, 1, 1))), Is.True);
            lines.Set(cave, lines.Openings(world, Registry, cave));
            lines.Walk(eye);
            Assert.That(lines.Reached(cave), Is.True);

            Fill(world, new Vector3Int(55, 31, 20), new Vector3Int(55, 31, 20), BlockRegistry.Graystone);
            Assert.That(lines.Set(new ChunkCoordinate(3, 1, 1), lines.Openings(world, Registry, new ChunkCoordinate(3, 1, 1))), Is.False,
                "Losing an opening hides chunks but cannot reveal any.");
            lines.Walk(eye);
            Assert.That(lines.Reached(cave), Is.False);
        }

        // The fires sit in the chunk below, so only their open chimney frames join the two rooms.
        [TestCase(23, 24, TestName = "ARaisedHearthInATunnelDoesNotHideTheRoomBehindIt")]
        [TestCase(16, 31, TestName = "ARaisedHearthFillingATunnelDoesNotHideTheRoomBehindIt")]
        public void RaisedHearthsStayOpen(int first, int last)
        {
            var world = new VoxelWorld(new WorldBounds(48, 32, 16), 16, 6401);
            Fill(world, new Vector3Int(16, 0, 0), new Vector3Int(31, 31, 15), BlockRegistry.Graystone);
            if (first > 16) Fill(world, new Vector3Int(16, 16, 8), new Vector3Int(31, 16, 8), BlockRegistry.Air);
            var eye = new Vector3(8, 16.5f, 8.5f);
            var room = new ChunkCoordinate(2, 1, 0);

            Fill(world, new Vector3Int(first, 16, 8), new Vector3Int(last, 16, 8), BlockRegistry.Graystone);
            var lines = Link(world);
            lines.Walk(eye);
            Assert.That(lines.Reached(room), Is.False, "Rock in place of the hearth closes the tunnel.");

            Fill(world, new Vector3Int(first, 15, 8), new Vector3Int(last, 15, 8), BlockRegistry.Fireplace);
            Fill(world, new Vector3Int(first, 16, 8), new Vector3Int(last, 17, 8), BlockRegistry.Chimney);
            for (int x = first; x <= last; x++)
                Assert.That(HearthLayout.Describe(world, new BlockPosition(x, 16, 8)).Piece, Is.EqualTo(HearthPiece.Extension));
            lines = Link(world);
            lines.Walk(eye);
            Assert.That(lines.Reached(room), Is.True);
        }

        [Test]
        public void UnknownChunksAndAViewerOutsideTheWorldNeverHideTerrain()
        {
            var world = new VoxelWorld(new WorldBounds(48, 32, 48), 16, 6401);
            Fill(world, Vector3Int.zero, new Vector3Int(47, 15, 47), BlockRegistry.Graystone);
            var lines = new ChunkSightlines(32, 16);
            lines.Walk(new Vector3(24, 90, 24));
            Assert.That(lines.Reached(new ChunkCoordinate(0, 0, 0)), Is.True, "Nothing recorded yet.");
            lines = Link(world);
            foreach (var eye in new[] { new Vector3(24, 200, 24), new Vector3(-90, 20, -90), new Vector3(24, -60, 24) })
            {
                lines.Walk(eye);
                for (int z = 0; z < 3; z++) for (int x = 0; x < 3; x++)
                    if (eye.y > 0 && eye.x > 0) Assert.That(lines.Reached(new ChunkCoordinate(x, 0, z)), Is.True);
                Assert.That(lines.Reached(new ChunkCoordinate(eye.x < 0 ? 0 : 1, 0, eye.x < 0 ? 0 : 1)), Is.True);
            }
            lines.ForgetColumn(1, 1);
            lines.Walk(new Vector3(24, 200, 24));
            Assert.That(lines.Reached(new ChunkCoordinate(1, 0, 1)), Is.True);
        }
    }
}
