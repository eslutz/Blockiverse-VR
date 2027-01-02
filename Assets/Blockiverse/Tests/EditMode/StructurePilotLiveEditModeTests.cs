using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Blockiverse.Npc;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.EditMode
{
    public sealed class StructurePilotLiveEditModeTests
    {
        [TestCase(6401, 128)]
        [TestCase(6401, 256)]
        [TestCase(123, 128)]
        [TestCase(42, 256)]
        [TestCase(8675309, 128)]
        [TestCase(6401, 384)]
        [TestCase(6401, 192)]
        [TestCase(42, 192)]
        public void FinishedWorldKeepsFourUsableLots(int seed, int width)
        {
            var (world, sites) = Generate(seed, width);
            Assert.That(world.TerrainRevision, Is.EqualTo(TerrainRevision.StructurePilot));
            Assert.That(sites.Templates.Select(lot => lot.TemplateId), Is.EquivalentTo(new[]
            {
                "official.cottage", "official.bakery_workshop", "official.wickkeeper_lodge", "official.copper_kettle_inn"
            }));
            Assert.That(sites.Trails.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(sites.TryTemplate("official.cottage", out var cottage), Is.True);
            Assert.That(cottage.Design.Degrees, Is.EqualTo(0).Or.EqualTo(180));
            Assert.That(sites.TryTemplate("official.bakery_workshop", out var bakery), Is.True);
            Assert.That(bakery.TryMarker("bed.resident.01", out var bed), Is.True);
            Assert.That(world.GetBlockState(bed.Position), Is.EqualTo(6));
            Assert.That(RestPlace.Usable(world, bed.Position, true), Is.True);
            Assert.That(SettlementFurnishings.Oven.Locate(sites, out var oven), Is.True);
            Assert.That(bakery.TryMarker("hearth.baker", out var hearth), Is.True);
            Assert.That(oven, Is.EqualTo(hearth.Position));
            Assert.That(StationProximity.TryGetActiveStation(world, oven, out _), Is.True);
            Assert.That(SettlementFurnishings.WickRack.Locate(sites, out var rack), Is.True);
            Assert.That(world.GetBlock(rack), Is.EqualTo(B.ToolRack));
            Assert.That(SettlementFurnishings.WickRack.TryApproach(sites, out _), Is.True);
            Assert.That(sites.TryInnBed(out var guest) && sites.PilotGuestBed(guest), Is.True);
            Assert.That(sites.TryTemplate("official.copper_kettle_inn", out var inn), Is.True);
            Assert.That(Furniture.TryUsableWoodenBed(world, guest, out var foot), Is.True);
            Assert.That(world.GetBlock(foot), Is.EqualTo(B.WoodenBedFoot));
            Assert.That(inn.TryMarker("bed.guest.owen", out var guestRoom), Is.True);
            Assert.That(sites.TryInnSpawn(world, out var bedside), Is.True);
            Assert.That(bedside, Is.EqualTo(guestRoom.Approach.Value));
            Assert.That(inn.TryMarker("door.public.01", out var entry), Is.True);
            Assert.That(guest.Y, Is.GreaterThan(entry.Position.Y));
            Assert.That(SettlementFurnishings.Hearth.Locate(sites, out var innHearth), Is.True);
            Assert.That(StationProximity.TryGetActiveStation(world, innHearth, out _), Is.True);
            Assert.That(inn.TryMarker("quest.window.01", out var window), Is.True);
            Assert.That(sites.LightMarkerFor(default, WorldSites.Inn, 0), Is.EqualTo(window.Position));
            Assert.DoesNotThrow(() => StructurePilotAccess.Validate(world, B.Default, sites));
        }

        [Test]
        public void AnObstructedWorkApproachFailsValidationAgainstTheStagedWorld()
        {
            var (world, sites) = Generate(6401, 128);
            Assert.That(SettlementFurnishings.Oven.TryApproach(sites, out var stand), Is.True);
            world.SetBlock(stand, B.Graystone);
            var error = Assert.Throws<InvalidOperationException>(() => StructurePilotAccess.Validate(world, B.Default, sites));
            Assert.That(error.Message, Does.Contain("hearth.baker"));
        }

        [Test]
        public void AGapAtTheEndOfTheInnPartitionConnectsTheGuestAndResidentRooms()
        {
            var (world, sites) = Generate(6401, 192);
            Assert.That(sites.TryTemplate("official.copper_kettle_inn", out var inn), Is.True);
            var gap = inn.Anchor + new BlockPosition(1, 9, 5);
            world.SetBlock(gap, B.Air);
            world.SetBlock(gap + new BlockPosition(0, 1, 0), B.Air);
            var error = Assert.Throws<InvalidOperationException>(() => StructurePilotAccess.Validate(world, B.Default, sites));
            Assert.That(error.Message, Does.Contain("bed.guest.owen").And.Contain("opens into resident lodging"));
        }

        static (VoxelWorld world, WorldSites sites) Generate(int seed, int width, [CallerFilePath] string file = "")
        {
            var path = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file), "../../Content/Structures"));
            var catalog = StructurePilotCatalog.Load(path, B.Default);
            var settings = WorldGenerationSettings.CreateSurvivalTerrain(width, 128, width, 16, seed);
            var generator = new SurvivalTerrainPreset(B.Default, settings);
            return (generator.GenerateStructurePilot(catalog), generator.Sites);
        }
    }
}
