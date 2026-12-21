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

        public void Arm(CreativeTool tool, Func<BlockPosition, bool> action, BlockPosition? corner = null)
        {
            ArmedTool = tool;
            FirstCorner = corner;
            execute = action;
        }

        public void CancelTool() => Arm(CreativeTool.None, null);
        public bool ApplyTool(BlockPosition cell)
        {
            if (!ToolArmed || execute == null || !Blockiverse.Core.BlockiverseRuntimeState.AllowWorldInput ||
                !TryGetBlock(cell, out _)) return false;
            var apply = execute;
            CancelTool();
            return apply(cell);
        }
    }
}
