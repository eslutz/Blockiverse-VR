namespace Blockiverse.Core
{
    public static class BlockiverseRuntimeState
    {
        // Hold only the publisher token. A static reference to the router itself
        // would also retain its event listeners and their scene objects.
        static Publisher current;

        public sealed class Publisher
        {
            public void Publish(bool isGamePaused, bool allowWorldInput, bool inTitleWorld)
            {
                SetRouterState(isGamePaused, allowWorldInput, inTitleWorld);
                current = this;
            }

            // Keep the existing pause during a temporary disable. An outgoing
            // scene cannot change the active scene's input or pause state.
            public void Suspend()
            {
                if (current == this)
                    AllowWorldInput = false;
            }

            public void Release()
            {
                if (current == this)
                    Reset();
            }
        }

        public static bool IsGamePaused { get; private set; }
        public static bool AllowWorldInput { get; private set; }

        public static bool InTitleWorld { get; private set; }

        // A panel can own both hands while the world keeps running.
        public static bool WorldRunning => !InTitleWorld && !IsGamePaused;

        public static void SetRouterState(bool isGamePaused, bool allowWorldInput, bool inTitleWorld = false)
        {
            current = null;
            InTitleWorld = inTitleWorld;
            IsGamePaused = isGamePaused;
            AllowWorldInput = allowWorldInput;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() => SetRouterState(false, false);
    }
}
