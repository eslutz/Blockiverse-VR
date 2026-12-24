namespace Blockiverse.Core
{
    public interface IBlockiverseInteractionHaptics
    {
        void PlayUiTick();
        void PlayUiClick();
        void QueueUiContact(bool activated);
        void PlayCraftResult(bool succeeded);
    }
}
