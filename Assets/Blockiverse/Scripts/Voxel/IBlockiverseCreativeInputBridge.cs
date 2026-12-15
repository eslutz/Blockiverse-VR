using System;

namespace Blockiverse.Voxel
{
    public interface IBlockiverseCreativeInputBridge
    {
        BlockPosition? HarvestTarget { get; }
        event Action<BlockPosition, float, float> MiningProgressChanged;
        event Action MiningProgressCleared;
    }
}
