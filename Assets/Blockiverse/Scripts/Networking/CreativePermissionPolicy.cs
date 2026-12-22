namespace Blockiverse.Networking
{
    // A player's capabilities follow the world that was accepted, never the source of
    // the menu request. Direct creative mutations are still validated by the host.
    public readonly struct PlayerCapabilities
    {
        public bool HasInventory { get; }
        public bool HasVitals => HasInventory;
        public bool CanConsume => HasInventory;
        public bool HasBlockCatalog { get; }
        public bool CanEditBlocks => HasBlockCatalog;
        public bool CanFly => HasBlockCatalog;
        public bool CanReplayLocalEdits => HasBlockCatalog;
        public bool CanControlEnvironment { get; }
        public bool CanEditRegions { get; }

        public PlayerCapabilities(WorldGameMode world, PlayerModeState player, bool online, bool guest)
        {
            HasInventory = player == PlayerModeState.Survival && (!guest || world == WorldGameMode.Survival);
            HasBlockCatalog = player == PlayerModeState.Creative && world == WorldGameMode.Creative;
            CanControlEnvironment = HasBlockCatalog && !guest;
            CanEditRegions = CanControlEnvironment && !online;
        }
    }

    public static class CreativePermissionPolicy
    {
        public static bool CanUseCreativeMode(WorldGameMode worldMode)
        {
            return CanSubmitDirectCreativeMutation(worldMode);
        }

        public static bool CanTogglePlayerMode(
            WorldGameMode worldMode,
            PlayerModeState currentPlayerMode,
            bool isClientOnly)
        {
            if (isClientOnly)
                return false;

            return worldMode == WorldGameMode.Creative ||
                   currentPlayerMode == PlayerModeState.Creative;
        }

        public static bool CanSubmitDirectCreativeMutation(WorldGameMode worldMode)
        {
            return worldMode == WorldGameMode.Creative;
        }
    }
}