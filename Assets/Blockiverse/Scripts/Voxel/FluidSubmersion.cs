namespace Blockiverse.Voxel
{
    // How deep in a fluid the player is, in the only terms the game needs: which of the three
    // sample points are inside fluid.
    public enum FluidImmersion
    {
        None = 0,
        Feet = 1,
        Body = 2,
        Head = 3
    }

    public readonly struct FluidSubmersionState
    {
        public FluidSubmersionState(
            bool inFluid,
            FluidFamily family,
            FluidImmersion immersion,
            bool feetSubmerged,
            bool bodySubmerged,
            bool headSubmerged,
            bool hasSurface,
            int surfaceCellY,
            bool fluidBelowFeet = false,
            bool supportedByShelf = false,
            float? surfaceY = null)
        {
            InFluid = inFluid;
            Family = family;
            Immersion = immersion;
            FeetSubmerged = feetSubmerged;
            BodySubmerged = bodySubmerged;
            HeadSubmerged = headSubmerged;
            HasSurface = hasSurface;
            SurfaceCellY = surfaceCellY;
            SurfaceY = surfaceY ?? FluidSubmersion.SurfaceWorldY(surfaceCellY);
            FluidBelowFeet = fluidBelowFeet;
            SupportedByShelf = supportedByShelf;
        }

        public bool InFluid { get; }

        /// <summary>
        /// Whether the cell directly beneath the feet is also fluid — that is, whether the player
        /// is floating above more fluid rather than standing on the bottom.
        ///
        /// This is what separates "one block of water" from "the top of a deep column". Both put
        /// the surface cell at the feet cell, so the surface alone cannot tell them apart, and
        /// reading only the surface makes a player who has risen to the top of deep water look
        /// like they are standing in a puddle.
        /// </summary>
        public bool FluidBelowFeet { get; }

        // The axis can overhang a drop while the capsule still rests on a neighbouring cell.
        public bool SupportedByShelf { get; }
        public bool Afloat => FluidBelowFeet && !SupportedByShelf;

        // The deepest sample's family wins, so wading out of freshwater into an emberflow pool
        // reports emberflow the moment the feet reach it.
        public FluidFamily Family { get; }

        public FluidImmersion Immersion { get; }

        public bool FeetSubmerged { get; }

        // The swim trigger. Feet alone is wading, which stays walkable.
        public bool BodySubmerged { get; }

        public bool HeadSubmerged { get; }

        public bool HasSurface { get; }

        // Highest contiguous fluid cell of the same family above the sample. Meaningful only when
        // HasSurface is true.
        public int SurfaceCellY { get; }

        // Actual height at the sample, including a sloping top on a flowing cell.
        public float SurfaceY { get; }
    }

    // Engine-free submersion query: no physics. A raycast against the
    // fluid collider would contend with the throttled collider recook queue and would disagree with
    // the GPU wave, which is presentation-only; the voxel grid is the authority for where fluid is.
    public static class FluidSubmersion
    {
        // Keep vision, stroke audio and swimming motion on the same side of
        // the waterline during small involuntary headset movements.
        public const float EyeHysteresisMeters = .06f;

        // The physical surface is authoritative for swimming, vision and air.
        // Entry probes above the eye, exit below it. This intentionally
        // excludes visual waves, particle effects and the camera fade.
        public static bool TrySampleEye(VoxelWorld world, float x, float y, float z,
            bool previouslySubmerged, out FluidFamily family)
        {
            float probeY = y + (previouslySubmerged ? -EyeHysteresisMeters : EyeHysteresisMeters);
            var cell = new BlockPosition((int)System.Math.Floor(x), (int)System.Math.Floor(probeY), (int)System.Math.Floor(z));
            return FluidSurface.TrySample(world, cell, x, probeY, z, out family);
        }

        // Deep enough to find the surface above a player who has sunk a little, cheap enough to run
        // every frame while submerged. Beyond this the answer stops mattering: the surface is far
        // out of reach either way.
        public const int DefaultSurfaceScanCells = 6;

        // Both the eye and the surface receiving light use the same waterline.
        // Beyond this depth the optical model saturates, even for an ocean trench.
        public const int OpticalScanCells = 16;

        public static bool TryGetOpticalSurface(VoxelWorld world, BlockPosition cell,
            float x, float z, out FluidFamily family, out float surface)
        {
            surface = 0;
            if (world == null)
            {
                family = default;
                return false;
            }
            if (!TryGetFluidFamily(world, cell, out family) ||
                !TryFindSurfaceCellY(world, cell, family, OpticalScanCells, out int y)) return false;
            surface = FluidSurface.WorldY(world, new BlockPosition(cell.X, y, cell.Z), x, z);
            return true;
        }

        // Sampling and arrival must agree at every player height. A teleport
        // has no impact velocity. Put the torso just inside the surface so the
        // next swim tick immediately respects the passive sinking preference.
        public const float BodySampleCapsuleFraction = .55f;
        public const float SurfaceBodyMarginMeters = .10f;

        public static bool TryGetLandingBaseY(VoxelWorld world, BlockPosition top,
            float x, float z, float height, float radius, float skinWidth, float eyeHeight,
            out float baseY)
        {
            baseY = default;
            if (world == null || !TryGetFluidFamily(world, top, out _) ||
                TryGetFluidFamily(world, new BlockPosition(top.X, top.Y + 1, top.Z), out _) ||
                !(height > 0 && radius > 0 && skinWidth >= 0 && eyeHeight > 0) ||
                !(x >= top.X && x < top.X + 1 && z >= top.Z && z < top.Z + 1))
                return false;

            var below = new BlockPosition(top.X, top.Y - 1, top.Z);
            bool deep = TryGetFluidFamily(world, below, out _);
            if (!deep && (!world.Contains(below) ||
                !BlockRegistry.Default.Get(world.GetBlock(below)).HasGroundCollider))
                return false;

            // Shallow ground and the circular lip of a shelf support the
            // capsule at the floor. Never put a short player's eyes underwater.
            float surface = FluidSurface.WorldY(world, top, x, z);
            baseY = deep && !OverlapsShelf(world, top, x, z, radius)
                ? surface - height * BodySampleCapsuleFraction - SurfaceBodyMarginMeters - skinWidth
                : top.Y;
            return baseY + eyeHeight > surface + EyeHysteresisMeters;
        }

        public static FluidSubmersionState Sample(
            VoxelWorld world,
            BlockPosition feet,
            BlockPosition body,
            BlockPosition head,
            int surfaceScanCells = DefaultSurfaceScanCells,
            float capsuleX = 0, float capsuleBaseY = 0, float capsuleZ = 0,
            float radius = 0, float skinWidth = 0,
            float? feetY = null, float? bodyY = null, (float X, float Y, float Z)? eye = null)
        {
            // A null world is a real state -- the title screen, and the window during a world
            // reload -- and it must read as dry, or a reload while swimming would leave gravity
            // locked off forever.
            if (world == null)
                return default;

            // Discrete callers can ask about occupancy alone. For a tracked rig
            // test each point against the corresponding triangle of the flow.
            bool feetInFluid = feetY.HasValue
                ? FluidSurface.TrySample(world, feet, capsuleX, feetY.Value, capsuleZ, out FluidFamily feetFamily)
                : TryGetFluidFamily(world, feet, out feetFamily);
            bool bodyInFluid = bodyY.HasValue
                ? FluidSurface.TrySample(world, body, capsuleX, bodyY.Value, capsuleZ, out FluidFamily bodyFamily)
                : TryGetFluidFamily(world, body, out bodyFamily);
            bool headInFluid = eye.HasValue
                ? FluidSurface.TrySample(world, head, eye.Value.X, eye.Value.Y, eye.Value.Z, out FluidFamily headFamily)
                : TryGetFluidFamily(world, head, out headFamily);

            if (!feetInFluid && !bodyInFluid && !headInFluid)
                return default;

            FluidImmersion immersion = headInFluid
                ? FluidImmersion.Head
                : bodyInFluid
                    ? FluidImmersion.Body
                    : FluidImmersion.Feet;

            // Deepest sample first: the feet are the lowest point, so their fluid is the one the
            // player is standing in even when the body is in something else.
            FluidFamily family = feetInFluid ? feetFamily : bodyInFluid ? bodyFamily : headFamily;
            BlockPosition surfaceScanFrom = headInFluid ? head : bodyInFluid ? body : feet;
            bool hasSurface = TryFindSurfaceCellY(world, surfaceScanFrom, family, surfaceScanCells, out int surfaceCellY);

            bool useEye = headInFluid && eye.HasValue;
            var surfaceCell = new BlockPosition(surfaceScanFrom.X, surfaceCellY, surfaceScanFrom.Z);
            float surfaceY = hasSurface ? FluidSurface.WorldY(world, surfaceCell,
                useEye ? eye.Value.X : capsuleX, useEye ? eye.Value.Z : capsuleZ) : 0f;

            // One cell down from the feet, so "am I standing on the bottom of this" is answered
            // from the world rather than inferred from where the surface happens to be.
            bool fluidBelowFeet = feetInFluid &&
                TryGetFluidFamily(world, new BlockPosition(feet.X, feet.Y - 1, feet.Z), out _);

            return new FluidSubmersionState(
                inFluid: true,
                family: family,
                immersion: immersion,
                feetSubmerged: feetInFluid,
                bodySubmerged: bodyInFluid,
                headSubmerged: headInFluid,
                hasSurface: hasSurface,
                surfaceCellY: surfaceCellY,
                fluidBelowFeet: fluidBelowFeet,
                supportedByShelf: fluidBelowFeet && hasSurface && surfaceCellY == feet.Y &&
                    radius > 0 && capsuleBaseY <= feet.Y + skinWidth &&
                    OverlapsShelf(world, feet, capsuleX, capsuleZ, radius),
                surfaceY: surfaceY);
        }

        // The rig's radius is less than one cell. Only test neighbours whose top square
        // intersects the circular footprint. A square probe catches empty diagonal corners.
        static bool OverlapsShelf(VoxelWorld world, BlockPosition feet, float x, float z, float radius)
        {
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0)
                    continue;

                var cell = new BlockPosition(feet.X + dx, feet.Y - 1, feet.Z + dz);
                float gapX = x - System.Math.Clamp(x, cell.X, cell.X + 1);
                float gapZ = z - System.Math.Clamp(z, cell.Z, cell.Z + 1);
                if (gapX * gapX + gapZ * gapZ >= radius * radius || !world.Contains(cell))
                    continue;

                BlockDefinition block = BlockRegistry.Default.Get(world.GetBlock(cell));
                if (block.HasGroundCollider)
                    return true;
            }
            return false;
        }

        // Walks up from a fluid cell to the highest contiguous cell of the same family. Stops at a
        // different family so a freshwater layer floating over emberflow reports its own surface,
        // and stops at the scan limit rather than walking a whole ocean column.
        public static bool TryFindSurfaceCellY(
            VoxelWorld world,
            BlockPosition from,
            FluidFamily family,
            int maxScanCells,
            out int surfaceCellY)
        {
            surfaceCellY = 0;

            if (world == null)
                return false;

            if (!TryGetFluidFamily(world, from, out FluidFamily startFamily) || startFamily != family)
                return false;

            surfaceCellY = from.Y;

            for (int step = 1; step <= maxScanCells; step++)
            {
                var above = new BlockPosition(from.X, from.Y + step, from.Z);

                if (!TryGetFluidFamily(world, above, out FluidFamily aboveFamily) || aboveFamily != family)
                    break;

                surfaceCellY = above.Y;
            }

            return true;
        }

        // Full cells and discrete previews. Use FluidSurface.WorldY for live flows.
        public static float SurfaceWorldY(int surfaceCellY) => surfaceCellY + 1.0f;

        static bool TryGetFluidFamily(VoxelWorld world, BlockPosition position, out FluidFamily family)
        {
            family = default;

            // Out of bounds is dry, not an exception: the head cell is above WorldMaxY whenever the
            // player is near the ceiling, and that is an ordinary frame.
            if (!world.Contains(position))
                return false;

            return FluidBlocks.TryGetFamily(world.GetBlock(position), out family);
        }
    }
}
