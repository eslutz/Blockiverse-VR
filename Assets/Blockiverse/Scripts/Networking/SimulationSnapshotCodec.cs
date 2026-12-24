using System;
using System.Collections.Generic;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using Unity.Netcode;

namespace Blockiverse.Networking
{
    // Only the simulation queues in the save snapshot go on this channel. Never serialize
    // WorldSaveExtras as a blob: it can also hold private player and resident data.
    internal sealed class SimulationSnapshotCodec
    {
        enum Kind { Sapling, Wild, Berry }

        // Fixed-width records keep the same byte budget as a changed-block batch. The
        // connection handshake verifies registry hashes before numeric IDs are accepted.
        public const int RecordBytes = 6 * sizeof(int) + sizeof(long);
        public const int MaxRecords = MultiplayerChunkAuthoritySync.SnapshotBatchMaxBlocks *
            MultiplayerChunkAuthoritySync.SnapshotBlockBytes / RecordBytes;

        public static int Count(WorldSaveExtras snapshot) =>
            (snapshot.Saplings?.Length ?? 0) + (snapshot.WildRegrowth?.Length ?? 0) +
            (snapshot.BerrybushRegrowth?.Length ?? 0);

        public static int Batches(int count) => (count + MaxRecords - 1) / MaxRecords;

        public static void Write(ref FastBufferWriter writer, WorldSaveExtras snapshot,
            BlockRegistry registry, int offset, int count)
        {
            int saplings = snapshot.Saplings?.Length ?? 0;
            int wild = snapshot.WildRegrowth?.Length ?? 0;
            for (int i = offset; i < offset + count; i++)
            {
                if (i < saplings)
                {
                    VxlwSaplingProgress item = snapshot.Saplings[i];
                    WriteRecord(ref writer, Kind.Sapling, item.X, item.Y, item.Z, item.AccumulatedTicks);
                }
                else if (i - saplings < wild)
                {
                    VxlwWildRegrowthMarker item = snapshot.WildRegrowth[i - saplings];
                    if (!registry.TryGetByCanonicalId(item.CanonicalId, out BlockDefinition block))
                        throw new InvalidOperationException("Unregistered wild regrowth block in world snapshot.");
                    WriteRecord(ref writer, Kind.Wild, item.X, item.Y, item.Z, item.RegrowAfterTick,
                        block.Id.Value, item.AttemptsLeft);
                }
                else
                {
                    VxlwBerrybushRegrowth item = snapshot.BerrybushRegrowth[i - saplings - wild];
                    WriteRecord(ref writer, Kind.Berry, item.X, item.Y, item.Z, item.AccumulatedTicks);
                }
            }
        }

        static void WriteRecord(ref FastBufferWriter writer, Kind kind, int x, int y, int z, long ticks,
            int id = 0, int attempts = 0)
        {
            writer.WriteValueSafe((int)kind);
            writer.WriteValueSafe(x);
            writer.WriteValueSafe(y);
            writer.WriteValueSafe(z);
            writer.WriteValueSafe(ticks);
            writer.WriteValueSafe(id);
            writer.WriteValueSafe(attempts);
        }

        // Grow from received records only. A corrupt count in the header never drives allocation.
        readonly List<VxlwSaplingProgress> saplings = new();
        readonly List<VxlwWildRegrowthMarker> wild = new();
        readonly List<VxlwBerrybushRegrowth> berries = new();

        public bool TryRead(ref FastBufferReader reader, WorldBounds bounds, int count)
        {
            if (count < 1 || count > MaxRecords || reader.Length - reader.Position != count * RecordBytes)
                return false;
            int s = saplings.Count, w = wild.Count, b = berries.Count;
            for (int i = 0; i < count; i++)
            {
                if (TryReadRecord(ref reader, bounds))
                    continue;
                saplings.RemoveRange(s, saplings.Count - s);
                wild.RemoveRange(w, wild.Count - w);
                berries.RemoveRange(b, berries.Count - b);
                return false;
            }
            return true;
        }

        bool TryReadRecord(ref FastBufferReader reader, WorldBounds bounds)
        {
            reader.ReadValueSafe(out int kind);
            reader.ReadValueSafe(out int x);
            reader.ReadValueSafe(out int y);
            reader.ReadValueSafe(out int z);
            reader.ReadValueSafe(out long ticks);
            reader.ReadValueSafe(out int id);
            reader.ReadValueSafe(out int attempts);
            if (ticks < 0 || !bounds.WithinLimit(new BlockPosition(x, y, z)))
                return false;

            if ((Kind)kind == Kind.Wild)
            {
                if (attempts < 1 || id < 0 || !BlockRegistry.Default.TryGet(new BlockId(id), out BlockDefinition block))
                    return false;
                wild.Add(new VxlwWildRegrowthMarker
                {
                    X = x, Y = y, Z = z, CanonicalId = block.CanonicalId,
                    RegrowAfterTick = ticks, AttemptsLeft = attempts
                });
                return true;
            }

            if (id != 0 || attempts != 0 || ticks > int.MaxValue)
                return false;
            if ((Kind)kind == Kind.Sapling)
                saplings.Add(new VxlwSaplingProgress { X = x, Y = y, Z = z, AccumulatedTicks = (int)ticks });
            else if ((Kind)kind == Kind.Berry)
                berries.Add(new VxlwBerrybushRegrowth { X = x, Y = y, Z = z, AccumulatedTicks = (int)ticks });
            else
                return false;
            return true;
        }

        public WorldSaveData ToSaveData(MultiplayerChunkAuthoritySync.EnvironmentSnapshotState environment) =>
            new()
            {
                Saplings = saplings.ToArray(),
                WildRegrowth = wild.ToArray(),
                BerrybushRegrowth = berries.ToArray(),
                WeatherState = environment.WeatherState.ToString(),
                WeatherTicksInState = environment.WeatherTicks,
                WeatherRngState = environment.WeatherRngState,
                Calendar = environment.Calendar,
                WorldTimeTicks = environment.WorldTimeTicks
            };
    }
}
