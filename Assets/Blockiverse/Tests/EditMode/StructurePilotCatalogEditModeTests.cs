using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;

namespace Blockiverse.Tests.EditMode
{
    public sealed class StructurePilotCatalogEditModeTests
    {
        [Test]
        public void AuthoredPilotSourcesProvideAllFourRequiredDesigns()
        {
            var catalog = StructurePilotCatalog.Load(SourceFolder(), BlockRegistry.Default);
            Assert.That(catalog.Select(template => template.TemplateId), Is.EqualTo(new[]
            {
                "official.cottage", "official.bakery_workshop",
                "official.wickkeeper_lodge", "official.copper_kettle_inn"
            }));
            Assert.That(catalog[3].GetRotation(0).Markers.Single(marker => marker.Id == "bed.guest.owen").Approach,
                Is.Not.Null);
        }

        [TestCase(0, 2, 2)]
        [TestCase(1, 2, 2)]
        [TestCase(2, 4, 3)]
        [TestCase(3, 4, 8)]
        public void AllRotationsProvideFullBedsAndDistinctDiningApproaches(int design, int bedCount, int seatCount)
        {
            var template = StructurePilotCatalog.Load(SourceFolder(), BlockRegistry.Default)[design];
            foreach (var rotation in template.Rotations)
            {
                var beds = rotation.Markers.Where(m => m.Role is "bed.resident" or "bed.guest").ToArray();
                var seats = rotation.Markers.Where(m => m.Role == "seat.dining").ToArray();
                Assert.That(beds.Length, Is.EqualTo(bedCount));
                Assert.That(seats.Length, Is.EqualTo(seatCount));
                Assert.That(seats.Select(m => m.Approach).Distinct().Count(), Is.EqualTo(seatCount));
                var cells = rotation.Cells.ToDictionary(cell => cell.Position);
                Assert.That(cells.Values.Any(cell => cell.Block == BlockRegistry.Bedroll), Is.False);
                foreach (var marker in beds)
                {
                    var bed = cells[marker.Position];
                    Assert.That(bed.Block, Is.EqualTo(BlockRegistry.WoodenBed));
                    var foot = cells[Furniture.SleepFoot(bed.Position, bed.Block, bed.State)];
                    Assert.That(foot.Block, Is.EqualTo(BlockRegistry.WoodenBedFoot));
                    Assert.That(foot.State, Is.EqualTo(bed.State));
                }
            }
        }

        static string SourceFolder([CallerFilePath] string path = "")
        {
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), "../../Content/Structures"));
        }
    }
}
