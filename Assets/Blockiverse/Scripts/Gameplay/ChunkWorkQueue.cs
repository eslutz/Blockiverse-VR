using System;
using System.Collections.Generic;
using Blockiverse.Voxel;
using UnityEngine.Pool;
using Node = System.Collections.Generic.LinkedListNode<Blockiverse.Voxel.ChunkCoordinate>;

namespace Blockiverse.Gameplay
{
    // One live FIFO entry per chunk. Eviction and promotion must unlink the entry
    // immediately so a reused coordinate cannot inherit a previous generation's turn.
    internal sealed class ChunkWorkQueue
    {
        readonly Dictionary<ChunkCoordinate, Node> pending = new();
        readonly LinkedList<ChunkCoordinate> regular = new();
        readonly LinkedList<ChunkCoordinate> priority = new();
        readonly ObjectPool<Node> pool = new(() => new Node(default), collectionCheck: false);

        public int Count => pending.Count;
        public bool HasPriority => priority.Count > 0;
        public bool Contains(ChunkCoordinate chunk) => pending.ContainsKey(chunk);

        // Walk the two FIFO lists without allocating a predicate for every selection.
        public bool TryFirstEdit(ChunkCoordinate eye, int radius, HashSet<ChunkCoordinate> deferred,
            HashSet<ChunkCoordinate> lightingOnly, out ChunkCoordinate chunk)
        {
            // Include the ring of supports immediately outside the direct area. They
            // must enter the worker FIFO before any adjacent player-built crown.
            int reach = lightingOnly.Count > 0 ? radius + 1 : radius;
            bool Matches(ChunkCoordinate c) => Math.Abs(c.X - eye.X) <= reach &&
                Math.Abs(c.Z - eye.Z) <= reach && !deferred.Contains(c) && !lightingOnly.Contains(c);
            for (var node = priority.First; node != null; node = node.Next)
                if (Matches(chunk = node.Value)) return true;
            for (var node = regular.First; node != null; node = node.Next)
                if (Matches(chunk = node.Value)) return true;
            chunk = default;
            return false;
        }

        public bool Enqueue(ChunkCoordinate chunk, bool prioritize = false)
        {
            if (pending.TryGetValue(chunk, out var existing))
            {
                if (prioritize && existing.List == regular)
                {
                    regular.Remove(existing);
                    priority.AddLast(existing);
                }
                return false;
            }
            var node = pool.Get();
            node.Value = chunk;
            pending.Add(chunk, node);
            (prioritize ? priority : regular).AddLast(node);
            return true;
        }

        public bool Remove(ChunkCoordinate chunk)
        {
            if (!pending.Remove(chunk, out var node)) return false;
            node.List.Remove(node);
            pool.Release(node);
            return true;
        }

        // Resolve against the viewer now, not the position when a bake was queued.
        // Try the head and floor first, then the surrounding 3x3x3 neighborhood.
        // Null on a reserved FIFO turn keeps old work moving under repeated edits.
        public ChunkCoordinate Dequeue(ChunkCoordinate? viewer = null)
        {
            var chunk = Peek(viewer);
            Remove(chunk);
            return chunk;
        }

        public ChunkCoordinate Peek(ChunkCoordinate? viewer)
        {
            if (viewer is ChunkCoordinate eye)
            {
                if (pending.ContainsKey(eye)) return eye;
                var floor = new ChunkCoordinate(eye.X, eye.Y - 1, eye.Z);
                if (pending.ContainsKey(floor)) return floor;
                for (int y = eye.Y - 1; y <= eye.Y + 1; y++)
                for (int z = eye.Z - 1; z <= eye.Z + 1; z++)
                for (int x = eye.X - 1; x <= eye.X + 1; x++)
                {
                    if (x == eye.X && z == eye.Z && y <= eye.Y) continue;
                    var nearby = new ChunkCoordinate(x, y, z);
                    if (pending.ContainsKey(nearby)) return nearby;
                }
            }
            var source = HasPriority ? priority : regular;
            return source.First.Value;
        }

        public void Clear()
        {
            while (Count > 0) Dequeue();
        }
    }
}
