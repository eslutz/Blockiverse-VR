using System;

namespace Blockiverse.Voxel
{
    public enum StartingBiome { Automatic, Meadow, Pinewild, Wetland, Drybrush, Dunes, Tundra, Highlands }
    public enum StartingTime { Morning, Midday, Sunset, Night, Sunrise }

    // The all-zero encoding is the default for every entry point, including LAN and headless hosts.
    public readonly struct WorldCreationOptions
    {
        public StartingBiome Biome { get; }
        public StartingTime Time { get; }
        readonly bool disableNeeds, disableStory;
        public bool HungerAndThirstEnabled => !disableNeeds;
        public bool StoryEnabled => !disableStory;

        public WorldCreationOptions(StartingBiome biome = default, StartingTime time = default,
            bool hungerAndThirstEnabled = true, bool storyEnabled = true)
        {
            if ((uint)biome > (uint)StartingBiome.Highlands) throw new ArgumentOutOfRangeException(nameof(biome));
            if ((uint)time > (uint)StartingTime.Sunrise) throw new ArgumentOutOfRangeException(nameof(time));
            Biome = biome;
            Time = time;
            disableNeeds = !hungerAndThirstEnabled;
            disableStory = !storyEnabled;
        }

        // One wrapping order for every menu. Keep the last members in step with the constructor.
        public static StartingBiome Next(StartingBiome biome, bool forward = true) =>
            (StartingBiome)Step((int)biome, (int)StartingBiome.Highlands + 1, forward);
        public static StartingTime Next(StartingTime time, bool forward = true) =>
            (StartingTime)Step((int)time, (int)StartingTime.Sunrise + 1, forward);
        static int Step(int index, int count, bool forward) => (index + (forward ? 1 : count - 1)) % count;

        // Solar phase zero is 06:00. Convert displayed minutes, never elapsed simulation ticks.
        public float InitialPhase => Time switch
        {
            StartingTime.Sunrise => 1420f / 1440f,
            StartingTime.Midday => .25f,
            StartingTime.Sunset => 700f / 1440f,
            StartingTime.Night => .625f,
            _ => .125f
        };

        public int Packed => (int)Biome | ((int)Time << 3) | (disableNeeds ? 64 : 0) | (disableStory ? 128 : 0);
        public static bool TryDecode(int packed, out WorldCreationOptions options)
        {
            options = default;
            if ((uint)packed > 255 || ((packed >> 3) & 7) > (int)StartingTime.Sunrise) return false;
            options = new WorldCreationOptions((StartingBiome)(packed & 7), (StartingTime)((packed >> 3) & 7),
                (packed & 64) == 0, (packed & 128) == 0);
            return true;
        }
    }
}
