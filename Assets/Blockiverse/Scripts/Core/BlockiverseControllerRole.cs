namespace Blockiverse.Core
{
    // A transform can continue to hold its last pose when its device is lost.
    public interface IControllerTrackingState
    {
        bool IsTracked { get; }
    }

    public enum BlockiverseControllerRole
    {
        Left,
        Right
    }
}
