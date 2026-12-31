using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public enum WeatherShelter
    {
        OpenSky, Canopy, Roof, CaveMouth, Underground, Underwater
    }

    /// <summary>Listener-local presentation. Uses the voxel column, so a transparent roof
    /// can admit daylight and still keep rain off the player. Never changes weather simulation.</summary>
    public readonly struct WeatherExposure
    {
        public readonly WeatherShelter Shelter;
        public bool IsOpen => Shelter == WeatherShelter.OpenSky;
        public bool IsCave => Shelter is WeatherShelter.CaveMouth or WeatherShelter.Underground;
        public bool IsSubmerged => Shelter == WeatherShelter.Underwater;

        public WeatherExposure(WeatherShelter shelter) => Shelter = shelter;

        public float OutdoorVolume => Shelter switch
        {
            WeatherShelter.Canopy => .52f,
            WeatherShelter.Roof => .30f,
            WeatherShelter.CaveMouth => .15f,
            WeatherShelter.Underground or WeatherShelter.Underwater => 0f,
            _ => 1f
        };

        public float OutdoorCutoffHz => Shelter switch
        {
            WeatherShelter.Canopy => 3200f,
            WeatherShelter.Roof => 1450f,
            WeatherShelter.CaveMouth => 850f,
            WeatherShelter.Underground or WeatherShelter.Underwater => 480f,
            _ => 22000f
        };

        // WaterView owns the transition to depth fog. Surface fog is damped
        // separately so the player does not see outdoor mist inside a cave.
        public float FogScale => Shelter switch
        {
            WeatherShelter.Canopy => .65f,
            WeatherShelter.Roof => .42f,
            WeatherShelter.CaveMouth => .24f,
            WeatherShelter.Underground => .04f,
            _ => 1f
        };

        public static WeatherExposure Sample(VoxelWorld world, BlockPosition head, Vector3? eye = null)
        {
            if (world == null || !world.Contains(head))
                return default;
            if (eye.HasValue
                ? FluidSurface.TrySample(world, head, eye.Value.x, eye.Value.y, eye.Value.z, out _)
                : FluidBlocks.IsFluid(world.GetBlock(head)))
                return new WeatherExposure(WeatherShelter.Underwater);

            int roof = FindRoof(world, head, out bool porous);
            if (roof < 0)
                return default;
            if (porous)
                return new WeatherExposure(WeatherShelter.Canopy);

            // Distinguish a single roof from overburden. Only sample sight
            // lines at a cave mouth when there is a thick ceiling.
            int depth = 1;
            for (; depth < 4 && roof + depth < world.Bounds.Height; depth++)
                if (!BlocksSky(world, new BlockPosition(head.X, roof + depth, head.Z), out _))
                    break;
            if (depth < 3)
                return new WeatherExposure(WeatherShelter.Roof);

            bool opening = SeesOpening(world, head, 1, 0) || SeesOpening(world, head, -1, 0) ||
                           SeesOpening(world, head, 0, 1) || SeesOpening(world, head, 0, -1);
            return new WeatherExposure(opening ? WeatherShelter.CaveMouth : WeatherShelter.Underground);
        }

        // A roof blocks drops but sound can still come in from the sides.
        // Only the audio listener needs these lateral samples.
        public float AudibleOpening(VoxelWorld world, BlockPosition head)
        {
            if (IsOpen) return 1f;
            if (world == null || Shelter is WeatherShelter.Underground or WeatherShelter.Underwater) return 0f;
            float east = Opening(world, head, 1, 0), west = Opening(world, head, -1, 0);
            float north = Opening(world, head, 0, 1), south = Opening(world, head, 0, -1);
            float nearest = Mathf.Max(Mathf.Max(east, west), Mathf.Max(north, south));
            return nearest * .6f + (east + west + north + south) * .1f;
        }

        static bool SeesOpening(VoxelWorld world, BlockPosition head, int dx, int dz) =>
            Opening(world, head, dx, dz) > 0f;

        static float Opening(VoxelWorld world, BlockPosition head, int dx, int dz)
        {
            for (int distance = 1; distance <= 4; distance++)
            {
                var cell = new BlockPosition(head.X + dx * distance, head.Y, head.Z + dz * distance);
                if (!world.Contains(cell) || BlocksSky(world, cell, out _))
                    return 0f;
                if (FindRoof(world, cell, out _) < 0)
                    return 1f / distance;
            }
            return 0f;
        }

        static int FindRoof(VoxelWorld world, BlockPosition head, out bool porous)
        {
            // A skylight or a branch beneath a heavier ceiling cannot bring
            // outside sound into a cellar. Prefer the first solid roof.
            int canopy = -1;
            porous = false;
            for (int y = head.Y + 1; y < world.Bounds.Height; y++)
            {
                if (!BlocksSky(world, new BlockPosition(head.X, y, head.Z), out bool lightCover))
                    continue;
                if (!lightCover)
                    return y;
                if (canopy < 0)
                    canopy = y;
            }
            porous = canopy >= 0;
            return canopy;
        }

        static bool BlocksSky(VoxelWorld world, BlockPosition cell, out bool porous)
        {
            BlockId block = world.GetBlock(cell);
            porous = block == BlockRegistry.Leafmoss || block == BlockRegistry.ClearpaneGlass ||
                     block == BlockRegistry.Frostglass;
            if (block == BlockRegistry.Air)
                return false;
            return BlockRegistry.Default.TryGet(block, out var definition) &&
                VoxelSkyLightMap.CatchesPrecipitation(definition);
        }
    }
}
