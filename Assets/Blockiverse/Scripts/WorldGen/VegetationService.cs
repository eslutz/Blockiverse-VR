using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    public sealed class VegetationService
    {
        const int LeafDecayMaxDistance = 5;
        const int LeafDecayIntervalTicks = 120;

        readonly Dictionary<BlockPosition, int> saplingTicks = new();
        int leafDecayAccumulator;

        // Leaf decay works off a candidate set instead of a full-world scan per interval:
        // seeded once from the world, then maintained incrementally as logs are removed and
        // Leafmoss is placed. Supported leaves drop out of the set after a check and are
        // re-marked when a nearby log disappears.
        readonly HashSet<BlockPosition> leafDecayCandidates = new();
        readonly List<BlockPosition> leafDecayScratch = new();
        bool leafDecayCandidatesSeeded;

        // The supporting logs of each 16-block section one decay pass has looked at, as a range
        // of supportLogs. Valid within that pass only: logs and loaded columns change between.
        readonly Dictionary<(int x, int y, int z), (int start, int end)> supportSections = new();
        readonly List<BlockPosition> supportLogs = new();

        // Scratch lists reused across TickSapling calls to avoid per-tick allocations.
        readonly List<BlockPosition> saplingRemoveScratch = new();
        readonly List<(BlockPosition pos, int accumulated)> saplingAdvanceScratch = new();
        readonly List<(BlockPosition pos, int value)> saplingUpdateScratch = new();

        // Reuse the scan buffer for startup saplings and newly loaded trees.
        readonly List<BlockPosition> treeScanScratch = new();

        Func<int, int, int> biomeResolver; // (x, z) → TerrainBiome as int; null = default Meadow

        // Windbranch bends downwind, and the wind is seed-derived. A sapling maturing into one has
        // to reach the same answer worldgen did, so the seed lives here rather than being passed in
        // at each call.
        int worldSeed;

        public void Configure(Func<int, int, int> biomeAt, int seed = 0)
        {
            biomeResolver = biomeAt;
            worldSeed = seed;
        }

        // The set and the test below name the same blocks; the test is the cheap form for single cells.
        static readonly HashSet<BlockId> SupportBlocks =
            new() { BlockRegistry.BranchwoodLog, BlockRegistry.SmoothBranchwood };

        public static bool IsLeafSupportBlock(BlockId block) =>
            block == BlockRegistry.BranchwoodLog || block == BlockRegistry.SmoothBranchwood;

        // ── The seven canonical species (ruleset §9) ─────────────────────────
        //
        // Named for the species rather than the silhouette, because the ruleset's per-biome tables,
        // drops and audio hooks all key off these names. Three of them carry mechanics the generic
        // shapes never had: Leanbranch leans toward water, Windbranch bends with the prevailing
        // wind, and Fanbranch is rare except near brine.

        /// <summary>§9.1 Crownbranch — the temperate round-crowned tree of Meadow.</summary>
        public void PlaceCrownbranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (!TrunkClear(world, basePos, trunkHeight: 4)) return;
            PlaceTrunk(world, basePos, trunkHeight: 4, trackChange: trackChange);
            PlaceCanopyRound(world, basePos, new BlockPosition(basePos.X, basePos.Y + 4, basePos.Z), radius: 2, layers: 2, trackChange: trackChange);
        }

        /// <summary>§9.7 Windbranch — Highlands. Bends with the prevailing wind; see the overload
        /// that takes a wind direction.</summary>
        public void PlaceWindbranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (!TrunkClear(world, basePos, trunkHeight: 7)) return;
            PlaceTrunk(world, basePos, trunkHeight: 7, trackChange: trackChange);
            PlaceCanopyRound(world, basePos, new BlockPosition(basePos.X, basePos.Y + 7, basePos.Z), radius: 1, layers: 2, trackChange: trackChange);
        }

        /// <summary>§9.2 Needlebranch — the conifer of Pinewild.</summary>
        public void PlaceNeedlebranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (world.TerrainRevision != TerrainRevision.Original)
            {
                PlaceTaperedNeedlebranch(world, basePos, trackChange);
                return;
            }

            if (!TrunkClear(world, basePos, trunkHeight: 6)) return;
            PlaceTrunk(world, basePos, trunkHeight: 6, trackChange: trackChange);
            // Layered conical canopy: each layer one block smaller
            for (int layer = 0; layer < 4; layer++)
            {
                int r = 3 - layer;
                var center = new BlockPosition(basePos.X, basePos.Y + 3 + layer, basePos.Z);
                PlaceCanopySquare(world, basePos, center, radius: r, trackChange: trackChange);
            }
        }

        // §9.2. A solid 7x7 bottom tier joins every neighbour at five-block spacing.
        // Seeded, tapering disks leave light at the forest floor and legible silhouettes.
        static void PlaceTaperedNeedlebranch(VoxelWorld world, BlockPosition p, bool trackChange)
        {
            BlockPosition origin = p;
            int height = TreeHeight(world, p, 7, 13, 5779);
            if (!TrunkClear(world, p, height)) return;
            PlaceTrunk(world, p, height, trackChange);
            int widest = height >= 11 ? 3 : 2;
            for (int y = 3; y < height; y++)
            {
                int radius = Math.Min(widest, (height - y) / 3 + 1);
                // Each branch tier gets a narrow shoulder before the next tier begins.
                if ((y & 1) == 0) radius = Math.Max(1, radius - 1);
                for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    int d = dx * dx + dz * dz;
                    if (d == 0 || d > radius * radius) continue;
                    var leaf = new BlockPosition(p.X + dx, p.Y + y, p.Z + dz);
                    if (d > (radius - 1) * (radius - 1) && radius > 1 &&
                        DeterministicHash.Hash(world.Seed, leaf.X, leaf.Y, leaf.Z, 5783) % 4 == 0)
                        continue;
                    TrySetBlock(world, origin, leaf, BlockRegistry.Leafmoss, trackChange);
                }
            }
            TrySetBlock(world, origin, new BlockPosition(p.X, p.Y + height, p.Z), BlockRegistry.Leafmoss, trackChange);
        }

        static int TreeHeight(VoxelWorld world, BlockPosition p, int min, int max, int salt) =>
            min + (int)(DeterministicHash.Hash(world.Seed, p.X, p.Y, p.Z, salt) % (uint)(max - min + 1));

        /// <summary>§9.4 Scrubbranch — the low, wide shrub-tree of Drybrush.</summary>
        public void PlaceScrubbranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (!TrunkClear(world, basePos, trunkHeight: 4)) return;
            PlaceTrunk(world, basePos, trunkHeight: 4, trackChange: trackChange);
            PlaceCanopyRound(world, basePos, new BlockPosition(basePos.X, basePos.Y + 4, basePos.Z), radius: 3, layers: 1, trackChange: trackChange);
        }

        /// <summary>§9.3 Leanbranch — Wetland. Leans toward water; see the overload that takes a
        /// lean direction.</summary>
        public void PlaceLeanbranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (!TrunkClear(world, basePos, trunkHeight: 5)) return;
            PlaceTrunk(world, basePos, trunkHeight: 5, trackChange: trackChange);
            var canopyBase = new BlockPosition(basePos.X, basePos.Y + 5, basePos.Z);
            PlaceCanopyRound(world, basePos, canopyBase, radius: 3, layers: 2, trackChange: trackChange);
            // Drooping leaves one below canopy edge
            PlaceCanopyRound(world, basePos, new BlockPosition(basePos.X, basePos.Y + 4, basePos.Z), radius: 2, layers: 1, trackChange: trackChange);
        }

        /// <summary>§9.6 Frostbranch — the tall, sparse-crowned tree of Tundra.</summary>
        public void PlaceFrostbranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (world.TerrainRevision != TerrainRevision.Original)
            {
                int height = TreeHeight(world, basePos, 4, 6, 5791);
                if (!TrunkClear(world, basePos, height)) return;
                PlaceTrunk(world, basePos, height, trackChange);
                PlaceCanopyRound(world, basePos, new BlockPosition(basePos.X, basePos.Y + height - 1, basePos.Z),
                    radius: 2, layers: 1, trackChange: trackChange);
                PlaceCanopyRound(world, basePos, new BlockPosition(basePos.X, basePos.Y + height, basePos.Z),
                    radius: 1, layers: 1, trackChange: trackChange);
                return;
            }
            if (!TrunkClear(world, basePos, trunkHeight: 8)) return;
            PlaceTrunk(world, basePos, trunkHeight: 8, trackChange: trackChange);
            PlaceCanopySquare(world, basePos, new BlockPosition(basePos.X, basePos.Y + 8, basePos.Z), radius: 1, trackChange: trackChange);
            PlaceCanopySquare(world, basePos, new BlockPosition(basePos.X, basePos.Y + 9, basePos.Z), radius: 1, trackChange: trackChange);
        }

        /// <summary>§9.5 Fanbranch — Dunes. A fan of fronds on a bare trunk, and the only species
        /// whose RARITY is part of its identity: common only near brine, absent elsewhere. The
        /// caller owns that gate (see IsNearBrine) because it needs the world, not just a base.</summary>
        public void PlaceFanbranchTree(VoxelWorld world, BlockPosition basePos, bool trackChange = false)
        {
            if (!TrunkClear(world, basePos, trunkHeight: 5)) return;
            PlaceTrunk(world, basePos, trunkHeight: 5, trackChange: trackChange);

            // A flat crown of fronds rather than a volume: four arms and a cap, so it reads as a
            // palm silhouette instead of a small round tree.
            var crown = new BlockPosition(basePos.X, basePos.Y + 5, basePos.Z);
            BlockPosition origin = basePos;
            TrySetBlock(world, origin, crown, BlockRegistry.Leafmoss, trackChange);
            foreach (BlockPosition arm in FrondOffsets)
            {
                TrySetBlock(world, origin, new BlockPosition(crown.X + arm.X, crown.Y, crown.Z + arm.Z), BlockRegistry.Leafmoss, trackChange);
                TrySetBlock(world, origin, new BlockPosition(crown.X + arm.X * 2, crown.Y - 1, crown.Z + arm.Z * 2), BlockRegistry.Leafmoss, trackChange);
            }
        }

        static readonly BlockPosition[] FrondOffsets =
        {
            new(1, 0, 0), new(-1, 0, 0), new(0, 0, 1), new(0, 0, -1),
        };

        /// <summary>§9.3 Leanbranch with an explicit lean. The canopy is offset one cell toward
        /// <paramref name="leanX"/>/<paramref name="leanZ"/> so a waterside stand visibly reaches
        /// over the water, which is the whole read of a wetland treeline.</summary>
        public void PlaceLeanbranchTree(
            VoxelWorld world, BlockPosition basePos, int leanX, int leanZ, bool trackChange = false)
        {
            if (!TrunkClear(world, basePos, trunkHeight: 5)) return;
            PlaceTrunk(world, basePos, trunkHeight: 5, trackChange: trackChange);

            var canopyBase = new BlockPosition(basePos.X + leanX, basePos.Y + 5, basePos.Z + leanZ);
            PlaceCanopyRound(world, basePos, canopyBase, radius: 3, layers: 2, trackChange: trackChange);
            PlaceCanopyRound(
                world, basePos, new BlockPosition(basePos.X + leanX, basePos.Y + 4, basePos.Z + leanZ),
                radius: 2, layers: 1, trackChange: trackChange);
        }

        /// <summary>§9.7 Windbranch with an explicit bend. Same shape as the unbent form with the
        /// crown displaced downwind, so an exposed highland ridge reads as weather-shaped rather
        /// than as a row of identical trees.</summary>
        public void PlaceWindbranchTree(
            VoxelWorld world, BlockPosition basePos, int windX, int windZ, bool trackChange = false)
        {
            int height = world.TerrainRevision == TerrainRevision.Original ? 7 : TreeHeight(world, basePos, 4, 5, 5801);
            if (!TrunkClear(world, basePos, height)) return;
            PlaceTrunk(world, basePos, height, trackChange);
            PlaceCanopyRound(
                world, basePos, new BlockPosition(basePos.X + windX, basePos.Y + height, basePos.Z + windZ),
                radius: 1, layers: 2, trackChange: trackChange);
        }

        /// <summary>Direction from <paramref name="basePos"/> toward the nearest fluid within
        /// <paramref name="searchRadius"/>, as a unit step on one axis, or (0,0) when there is none.
        /// Deliberately axis-aligned: the canopy offset is a whole cell, so a diagonal would round
        /// to one of these anyway.</summary>
        public static bool TryGetLeanTowardFluid(
            VoxelWorld world, BlockPosition basePos, int searchRadius, out int leanX, out int leanZ)
        {
            leanX = 0;
            leanZ = 0;

            int bestDistanceSquared = int.MaxValue;
            for (int dx = -searchRadius; dx <= searchRadius; dx++)
            {
                for (int dz = -searchRadius; dz <= searchRadius; dz++)
                {
                    if (dx == 0 && dz == 0)
                        continue;

                    var probe = new BlockPosition(basePos.X + dx, basePos.Y - 1, basePos.Z + dz);
                    if (!world.SimSees(basePos, probe) || !FluidBlocks.IsFluid(world.GetBlock(probe)))
                        continue;

                    int distanceSquared = dx * dx + dz * dz;
                    if (distanceSquared >= bestDistanceSquared)
                        continue;

                    bestDistanceSquared = distanceSquared;
                    leanX = System.Math.Sign(dx);
                    leanZ = System.Math.Sign(dz);
                }
            }

            return bestDistanceSquared != int.MaxValue;
        }

        /// <summary>Whether brine sits within <paramref name="searchRadius"/> — the oasis test that
        /// gates Fanbranch (§9.5/§13.5).</summary>
        public static bool IsNearBrine(VoxelWorld world, BlockPosition basePos, int searchRadius)
        {
            for (int dx = -searchRadius; dx <= searchRadius; dx++)
            {
                for (int dz = -searchRadius; dz <= searchRadius; dz++)
                {
                    var probe = new BlockPosition(basePos.X + dx, basePos.Y - 1, basePos.Z + dz);
                    if (!world.SimSees(basePos, probe))
                        continue;

                    BlockId block = world.GetBlock(probe);
                    if (block == BlockRegistry.Brine || block == BlockRegistry.BrineFlow)
                        return true;
                }
            }

            return false;
        }

        /// <summary>A world's prevailing wind, as one of the four axis directions, derived from the
        /// seed. There is no wind in the weather model, and generation needs an answer that is the
        /// same on every peer and every reload — a seed-derived constant is both.</summary>
        public static void GetPrevailingWind(int seed, out int windX, out int windZ)
        {
            uint roll = DeterministicHash.Hash(seed, 0, 0, 0, salt: 4231) % 4u;
            windX = roll == 0 ? 1 : roll == 1 ? -1 : 0;
            windZ = roll == 2 ? 1 : roll == 3 ? -1 : 0;
        }

        // ── Biome-aware tree dispatch ────────────────────────────────────────

        // How far a Leanbranch looks for water, and a Fanbranch for brine. Both are per-tree scans
        // over a small square, so the radius is the cost knob.
        const int LeanSearchRadius = 4;
        const int OasisSearchRadius = 5;

        /// <summary>Which species a biome grows (ruleset §9/§13), including the three mechanics that
        /// depend on surroundings: Leanbranch's lean toward water, Windbranch's downwind bend, and
        /// Fanbranch's brine-oasis gate.
        ///
        /// ONE dispatch, deliberately. Worldgen and sapling maturation both ask this question, and
        /// when they each answered it separately a player-grown tree could be a different species
        /// from the wild ones around it — visible in play, and nothing would have reported it.</summary>
        public void PlaceBiomeTree(VoxelWorld world, BlockPosition pos, TerrainBiome biome, bool trackChange = false)
        {
            switch (biome)
            {
                case TerrainBiome.Pinewild:
                    PlaceNeedlebranchTree(world, pos, trackChange);
                    break;

                case TerrainBiome.Wetland:
                    // §9.3: lean toward water when there is any, otherwise stand straight.
                    if (TryGetLeanTowardFluid(world, pos, LeanSearchRadius, out int leanX, out int leanZ))
                        PlaceLeanbranchTree(world, pos, leanX, leanZ, trackChange);
                    else
                        PlaceLeanbranchTree(world, pos, trackChange: trackChange);
                    break;

                case TerrainBiome.Drybrush:
                    PlaceScrubbranchTree(world, pos, trackChange);
                    break;

                case TerrainBiome.Tundra:
                    PlaceFrostbranchTree(world, pos, trackChange);
                    break;

                case TerrainBiome.Highlands:
                    // §9.7: bend downwind. The wind is seed-derived, so a ridge reads as
                    // weather-shaped and every peer agrees on which way.
                    GetPrevailingWind(worldSeed, out int windX, out int windZ);
                    PlaceWindbranchTree(world, pos, windX, windZ, trackChange);
                    break;

                case TerrainBiome.Dunes:
                    // §9.5/§13.5: Fanbranch only near brine; the rest of the dunes keep scrub.
                    if (IsNearBrine(world, pos, OasisSearchRadius))
                        PlaceFanbranchTree(world, pos, trackChange);
                    else
                        PlaceScrubbranchTree(world, pos, trackChange);
                    break;

                default:
                    PlaceCrownbranchTree(world, pos, trackChange);
                    break;
            }
        }

        // ── Sapling growth ───────────────────────────────────────────────────

        public void ScanAndTrackSaplings(VoxelWorld world)
        {
            // Prune entries for positions no longer holding sapling blocks.
            var toRemove = new List<BlockPosition>();
            foreach (BlockPosition pos in saplingTicks.Keys)
            {
                BlockId b = world.GetBlock(pos);
                if (b != BlockRegistry.Sapling && b != BlockRegistry.Sapling_S1 && b != BlockRegistry.Sapling_S2)
                    toRemove.Add(pos);
            }
            foreach (BlockPosition pos in toRemove)
                saplingTicks.Remove(pos);

            // Add newly found saplings without resetting ticks for already-tracked ones.
            // Flat-array sweeps (see VoxelWorld.CollectBlockPositions) — a per-position GetBlock
            // scan over a full-size world (4M+ blocks) stalls the main thread on world init,
            // including the late-join client finalize path.
            treeScanScratch.Clear();
            world.CollectBlockPositions(BlockRegistry.Sapling, treeScanScratch);
            world.CollectBlockPositions(BlockRegistry.Sapling_S1, treeScanScratch);
            world.CollectBlockPositions(BlockRegistry.Sapling_S2, treeScanScratch);
            foreach (BlockPosition pos in treeScanScratch)
                TrackSapling(pos);
            treeScanScratch.Clear();
        }

        static readonly HashSet<BlockId> ColumnTrees = new(SupportBlocks)
        {
            BlockRegistry.Sapling, BlockRegistry.Sapling_S1, BlockRegistry.Sapling_S2
        };

        /// <summary>Track new saplings and queue leaves that may lack support.
        /// Saved edits have already been applied without change events.</summary>
        public void TrackFrontierColumn(VoxelWorld world, int chunkX, int chunkZ)
        {
            Span<BlockPosition> columnLogs = stackalloc BlockPosition[32];
            int logs = 0;
            treeScanScratch.Clear();
            world.CollectColumnBlockPositions(chunkX, chunkZ, ColumnTrees, treeScanScratch);
            foreach (BlockPosition pos in treeScanScratch)
            {
                if (!IsLeafSupportBlock(world.GetBlock(pos)))
                    TrackSapling(pos);
                else if (logs < columnLogs.Length)
                    columnLogs[logs++] = pos;
            }
            treeScanScratch.Clear();

            // A loaded column and its own logs cannot separate at an unload or cross
            // the core seam. Certify support locally as columns arrive, avoiding one
            // large sweep of healthy trees on the next decay tick. A later felled
            // trunk still requeues its canopy via MarkLeafDecayCandidates. Reloads
            // are checked after saved edits. Never trust support from a neighbour
            // here or remove a leaf early. Dense builds use the ordinary sweep.
            if (logs == 0 || logs == columnLogs.Length)
            {
                world.CollectColumnBlockPositions(chunkX, chunkZ, LeafBlocks, leafDecayCandidates);
                return;
            }
            world.CollectColumnBlockPositions(chunkX, chunkZ, LeafBlocks, treeScanScratch);
            foreach (var leaf in treeScanScratch)
            {
                int i = 0;
                while (i < logs && !WithinReach(leaf, columnLogs[i])) i++;
                if (i == logs) leafDecayCandidates.Add(leaf);
            }
            treeScanScratch.Clear();
        }

        static readonly HashSet<BlockId> LeafBlocks = new() { BlockRegistry.Leafmoss };

        public void TrackSapling(BlockPosition position)
        {
            if (!saplingTicks.ContainsKey(position))
                saplingTicks[position] = 0;
        }

        public void TickSapling(VoxelWorld world, int ticks)
        {
            if (ticks <= 0) return;

            // Reused scratch lists — this runs on every world tick batch, so per-call
            // allocations would add steady GC pressure.
            List<BlockPosition> toRemove = saplingRemoveScratch;
            List<(BlockPosition pos, int accumulated)> toAdvance = saplingAdvanceScratch;
            List<(BlockPosition pos, int value)> toUpdate = saplingUpdateScratch;
            toRemove.Clear();
            toAdvance.Clear();
            toUpdate.Clear();

            foreach (var kv in saplingTicks)
            {
                // ADR 0013: an unloaded frontier column pauses; its state waits for it.
                if (!world.Simulates(kv.Key)) continue;
                BlockId block = world.GetBlock(kv.Key);
                if (block != BlockRegistry.Sapling && block != BlockRegistry.Sapling_S1 && block != BlockRegistry.Sapling_S2)
                {
                    toRemove.Add(kv.Key);
                    continue;
                }

                int accumulated = kv.Value + ticks;
                if (accumulated >= world.GrowthIntervalTicks)
                    toAdvance.Add((kv.Key, accumulated));
                else
                    toUpdate.Add((kv.Key, accumulated));
            }

            foreach (var pos in toRemove)         saplingTicks.Remove(pos);
            foreach (var (pos, val) in toUpdate)  saplingTicks[pos] = val;
            foreach (var (pos, accumulated) in toAdvance) AdvanceSapling(world, pos, accumulated - world.GrowthIntervalTicks);
        }

        void AdvanceSapling(VoxelWorld world, BlockPosition pos, int remainder)
        {
            while (true)
            {
                BlockId current = world.GetBlock(pos);
                if (current == BlockRegistry.Sapling)
                {
                    world.SetBlock(pos, BlockRegistry.Sapling_S1);
                }
                else if (current == BlockRegistry.Sapling_S1)
                {
                    world.SetBlock(pos, BlockRegistry.Sapling_S2);
                }
                else if (current == BlockRegistry.Sapling_S2)
                {
                    world.SetBlock(pos, BlockRegistry.Air);
                    int biomeIndex = biomeResolver != null ? biomeResolver(pos.X, pos.Z) : 0;
                    PlaceBiomeTree(world, pos, (TerrainBiome)biomeIndex, trackChange: true);

                    // Each biome tree checks its own trunk clearance (4–8 blocks) and silently
                    // no-ops when blocked; in that case the trunk base is still Air — restore the
                    // mature sapling and retry next interval instead of destroying it.
                    if (world.GetBlock(pos) == BlockRegistry.Air)
                    {
                        world.SetBlock(pos, BlockRegistry.Sapling_S2);
                        saplingTicks[pos] = remainder;
                        return;
                    }

                    saplingTicks.Remove(pos);
                    return;
                }
                else
                {
                    saplingTicks[pos] = remainder;
                    return;
                }

                if (remainder < world.GrowthIntervalTicks)
                {
                    saplingTicks[pos] = remainder;
                    return;
                }
                remainder -= world.GrowthIntervalTicks;
            }
        }

        // ── Wild regrowth queue ──────────────────────────────────────────────

        public readonly struct WildRegrowthMarker
        {
            public readonly BlockId BlockId;
            public readonly BlockPosition Position;
            public readonly long RegrowAfterTick;  // absolute world tick when regrowth may happen
            public readonly int AttemptsLeft;

            public WildRegrowthMarker(BlockId blockId, BlockPosition position, long regrowAfterTick, int attemptsLeft = 5)
            {
                BlockId = blockId;
                Position = position;
                RegrowAfterTick = regrowAfterTick;
                AttemptsLeft = attemptsLeft;
            }
        }

        readonly List<WildRegrowthMarker> wildRegrowthQueue = new();

        // Call when a wild plant is harvested. currentTick is the absolute world time in ticks
        // (long, matching WorldTimeClock.TotalElapsedTicks).
        public void MarkWildHarvest(BlockId blockId, BlockPosition position, long currentTick,
            WorldCalendar calendar = WorldCalendar.Dawn)
        {
            int delay = WildRegrowthDelayTicks(blockId, SimulationTime.DayTicks(calendar));
            if (delay <= 0) return;
            wildRegrowthQueue.Add(new WildRegrowthMarker(blockId, position, currentTick + delay));
        }

        // Call every game tick with the current absolute world time. Restores harvested wild plants.
        public void TickWildRegrowth(VoxelWorld world, long currentTick)
        {
            for (int i = wildRegrowthQueue.Count - 1; i >= 0; i--)
            {
                WildRegrowthMarker marker = wildRegrowthQueue[i];
                if (currentTick < marker.RegrowAfterTick) continue;
                // ADR 0013: an unloaded frontier column pauses; its state waits for it.
                if (!world.Simulates(marker.Position)) continue;

                BlockId current = world.GetBlock(marker.Position);
                if (current != BlockRegistry.Air)
                {
                    // Position was filled by something else — remove marker.
                    wildRegrowthQueue.RemoveAt(i);
                    continue;
                }

                BlockPosition below = new BlockPosition(marker.Position.X, marker.Position.Y - 1, marker.Position.Z);
                bool hasGround = world.Contains(below) && world.GetBlock(below) != BlockRegistry.Air;

                if (hasGround)
                {
                    world.SetBlock(marker.Position, marker.BlockId);
                    wildRegrowthQueue.RemoveAt(i);
                }
                else if (marker.AttemptsLeft > 1)
                {
                    // Spot is unsupported (no ground below) — delay and retry.
                    wildRegrowthQueue[i] = new WildRegrowthMarker(
                        marker.BlockId, marker.Position,
                        currentTick + world.DayTicks,
                        marker.AttemptsLeft - 1);
                }
                else
                {
                    wildRegrowthQueue.RemoveAt(i);
                }
            }
        }

        // Exposes current regrowth queue count for tests and save/load.
        public int WildRegrowthQueueCount => wildRegrowthQueue.Count;
        public int TrackedSaplingCount => saplingTicks.Count;

        // ── Save/load (world persistence) ────────────────────────────────────

        // Snapshot of per-sapling growth progress (accumulated ticks toward the next stage).
        public IReadOnlyList<(BlockPosition position, int accumulatedTicks)> ExportSaplingProgress()
        {
            var result = new List<(BlockPosition, int)>(saplingTicks.Count);
            foreach (KeyValuePair<BlockPosition, int> entry in saplingTicks)
                result.Add((entry.Key, entry.Value));
            return result;
        }

        // Replaces the sapling tracker with saved progress. Entries are validated against the
        // world on the next tick (TickSapling prunes positions that no longer hold saplings).
        public void RestoreSaplingProgress(IEnumerable<(BlockPosition position, int accumulatedTicks)> entries)
        {
            saplingTicks.Clear();
            if (entries == null)
                return;

            foreach ((BlockPosition position, int accumulatedTicks) in entries)
                saplingTicks[position] = Math.Max(0, accumulatedTicks);
        }

        // Snapshot of the pending wild-regrowth markers (absolute-tick deadlines).
        public IReadOnlyList<WildRegrowthMarker> ExportWildRegrowth()
        {
            return wildRegrowthQueue.ToArray();
        }

        // Replaces the wild-regrowth queue with saved markers.
        public void RestoreWildRegrowth(IEnumerable<WildRegrowthMarker> markers)
        {
            wildRegrowthQueue.Clear();
            if (markers == null)
                return;

            wildRegrowthQueue.AddRange(markers);
        }

        static int WildRegrowthDelayTicks(BlockId blockId, int day)
        {
            if (blockId == BlockRegistry.GrainStalk) return 3 * day;
            if (blockId == BlockRegistry.Reedgrass) return day;
            if (blockId == BlockRegistry.Thornbrush) return 4 * day;
            return 2 * day;
        }

        // ── Leaf decay ───────────────────────────────────────────────────────

        // Marks a single Leafmoss position for the next decay check (call when Leafmoss is placed).
        public void MarkLeafDecayCandidate(BlockPosition position)
        {
            leafDecayCandidates.Add(position);
        }

        // Marks all Leafmoss within decay range of a removed log for re-checking — those leaves
        // may have just lost their last supporting log.
        public void MarkLeafDecayCandidates(VoxelWorld world, BlockPosition removedLogPosition)
        {
            // ADR 0013: the box is not clamped to the core, so a felled frontier tree marks its
            // canopy too; SimSees keeps the search on the log's own side of the seam.
            int x0 = removedLogPosition.X - LeafDecayMaxDistance;
            int x1 = removedLogPosition.X + LeafDecayMaxDistance;
            int y0 = Math.Max(0, removedLogPosition.Y - LeafDecayMaxDistance);
            int y1 = Math.Min(world.Bounds.Height - 1, removedLogPosition.Y + LeafDecayMaxDistance);
            int z0 = removedLogPosition.Z - LeafDecayMaxDistance;
            int z1 = removedLogPosition.Z + LeafDecayMaxDistance;

            for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                var pos = new BlockPosition(x, y, z);
                if (world.SimSees(removedLogPosition, pos) && world.GetBlock(pos) == BlockRegistry.Leafmoss)
                    leafDecayCandidates.Add(pos);
            }
        }

        public void TickLeafDecay(VoxelWorld world, int ticks)
        {
            if (ticks <= 0) return;

            leafDecayAccumulator += ticks;
            if (leafDecayAccumulator < LeafDecayIntervalTicks)
                return;

            // Consume all elapsed intervals up front: decay is idempotent within a call (removing
            // an orphan leaf cannot orphan another — support comes from logs, not leaves), so one
            // candidate pass covers any number of elapsed intervals.
            leafDecayAccumulator %= LeafDecayIntervalTicks;

            // First sweep seeds the candidate set with every Leafmoss in the world (covers
            // worldgen canopies and loaded saves); afterwards the set is maintained
            // incrementally by the Mark* calls.
            if (!leafDecayCandidatesSeeded)
            {
                leafDecayCandidatesSeeded = true;
                SeedLeafDecayCandidates(world);
            }

            if (leafDecayCandidates.Count == 0)
                return;

            leafDecayScratch.Clear();
            leafDecayScratch.AddRange(leafDecayCandidates);
            leafDecayCandidates.Clear();
            supportSections.Clear();
            supportLogs.Clear();

            foreach (BlockPosition pos in leafDecayScratch)
            {
                // ADR 0013: an unloaded frontier column pauses; its state waits for it.
                if (!world.Simulates(pos))
                {
                    if (!world.Contains(pos)) leafDecayCandidates.Add(pos);
                    continue;
                }
                if (world.GetBlock(pos) != BlockRegistry.Leafmoss)
                    continue;

                // Player-placed leaves never decay. Decay's whole premise is "this canopy lost its
                // tree", which is true of a felled trunk and false of a hedge someone built by
                // hand — that rots for no reason the player can see or prevent.
                if (BlockState.IsPersistent(world.GetBlockState(pos)))
                    continue;

                if (!IsSupported(world, pos))
                    world.SetBlock(pos, BlockRegistry.Air);
                // Supported leaves leave the candidate set; MarkLeafDecayCandidates re-adds
                // them when a nearby log is removed.
            }
        }

        void SeedLeafDecayCandidates(VoxelWorld world)
        {
            // Single flat-array pass; per-position GetBlock over a full-size world (4M+ blocks)
            // pays a bounds check and index computation per block and stalls the first decay tick.
            world.CollectBlockPositions(BlockRegistry.Leafmoss, leafDecayCandidates);
        }

        // The same answer as HasNearbyLog(world, leaf, LeafDecayMaxDistance), for a pass over many
        // leaves. A column that just loaded brings hundreds, and reading up to 1,331 blocks for
        // each was a visible hitch. Here a section is read once and its leaves share the logs in
        // it. The pass must stay in one tick: every peer decays the core on the same one.
        bool IsSupported(VoxelWorld world, BlockPosition leaf)
        {
            // The reach is shorter than a section, so on each axis it spans the leaf's own section
            // and at most one more. The own column comes first: a generated tree stays inside it.
            int homeX = leaf.X >> 4, homeY = leaf.Y >> 4, homeZ = leaf.Z >> 4;
            int nextX = Neighbour(leaf.X), nextY = Neighbour(leaf.Y), nextZ = Neighbour(leaf.Z);
            for (int i = 0; i < 8; i++)
            {
                bool offY = (i & 1) != 0, offX = (i & 2) != 0, offZ = (i & 4) != 0;
                if (offY && nextY == homeY || offX && nextX == homeX || offZ && nextZ == homeZ) continue;
                if (SectionSupports(world, leaf, (offX ? nextX : homeX, offY ? nextY : homeY, offZ ? nextZ : homeZ)))
                    return true;
            }
            return false;

            static int Neighbour(int cell)
            {
                int low = cell - LeafDecayMaxDistance >> 4, high = cell + LeafDecayMaxDistance >> 4;
                return low != cell >> 4 ? low : high;
            }
        }

        static bool WithinReach(BlockPosition leaf, BlockPosition log) =>
            Math.Abs(log.X - leaf.X) <= LeafDecayMaxDistance && Math.Abs(log.Y - leaf.Y) <= LeafDecayMaxDistance &&
            Math.Abs(log.Z - leaf.Z) <= LeafDecayMaxDistance;

        bool SectionSupports(VoxelWorld world, BlockPosition leaf, (int x, int y, int z) section)
        {
            if (!supportSections.TryGetValue(section, out var logs))
            {
                int start = supportLogs.Count;
                world.CollectSectionBlockPositions(section.x, section.y, section.z, SupportBlocks, supportLogs);
                supportSections.Add(section, logs = (start, supportLogs.Count));
            }
            for (int i = logs.start; i < logs.end; i++)
            {
                BlockPosition log = supportLogs[i];
                if (WithinReach(leaf, log) && world.SimSees(leaf, log))
                    return true;
            }
            return false;
        }

        // Searches a cube of half-extent maxDist, not a sphere. Corner-diagonal leaves
        // (up to maxDist * √3 actual distance) are preserved — intentional, consistent behaviour.
        public static bool HasNearbyLog(VoxelWorld world, BlockPosition pos, int maxDist)
        {
            // A frontier leaf searches the frontier around it; the box below is clamped to the
            // core and would miss (or, at the seam, read across) everything a frontier tree has.
            if (!world.Bounds.Contains(pos))
            {
                for (int y = Math.Max(0, pos.Y - maxDist); y <= Math.Min(world.Bounds.Height - 1, pos.Y + maxDist); y++)
                for (int z = pos.Z - maxDist; z <= pos.Z + maxDist; z++)
                for (int x = pos.X - maxDist; x <= pos.X + maxDist; x++)
                {
                    var at = new BlockPosition(x, y, z);
                    if (world.SimSees(pos, at) && IsLeafSupportBlock(world.GetBlock(at)))
                        return true;
                }
                return false;
            }

            int x0 = Math.Max(0, pos.X - maxDist);
            int x1 = Math.Min(world.Bounds.Width - 1, pos.X + maxDist);
            int y0 = Math.Max(0, pos.Y - maxDist);
            int y1 = Math.Min(world.Bounds.Height - 1, pos.Y + maxDist);
            int z0 = Math.Max(0, pos.Z - maxDist);
            int z1 = Math.Min(world.Bounds.Depth - 1, pos.Z + maxDist);

            for (int y = y0; y <= y1; y++)
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                if (IsLeafSupportBlock(world.GetBlock(new BlockPosition(x, y, z))))
                    return true;
            }

            return false;
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        static void PlaceTrunk(VoxelWorld world, BlockPosition basePos, int trunkHeight, bool trackChange)
        {
            BlockPosition origin = basePos;
            for (int dy = 0; dy < trunkHeight; dy++)
                TrySetBlock(world, origin, new BlockPosition(basePos.X, basePos.Y + dy, basePos.Z), BlockRegistry.BranchwoodLog, trackChange);
        }

        static void PlaceCanopyRound(VoxelWorld world, BlockPosition origin, BlockPosition center, int radius, int layers, bool trackChange)
        {
            for (int layer = 0; layer < layers; layer++)
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                if (dx * dx + dz * dz <= radius * radius + 1)
                    TrySetBlock(world, origin, new BlockPosition(center.X + dx, center.Y + layer, center.Z + dz), BlockRegistry.Leafmoss, trackChange);
            }
        }

        static void PlaceCanopySquare(VoxelWorld world, BlockPosition origin, BlockPosition center, int radius, bool trackChange)
        {
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
                TrySetBlock(world, origin, new BlockPosition(center.X + dx, center.Y, center.Z + dz), BlockRegistry.Leafmoss, trackChange);
        }

        static bool TrunkClear(VoxelWorld world, BlockPosition basePos, int trunkHeight)
        {
            for (int dy = 0; dy < trunkHeight; dy++)
            {
                var pos = new BlockPosition(basePos.X, basePos.Y + dy, basePos.Z);
                if (!world.SimSees(basePos, pos) || world.GetBlock(pos) != BlockRegistry.Air)
                    return false;
            }
            return true;
        }

        // ADR 0013: a growing tree never writes across the seam between the core and the frontier.
        // The core grows in lockstep on every peer and the frontier only on the host, which
        // broadcasts frontier changes alone, so a crossing canopy would diverge between peers.
        static void TrySetBlock(VoxelWorld world, BlockPosition origin, BlockPosition pos, BlockId block, bool trackChange)
        {
            if (world.SimSees(origin, pos) && world.GetBlock(pos) == BlockRegistry.Air)
                world.SetBlock(pos, block, trackChange);
        }
    }
}
