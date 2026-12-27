namespace Blockiverse.Core
{
    public interface IBlockiverseInteractionHaptics
    {
        void PlayUiTick();
        void PlayUiClick();
        void QueueUiContact(bool activated, BlockiverseControllerRole? hand = null);
        void PlayCraftResult(bool succeeded);
    }
}
