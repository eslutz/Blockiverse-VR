namespace Blockiverse.Core
{
    public enum HeightRecovery { None, Recalibrate, RestoreOffset }

    public interface IBlockiverseHeightReset
    {
        HeightRecovery Recovery { get; }
        void ResetHeight();
        void ApplyStandingEyeHeight(float standingEyeHeight);
    }
}
