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

        // A resident closes only doors opened by residents. Delay from the
        // last passage so followers and the interpolated body clear it.
        public Func<BlockPosition, bool> CloseEntrance { get; set; }
        readonly System.Collections.Generic.Dictionary<BlockPosition, long> thresholds = new();
        readonly System.Collections.Generic.List<BlockPosition> clearThresholds = new();

        public void PlayerToggledDoor(BlockPosition lower) => thresholds.Remove(lower);

        bool OpenPair(BlockPosition at) =>
            world.Contains(at) && world.GetBlock(at) == BlockRegistry.DoorleafOpen &&
            world.GetBlock(Offset(at, 0, 1, 0)) == BlockRegistry.DoorleafUpperOpen;

        NpcDoorClose[] PendingDoors()
        {
            if (thresholds.Count == 0) return Array.Empty<NpcDoorClose>();
            var result = new NpcDoorClose[thresholds.Count];
            int i = 0;
            foreach (var entry in thresholds)
                if (OpenPair(entry.Key)) result[i++] = new NpcDoorClose(entry.Key, entry.Value);
            if (i != result.Length) Array.Resize(ref result, i);
            return result;
        }

        void CloseUnusedEntrances()
        {
            if (CloseEntrance == null || thresholds.Count == 0) return;
            clearThresholds.Clear();
            foreach (var entry in thresholds)
            {
                var at = entry.Key;
                if (!OpenPair(at) || entry.Value <= now &&
                    !ActorOccupies(at) && !ActorOccupies(Offset(at, 0, 1, 0)) && CloseEntrance(at))
                    clearThresholds.Add(at);
            }
            foreach (var at in clearThresholds) thresholds.Remove(at);
        }

        bool CanOpenEntrance(BlockPosition p) =>
            OpenEntrance != null && sites.IsPublicEntrance(p) &&
            world.GetBlock(p) == BlockRegistry.Doorleaf &&
            world.GetBlock(Offset(p, 0, 1, 0)) == BlockRegistry.DoorleafUpper;
    }
}
