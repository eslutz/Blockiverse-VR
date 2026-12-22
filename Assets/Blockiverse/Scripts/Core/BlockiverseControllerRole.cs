namespace Blockiverse.Core
{
    // A transform can continue to hold its last pose when its device is lost.
    public interface IControllerTrackingState
    {
        bool IsTracked { get; }
    }

    // A first-run hint only. Null means the platform has no preference.
    public interface IControllerHandPreference
    {
        BlockiverseControllerRole? Read();
    }

    public enum BlockiverseControllerRole
    {
        Left,
        Right
    }
}
