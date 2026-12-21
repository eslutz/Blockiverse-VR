using System;
using Blockiverse.Voxel;

namespace Blockiverse.Gameplay
{
    public enum CreativeTool { None, FirstCorner, SecondCorner, Pick, Paste, SpawnTree, SpawnRuin }

    public sealed partial class CreativeInteractionController
    {
        public CreativeTool ArmedTool { get; private set; }
        public bool ToolArmed => ArmedTool != CreativeTool.None;
        public BlockPosition? FirstCorner { get; private set; }
        Func<BlockPosition, bool> execute;
        BlockPosition? selectedFrom, selectedTo;

        public void ShowRegion(BlockPosition? from, BlockPosition? to)
        {
            selectedFrom = from;
            selectedTo = to;
            if (!from.HasValue || !to.HasValue) ClearRegionFrames();
        }

        public void Arm(CreativeTool tool, Func<BlockPosition, bool> action, BlockPosition? corner = null)
        {
            ArmedTool = tool;
            FirstCorner = corner;
            execute = action;
        }

        public void CancelTool()
        {
            Arm(CreativeTool.None, null);
            ShowRegion(null, null);
        }
        public bool ApplyTool(BlockPosition cell)
        {
            if (!ToolArmed || execute == null || !Blockiverse.Core.BlockiverseRuntimeState.AllowWorldInput ||
                !TryGetBlock(cell, out var target) || target == BlockRegistry.Air) return false;
            var apply = execute;
            CancelTool();
            return apply(cell);
        }
    }
}
