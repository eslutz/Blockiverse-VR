using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blockiverse.Tests.EditMode
{
    public sealed class WaterRenderingEditModeTests
    {
        const string VoxelShaderPath = "Assets/Blockiverse/Shaders/BlockiverseVoxelLit.shader";

        [TestCase("Blockiverse/Voxel Lit")]
        [TestCase("Blockiverse/Field Surface")]
        [TestCase("Blockiverse/Living Palette")]
        public void WaterAndAirShareFogPrograms(string name)
        {
            var shader = Shader.Find(name);
            Assert.That(shader, Is.Not.Null);
            foreach (string mode in new[] { "FOG_EXP", "FOG_EXP2" })
            {
                var keyword = shader.keywordSpace.FindKeyword(mode);
                Assert.That(keyword.isValid, Is.True, mode);
                Assert.That(keyword.isDynamic, Is.True, mode);
            }
        }

        [TestCase(FluidFamily.Freshwater, .25f)]
        [TestCase(FluidFamily.Freshwater, .5f)]
        [TestCase(FluidFamily.Freshwater, .75f)]
        [TestCase(FluidFamily.Brine, .25f)]
        [TestCase(FluidFamily.Brine, .5f)]
        [TestCase(FluidFamily.Brine, .75f)]
        public void SeabedCarriesOneWaterlineAndClearsOnApproach(FluidFamily family, float time)
        {
            var world = new VoxelWorld(new WorldBounds(16, 32, 16), 16, 6401);
            world.SetBlock(new BlockPosition(4, 8, 4), BlockRegistry.Graystone);
            for (int y = 9; y < 19; y++)
                world.SetBlock(new BlockPosition(4, y, 4), FluidBlocks.SourceOf(family));
            var mesh = ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(0, 0, 0), out _);
            Assert.That(mesh.WaterContact, Has.Count.EqualTo(mesh.Vertices.Count));
            Assert.That(mesh.WaterContact.Count(c => c.y > 0f), Is.EqualTo(4));
            var wet = mesh.WaterContact.FindIndex(c => c.y > 0f);
            Assert.That(mesh.WaterContact[wet], Is.EqualTo(new Vector2(19f, family == FluidFamily.Brine ? 2f : 1f)));
            var state = new WorldMediumSample(LightingCycleEvaluator.Evaluate(time), 1f);
            var water = state.WaterParameters(family);
            float sky = VoxelLightSampler.UnderwaterSkyTransmission(10f, family);
            Assert.That(mesh.Colors[wet].r, Is.EqualTo(sky).Within(.001f));
            Assert.That(sky, Is.InRange(.45f, .75f));
            Assert.That(water.z, Is.GreaterThan(0f));
            // The per-eye vertex solve uses the distance below this face's waterline.
            float Visibility(float eyeHeight)
            {
                float length = Mathf.Min(eyeHeight, mesh.WaterContact[wet].x) - mesh.Vertices[wet].y;
                return Mathf.Exp(-water.w * water.w * length * length);
            }
            Assert.That(Visibility(22f), Is.EqualTo(Visibility(19f)));
            Assert.That(Visibility(19f), Is.LessThan(Visibility(15f)));
            Assert.That(Visibility(15f), Is.LessThan(Visibility(10f)));
            Assert.That(Visibility(10f), Is.GreaterThan(.98f));
        }

        // Water optics on every terrain triangle cost 4 to 7 ms a frame on Quest 3.
        [Test]
        public void OnlyFacesTouchingWaterPayForWaterOptics()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            for (int x = 0; x < 16; x++)
                for (int z = 0; z < 16; z++)
                    world.SetBlock(new BlockPosition(x, 0, z), BlockRegistry.Graystone);
            var pond = new BlockPosition(4, 1, 4);
            var leaves = new BlockPosition(4, 1, 5);
            var window = new BlockPosition(4, 1, 3);
            world.SetBlock(leaves, BlockRegistry.Leafmoss);
            world.SetBlock(window, BlockRegistry.ClearpaneGlass);
            var root = new GameObject("Shore");
            var source = CreateBlockAtlasMaterial(out var atlas);
            try
            {
                var renderer = root.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, BlockRegistry.Default, source, -1);
                bool Wet(Material m) => m.IsKeywordEnabled(BlockVisualAtlas.SubmergedShaderKeyword);
                (Mesh mesh, Material[] materials) Terrain()
                {
                    var target = root.GetComponentInChildren<VoxelChunkTarget>();
                    var mesh = target.GetComponent<MeshFilter>().sharedMesh;
                    var drawn = root.GetComponentsInChildren<MeshRenderer>()
                        .Single(r => r.enabled && r.GetComponent<MeshFilter>().sharedMesh == mesh);
                    return (mesh, drawn.sharedMaterials);
                }
                var dry = Terrain();
                Assert.That(dry.materials.Length, Is.EqualTo(3));
                Assert.That(dry.materials.Any(Wet), Is.False, "Dry land must keep the inexpensive shader.");
                int indices = Enumerable.Range(0, 3).Sum(i => (int)dry.mesh.GetIndexCount(i));

                world.SetBlock(pond, BlockRegistry.Freshwater);
                renderer.RebuildDirty();
                var shore = Terrain();
                Assert.That(shore.materials.Length, Is.EqualTo(shore.mesh.subMeshCount));
                Assert.That(shore.materials.Select(Wet), Is.EqualTo(new[] { false, true, true, true }));

                // Opaque wet faces draw together after the dry ones, before the sky. Glass stays sorted.
                int[] dryQueues = dry.materials.Select(m => m.renderQueue).ToArray();
                Assert.That(dryQueues, Is.EqualTo(new[] { (int)RenderQueue.Geometry, BlockVisualAtlas.CutoutRenderQueue, (int)RenderQueue.Transparent + 1 }));
                Assert.That(shore.materials.Select(m => m.renderQueue), Is.EqualTo(new[] { dryQueues[0], dryQueues[1] + 1, dryQueues[2], dryQueues[0] + 1 }));
                Assert.That(shore.materials[3].renderQueue, Is.LessThan(BlockVisualAtlas.SkyRenderQueue));

                // Apart from water optics and draw order, a wet surface is its dry surface.
                foreach (var (wet, land) in new[] { (shore.materials[1], dry.materials[1]), (shore.materials[2], dry.materials[2]), (shore.materials[3], dry.materials[0]) })
                {
                    Assert.That(wet.shader, Is.SameAs(land.shader));
                    Assert.That(wet.shaderKeywords, Is.EquivalentTo(land.shaderKeywords.Append(BlockVisualAtlas.SubmergedShaderKeyword)));
                    foreach (string state in new[] { "_SrcBlend", "_DstBlend", "_ZWrite", "_Cull", "_Cutoff" })
                        if (land.HasProperty(state)) Assert.That(wet.GetFloat(state), Is.EqualTo(land.GetFloat(state)), state);
                    foreach (string pass in new[] { "ShadowCaster", "DepthOnly" })
                        Assert.That(wet.GetShaderPassEnabled(pass), Is.EqualTo(land.GetShaderPassEnabled(pass)), pass);
                }

                var replacement = new Texture2D(BlockVisualAtlas.AtlasWidthPixels, BlockVisualAtlas.AtlasHeightPixels) { name = BlockVisualAtlas.AuthoredAtlasName };
                try
                {
                    Assert.That(renderer.RebindAtlas(replacement), Is.True);
                    Assert.That(shore.materials.Select(m => m.GetTexture("_BaseMap")), Is.All.SameAs(replacement), "A texture change must reach wet faces too.");
                }
                finally { Object.DestroyImmediate(replacement); }
                Assert.That(shore.mesh.GetIndexCount(3), Is.EqualTo(6), "Only the pond floor is submerged stone.");
                Assert.That(Enumerable.Range(0, 4).Sum(i => (int)shore.mesh.GetIndexCount(i)), Is.EqualTo(indices));
                var contact = shore.mesh.uv2;
                Assert.That(shore.mesh.GetTriangles(3).All(i => contact[i].y > 0f), Is.True);
                Assert.That(shore.mesh.GetTriangles(0).Any(i => contact[i].y > 0f), Is.False);

                world.SetBlock(pond, BlockRegistry.Air);
                renderer.RebuildDirty();
                Assert.That(Terrain().materials.Any(Wet), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(atlas);
            }

            // The attribute and interpolator must compile out, not just branch away.
            string shader = File.ReadAllText(VoxelShaderPath);
            Assert.That(shader, Does.Contain("#pragma multi_compile_local _ _BLOCKIVERSE_SUBMERGED"));
            foreach (string cost in new[] { "float2 waterContact : TEXCOORD1;", "half4 mediumFog : TEXCOORD5;", "output.mediumFog.a = -1.0h;", "if (input.mediumFog.a >= 0.0h)" })
            {
                int at = shader.IndexOf(cost, System.StringComparison.Ordinal);
                Assert.That(at, Is.GreaterThan(0), cost);
                int guard = shader.LastIndexOf("#", at, System.StringComparison.Ordinal);
                Assert.That(shader.Substring(guard, at - guard), Does.Contain("defined(_BLOCKIVERSE_SUBMERGED)"), cost);
            }
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        public void RainInheritsWaterTintAndDiminishesWithLightAndShelter(FluidFamily family)
        {
            var day = WorldMediumSample.Daylight;
            var night = new WorldMediumSample(LightingCycleEvaluator.Evaluate(.75f), .7f);
            Color sun = day.SurfaceTint(family, 1f, true);
            Color shade = day.SurfaceTint(family, .25f, true);
            Color moon = night.SurfaceTint(family, 1f, true);
            Color wake = day.SurfaceTint(family, 1f, false);
            Assert.That(sun.a, Is.InRange(.41f, .48f));
            Assert.That(wake.a, Is.GreaterThan(sun.a));
            Assert.That(shade.grayscale, Is.LessThan(.5f * sun.grayscale));
            Assert.That(moon.grayscale, Is.InRange(.05f, .5f * sun.grayscale));
            Assert.That(moon.a, Is.EqualTo(sun.a));
            if (family == FluidFamily.Brine)
                Assert.That(sun.g, Is.EqualTo(sun.b).Within(.01f));
            else
                Assert.That(sun.g, Is.LessThan(sun.b));
        }

        [Test]
        public void NighttimeDiffuseFloorIsLimitedToExposedTerrain()
        {
            var night = new WorldMediumSample(LightingCycleEvaluator.Evaluate(.75f, 0), .6f);
            var dusk = new WorldMediumSample(LightingCycleEvaluator.Evaluate(.5f, 0), .6f);
            Assert.That(WorldMediumSample.Daylight.DiffuseFloor, Is.EqualTo(Vector3.zero));
            Assert.That(night.DiffuseFloor.y, Is.InRange(.03f, .04f));
            Assert.That(dusk.DiffuseFloor.y, Is.EqualTo(night.DiffuseFloor.y).Within(.001f));
            Assert.That(night.WaterColor(FluidFamily.Brine).b,
                Is.LessThan(WorldMediumSample.Daylight.WaterColor(FluidFamily.Brine).b));
            Assert.That(night.WaterColor(FluidFamily.Emberflow),
                Is.EqualTo(WorldMediumSample.Daylight.WaterColor(FluidFamily.Emberflow)));
            var shader = File.ReadAllText(VoxelShaderPath);
            var surface = File.ReadAllText("Assets/Blockiverse/Shaders/BlockiverseSurfaceLighting.hlsl");
            StringAssert.Contains("max(SampleSH(normalWS), floorLight)", surface);
            StringAssert.Contains("SurfaceAmbient(normalWS) * bakedSky", shader);
            StringAssert.Contains("GetCameraPositionWS() - positionInputs.positionWS", shader);
            StringAssert.Contains("waterT * airT", shader);
        }

        [Test]
        public void RemovingTheSurfaceInvalidatesSubmergedFacesAcrossChunks()
        {
            var world = new VoxelWorld(new WorldBounds(16, 32, 16), 16, 6401);
            for (int y = 9; y <= 19; ++y)
                world.SetBlock(new BlockPosition(5, y, 5), BlockRegistry.Brine);
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, BlockRegistry.Default));
            world.SetBlock(new BlockPosition(5, 19, 5), BlockRegistry.Air);
            Assert.That(queue.DrainDirtyChunks(), Has.Member(new ChunkCoordinate(0, 0, 0)));
            queue.Detach();
        }

        [Test]
        public void OnlyTopFaceQuadsCarryTheSurfaceMask()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 11);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            Assert.That(fluid.FaceCount, Is.EqualTo(6),
                "A lone water block in open air exposes all six faces.");

            AssertSurfaceMaskMarksExactlyTheTopQuads(fluid, topPlaneY: 3.0f);
        }

        [TestCase(FluidFamily.Freshwater)]
        [TestCase(FluidFamily.Brine)]
        [TestCase(FluidFamily.Emberflow)]
        public void WaterSurfaceUvsJoinAtChunkEdgesAndStayInsideTheFamilyTile(FluidFamily family)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 11);
            var registry = BlockRegistry.Default;
            var tile = BlockVisualAtlas.GetTileRect(FluidBlocks.SourceOf(family));
            for (int x = 12; x < 20; x++)
            for (int z = 3; z < 10; z++)
                world.SetBlock(new BlockPosition(x, 5, z),
                    x < 16 ? FluidBlocks.SourceOf(family) : FluidBlocks.FlowOf(family), trackChange: false);

            var corners = new Dictionary<Vector3, Vector2>();
            int seams = 0;
            for (int cx = 0; cx < 2; cx++)
            {
                ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(cx, 0, 0), out ChunkMeshData fluid);
                for (int face = 0; face < fluid.FaceCount; face++)
                {
                    int start = face * 4;
                    if (fluid.Vertices[start].y != 6 || fluid.Vertices[start + 1].y != 6 ||
                        fluid.Vertices[start + 2].y != 6 || fluid.Vertices[start + 3].y != 6) continue;
                    for (int i = start; i < start + 4; i++)
                    {
                        var corner = fluid.Vertices[i];
                        Vector2 uv = fluid.Uvs[i];
                        Assert.That(uv.x, Is.InRange(tile.xMin, tile.xMax));
                        Assert.That(uv.y, Is.InRange(tile.yMin, tile.yMax));
                        if (corners.TryGetValue(corner, out var existing))
                        {
                            Assert.That(uv, Is.EqualTo(existing));
                            if (cx == 1 && corner.x == 16) seams++;
                        }
                        else corners.Add(corner, uv);
                    }
                }
            }
            Assert.That(corners.Count, Is.EqualTo(9 * 8));
            Assert.That(seams, Is.AtLeast(8));
            Assert.That(corners.Values.Distinct().Count(), Is.GreaterThan(60),
                "A repeating single-block water tile uses the same four coordinates everywhere.");
        }

        [Test]
        public void WaterUnderASolidCeilingEmitsNoMaskedVertex()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 12);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(4, 3, 4), BlockRegistry.Graystone, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            Assert.That(fluid.FluidVertexData.Any(data => data.x > 0.0f), Is.False,
                "A capped water cell emits no +Y face, so nothing is masked and the shader has nothing it could displace.");
        }

        [Test]
        public void SaplingAboveWaterStillEmitsAMaskedTopFace()
        {
            // The crack mode that killed the surface-drop design: a sapling is renderable but not
            // solid, so ShouldRenderFace still emits the water's top face. If masking depended on
            // "has air above" instead of "a +Y face was emitted", this cell would stay put while
            // its neighbours dipped and the shared vertical face -- which is culled -- could not
            // bridge the gap.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 13);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(4, 3, 4), BlockRegistry.Sapling, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            AssertSurfaceMaskMarksExactlyTheTopQuads(fluid, topPlaneY: 3.0f);
        }

        [Test]
        public void EmberflowAboveFreshwaterStillEmitsAMaskedTopFace()
        {
            // Same crack mode, cross-family: the same-family merge in ShouldRenderFace does not
            // apply, so the freshwater top face survives and must carry the mask.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 14);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(4, 3, 4), BlockRegistry.Emberflow, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            List<Vector2> masked = MaskedQuadData(fluid, topPlaneY: 3.0f).ToList();

            Assert.That(masked.Count, Is.EqualTo(4),
                "The freshwater cell keeps a full-height, masked top face even with a different fluid family above it.");
            Assert.That(masked.All(data => Mathf.Approximately(data.y, (int)FluidFamily.Freshwater)), Is.True,
                "The masked top face belongs to the freshwater cell, so it must carry the freshwater family index.");
        }

        [Test]
        public void PlacingASolidBlockOnALakeLeavesEveryFluidVertexOnTheVoxelGrid()
        {
            // Two same-family water cells. The common rim stays against the
            // underside of the solid while the exposed edge can still dip.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 15);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(5, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(5, 3, 4), BlockRegistry.Graystone, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            Assert.That(fluid.Vertices.All(vertex =>
                    Mathf.Approximately(vertex.x, Mathf.Round(vertex.x)) &&
                    Mathf.Approximately(vertex.y, Mathf.Round(vertex.y)) &&
                    Mathf.Approximately(vertex.z, Mathf.Round(vertex.z))),
                Is.True,
                "Fluid geometry stays on the voxel grid; the wave is a shader displacement, never a mesh edit.");

            List<Vector2> masked = MaskedQuadData(fluid, topPlaneY: 3.0f).ToList();

            Assert.That(masked.Count, Is.EqualTo(2));
            for (int i = 0; i < fluid.Vertices.Count; i++)
                if (fluid.FluidVertexData[i].x > 0)
                    Assert.That(fluid.Vertices[i].x, Is.EqualTo(4f), "Only the open edge can dip.");
        }

        [TestCase(false, 0)]
        [TestCase(true, 0)]
        [TestCase(false, 1)]
        [TestCase(true, 2)]
        public void BothSidesOfMixedWaterContactEmitOnlyTheExposedStep(bool reverse, int step)
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 6401);
            var left = reverse ? FluidFamily.Brine : FluidFamily.Freshwater;
            var right = reverse ? FluidFamily.Freshwater : FluidFamily.Brine;
            for (int y = 1; y <= 3 + step; y++)
            {
                if (y <= 3) world.SetBlock(new BlockPosition(15, y, 4), FluidBlocks.SourceOf(left));
                world.SetBlock(new BlockPosition(16, y, 4), FluidBlocks.SourceOf(right));
            }
            float exposed = 0;
            int moving = 0;
            foreach (int cx in reverse ? new[] { 1, 0 } : new[] { 0, 1 })
            {
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(cx, 0, 0), out var mesh);
                var family = cx == 0 ? left : right;
                for (int i = 0; i < mesh.Vertices.Count; ++i)
                {
                    var point = mesh.Vertices[i];
                    Assert.That(mesh.FluidVertexData[i].y, Is.EqualTo((float)family));
                    if (point.x == 16 && point.y == 4 && mesh.FluidVertexData[i].x > 0) moving++;
                }
                for (int i = 0; i < mesh.Triangles.Count; i += 3)
                {
                    var a = mesh.Vertices[mesh.Triangles[i]];
                    var b = mesh.Vertices[mesh.Triangles[i + 1]];
                    var c = mesh.Vertices[mesh.Triangles[i + 2]];
                    if (a.x != 16 || b.x != 16 || c.x != 16) continue;
                    Assert.That(Mathf.Min(a.y, b.y, c.y), Is.GreaterThanOrEqualTo(4f));
                    exposed += Vector3.Cross(b - a, c - a).magnitude * .5f;
                }
            }
            Assert.That(exposed, Is.EqualTo((float)step));
            Assert.That(moving, Is.EqualTo(4), "Two paired corners share wave displacement across the join.");
        }

        [Test]
        public void MixedShallowFlowsMeetAtTheirTallerNormalizedHeightWithoutCreatingASource()
        {
            var world = new VoxelWorld(new WorldBounds(32, 16, 16), 16, 6401);
            var left = new BlockPosition(15, 2, 4);
            var right = new BlockPosition(16, 2, 4);
            world.SetBlock(left, BlockRegistry.FreshwaterFlow);
            world.SetBlock(right, BlockRegistry.BrineFlow);
            world.BindFlowLevels(new Dictionary<BlockPosition, int> { [left] = 2, [right] = 2 });
            float seam = 2f + 2.5f / (FluidBlocks.FlowDistance(FluidFamily.Brine) + .5f);
            Assert.That(FluidSurface.WorldY(world, left, 16f, 4.5f), Is.EqualTo(seam).Within(.00001f));
            Assert.That(FluidSurface.WorldY(world, right, 16f, 4.5f), Is.EqualTo(seam).Within(.00001f));
            foreach (int x in new[] { 0, 1 })
            {
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(x, 0, 0), out var mesh);
                Assert.That(mesh.FaceCount, Is.EqualTo(5));
                Assert.That(mesh.Vertices.Where(p => p.x == 16 && p.y > 2)
                    .All(p => Mathf.Abs(p.y - seam) < .00001f), Is.True);
            }
        }

        [Test]
        public void DeckEditRebuildsTheCrossChunkContactAndReleasesItsWaveMask()
        {
            var world = new VoxelWorld(new WorldBounds(32, 32, 16), 16, 6401);
            var deck = new BlockPosition(16, 16, 4);
            world.SetBlock(new BlockPosition(15, 15, 4), BlockRegistry.Freshwater);
            world.SetBlock(new BlockPosition(16, 15, 4), BlockRegistry.Brine);
            var registry = BlockRegistry.Default;
            var queue = new ChunkRebuildQueue(world, new VoxelSkyLightMap(world, registry));
            foreach (var block in new[] { BlockRegistry.WorkPlank, BlockRegistry.Air })
            {
                world.SetBlock(deck, block);
                var updates = queue.DrainDirtyChunks();
                var open = new ChunkCoordinate(0, 0, 0);
                Assert.That(updates, Does.Contain(open));
                Assert.That(updates, Does.Contain(new ChunkCoordinate(1, 0, 0)));
                ChunkMeshBuilder.Build(world, registry, open, out var mesh);
                Assert.That(MaskedQuadData(mesh, 16f).Count(), Is.EqualTo(block == BlockRegistry.Air ? 4 : 2));
                Assert.That(world.GetBlock(new BlockPosition(16, 15, 4)), Is.EqualTo(BlockRegistry.Brine));
            }
            queue.Detach();
        }

        [Test]
        public void UnloadedWaterNeighborRestoresItsOuterWallUntilTheColumnReturns()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            world.SetBlock(new BlockPosition(0, 4, 7), BlockRegistry.Freshwater);
            foreach (bool loaded in new[] { false, true, false, true })
            {
                if (loaded)
                {
                    world.LoadFrontierColumn(-1, 0);
                    world.SetBlock(new BlockPosition(-1, 4, 7), BlockRegistry.Brine, false);
                }
                else if (world.HasFrontier) world.UnloadFrontierColumn(-1, 0);
                ChunkMeshBuilder.Build(world, BlockRegistry.Default, new ChunkCoordinate(0, 0, 0), out var mesh);
                Assert.That(mesh.FaceCount, Is.EqualTo(loaded ? 5 : 6));
            }
        }

        [Test]
        public void AWallStandingOnALowerWaterSurfaceRidesItDown()
        {
            // A step in flowing water: a two-deep column beside a one-deep one. The lower surface
            // dips under the wave while the taller column's wall stands on that same plane. If the
            // wall's foot stayed put, the wave would open a see-through slit under it at every
            // step. Both sets of vertices share an x/z edge, and the wave is a pure function of
            // x/z, so masking the foot closes the seam exactly rather than approximately.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 22);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(5, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(5, 3, 4), BlockRegistry.Freshwater, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            // The wall of the tall column that faces the short one is the only quad lying wholly in
            // the x = 5 plane: its foot sits at y = 3, exactly where the short column's top face is.
            // Matching per vertex instead of per quad would also catch the top face's own corners,
            // which share those coordinates.
            int wallQuad = -1;

            for (int quad = 0; quad < fluid.Vertices.Count / 4; quad++)
            {
                bool inThePlane = Enumerable.Range(quad * 4, 4)
                    .All(index => Mathf.Approximately(fluid.Vertices[index].x, 5.0f));

                if (inThePlane)
                    wallQuad = quad;
            }

            Assert.That(wallQuad, Is.GreaterThanOrEqualTo(0),
                "Fixture precondition: the tall column must emit a wall facing the short one.");

            foreach (int index in Enumerable.Range(wallQuad * 4, 4))
            {
                float expected = Mathf.Approximately(fluid.Vertices[index].y, 3.0f) ? 1.0f : 0.0f;

                Assert.That(fluid.FluidVertexData[index].x, Is.EqualTo(expected).Within(0.0001f),
                    Mathf.Approximately(fluid.Vertices[index].y, 3.0f)
                        ? "The wall foot shares a plane with the lower surface and must dip with it, or a slit opens under every step in flowing water."
                        : "Only the foot rides the lower surface; the wall's own top edge belongs to the taller column and must not move.");
            }
        }

        [Test]
        public void AFreestandingWaterWallKeepsItsFootPlanted()
        {
            // The inverse case, and why the rule checks the cell BELOW the neighbour: a two-deep
            // column with open air beside it all the way down has nothing under its wall to track.
            // Dipping that foot would tear the wall away from the cell below it.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 23);
            world.SetBlock(new BlockPosition(5, 2, 4), BlockRegistry.Freshwater, trackChange: false);
            world.SetBlock(new BlockPosition(5, 3, 4), BlockRegistry.Freshwater, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            for (int index = 0; index < fluid.Vertices.Count; index++)
            {
                if (Mathf.Approximately(fluid.Vertices[index].y, 4.0f))
                    continue;

                Assert.That(fluid.FluidVertexData[index].x, Is.EqualTo(0.0f).Within(0.0001f),
                    $"Vertex {index} at y={fluid.Vertices[index].y} was masked, but only the top face at y=4 may move on a freestanding column.");
            }
        }

        [Test]
        public void FluidVertexDataCarriesTheFamilyIndexForEveryFamily()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();

            foreach (FluidFamily family in new[] { FluidFamily.Freshwater, FluidFamily.Brine, FluidFamily.Emberflow })
            {
                var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 16);
                world.SetBlock(new BlockPosition(4, 2, 4), FluidBlocks.SourceOf(family), trackChange: false);

                ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

                Assert.That(fluid.FluidVertexData.Count, Is.EqualTo(fluid.Vertices.Count),
                    $"Every {family} vertex needs its own packed entry or the channel desynchronises from the mesh.");
                Assert.That(fluid.FluidVertexData.All(data => Mathf.Approximately(data.y, (int)family)), Is.True,
                    $"{family} vertices must carry family index {(int)family} so the shader can select its tint and wave.");
            }
        }

        [Test]
        public void FlowingCellsCarryTheirSourceFamily()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 17);
            world.SetBlock(new BlockPosition(4, 2, 4), FluidBlocks.FlowOf(FluidFamily.Brine), trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            Assert.That(fluid.FaceCount, Is.EqualTo(6),
                "Guard against a vacuous pass: a flow cell must actually mesh, or the family assertion below is All() over nothing.");
            Assert.That(fluid.FluidVertexData.All(data => Mathf.Approximately(data.y, (int)FluidFamily.Brine)), Is.True,
                "A flowing cell renders as its family, so a stream must not tint differently from the lake feeding it.");
        }

        [Test]
        public void SolidMeshesCarryNoFluidVertexData()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 18);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Graystone, trackChange: false);

            ChunkMeshData solid = ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out _);

            Assert.That(solid.FluidVertexData, Is.Null,
                "Terrain carries no second UV channel: the water attributes exist only where water does.");
            Assert.That(solid.WaterContact, Is.Null);
        }

        [Test]
        public void FluidVertexColorsStillCarryBakedLightingOnEveryChannel()
        {
            // The reason the surface mask and family live in a UV channel at all: vertex COLOR is
            // already fully spent on lighting, and water needs all three channels as much as stone
            // does -- a torch-lit pool reads through G, a glowing emberflow through B.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 19);
            world.SetBlock(new BlockPosition(4, 2, 4), BlockRegistry.Freshwater, trackChange: false);

            ChunkMeshBuilder.Build(world, registry, new ChunkCoordinate(0, 0, 0), out ChunkMeshData fluid);

            Assert.That(fluid.Colors.Count, Is.EqualTo(fluid.Vertices.Count).And.GreaterThan(0),
                "Fluid vertices keep their baked lighting colour.");
            Assert.That(fluid.Colors.Any(color => color.r > 0.0f), Is.True,
                "Open-sky water must carry real sky exposure in R; a zeroed R would mean the water channel had displaced the lighting bake.");
            Assert.That(fluid.Colors.All(color => Mathf.Approximately(color.a, 1.0f)), Is.True,
                "COLOR.a stays a literal 1: it is the opacity multiplier the moment the material blends, never a flag.");
            Assert.That(fluid.FluidVertexData.Any(data => data.x > 0.0f), Is.True,
                "The packed channel carries the surface data instead, which is the whole reason COLOR is left alone.");
        }

        [Test]
        public void BothFluidMaterialsRenderFromUnderneathWhileTerrainStaysCulled()
        {
            // Every fluid quad winds outward and same-family interior faces are merged away, so
            // with back-face culling the surface simply did not exist when seen from below --
            // swimming under a lake and looking up showed a hole in the world.
            //
            // Both fluid materials must agree. If only the shading material un-culled, the prime
            // would write no depth at the underside and the double-blend that ADR 0007 section 4
            // exists to eliminate would come straight back for anyone looking up through water.
            Texture2D atlasTexture = null;
            Material sourceMaterial = null;
            Material fluidMaterial = null;
            Material primeMaterial = null;
            Material blockMaterial = null;

            try
            {
                sourceMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                fluidMaterial = BlockVisualAtlas.CreateFluidMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);
                primeMaterial = BlockVisualAtlas.CreateFluidDepthPrimeMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);
                blockMaterial = BlockVisualAtlas.CreateMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);

                Assert.That(fluidMaterial.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Off).Within(0.001f),
                    "The water surface has to be visible from below.");
                Assert.That(primeMaterial.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Off).Within(0.001f),
                    "The prime must claim the same pixels the shading pass will blend into, from every direction.");
                Assert.That(blockMaterial.GetFloat("_Cull"), Is.EqualTo((float)CullMode.Back).Within(0.001f),
                    "Opaque terrain never needs its backfaces and must keep paying nothing for them.");
            }
            finally
            {
                Object.DestroyImmediate(blockMaterial);
                Object.DestroyImmediate(primeMaterial);
                Object.DestroyImmediate(fluidMaterial);
                Object.DestroyImmediate(sourceMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidMaterialIsTransparentAndKeepsTheAuthoredAtlas()
        {
            Texture2D atlasTexture = null;
            Material sourceMaterial = null;
            Material fluidMaterial = null;

            try
            {
                sourceMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                fluidMaterial = BlockVisualAtlas.CreateFluidMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);

                Assert.That(fluidMaterial.renderQueue, Is.EqualTo((int)RenderQueue.Transparent),
                    "Water must render in the transparent queue or it blends against the clear colour before the seabed is drawn.");
                Assert.That(fluidMaterial.GetTag("RenderType", searchFallbacks: false), Is.EqualTo("Transparent"),
                    "The clone inherits the authored material's Opaque override tag unless it is explicitly replaced.");
                Assert.That(fluidMaterial.GetFloat("_SrcBlend"), Is.EqualTo((float)BlendMode.SrcAlpha).Within(0.001f));
                Assert.That(fluidMaterial.GetFloat("_DstBlend"), Is.EqualTo((float)BlendMode.OneMinusSrcAlpha).Within(0.001f));
                Assert.That(fluidMaterial.GetFloat("_ZWrite"), Is.EqualTo(0.0f).Within(0.001f),
                    "The depth prime already wrote water's depth; writing it again here would be redundant.");
                Assert.That(fluidMaterial.GetShaderPassEnabled(BlockVisualAtlas.WaterDepthPrimePassName), Is.False,
                    "The shading material must not also run the prime pass, or every water pixel is rasterised twice for nothing.");
                Assert.That(fluidMaterial.IsKeywordEnabled(BlockVisualAtlas.WaterShaderKeyword), Is.True,
                    "Without the keyword the water material renders through the opaque terrain path.");
                Assert.That(BlockVisualAtlas.TryGetBaseTexture(fluidMaterial, out Texture texture), Is.True);
                Assert.That(texture, Is.SameAs(atlasTexture),
                    "Water samples the same authored atlas as terrain; its transparency comes from the tint, not the texture.");
                Vector4 grid = fluidMaterial.GetVector("_FluidAtlasGrid");
                var tile = BlockVisualAtlas.GetTileRect(BlockRegistry.Freshwater);
                Assert.That(grid.x, Is.EqualTo(BlockVisualAtlas.Columns));
                Assert.That(grid.y, Is.EqualTo(BlockVisualAtlas.Rows));
                Assert.That(grid.z / grid.x, Is.EqualTo(tile.width).Within(1e-6f));
                Assert.That(grid.w / grid.y, Is.EqualTo(tile.height).Within(1e-6f));
                Assert.That(fluidMaterial.GetColor("_TintEmberflow").a, Is.EqualTo(1.0f).Within(0.001f),
                    "Emberflow is opaque lava, not translucent water.");
                Assert.That(fluidMaterial.GetColor("_TintFreshwater").a, Is.LessThan(1.0f),
                    "Freshwater must let the seabed through or the whole feature is invisible.");
            }
            finally
            {
                Object.DestroyImmediate(fluidMaterial);
                Object.DestroyImmediate(sourceMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void SolidAtlasMaterialStaysOpaqueWithTheWaterKeywordOff()
        {
            Texture2D atlasTexture = null;
            Material sourceMaterial = null;
            Material blockMaterial = null;

            try
            {
                // The source carries the water state, so the assertions below prove CreateMaterial
                // RE-ASSERTS opaque rather than merely inheriting it: the runtime material is a
                // clone of an authored asset, and whatever surface state that asset happens to
                // carry would otherwise ride along into terrain rendering.
                sourceMaterial = CreateWaterishSourceMaterial(out atlasTexture);
                blockMaterial = BlockVisualAtlas.CreateMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);

                Assert.That(sourceMaterial.IsKeywordEnabled(BlockVisualAtlas.WaterShaderKeyword), Is.True,
                    "Fixture precondition: the source material must start with the water state for this test to mean anything.");

                Assert.That(blockMaterial.renderQueue, Is.EqualTo((int)RenderQueue.Geometry),
                    "Terrain stays in the geometry queue; adding water must not move a single opaque pixel.");
                Assert.That(blockMaterial.GetTag("RenderType", searchFallbacks: false), Is.EqualTo("Opaque"));
                Assert.That(blockMaterial.GetFloat("_SrcBlend"), Is.EqualTo((float)BlendMode.One).Within(0.001f));
                Assert.That(blockMaterial.GetFloat("_DstBlend"), Is.EqualTo((float)BlendMode.Zero).Within(0.001f));
                Assert.That(blockMaterial.GetFloat("_ZWrite"), Is.EqualTo(1.0f).Within(0.001f));
                Assert.That(blockMaterial.IsKeywordEnabled(BlockVisualAtlas.WaterShaderKeyword), Is.False,
                    "Terrain must never compile through the water variant.");
                Assert.That(blockMaterial.GetShaderPassEnabled(BlockVisualAtlas.WaterDepthPrimePassName), Is.False,
                    "Terrain must never run the water depth prime; it would cost an extra pass over every chunk in the world.");
            }
            finally
            {
                Object.DestroyImmediate(blockMaterial);
                Object.DestroyImmediate(sourceMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidDepthPrimeMaterialDrawsDepthOnlyBeforeTheShadingMaterial()
        {
            // The prime is what makes water blending order-independent: it claims each pixel for
            // the nearest water fragment, so a far wall seen through a near surface, or another
            // chunk's surface behind this one, is depth-rejected before it can blend. Without it
            // the number of blended layers depended on voxel submission order, so a patch of water
            // changed density as the player walked around it.
            Texture2D atlasTexture = null;
            Material sourceMaterial = null;
            Material primeMaterial = null;
            Material shadingMaterial = null;

            try
            {
                sourceMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                primeMaterial = BlockVisualAtlas.CreateFluidDepthPrimeMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);
                shadingMaterial = BlockVisualAtlas.CreateFluidMaterial(sourceMaterial, atlasTexture, BlockTextureSetIds.Default);

                Assert.That(primeMaterial.renderQueue, Is.LessThan(shadingMaterial.renderQueue),
                    "Render queue is what orders the prime before every water shading draw in the scene; nothing else guarantees it.");
                Assert.That(primeMaterial.renderQueue, Is.EqualTo(BlockVisualAtlas.FluidDepthPrimeRenderQueue));
                Assert.That(primeMaterial.GetFloat("_ZWrite"), Is.EqualTo(1.0f).Within(0.001f),
                    "The prime exists to write depth; without it the pass is a no-op.");
                Assert.That(primeMaterial.GetShaderPassEnabled(BlockVisualAtlas.WaterDepthPrimePassName), Is.True);
                Assert.That(primeMaterial.GetShaderPassEnabled("UniversalForward"), Is.False,
                    "The prime must not also shade, or water would blend twice and the pass would defeat its own purpose.");
                Assert.That(primeMaterial.IsKeywordEnabled(BlockVisualAtlas.WaterShaderKeyword), Is.True,
                    "The prime must compile the same water variant, or its vertices land at the undisplaced height and the depth it writes is wrong.");
            }
            finally
            {
                Object.DestroyImmediate(shadingMaterial);
                Object.DestroyImmediate(primeMaterial);
                Object.DestroyImmediate(sourceMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidChildRendersWithTheTransparentMaterialAndSolidChunksWithTheOpaqueOne()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 20);
            world.SetBlock(new BlockPosition(1, 0, 1), BlockRegistry.MeadowTurf, trackChange: false);
            world.SetBlock(new BlockPosition(2, 0, 1), BlockRegistry.Freshwater, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, BlockiverseProject.InteractionLayerIndex);

                MeshRenderer fluidRenderer = worldObject.GetComponentsInChildren<MeshRenderer>()
                    .Single(mesh => mesh.gameObject.name == "Fluid");
                MeshRenderer chunkRenderer = fluidRenderer.transform.parent.GetComponent<MeshRenderer>();

                Assert.That(fluidRenderer.sharedMaterials.Length, Is.EqualTo(2),
                    "The fluid mesh is drawn twice, once per material: depth prime then shading.");
                Assert.That(fluidRenderer.sharedMaterials[0].name, Is.EqualTo(BlockVisualAtlas.FluidDepthPrimeMaterialName));
                Assert.That(fluidRenderer.sharedMaterials[1].name, Is.EqualTo(BlockVisualAtlas.FluidMaterialName),
                    "The fluid child must use the transparent clone; sharing the terrain material is what made water opaque.");
                Assert.That(fluidRenderer.sharedMaterials[0].renderQueue,
                    Is.LessThan(fluidRenderer.sharedMaterials[1].renderQueue),
                    "Queue order, not array order, is what actually sequences the two draws.");
                // The bank face beside the water has its own slot. Splitting it out must not draw
                // any terrain twice, and neither slot may blend like water.
                Mesh terrain = chunkRenderer.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(chunkRenderer.sharedMaterials.Length, Is.EqualTo(2));
                Assert.That(terrain.subMeshCount, Is.EqualTo(2));
                Assert.That(terrain.GetTriangles(0).Intersect(terrain.GetTriangles(1)), Is.Empty,
                    "Terrain is drawn once; only water pays for a second pass.");
                Assert.That(chunkRenderer.sharedMaterials.Select(m => m.renderQueue), Is.All.LessThan((int)RenderQueue.Transparent));
                Assert.That(chunkRenderer.sharedMaterial.name, Is.EqualTo(BlockVisualAtlas.BlockMaterialName),
                    "Solid chunks keep the opaque material.");
                Assert.That(fluidRenderer.sharedMaterial, Is.Not.SameAs(chunkRenderer.sharedMaterial),
                    "Distinct shared materials, so terrain batching is unaffected by the water blend state.");
                Assert.That(fluidRenderer.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off),
                    "A translucent sheet casting a solid shadow over the seabed reads as a bug.");

                // The one line that joins the packed CPU channel to the GPU. Everything else about
                // the water look is downstream of it, and nothing else would notice if it vanished.
                Mesh fluidMesh = fluidRenderer.GetComponent<MeshFilter>().sharedMesh;
                Mesh chunkMesh = chunkRenderer.GetComponent<MeshFilter>().sharedMesh;

                Assert.That(fluidMesh.uv2.Length, Is.EqualTo(fluidMesh.vertexCount),
                    "The fluid mesh must carry the packed water channel in UV1, or the shader reads zeros and water never moves.");
                Assert.That(fluidMesh.uv2.Any(packed => packed.x > 0.0f), Is.True,
                    "At least one surface vertex must be masked in the uploaded mesh.");
                // Only the turf's +X face touches the adjacent source. Its UV1 encodes the
                // surface at Y=1 and freshwater, independently of the fluid wave mask.
                var contact = chunkMesh.uv2;
                var normals = chunkMesh.normals;
                Assert.That(contact, Has.Length.EqualTo(chunkMesh.vertexCount));
                Assert.That(contact.Count(uv => uv.y != 0f), Is.EqualTo(4));
                for (int i = 0; i < contact.Length; ++i)
                    Assert.That(contact[i], Is.EqualTo(normals[i].x > .99f ? Vector2.one : Vector2.zero));

                world.SetBlock(new BlockPosition(2, 0, 1), BlockRegistry.Air);
                renderer.RebuildDirty();
                Assert.That(chunkMesh.uv2, Is.Empty, "Dry terrain should omit the water channel.");
            }
            finally
            {
                Object.DestroyImmediate(worldObject);
                Object.DestroyImmediate(blockMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void FluidMeshBoundsAbsorbTheWaveDip()
        {
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), chunkSize: 16, seed: 21);
            world.SetBlock(new BlockPosition(2, 0, 2), BlockRegistry.Graystone, trackChange: false);
            world.SetBlock(new BlockPosition(2, 3, 2), BlockRegistry.Freshwater, trackChange: false);
            var worldObject = new GameObject("Chunk Renderer");
            Texture2D atlasTexture = null;
            Material blockMaterial = null;

            try
            {
                blockMaterial = CreateBlockAtlasMaterial(out atlasTexture);
                VoxelWorldRenderer renderer = worldObject.AddComponent<VoxelWorldRenderer>();
                renderer.Configure(world, registry, blockMaterial, BlockiverseProject.InteractionLayerIndex);

                MeshFilter fluidFilter = worldObject.GetComponentsInChildren<MeshFilter>()
                    .Single(filter => filter.gameObject.name == "Fluid");
                MeshFilter chunkFilter = fluidFilter.transform.parent.GetComponent<MeshFilter>();

                Assert.That(fluidFilter.sharedMesh.bounds.min.y,
                    Is.LessThanOrEqualTo(3.0f - VoxelWorldRenderer.MaxWaveDipMeters + 0.0001f),
                    "Fluid bounds must be padded downward or a wave trough gets frustum-culled and pops at the edge of vision.");
                Assert.That(chunkFilter.sharedMesh.bounds.min.y, Is.EqualTo(0.0f).Within(0.0001f),
                    "Only the fluid mesh is padded; terrain bounds stay exact.");
            }
            finally
            {
                Object.DestroyImmediate(worldObject);
                Object.DestroyImmediate(blockMaterial);
                Object.DestroyImmediate(atlasTexture);
            }
        }

        [Test]
        public void WaveAmplitudesFitInsideTheMeshBoundsPadding()
        {
            // The shader dips a surface vertex by up to 2x its amplitude. If a future look-dev pass
            // raises an amplitude past the padding, troughs leave the mesh bounds and pop -- a
            // device-only artefact that no runtime test would catch.
            string shader = File.ReadAllText(VoxelShaderPath);
            MatchCollection matches = Regex.Matches(shader, @"_Wave\w+\(""[^""]*"",\s*Vector\)\s*=\s*\(\s*([0-9.]+)");

            Assert.That(matches.Count, Is.EqualTo(3),
                "One wave vector per fluid family is expected in the shader properties.");

            foreach (Match match in matches)
            {
                float amplitude = float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);

                Assert.That(amplitude * 2.0f, Is.LessThanOrEqualTo(VoxelWorldRenderer.MaxWaveDipMeters + 0.0001f),
                    $"Wave amplitude {amplitude} dips further than the {VoxelWorldRenderer.MaxWaveDipMeters} m the fluid mesh bounds are padded by.");
            }
        }

        [Test]
        public void VoxelShaderDeclaresWaterAsALocalMultiCompileKeyword()
        {
            // multi_compile, not shader_feature: no material ASSET references this shader (the
            // materials are runtime clones), so shader_feature variants would be stripped from the
            // Android player and water would render opaque on device but correct in the editor.
            string shader = File.ReadAllText(VoxelShaderPath);

            Assert.That(shader, Does.Contain("#pragma multi_compile_local _ _BLOCKIVERSE_WATER"),
                "The water variant must be a multi_compile keyword to survive player-build stripping.");
            Assert.That(shader, Does.Not.Contain("shader_feature_local _ _BLOCKIVERSE_WATER"),
                "shader_feature would strip the water variant out of the Quest build.");
            Assert.That(shader, Does.Contain(BlockVisualAtlas.WaterShaderKeyword),
                "The keyword the material enables and the keyword the shader declares must be the same string.");
        }

        [Test]
        public void VoxelShaderDrivesForwardSurfaceStateFromTheMaterial()
        {
            string shader = File.ReadAllText(VoxelShaderPath);

            Assert.That(shader, Does.Contain("Blend [_SrcBlend] [_DstBlend]"),
                "Blend state must come from the material so one shader serves both opaque terrain and transparent water.");
            Assert.That(shader, Does.Contain("ZWrite [_ZWrite]"));
            Assert.That(shader, Does.Contain("Cull [_Cull]"));
            Assert.That(shader, Does.Contain("\"LightMode\" = \"ShadowCaster\""),
                "The shadow pass survives the water work; terrain still casts shadows.");
        }

        [Test]
        public void UnderwaterFogPaletteCoversEveryFamilyAndEmberflowIsDensest()
        {
            float freshwater = BlockiverseWaterView.FogDensityFor(FluidFamily.Freshwater);
            float brine = BlockiverseWaterView.FogDensityFor(FluidFamily.Brine);
            float emberflow = BlockiverseWaterView.FogDensityFor(FluidFamily.Emberflow);

            Assert.That(freshwater, Is.GreaterThan(0.0f), "Every family needs a positive underwater density.");
            Assert.That(brine, Is.GreaterThan(freshwater), "Brine reads murkier than fresh water.");
            Assert.That(emberflow, Is.GreaterThan(brine),
                "Emberflow must be near-opaque at arm's length: being submerged in lava should not read as a clear view.");

            Assert.That(BlockiverseWaterView.FogColorFor(FluidFamily.Emberflow).r,
                Is.GreaterThan(BlockiverseWaterView.FogColorFor(FluidFamily.Emberflow).b),
                "Emberflow fog is hot, not cold.");
            Assert.That(BlockiverseWaterView.FogColorFor(FluidFamily.Freshwater).b,
                Is.GreaterThan(BlockiverseWaterView.FogColorFor(FluidFamily.Freshwater).r),
                "Freshwater fog is cold, not hot.");
        }

        static void AssertSurfaceMaskMarksExactlyTheTopQuads(ChunkMeshData fluid, float topPlaneY)
        {
            Assert.That(fluid.FluidVertexData, Is.Not.Null, "Fluid meshes must carry the packed water channel.");
            Assert.That(fluid.FluidVertexData.Count, Is.EqualTo(fluid.Vertices.Count),
                "One packed entry per vertex, or the channel desynchronises from the mesh.");

            int maskedQuads = 0;

            for (int quad = 0; quad < fluid.Vertices.Count / 4; quad++)
            {
                int start = quad * 4;
                bool isTopQuad = Enumerable.Range(start, 4)
                    .All(index => Mathf.Approximately(fluid.Vertices[index].y, topPlaneY));
                float expected = isTopQuad ? 1.0f : 0.0f;

                if (isTopQuad)
                    maskedQuads++;

                for (int index = start; index < start + 4; index++)
                {
                    Assert.That(fluid.FluidVertexData[index].x, Is.EqualTo(expected).Within(0.0001f),
                        $"Vertex {index} at y={fluid.Vertices[index].y} carries the wrong surface mask; only emitted +Y faces may move.");
                }
            }

            Assert.That(maskedQuads, Is.EqualTo(1), "Exactly one top face is expected in this fixture.");
        }

        static IEnumerable<Vector2> MaskedQuadData(ChunkMeshData fluid, float topPlaneY)
        {
            for (int index = 0; index < fluid.Vertices.Count; index++)
            {
                if (fluid.FluidVertexData[index].x > 0.0f && Mathf.Approximately(fluid.Vertices[index].y, topPlaneY))
                    yield return fluid.FluidVertexData[index];
            }
        }

        // A source material already wearing the transparent water state, to prove the opaque path
        // actively resets it.
        static Material CreateWaterishSourceMaterial(out Texture2D atlasTexture)
        {
            Material material = CreateBlockAtlasMaterial(out atlasTexture);
            material.shader = Shader.Find(BlockVisualAtlas.VoxelLitShaderName);
            material.SetTexture("_BaseMap", atlasTexture);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword(BlockVisualAtlas.WaterShaderKeyword);
            return material;
        }

        static Material CreateBlockAtlasMaterial(out Texture2D atlasTexture)
        {
            atlasTexture = new Texture2D(
                BlockVisualAtlas.AtlasWidthPixels,
                BlockVisualAtlas.AtlasHeightPixels,
                TextureFormat.RGBA32,
                mipChain: false)
            {
                name = BlockVisualAtlas.AuthoredAtlasName
            };

            Material material = new(Shader.Find("Sprites/Default"));
            material.mainTexture = atlasTexture;
            return material;
        }
    }
}
