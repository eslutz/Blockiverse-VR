using System;
using System.Collections.Generic;
using Blockiverse.Voxel;

namespace Blockiverse.WorldGen
{
    public readonly struct StructureGradeLimits
    {
        public StructureGradeLimits(int maxRelief, int maxCut, int maxFill, int maxDisturbance)
        {
            MaxRelief = Nonnegative(maxRelief, nameof(maxRelief));
            MaxCut = Nonnegative(maxCut, nameof(maxCut));
            MaxFill = Nonnegative(maxFill, nameof(maxFill));
            MaxDisturbance = Nonnegative(maxDisturbance, nameof(maxDisturbance));
        }

        public int MaxRelief { get; }
        public int MaxCut { get; }
        public int MaxFill { get; }
        public int MaxDisturbance { get; }

        static int Nonnegative(int value, string parameter) =>
            value >= 0 ? value : throw new ArgumentOutOfRangeException(parameter);
    }

    public readonly struct StructureBearingColumn
    {
        public StructureBearingColumn(int surfaceY, bool wet)
        {
            SurfaceY = surfaceY;
            Wet = wet;
        }

        public int SurfaceY { get; }
        public bool Wet { get; }
    }

    public sealed class StructureGradePlan
    {
        internal StructureGradePlan(int gradeY, int relief, List<BlockPosition> cuts, List<BlockPosition> fills)
        {
            GradeY = gradeY;
            Relief = relief;
            Cuts = cuts.AsReadOnly();
            Fills = fills.AsReadOnly();
        }

        public int GradeY { get; }
        public int Relief { get; }
        public IReadOnlyList<BlockPosition> Cuts { get; }
        public IReadOnlyList<BlockPosition> Fills { get; }
    }

    public enum StructureGradeRejection
    {
        None,
        InvalidFootprint,
        OutsideCore,
        MissingBearingSurface,
        WetColumn,
        Relief,
        CutDepth,
        FillDepth,
        TotalDisturbance,
        ProtectedCell
    }

    public readonly struct StructureGradeFailure
    {
        internal StructureGradeFailure(StructureGradeRejection reason, BlockPosition position)
        {
            Reason = reason;
            Position = position;
        }

        public StructureGradeRejection Reason { get; }
        public BlockPosition Position { get; }
    }

    // Evaluates one dry, level lot. The caller supplies stable bearing heights from a
    // terrain snapshot and owns site access, reservations and all subsequent edits.
    public static class StructureGradePlanner
    {
        public static bool TryPlan(WorldBounds core, BlockPosition anchor, IReadOnlyList<BlockPosition> footprint,
            int gradeY, StructureGradeLimits limits, Func<int, int, StructureBearingColumn?> sample,
            Func<BlockPosition, bool> mayChange, out StructureGradePlan plan, out StructureGradeFailure failure)
        {
            if (footprint == null) throw new ArgumentNullException(nameof(footprint));
            if (sample == null) throw new ArgumentNullException(nameof(sample));
            if (mayChange == null) throw new ArgumentNullException(nameof(mayChange));

            plan = null;
            var origin = new BlockPosition(anchor.X, gradeY, anchor.Z);
            if (!core.Contains(origin))
                return Reject(StructureGradeRejection.OutsideCore, origin, out failure);
            if (footprint.Count == 0)
                return Reject(StructureGradeRejection.InvalidFootprint, origin, out failure);

            var columns = new BlockPosition[footprint.Count];
            for (int i = 0; i < columns.Length; i++)
            {
                BlockPosition local = footprint[i];
                if (local.Y != 0 || local.X < 0 || local.Z < 0)
                    return Reject(StructureGradeRejection.InvalidFootprint, local, out failure);
                long x = (long)anchor.X + local.X, z = (long)anchor.Z + local.Z;
                if (x > int.MaxValue || z > int.MaxValue)
                    return Reject(StructureGradeRejection.OutsideCore, origin, out failure);
                var position = new BlockPosition((int)x, gradeY, (int)z);
                if (!core.Contains(position))
                    return Reject(StructureGradeRejection.OutsideCore, position, out failure);
                columns[i] = position;
            }

            Array.Sort(columns, (a, b) => a.Z == b.Z ? a.X.CompareTo(b.X) : a.Z.CompareTo(b.Z));
            var heights = new int[columns.Length];
            int lowest = core.Height, highest = 0;
            for (int i = 0; i < columns.Length; i++)
            {
                BlockPosition column = columns[i];
                if (i > 0 && column == columns[i - 1])
                    return Reject(StructureGradeRejection.InvalidFootprint, column, out failure);
                StructureBearingColumn? bearing = sample(column.X, column.Z);
                if (bearing == null || bearing.Value.SurfaceY < 0 || bearing.Value.SurfaceY >= core.Height)
                    return Reject(StructureGradeRejection.MissingBearingSurface, column, out failure);
                if (bearing.Value.Wet)
                    return Reject(StructureGradeRejection.WetColumn, column, out failure);
                int height = bearing.Value.SurfaceY;
                heights[i] = height;
                lowest = Math.Min(lowest, height);
                highest = Math.Max(highest, height);
            }

            int relief = highest - lowest;
            if (relief > limits.MaxRelief)
                return Reject(StructureGradeRejection.Relief, origin, out failure);

            int disturbance = 0;
            for (int i = 0; i < columns.Length; i++)
            {
                int difference = heights[i] - gradeY;
                if (difference > limits.MaxCut)
                    return Reject(StructureGradeRejection.CutDepth, columns[i], out failure);
                if (-difference > limits.MaxFill)
                    return Reject(StructureGradeRejection.FillDepth, columns[i], out failure);
                int depth = Math.Abs(difference);
                if (depth > limits.MaxDisturbance - disturbance)
                    return Reject(StructureGradeRejection.TotalDisturbance, columns[i], out failure);
                disturbance += depth;
            }

            var cuts = new List<BlockPosition>();
            var fills = new List<BlockPosition>();
            for (int i = 0; i < columns.Length; i++)
            {
                BlockPosition column = columns[i];
                int height = heights[i];
                List<BlockPosition> changes = height > gradeY ? cuts : fills;
                int from = Math.Min(gradeY, height), to = Math.Max(gradeY, height);
                for (int y = from; y < to; y++)
                {
                    var position = new BlockPosition(column.X, y + 1, column.Z);
                    if (!mayChange(position))
                        return Reject(StructureGradeRejection.ProtectedCell, position, out failure);
                    changes.Add(position);
                }
            }

            plan = new StructureGradePlan(gradeY, relief, cuts, fills);
            failure = default;
            return true;
        }

        static bool Reject(StructureGradeRejection reason, BlockPosition position, out StructureGradeFailure failure)
        {
            failure = new StructureGradeFailure(reason, position);
            return false;
        }
    }
}
