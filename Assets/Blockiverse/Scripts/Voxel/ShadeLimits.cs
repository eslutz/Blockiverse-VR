namespace Blockiverse.Voxel
{
    // Maximum effective light at the first cell above a planted bed. Both
    // world generation and the garden growth rules respect these bounds.
    public static class ShadeLimits
    {
        public const int DeeplampCap = 5;
        public const int BluewaterMoss = 7;
        public const int MirrorFan = 7;
        public const int Pearlwort = 6;
        public const int Inkroot = 5;
        public const int CaveNeedle = 4;
        public const int CrownBladderweed = 6;
        public const int CandleThread = 8;
        public const int ScarletBrinebrush = 8;
    }
}
