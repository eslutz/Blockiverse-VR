namespace Blockiverse.Core
{
    public interface IBlockiverseInteractionHaptics
    {
        void PlayUiTick();
        void PlayUiClick();
        void PlayCraftResult(bool succeeded);
    }
}
