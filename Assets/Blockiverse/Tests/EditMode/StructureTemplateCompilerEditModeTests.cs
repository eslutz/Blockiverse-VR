using System;
using System.Linq;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class StructureTemplateCompilerEditModeTests
    {
        const string Basic = @"{
            ""formatVersion"": 1,
            ""templateId"": ""official.test.fixture"",
            ""templateRevision"": 1,
            ""size"": [3, 4, 2],
            ""groundY"": -1,
            ""rotations"": [0, 90, 180, 270],
            ""terrainStrategies"": [""level""],
            ""footprint"": [[1, 0], [1, 1]],
            ""cells"": [
                {""position"":[1, 0, 0], ""extent"":[1, 1, 2], ""op"":""PLACE"", ""block"":""work_plank""},
                {""position"":[1, 1, 0], ""op"":""PLACE"", ""block"":""wooden_stairs"", ""state"":6},
                {""position"":[0, 1, 1], ""op"":""CLEAR""}
            ],
            ""markers"": [
                {""id"":""path.01"", ""role"":""route.landing"", ""position"":[1, 2, 0],
                 ""facing"":[0, 0, -1], ""approach"":[1, 1, -1]}
            ]
        }";

        static StructureTemplate Compile(string raw) => StructureTemplateCompiler.Compile(raw, BlockRegistry.Default);

        [Test]
        public void RectangularRotationTransformsCellsFootprintOrientationAndExteriorApproach()
        {
            var template = Compile(Basic);
            var east = template.GetRotation(90);
            Assert.That(east.Size, Is.EqualTo(new BlockPosition(2, 4, 3)));
            Assert.That(east.GroundY, Is.EqualTo(-1));
            Assert.That(east.Footprint, Is.EquivalentTo(new[] { new BlockPosition(0, 0, 1), new BlockPosition(1, 0, 1) }));
            Assert.That(east.Cells.Count, Is.EqualTo(4));
            var stair = east.Cells.Single(c => c.Block == BlockRegistry.WoodenStairs);
            Assert.That(stair.Position, Is.EqualTo(new BlockPosition(0, 1, 1)));
            Assert.That(stair.State, Is.EqualTo(0));
            var clear = east.Cells.Single(c => c.Clear);
            Assert.That(clear.Position, Is.EqualTo(new BlockPosition(1, 1, 2)));
            var marker = east.Markers.Single();
            Assert.That(marker.Position, Is.EqualTo(new BlockPosition(0, 2, 1)));
            Assert.That(marker.Facing, Is.EqualTo(new BlockPosition(-1, 0, 0)));
            Assert.That(marker.Approach, Is.EqualTo(new BlockPosition(-1, 1, 1)));

            var west = template.GetRotation(270);
            Assert.That(west.Cells.Single(c => c.Block == BlockRegistry.WoodenStairs).State, Is.EqualTo(4));
            Assert.That(template.GetRotation(0).Cells.Single(c => c.Block == BlockRegistry.WoodenStairs).State, Is.EqualTo(6));
        }

        [TestCase(@"""formatVersion"": 1", @"""formatVersion"": 2")]
        [TestCase(@"""formatVersion"": 1", @"""formatVersion"": 1, ""formatVersion"": 1")]
        [TestCase(@"""formatVersion"": 1", @"""formatVersion"": 1, ""externalAsset"":""external.json""")]
        [TestCase(@"""size"": [3, 4, 2]", @"""size"": [128, 128, 128]")]
        [TestCase(@"""extent"":[1, 1, 2]", @"""extent"":[1, 1, 2147483647]")]
        [TestCase(@"""position"":[0, 1, 1]", @"""position"":[1, 0, 1]")]
        [TestCase(@"""block"":""work_plank""", @"""block"":""not_registered""")]
        [TestCase(@"""block"":""work_plank""", @"""block"":""WORK_PLANK""")]
        [TestCase(@"""block"":""work_plank""", @"""block"":""freshwater""")]
        [TestCase(@"""state"":6", @"""state"":7")]
        [TestCase(@"""op"":""CLEAR""", @"""op"":""CLEAR"", ""block"":""air""")]
        [TestCase(@"""op"":""CLEAR""", @"""op"":""SCRIPT""")]
        [TestCase(@"""rotations"": [0, 90, 180, 270]", @"""rotations"": [0, 45]")]
        [TestCase(@"""rotations"": [0, 90, 180, 270]", @"""rotations"": [0, 0]")]
        [TestCase(@"""terrainStrategies"": [""level""]", @"""terrainStrategies"": [""compress_hills""]")]
        [TestCase(@"""facing"":[0, 0, -1]", @"""facing"":[1, 0, -1]")]
        [TestCase(@"""approach"":[1, 1, -1]", @"""approach"":[1, 1, -100]")]
        public void RejectsUnsupportedOrInvalidInput(string from, string to)
        {
            var raw = Basic.Replace(from, to);
            Assert.That(raw, Is.Not.EqualTo(Basic));
            Assert.Throws<FormatException>(() => Compile(raw));
        }

        [Test]
        public void RotatesBothBedHalvesAndRejectsMissingPartner()
        {
            var raw = Basic.Replace(@"""wooden_stairs"", ""state"":6", @"""wooden_bed""")
                .Replace(@"""position"":[0, 1, 1], ""op"":""CLEAR""",
                    @"""position"":[1, 1, 1], ""op"":""PLACE"", ""block"":""wooden_bed_foot""");
            var east = Compile(raw).GetRotation(90);
            var head = east.Cells.Single(c => c.Block == BlockRegistry.WoodenBed);
            var foot = east.Cells.Single(c => c.Block == BlockRegistry.WoodenBedFoot);
            Assert.That(head.State, Is.EqualTo(2));
            Assert.That(foot.State, Is.EqualTo(2));
            Assert.That(Furniture.SleepFoot(head.Position, head.Block, head.State), Is.EqualTo(foot.Position));
            Assert.That(Assert.Throws<FormatException>(() =>
                Compile(raw.Replace(@"""block"":""wooden_bed_foot""", @"""block"":""work_plank"""))).Message,
                Does.Contain("partner"));
        }

        [TestCase(-2)]
        [TestCase(0)]
        [TestCase(-1)]
        public void RequiredMarkerRejectsMissingApproachOrAuthoredObstruction(int approachY)
        {
            string approach = approachY == -2 ? string.Empty : $@", ""approach"":[1, {approachY}, 1]";
            var source = Basic.Replace("[0, 90, 180, 270]", "[0]")
                .Replace(@"""wooden_stairs"", ""state"":6", @"""wooden_bed""")
                .Replace(@"""position"":[0, 1, 1], ""op"":""CLEAR""",
                    @"""position"":[1, 1, 1], ""op"":""PLACE"", ""block"":""wooden_bed_foot""")
                .Replace(@"""role"":""route.landing"", ""position"":[1, 2, 0]",
                    @"""role"":""bed.resident"", ""position"":[1, 1, 0]")
                .Replace(@", ""approach"":[1, 1, -1]", approach);
            Assert.That(Assert.Throws<FormatException>(() => Compile(source)).Message, Does.Contain("approach"));
        }
    }
}
