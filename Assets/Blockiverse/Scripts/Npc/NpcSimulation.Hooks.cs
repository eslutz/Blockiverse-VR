using System;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    // Every optional host hook, in one place (#62). The host sets them after
    // construction. Each may stay null: tests and tools run the simulation
    // without a host, and the documented null behaviour is the safe answer.
    public sealed partial class NpcSimulation
    {
        // True when a player is resting in or sitting on the furniture cell.
        // Null: no player is ever using furniture, so residents and Owen's
        // inn booking consider every free cell available.
        public Func<BlockPosition, bool> PlayerUsing { get; set; }

        // Player station slots have priority. An interrupted NPC batch keeps
        // its own reserved ingredients until the same post is usable again.
        // Null: no player is ever at a station.
        public Func<BlockPosition, bool> StationInUse { get; set; }

        // Places a clay kiln at the empty hearth for Bram's task and reports
        // whether the world changed. Null: an empty hearth cannot be restored,
        // so the Restore request is refused until the kiln is already there.
        public Func<NpcPlayer, BlockPosition, bool> RestoreKiln { get; set; }

        // Opens both panels of a public settlement door through the host and
        // reports success. Null: residents treat every closed door as a wall.
        public Func<BlockPosition, bool> OpenEntrance { get; set; }

        bool CanOpenEntrance(BlockPosition p) =>
            OpenEntrance != null && sites.IsPublicEntrance(p) &&
            world.GetBlock(p) == BlockRegistry.Doorleaf &&
            world.GetBlock(Offset(p, 0, 1, 0)) == BlockRegistry.DoorleafUpper;
    }
}
