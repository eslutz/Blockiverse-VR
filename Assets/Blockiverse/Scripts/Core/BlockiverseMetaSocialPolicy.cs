using System;

namespace Blockiverse.Core
{
    // Core seam that lets UI consult the Meta social-feature age policy without referencing the
    // Blockiverse.MetaPlatform assembly. The MetaPlatform layer registers
    // CanUseMetaSocialFeatureCallback when its age-category service type is first touched (scene
    // load in play mode, or test setup in edit mode). Keep fallback identity until
    // platform ownership and a live, eligible age result are both available.
    public static class BlockiverseMetaSocialPolicy
    {
        public static Func<bool> CanUseMetaSocialFeatureCallback;

        // Separate from avatar availability. A cached age or an unknown entitlement
        // must never unlock adult interactions, even while the menu is closed.
        public static Func<bool> IsEntitledAdultCallback;
        public static bool IsEntitledAdult => IsEntitledAdultCallback?.Invoke() == true;

        public static bool CanUseMetaSocialFeature =>
            CanUseMetaSocialFeatureCallback?.Invoke() == true;
    }
}
