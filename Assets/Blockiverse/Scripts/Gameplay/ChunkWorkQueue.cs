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

        public void Enqueue(ChunkCoordinate chunk, bool prioritize = false)
        {
            if (pending.TryGetValue(chunk, out var existing))
            {
                if (prioritize && existing.List == regular)
                {
                    regular.Remove(existing);
                    priority.AddLast(existing);
                }
                return;
            }
            var node = pool.Get();
            node.Value = chunk;
            pending.Add(chunk, node);
            (prioritize ? priority : regular).AddLast(node);
        }

        public bool Remove(ChunkCoordinate chunk)
        {
            if (!pending.Remove(chunk, out var node)) return false;
            node.List.Remove(node);
            pool.Release(node);
            return true;
        }

        public ChunkCoordinate Dequeue(bool preferPriority = true)
        {
            var source = regular.Count == 0 || preferPriority && HasPriority ? priority : regular;
            var chunk = source.First.Value;
            Remove(chunk);
            return chunk;
        }

        public void Clear()
        {
            while (Count > 0) Dequeue();
        }
    }
}
