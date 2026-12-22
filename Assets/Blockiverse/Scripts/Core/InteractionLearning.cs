namespace Blockiverse.Core
{
    public enum Lesson { Move, Turn, Wrist, Take, Use, Belt, Pack, Menu, Swim, Fly }

    public static class InteractionLearning
    {
        const string Prefix = "Blockiverse.Tips.";
        const string Places = Prefix + "Placed", Mines = Prefix + "Mined";
        static readonly string[] Names = System.Enum.GetNames(typeof(Lesson));
        static readonly string[] Keys = System.Array.ConvertAll(Names, name => Prefix + name);

        internal static int Revision { get; private set; }
        internal static int ResetCount { get; private set; }

        public static bool Learned(Lesson lesson) => BlockiversePlayerStorage.GetInt(Keys[(int)lesson]) == 1;
        public static void Complete(Lesson lesson)
        {
            if (Learned(lesson)) return;
            BlockiversePlayerStorage.SetInt(Keys[(int)lesson], 1);
            ++Revision;
        }

        static void Count(string key)
        {
            int value = BlockiversePlayerStorage.GetInt(key);
            if (value < 5) BlockiversePlayerStorage.SetInt(key, value + 1);
        }
        public static void Placed() => Count(Places);
        public static void Mined() => Count(Mines);
        public static bool Quiet => BlockiversePlayerStorage.GetInt(Places) >= 5 &&
            BlockiversePlayerStorage.GetInt(Mines) >= 5;

        public static void ShowAgain()
        {
            foreach (var key in Keys) BlockiversePlayerStorage.SetInt(key, 0);
            BlockiversePlayerStorage.SetInt(Places, 0);
            BlockiversePlayerStorage.SetInt(Mines, 0);
            ++Revision;
            ++ResetCount;
            BlockiversePlayerStorage.Save();
        }
    }
}
