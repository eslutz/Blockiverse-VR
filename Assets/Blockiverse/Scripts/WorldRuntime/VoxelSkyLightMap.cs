using System;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    // Per-column map of the highest light-blocking block, kept current from block changes.
    // Turns the renderer's sky-access checks (previously a full column walk per probe step,
    // millions of reads per rebuilt chunk) into O(1) lookups, and tells the rebuild queue
    // whether an edit changed the column's sky profile at all — only then do the cells below
    // need a lighting rebuild; underground edits invalidate just the probe halo around them.
    public sealed class VoxelSkyLightMap
    {
        readonly VoxelWorld world;
        readonly BlockRegistry registry;
        int[] highestBlockerY; // -1 = column fully light-passable
        // Topmost block that stops light DEAD (LightTransmission == 0). Leaves are excluded, which
        // is what lets a canopy shade without blacking out.
        int[] highestOpaqueY;
        int[] weatherSurface;
        // Lowest transmitting block above highestOpaqueY, i.e. where the canopy stops. Cells below
        // it are beneath the WHOLE canopy, so the cached column product is exactly their answer and
        // no walk is needed. int.MinValue when the column has no canopy.
        int[] lowestCanopyY;
        // Product over every transmitting layer in the column. Restored after being removed: it is
        // the O(1) answer for the forest FLOOR, which is most of the calls.
        float[] canopyTransmittance;

        // ADR 0013: frontier chunk columns keep their own 16x16 profile, built when the
        // column loads and dropped when it unloads. The core arrays above are unchanged.
        sealed class Profile
        {
            public readonly int[] Blocker = new int[256], Opaque = new int[256], LowestCanopy = new int[256];
            public readonly float[] Transmittance = new float[256];
            public readonly int[] WeatherSurface = new int[256];
        }
        readonly System.Collections.Generic.Dictionary<long, Profile> frontier = new();
        // Zero for a map of a whole world. Otherwise this is a copy of a square of columns.
        int windowSide, windowX, windowZ;
        static long Key(int cx, int cz) => (long)cx << 32 | (uint)cz;

        /// <summary>
        /// The share of skylight that reaches a cell no matter how much canopy is above it.
        /// </summary>
        /// <remarks>
        /// The layer product below is Beer–Lambert for a SINGLE VERTICAL RAY, and skylight is not
        /// one ray — it arrives from the whole hemisphere, so light that a straight-down path says
        /// is extinguished still gets in from the side, through gaps two cells over, off the
        /// ground. A pure product therefore over-darkens without limit: leafmoss transmits 0.45, so
        /// four stacked layers give 0.041 and a fifth gives 0.018 — within a few percent of the
        /// zero a sealed room gets, which puts a wood at noon and a cave in the same bucket. That is exactly what "once you start stacking layers of
        /// canopy it still gets pretty dark pretty quick in the woods, even midday on a clear day"
        /// was, and no per-layer transmission value fixes it — halving the extinction only moves
        /// which layer count goes black.
        ///
        /// A floor is the cheap stand-in for that side-scattered term: it saturates, which is what
        /// real canopy shade does. 0.25 keeps a deep wood clearly shaded and clearly readable, and
        /// still leaves the first few layers doing visible work (one layer 0.59, two 0.40, three
        /// 0.32, four 0.28, asymptote 0.25) so a thin crown and a dense one do not look the same.
        ///
        /// THIS IS ONE VALUE, and gameplay reads it too — deliberately (Eric's call, 2026-08-25):
        /// a single number is easier to reason about and to debug than a rendering value and a
        /// gameplay value that can silently drift apart. It does move farming, and the move is
        /// bounded, which is why it is acceptable rather than merely convenient. On the 0-15 scale
        /// FarmingService requires grain 8, berries 7, reeds 5:
        ///
        ///   layers   0      1      2      3      4     ->
        ///   light    15.00  8.81   6.03   4.78   4.21   3.75
        ///   grain    yes    YES*   no     no     no     no
        ///   berry    yes    YES*   no     no     no     no
        ///   reed     yes    yes    YES*   no     no     no
        ///
        /// So a player gains one layer of canopy for grain and berries and two for reeds, and
        /// nothing past that: the asymptote (3.75) sits BELOW the least demanding crop's minimum
        /// (5), so however thick the canopy gets, farming under it still stops. You can plant at
        /// the fringe of a tree, not inside a forest. If that ever needs tightening the lever is
        /// the crop's own minLight in FarmingService, not this constant.
        /// </remarks>
        public const float DiffuseCanopyFloor = 0.25f;

        public BlockRegistry Registry => registry;

        public VoxelSkyLightMap(VoxelWorld world, BlockRegistry registry)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.registry = registry ?? throw new ArgumentNullException(nameof(registry));
            int columns = world.Bounds.Width * world.Bounds.Depth;
            highestBlockerY = new int[columns];
            highestOpaqueY = new int[columns];
            weatherSurface = new int[columns];
            lowestCanopyY = new int[columns];
            canopyTransmittance = new float[columns];
            Rebuild();
        }

        VoxelSkyLightMap(VoxelWorld world, BlockRegistry registry, int side)
        {
            this.world = world;
            this.registry = registry;
            windowSide = side;
            highestBlockerY = Array.Empty<int>();
            highestOpaqueY = lowestCanopyY = weatherSurface = highestBlockerY;
            canopyTransmittance = Array.Empty<float>();
        }

        /// <summary>A map that <see cref="CopyWindow"/> fills, for a worker thread. It answers light
        /// questions inside its window only, and reads blocks from <paramref name="blocks"/>.</summary>
        public static VoxelSkyLightMap CreateWindow(VoxelSkyLightMap source, VoxelWorld blocks) =>
            new(blocks, source.registry, 1);

        /// <summary>Copies the light of a square of columns out of <paramref name="source"/>.</summary>
        public void CopyWindow(VoxelSkyLightMap source, int minX, int minZ, int side)
        {
            if (windowSide == 0) throw new InvalidOperationException("Only a map made by CreateWindow can be refilled.");
            if (highestBlockerY.Length != side * side)
            {
                highestBlockerY = new int[side * side];
                highestOpaqueY = new int[side * side];
                lowestCanopyY = new int[side * side];
                canopyTransmittance = new float[side * side];
            }
            windowSide = side;
            windowX = minX;
            windowZ = minZ;
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side;)
            {
                int from = source.Locate(minX + x, minZ + z, out var profile), to = x + side * z;
                // Up to the end of this row of the source.
                int left = profile == null && from >= 0 ? source.world.Bounds.Width - (minX + x) : 16 - (minX + x & 15);
                int run = Math.Min(side - x, left);
                if (from < 0)
                {
                    // Not loaded: open sky, as Read answers.
                    Array.Fill(highestBlockerY, -1, to, run);
                    Array.Fill(highestOpaqueY, -1, to, run);
                    Array.Fill(lowestCanopyY, int.MinValue, to, run);
                    Array.Fill(canopyTransmittance, 1f, to, run);
                }
                else
                {
                    Array.Copy(profile?.Blocker ?? source.highestBlockerY, from, highestBlockerY, to, run);
                    Array.Copy(profile?.Opaque ?? source.highestOpaqueY, from, highestOpaqueY, to, run);
                    Array.Copy(profile?.LowestCanopy ?? source.lowestCanopyY, from, lowestCanopyY, to, run);
                    Array.Copy(profile?.Transmittance ?? source.canopyTransmittance, from, canopyTransmittance, to, run);
                }
                x += run;
            }
        }

        public void Rebuild()
        {
            frontier.Clear();
            WorldBounds bounds = world.Bounds;
            for (int z = 0; z < bounds.Depth; z++)
            {
                for (int x = 0; x < bounds.Width; x++)
                    ScanColumn(x, z);
            }
            if (world.HasFrontier)
                foreach (var (x, z) in world.FrontierColumns()) LoadColumn(x, z);
        }

        // True when no light-blocking block sits strictly above the cell (matches the legacy
        // column walk in VoxelLightSampler.HasSkyAccess).
        public bool HasSkyAccess(BlockPosition position)
        {
            int index = Locate(position.X, position.Z, out var profile);
            if (profile != null) return profile.Blocker[index] <= position.Y;
            return index < 0 || highestBlockerY[index] <= position.Y;
        }

        /// <summary>Scans a newly loaded frontier column. Call after its blocks are in the world.</summary>
        public void LoadColumn(int chunkX, int chunkZ)
        {
            var profile = new Profile();
            frontier[Key(chunkX, chunkZ)] = profile;
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
                ScanColumn(chunkX * 16 + x, chunkZ * 16 + z);
        }

        public void UnloadColumn(int chunkX, int chunkZ) => frontier.Remove(Key(chunkX, chunkZ));

        // Core index, or a frontier profile and its index. -1 with no profile when the
        // column is not loaded at all: such a column reads as open sky.
        int Locate(int x, int z, out Profile profile)
        {
            profile = null;
            if (windowSide != 0)
            {
                int wx = x - windowX, wz = z - windowZ;
                return (uint)wx < (uint)windowSide && (uint)wz < (uint)windowSide ? wx + windowSide * wz : -1;
            }
            if (x >= 0 && z >= 0 && x < world.Bounds.Width && z < world.Bounds.Depth)
                return x + world.Bounds.Width * z;
            if (frontier.Count > 0 && frontier.TryGetValue(Key(x >> 4, z >> 4), out profile))
                return (x & 15) | (z & 15) << 4;
            return -1;
        }

        void Read(int x, int z, out int top, out int opaque, out int lowest, out float transmittance)
        {
            int index = Locate(x, z, out var profile);
            if (profile != null)
            {
                top = profile.Blocker[index]; opaque = profile.Opaque[index];
                lowest = profile.LowestCanopy[index]; transmittance = profile.Transmittance[index];
            }
            else if (index >= 0)
            {
                top = highestBlockerY[index]; opaque = highestOpaqueY[index];
                lowest = lowestCanopyY[index]; transmittance = canopyTransmittance[index];
            }
            else
            {
                top = -1; opaque = -1; lowest = int.MinValue; transmittance = 1.0f;
            }
        }

        void Write(int x, int z, int top, int opaque, int lowest, float transmittance)
        {
            int index = Locate(x, z, out var profile);
            if (profile != null)
            {
                profile.Blocker[index] = top; profile.Opaque[index] = opaque;
                profile.LowestCanopy[index] = lowest; profile.Transmittance[index] = transmittance;
            }
            else if (index >= 0)
            {
                highestBlockerY[index] = top; highestOpaqueY[index] = opaque;
                lowestCanopyY[index] = lowest; canopyTransmittance[index] = transmittance;
            }
        }

        // Applies a block change to the map; returns true when the column's sky PROFILE moved —
        // not just the topmost blocker, but the opaque top or the canopy transmittance beneath it
        // too. An edit below an existing higher leaf (add/remove an opaque block, or another leaf,
        // under a canopy) leaves highestBlockerY untouched while still changing what every cell
        // beneath it sees, so the top alone under-reports which columns need a full rebuild.
        public bool ApplyChange(BlockChange change, out int previousTop, out int newTop)
        {
            int x = change.Position.X, z = change.Position.Z;
            Read(x, z, out previousTop, out int previousOpaqueTop, out int previousLowestCanopy, out float previousTransmittance);

            // Rescans the whole column rather than nudging the top incrementally. The column is at
            // most WorldMaxY tall and edits happen at player rate, so the cost is irrelevant, and
            // the incremental form has values to keep consistent (top, opaque top, canopy profile)
            // where a missed case is a lighting artefact nobody traces back to a block placement.
            ScanColumn(x, z);

            Read(x, z, out newTop, out int opaqueTop, out int lowestCanopy, out float transmittance);
            return newTop != previousTop
                || opaqueTop != previousOpaqueTop
                || lowestCanopy != previousLowestCanopy
                || transmittance != previousTransmittance;
        }

        /// <summary>How much skylight reaches a cell, 0..1. 1 is open sky.
        ///
        /// ONE VALUE, used by the mesher and by gameplay alike (Eric's call, 2026-08-25): a single
        /// number is easier to reason about and to debug than a rendering value and a gameplay
        /// value that can drift apart. What it costs is recorded on
        /// <see cref="DiffuseCanopyFloor"/>, and it is bounded.
        ///
        /// Below the topmost opaque blocker this is 0 — a cell under a roof is genuinely dark.
        ///
        /// COUNTS ONLY WHAT IS ABOVE THE CELL. A single cached product per column is right for a
        /// cell beneath the whole canopy and wrong for every cell inside it: a cell level with the
        /// middle of a crown was charged for the leaves BELOW it as well, so the interior and
        /// underside of every canopy — the faces the mesher bakes and the player stands among —
        /// came out several times darker than the model intended.
        ///
        /// BOTH cases are handled, and that matters for cost. The walk is NOT bounded by canopy
        /// depth on its own: it runs from the topmost blocker down to the queried cell, and a tall
        /// tree over open ground puts those 20-25 blocks apart, on a path the mesher calls per face.
        /// Cells below the canopy — the forest floor, i.e. most calls — take the cached column
        /// product in O(1) instead, and only cells INSIDE the crown walk, where the bound really is
        /// the crown's own extent.</summary>
        public float SkyTransmittance(BlockPosition position)
        {
            Read(position.X, position.Z, out int top, out int opaqueTop, out int lowestCanopy, out float columnTransmittance);

            if (position.Y < opaqueTop)
                return 0.0f;

            if (position.Y >= top)
                return 1.0f;

            // ONE return for both paths, and that is structural rather than tidy. The first
            // version of this had the cached branch return directly, so the fast path — which is
            // the cell BELOW the whole canopy, i.e. the forest floor, i.e. the exact place the
            // floor exists to fix — came back as the bare product while cells inside the crown
            // came back floored. The ground under a tree was unlit and the tree's own interior was
            // fine, which is precisely backwards. Compute the product, then floor once.
            if (position.Y < lowestCanopy)
                return WithDiffuseFloor(columnTransmittance);

            float product = 1.0f;

            for (int y = top; y > position.Y; y--)
            {
                BlockDefinition definition = registry.Get(world.GetBlock(new BlockPosition(position.X, y, position.Z)));

                if (!definition.IsRenderable || !definition.BlocksLight)
                    continue;

                // Guard on the invariant, not a case the scan can produce: highestOpaqueY is the
                // TOPMOST opaque block, and we only get here with position.Y at or above it, so
                // nothing in this range is opaque. Kept because the alternative failure is silent
                // — a zero would multiply in and then be lifted back to the floor, i.e. a solid
                // roof quietly transmitting a quarter of the daylight.
                if (definition.LightTransmission <= 0.0f)
                    return 0.0f;

                product *= definition.LightTransmission;
            }

            return WithDiffuseFloor(product);
        }

        /// <summary>Lifts a raw canopy product to the transmittance the game uses.
        ///
        /// Every path out of <see cref="SkyTransmittance"/> that can carry canopy goes through
        /// here, so no future shortcut can return an unfloored value the way the cached path once
        /// did.</summary>
        static float WithDiffuseFloor(float product)
        {
            if (product >= 1.0f)
                return 1.0f;

            if (product <= 0.0f)
                return 0.0f;

            return DiffuseCanopyFloor + (1.0f - DiffuseCanopyFloor) * product;
        }

        // One pass per column, computing every value together so they cannot disagree.
        // Rain stops on the first exposed surface, including transparent cover.
        // Keep this in the existing column scan so edits and streaming invalidate
        // it at the same time as lighting, without physics queries per particle.
        public static bool CatchesPrecipitation(BlockDefinition block) =>
            block.HasGroundCollider || block.Id == BlockRegistry.Leafmoss ||
            block.Id == BlockRegistry.ClearpaneGlass || block.Id == BlockRegistry.Frostglass ||
            block.Category == BlockCategory.Fluid;

        // Glass, lamps and water can open or close a column to rain without
        // changing its light. Edits below the current cover cannot move it.
        public void ApplyPrecipitationChange(BlockChange change)
        {
            BlockDefinition before = registry.Get(change.PreviousBlock), after = registry.Get(change.NewBlock);
            if ((before.IsRenderable && CatchesPrecipitation(before)) == (after.IsRenderable && CatchesPrecipitation(after)))
                return;
            int index = Locate(change.Position.X, change.Position.Z, out var profile);
            if (index >= 0 && change.Position.Y >= (profile?.WeatherSurface ?? weatherSurface)[index])
                ScanColumn(change.Position.X, change.Position.Z);
        }

        // Column lookup handles the full drop path except inside the first
        // occupied voxel. There a flowing liquid can expose part of its cell
        // to rain, and a level change need not change the block ID.
        public bool StopsPrecipitation(float x, float y, float z)
        {
            int columnX = (int)Math.Floor(x), columnZ = (int)Math.Floor(z);
            int index = Locate(columnX, columnZ, out var profile);
            if (index < 0) return true;
            int top = (profile?.WeatherSurface ?? weatherSurface)[index];
            if (top < 0 || y >= top + 1f) return false;
            return y < top || y < FluidSurface.WorldY(world, new BlockPosition(columnX, top, columnZ), x, z);
        }

        void ScanColumn(int x, int z)
        {
            if (!world.Contains(new BlockPosition(x, 0, z))) return;
            int top = -1;
            int opaqueTop = -1;
            int surface = -1;
            int lowestCanopy = int.MaxValue;
            float transmittance = 1.0f;

            const int height = VoxelWorld.StorageSectionHeight;
            Span<BlockId> blocks = stackalloc BlockId[height];
            for (int section = (world.Bounds.Height - 1) / height; section >= 0 && opaqueTop < 0; section--)
            {
                int count = world.ReadVerticalSection(x, section, z, blocks);
                for (int i = count - 1; i >= 0; i--)
                {
                    if (blocks[i] == BlockRegistry.Air) continue;
                    int y = section * height + i;
                    BlockDefinition definition = registry.Get(blocks[i]);
                    if (surface < 0 && definition.IsRenderable && CatchesPrecipitation(definition))
                        surface = y;
                    if (!definition.IsRenderable || !definition.BlocksLight)
                        continue;

                    if (top < 0)
                        top = y;

                    if (definition.LightTransmission <= 0.0f)
                    {
                        // Opaque: everything below is fully shadowed. Nothing lower can matter.
                        opaqueTop = y;
                        break;
                    }

                    lowestCanopy = y;
                    transmittance *= definition.LightTransmission;
                }
            }

            int index = Locate(x, z, out var profile);
            if (index >= 0)
                (profile?.WeatherSurface ?? weatherSurface)[index] = surface;
            Write(x, z, top, opaqueTop, lowestCanopy == int.MaxValue ? int.MinValue : lowestCanopy, transmittance);
        }

        // Cells below both opaque tops are dark before and after this edit. Even a
        // change beneath a higher roof can interrupt a horizontal probe at the edit.
        public int ApplyChangeAndGetLowestAffectedY(BlockChange change)
        {
            Read(change.Position.X, change.Position.Z, out _, out int previousOpaque, out _, out _);
            ApplyChange(change, out _, out _);
            Read(change.Position.X, change.Position.Z, out _, out int opaque, out _, out _);
            return Math.Max(0, Math.Min(change.Position.Y, Math.Min(previousOpaque, opaque)));
        }
    }
}
