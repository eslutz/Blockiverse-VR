using System.Collections.Generic;
using System.Linq;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class StructureGradePlannerEditModeTests
    {
        static readonly WorldBounds Core = new WorldBounds(48, 128, 48);
        static readonly BlockPosition Anchor = new BlockPosition(12, 0, 12);
        static readonly StructureGradeLimits Limits = new StructureGradeLimits(3, 2, 3, 20);

        static BlockPosition[] Footprint() =>
            (from z in Enumerable.Range(0, 9)
             from x in Enumerable.Range(0, 9)
             select new BlockPosition(x, 0, z)).ToArray();

        static StructureBearingColumn? Cottage(int x, int z) =>
            new StructureBearingColumn(x == 12 ? 64 : x == 20 ? 66 : 65, false);

        [Test]
        public void WorkedCottageFitsAcrossChunksInStableOrder()
        {
            var footprint = Footprint();
            Assert.That(StructureGradePlanner.TryPlan(Core, Anchor, footprint, 65, Limits, Cottage,
                _ => true, out var plan, out _), Is.True);
            Assert.That(StructureGradePlanner.TryPlan(Core, Anchor, footprint.Reverse().ToArray(), 65,
                Limits, Cottage, _ => true, out var reversed, out _), Is.True);

            Assert.That(plan.GradeY, Is.EqualTo(65));
            Assert.That(plan.Relief, Is.EqualTo(2));
            Assert.That(plan.Cuts.Count, Is.EqualTo(9));
            Assert.That(plan.Fills.Count, Is.EqualTo(9));
            Assert.That(plan.Cuts, Is.EqualTo(reversed.Cuts));
            Assert.That(plan.Fills, Is.EqualTo(reversed.Fills));
            Assert.That(plan.Cuts.All(p => p.X == 20 && p.Y == 66), Is.True);
            Assert.That(plan.Fills.All(p => p.X == 12 && p.Y == 65), Is.True);
        }

        [TestCase(64)]
        [TestCase(66)]
        public void ExcessiveTotalGradingReturnsNoPlan(int grade)
        {
            Assert.That(StructureGradePlanner.TryPlan(Core, Anchor, Footprint(), grade, Limits, Cottage,
                _ => true, out var plan, out var failure), Is.False);
            Assert.That(plan, Is.Null);
            Assert.That(failure.Reason, Is.EqualTo(StructureGradeRejection.TotalDisturbance));
        }

        [Test]
        public void ExcessReliefIsRefusedBeforeCheckingAnyWrites()
        {
            StructureBearingColumn? Cliff(int x, int z) =>
                x == Anchor.X ? new StructureBearingColumn(62, false) : Cottage(x, z);

            Assert.That(StructureGradePlanner.TryPlan(Core, Anchor, Footprint(), 65, Limits, Cliff,
                _ => throw new AssertionException("Writes were considered for an invalid site."),
                out var plan, out var failure), Is.False);
            Assert.That(plan, Is.Null);
            Assert.That(failure.Reason, Is.EqualTo(StructureGradeRejection.Relief));
        }

        [Test]
        public void WetUnknownAndProtectedColumnsLeaveNoPlan()
        {
            var cases = new (System.Func<int, int, StructureBearingColumn?> sample,
                System.Func<BlockPosition, bool> mayChange, StructureGradeRejection reason)[]
            {
                ((x, z) => new StructureBearingColumn(65, x == 20), _ => true, StructureGradeRejection.WetColumn),
                ((x, z) => x == 20 ? (StructureBearingColumn?)null : Cottage(x, z), _ => true,
                    StructureGradeRejection.MissingBearingSurface),
                ((x, z) => Cottage(x, z), p => p != new BlockPosition(20, 66, 20),
                    StructureGradeRejection.ProtectedCell)
            };
            foreach (var (sample, mayChange, reason) in cases)
            {
                Assert.That(StructureGradePlanner.TryPlan(Core, Anchor, Footprint(), 65, Limits, sample,
                    mayChange, out var plan, out var failure), Is.False);
                Assert.That(plan, Is.Null);
                Assert.That(failure.Reason, Is.EqualTo(reason));
            }
        }

        [Test]
        public void AFootprintMayNotReachTheFrontier()
        {
            var footprint = new List<BlockPosition> { new BlockPosition(0, 0, 0), new BlockPosition(1, 0, 0) };
            Assert.That(StructureGradePlanner.TryPlan(Core, new BlockPosition(47, 0, 12), footprint, 65,
                Limits, (x, z) => new StructureBearingColumn(65, false), _ => true,
                out var plan, out var failure), Is.False);
            Assert.That(plan, Is.Null);
            Assert.That(failure.Reason, Is.EqualTo(StructureGradeRejection.OutsideCore));
            Assert.That(failure.Position, Is.EqualTo(new BlockPosition(48, 65, 12)));
        }
    }
}
