using System;
using System.Collections.Generic;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using static Blockiverse.Survival.GardenCatalog;

namespace Blockiverse.Npc
{
    // Host save data. Brook Ribbon ownership is needed for Tess's lesson.
    // Neither ownership nor quest progress belongs in a public GardenView.
    [Serializable]
    public sealed class GardenPlot
    {
        public int x, y, z;
        public GardenKind kind;
        public byte stage, destination;
        public bool wild, compost, pegged;
        public long nextCheck;
        public string plantedBy;
        public BlockPosition Floor => new(x, y, z);
        public GardenPlot Copy() => (GardenPlot)MemberwiseClone();

        public static bool Valid(GardenPlot[] plots, WorldBounds bounds)
        {
            if (plots == null || plots.Length > MaxBeds) return false;
            var keys = new HashSet<BlockPosition>();
            foreach (var plot in plots)
            {
                if (plot == null || !bounds.WithinLimit(plot.Floor) || !bounds.WithinLimit(Up(plot.Floor)) ||
                    !keys.Add(plot.Floor) || !Known(plot.kind) || plot.nextCheck < 0 ||
                    plot.stage > Mature || plot.destination > NpcCatalog.PeopleCount ||
                    plot.destination != 0 && plot.kind != GardenKind.RouteBoard) return false;
                var d = Get(plot.kind);
                if (!d.Plant && (plot.compost || plot.pegged || plot.stage != Mature) ||
                    plot.compost && plot.stage == Mature || d.Decoration && plot.wild ||
                    d.Group == GardenGroup.Deposit && !plot.wild) return false;
            }
            return true;
        }
    }

    public readonly struct GardenView : IEquatable<GardenView>
    {
        public readonly BlockPosition Floor;
        public readonly GardenKind Kind;
        public readonly byte Stage, Depth, Destination, Flags;
        public bool Wild => (Flags & 1) != 0;
        public bool Pegged => (Flags & 2) != 0;
        public bool Compost => (Flags & 4) != 0;
        public bool Dormant => (Flags & 8) != 0;
        public GardenView(BlockPosition floor, GardenKind kind, byte stage, byte depth, byte destination, byte flags)
        {
            Floor = floor;
            Kind = kind;
            Stage = stage;
            Depth = depth;
            Destination = destination;
            Flags = flags;
        }

        public bool Equals(GardenView other) => Floor == other.Floor && Kind == other.Kind &&
            Stage == other.Stage && Depth == other.Depth && Destination == other.Destination && Flags == other.Flags;
        public override bool Equals(object obj) => obj is GardenView other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Floor, Kind, Stage, Depth, Destination, Flags);
    }
}
