using System;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    // Deterministic biome + surface-height resolver derived purely from the world seed.
    //
    // Shared by SurvivalTerrainPreset (generation time) and the runtime (sapling growth
    // dispatch, structure placement) so biome classification is byte-identical everywhere
    // without storing or transmitting the full biome map. Because every result is a pure
    // function of (seed, worldHeight, spawn, biome setting, x, z), a client reconstructs the
    // exact same biomes the host generated.
    //
    // BiomeIndexAt returns the TerrainBiome value as an int (0–6) so callers in other
    // assemblies can consume it without the internal TerrainBiome enum. Public helper
    // methods below are the only supported way to map canonical biome IDs to these indexes.
    public sealed class SurvivalBiomeResolver
    {
        public const int AnyBiomeIndex = -1;
        public const int MeadowBiomeIndex = (int)TerrainBiome.Meadow;
        public const int PinewildBiomeIndex = (int)TerrainBiome.Pinewild;
        public const int WetlandBiomeIndex = (int)TerrainBiome.Wetland;
        public const int DrybrushBiomeIndex = (int)TerrainBiome.Drybrush;
        public const int DunesBiomeIndex = (int)TerrainBiome.Dunes;
        public const int TundraBiomeIndex = (int)TerrainBiome.Tundra;
        public const int HighlandsBiomeIndex = (int)TerrainBiome.Highlands;

        readonly int seed;
        readonly int worldHeight;
        readonly int terrainProfile;

        readonly StartingBiome startingBiome;
        readonly BlockPosition spawn;

        public SurvivalBiomeResolver(int seed, int worldHeight, BlockPosition spawn = default, StartingBiome startingBiome = default)
        {
            if (worldHeight < 1)
                throw new ArgumentOutOfRangeException(nameof(worldHeight), "World height must be positive.");

            this.spawn = spawn;
            this.startingBiome = startingBiome;
            this.seed = seed;
            this.worldHeight = worldHeight;
            terrainProfile = (int)(DeterministicHash.Hash(seed, 0, 0, 0, salt: 991) % 4u);
        }

        // Raw terrain surface height at the given column (pre spawn-flatten), matching
        // SurvivalTerrainPreset.CalculateSurfaceHeight exactly.
        public int SurfaceHeight(int x, int z)
        {
            (int continentScale, int hillScale, int continentalRelief, int hillRelief) = terrainProfile switch
            {
                0 => (420, 53, 24, 11), // broken highlands
                1 => (540, 79, 18, 16), // rolling continental interior
                2 => (360, 61, 28, 9),  // broad basins and steep rims
                _ => (620, 91, 21, 13), // long, gentle ranges
            };

            // Warping the large-scale coordinates stops climate and terrain boundaries from
            // following the same broad square-grid pattern in every world.
            double warpX = (ValueNoise2D(x, z, scale: 211, seed, salt: 419) - 0.5) * 96d;
            double warpZ = (ValueNoise2D(x, z, scale: 211, seed, salt: 431) - 0.5) * 96d;
            int warpedX = (int)Math.Round(x + warpX);
            int warpedZ = (int)Math.Round(z + warpZ);

            double continent = (ValueNoise2D(warpedX, warpedZ, continentScale, seed, salt: 101) - 0.5) * 2.0;
            double hills      = (ValueNoise2D(warpedX, warpedZ, hillScale,      seed, salt: 211) - 0.5) * 2.0;
            double ridges     = 1d - Math.Abs((ValueNoise2D(warpedX, warpedZ, 137, seed, salt: 277) - 0.5) * 2d);
            double detail     = (ValueNoise2D(x, z, scale: 17, seed, salt: 323) - 0.5) * 2.0;

            // R4b: amplitude scaled down for the 128-tall world (was 42/18/5 for the old 256-tall
            // world). Peak relief is SeaLevel + 48, so with SeaLevel = 64 the tallest natural column
            // is ~112 — leaving headroom under WorldMaxY (127) for trees and surface structures
            // without clamping peaks into flat plateaus.
            int height = (int)Math.Round(
                WorldConstants.SeaLevel + continent * continentalRelief + hills * hillRelief + (ridges - 0.5) * 10 + detail * 4);
            return Clamp(height, 40, worldHeight - 1);
        }

        // TerrainBiome value (0–6) at the given column.
        public int BiomeIndexAt(int x, int z) => (int)BiomeAt(x, z);

        public static int BiomeIndexForCanonicalId(string biomeId)
        {
            return TryGetBiomeIndex(biomeId, out int index) ? index : AnyBiomeIndex;
        }

        public static bool TryGetBiomeIndex(string biomeId, out int index)
        {
            switch (biomeId)
            {
                case "meadow":
                    index = MeadowBiomeIndex;
                    return true;
                case "pinewild":
                    index = PinewildBiomeIndex;
                    return true;
                case "wetland":
                    index = WetlandBiomeIndex;
                    return true;
                case "drybrush":
                    index = DrybrushBiomeIndex;
                    return true;
                case "dunes":
                    index = DunesBiomeIndex;
                    return true;
                case "tundra":
                    index = TundraBiomeIndex;
                    return true;
                case "highlands":
                    index = HighlandsBiomeIndex;
                    return true;
                default:
                    index = AnyBiomeIndex;
                    return false;
            }
        }

        // The inverse of TryGetBiomeIndex. Added for the gameplay debug readout, which has an INDEX
        // from BiomeIndexAt and needs the canonical id — canonical ids being this project's UI,
        // persistence and wire vocabulary.
        //
        // A switch over the same constants rather than a table, so adding a biome fails to compile
        // in one place instead of silently returning null in another. Null (not a placeholder) for
        // AnyBiomeIndex: a world with no biomes is a real state — flat creative and void-builder
        // presets — and the caller decides how to say so.
        public static string CanonicalIdForBiomeIndex(int biomeIndex) => biomeIndex switch
        {
            MeadowBiomeIndex => "meadow",
            PinewildBiomeIndex => "pinewild",
            WetlandBiomeIndex => "wetland",
            DrybrushBiomeIndex => "drybrush",
            DunesBiomeIndex => "dunes",
            TundraBiomeIndex => "tundra",
            HighlandsBiomeIndex => "highlands",
            _ => null,
        };

        public static bool IsTundraBiomeIndex(int biomeIndex) => biomeIndex == TundraBiomeIndex;

        internal TerrainBiome BiomeAt(int x, int z) => Classify(x, z, SurfaceHeight(x, z));

        internal TerrainBiome Classify(int x, int z, int surfaceY)
        {
            // Noise perturbs the edge of a guaranteed 20-block starter patch without changing
            // distant climate, terrain elevations or any other use of the original seed.
            if (startingBiome != StartingBiome.Automatic)
            {
                int dx = x - spawn.X, dz = z - spawn.Z;
                int d = dx * dx + dz * dz;
                if (d < 36 * 36)
                {
                    double radius = 20 + 16 * ValueNoise2D(x, z, 13, seed, 7643);
                    if (d <= radius * radius) return (TerrainBiome)((int)startingBiome - 1);
                }
            }
            // R4b: thresholds scaled to the 128-tall world. The original 256-tall world used
            // SeaLevel + 34 (130) for the highlands gate and SeaLevel + 24 (120) for altitude
            // cooling; preserve those offsets above the (now lower) sea level so highlands terrain
            // still occurs on the tallest columns.
            if (surfaceY >= WorldConstants.SeaLevel + 34)
                return TerrainBiome.Highlands;

            double warpX = (ValueNoise2D(x, z, scale: 223, seed, salt: 613) - 0.5) * 112d;
            double warpZ = (ValueNoise2D(x, z, scale: 223, seed, salt: 647) - 0.5) * 112d;
            int climateX = (int)Math.Round(x + warpX);
            int climateZ = (int)Math.Round(z + warpZ);
            int climateScale = terrainProfile switch { 0 => 190, 1 => 275, 2 => 165, _ => 320 };
            double temperature = ValueNoise2D(climateX, climateZ, climateScale, seed + 11, salt: 511);
            double moisture    = ValueNoise2D(climateX, climateZ, climateScale, seed + 23, salt: 737);
            temperature -= Math.Max(0, surfaceY - (WorldConstants.SeaLevel + 24)) * 0.006;

            if (temperature < 0.25)
                return TerrainBiome.Tundra;

            if (temperature > 0.72 && moisture < 0.28)
                return TerrainBiome.Dunes;

            if (temperature > 0.58 && moisture < 0.45)
                return TerrainBiome.Drybrush;

            if (moisture > 0.65)
                return TerrainBiome.Wetland;

            if (temperature < 0.45 && moisture > 0.52)
                return TerrainBiome.Pinewild;

            return TerrainBiome.Meadow;
        }

        // ── Shared deterministic noise/hash primitives ───────────────────────

        internal static double ValueNoise2D(int x, int z, int scale, int seed, int salt)
        {
            // Floor division (not truncation) so negative coordinates land in the correct cell;
            // identical to the previous math for the non-negative coordinates of bounded worlds.
            int cellX = (int)Math.Floor(x / (double)scale);
            int cellZ = (int)Math.Floor(z / (double)scale);
            double fractionX = (x - cellX * (double)scale) / scale;
            double fractionZ = (z - cellZ * (double)scale) / scale;
            double smoothX = SmoothStep(fractionX);
            double smoothZ = SmoothStep(fractionZ);

            double a = HashUnit(seed, cellX, 0, cellZ, salt);
            double b = HashUnit(seed, cellX + 1, 0, cellZ, salt);
            double c = HashUnit(seed, cellX, 0, cellZ + 1, salt);
            double d = HashUnit(seed, cellX + 1, 0, cellZ + 1, salt);

            return Lerp(Lerp(a, b, smoothX), Lerp(c, d, smoothX), smoothZ);
        }

        static double HashUnit(int seed, int x, int y, int z, int salt)
        {
            return (DeterministicHash.Hash(seed, x, y, z, salt) & 0x00ffffffu) / 16777215d;
        }

        static double SmoothStep(double value) => value * value * (3d - 2d * value);

        static double Lerp(double a, double b, double t) => a + (b - a) * t;

        static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }
    }
}
