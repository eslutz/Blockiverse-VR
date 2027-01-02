using System;
using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Blockiverse.Gameplay
{
    public static class BlockVisualAtlas
    {
        // 16x10 = 160 slots, 107 used: 105 named tiles and two dyed bedding tiles.
        // Mirrors ATLAS_COLUMNS/ATLAS_ROWS in scripts/art/generate-art-assets.py; the two must
        // agree or every UV rect addresses the wrong pixels.
        //
        // COLUMNS IS 16 SO A TILE INDEX IS ITS OWN COORDINATE IN HEX: index = row << 4 | column,
        // so 0x63 is row 6, column 3. That is why the tables below are written as hex -- in
        // decimal the same tile is 99, which reads as nothing and hides a wrong row.
        //
        // GROW BY ROWS, NEVER COLUMNS. Appending rows leaves every existing index and every
        // existing pixel exactly where it was; changing Columns reflows the whole atlas. Width is
        // fixed at 16*48 = 768, so height may reach the importer's 1024 ceiling at 21 rows.
        public const int Columns = 16;
        public const int Rows = 10;
        public const int TilePixels = 32;
        public const int TilePaddingPixels = 8;
        public const int TileStridePixels = TilePixels + TilePaddingPixels * 2;
        public const int AtlasWidthPixels = Columns * TileStridePixels;
        public const int AtlasHeightPixels = Rows * TileStridePixels;
        public const string AuthoredAtlasName = "blockiverse_block_atlas";
        public const string AuthoredAtlasPath = "Assets/Blockiverse/Art/Textures/Blocks/TextureSets/grove/blockiverse_block_atlas.png";
        public const string VoxelLitShaderName = "Blockiverse/Voxel Lit";

        // Local multi_compile keyword on the one voxel shader. There is deliberately no second
        // .shader file: GraphicsSettings' m_AlwaysIncludedShaders lists this shader alone, so a
        // separate water shader reached only through Shader.Find would be stripped from the
        // Android player and water would render magenta on device while looking right in editor.
        public const string GlassShaderKeyword = "_BLOCKIVERSE_GLASS";
        public const string WaterShaderKeyword = "_BLOCKIVERSE_WATER";

        // Same stripping constraint as the water keyword above: it is a third state on the SAME
        // multi_compile_local line, never a separate .shader asset.
        public const string CutoutShaderKeyword = "_BLOCKIVERSE_CUTOUT";
        public const string SkyShaderKeyword = "_BLOCKIVERSE_SKY";
        public const string SubmergedShaderKeyword = "_BLOCKIVERSE_SUBMERGED";
        public const string DistantShaderKeyword = "_BLOCKIVERSE_DISTANT";

        public const string BlockMaterialName = "Blockiverse Authored Block Atlas Material";
        public const string FluidMaterialName = "Blockiverse Authored Fluid Atlas Material";
        public const string FluidDepthPrimeMaterialName = "Blockiverse Authored Fluid Depth Prime Material";
        public const string CutoutMaterialName = "Blockiverse Authored Cutout Atlas Material";
        public const string PlantMaterialName = "Blockiverse Plant Palette Material";
        public const string SkyMaterialName = "Blockiverse Authored Sky Atlas Material";

        // LightMode tag of the water depth-prime pass. Only the prime material runs it; terrain and
        // the water shading material both switch it off, so neither pays for a pass it never wants.
        public const string WaterDepthPrimePassName = "SRPDefaultUnlit";
        const string ForwardPassName = "UniversalForward";

        // One below the transparent queue, which is what orders the prime before every water
        // shading draw in the scene -- including other chunks', so the nearest water surface
        // anywhere claims the pixel. Render queue is the primary sort key, so this ordering does
        // not depend on the pipeline's internal shader-tag order.
        public const int FluidDepthPrimeRenderQueue = (int)RenderQueue.Transparent - 1;

        // URP's AlphaTest band: after all opaque geometry (2000) and before transparent (3000), so
        // opaque depth still rejects hidden foliage before the alpha test costs anything.
        public const int CutoutRenderQueue = (int)RenderQueue.AlphaTest;
        public const int DistantRenderQueue = (int)RenderQueue.Geometry + 40;
        public const int SkyRenderQueue = (int)RenderQueue.Geometry + 50;

        // Half coverage. Deliberately not near 0: a low threshold keeps almost-transparent
        // fringe pixels alive, which on a point-filtered atlas reads as a halo around every blade.
        public const float DefaultAlphaCutoff = 0.5f;

        /// <summary>
        /// Largest integer multiple of the authored grid a composited texture-pack atlas may use.
        /// Declared at 4 even though packs are capped at 64px tiles (scale 2) so that raising the
        /// cap later is a validation change rather than a UV change -- see UvInsetPixels.
        /// </summary>
        public const int MaxAtlasScale = 4;

        // Half a texel, kept strictly inside the tile so filtering cannot sample a neighbour.
        //
        // EXPRESSED AT MaxAtlasScale ON PURPOSE, and this is subtle. Normalized UVs are scale-free,
        // so a fixed 0.5 authored-pixel inset becomes 0.5 * S TARGET texels on an atlas composited
        // at scale S -- at scale 2 the outermost texel of every edge of a pack's 64px tile would
        // never be sampled, silently cropping the author's art. Dividing by MaxAtlasScale makes
        // GetTileRect independent of which atlas is bound, which is in turn what lets a texture
        // swap skip the chunk re-mesh entirely.
        //
        // Safe at scale 1 (1/8 of a texel) because the padding is edge-clamp REPLICATION: the
        // texel immediately outside the tile is a byte-identical copy of the edge texel, so a UV
        // that rounds outward samples the same colour either way.
        const float UvInsetPixels = 0.5f / MaxAtlasScale;

        static readonly Dictionary<int, int> TileIndexByBlockId = new()
        {
            { BlockRegistry.MeadowTurf.Value,         0x00 },
            { BlockRegistry.LooseLoam.Value,          0x01 },
            { BlockRegistry.Graystone.Value,          0x02 },
            { BlockRegistry.BranchwoodLog.Value,      0x03 },
            { BlockRegistry.Leafmoss.Value,           0x04 },
            { BlockRegistry.LumenQuartzCluster.Value, 0x05 },
            { BlockRegistry.EmbercoalSeam.Value,      0x06 },
            { BlockRegistry.RosycopperBloom.Value,    0x07 },
            { BlockRegistry.RustcoreOre.Value,        0x08 },
            { BlockRegistry.BuildTable.Value,         0x09 },
            { BlockRegistry.Glowwick.Value,           0x0A },
            { BlockRegistry.StorageCrate.Value,       0x0B },
            { BlockRegistry.Worldroot.Value,          0x0C },
            { BlockRegistry.Deepmantle.Value,         0x0D },
            { BlockRegistry.DarkSlate.Value,          0x0E },
            { BlockRegistry.WarmGranite.Value,        0x0F },
            { BlockRegistry.WhiteLimestone.Value,     0x10 },
            { BlockRegistry.BlackBasalt.Value,        0x11 },
            { BlockRegistry.DryTurf.Value,            0x12 },
            { BlockRegistry.SnowcapTurf.Value,        0x13 },
            { BlockRegistry.Rootsoil.Value,           0x14 },
            { BlockRegistry.Claybed.Value,            0x15 },
            { BlockRegistry.RiverSilt.Value,          0x16 },
            { BlockRegistry.PaleSand.Value,           0x17 },
            { BlockRegistry.ShingleGravel.Value,      0x18 },
            { BlockRegistry.SnowDust.Value, 0x19 },
            { BlockRegistry.SnowCover.Value, 0x19 },
            { BlockRegistry.SnowDrift.Value, 0x19 },
            { BlockRegistry.Snowpack.Value,           0x19 },
            { BlockRegistry.Frostglass.Value,         0x1A },
            { BlockRegistry.Thornbrush.Value,         0x1B },
            { BlockRegistry.Reedgrass.Value,          0x1C },
            { BlockRegistry.WorkPlank.Value,          0x1D },
            { BlockRegistry.CutstoneBlock.Value,      0x1E },
            { BlockRegistry.WoodenStairs.Value,       0x62 },
            { BlockRegistry.CutstoneStairs.Value,     0x63 },
            { BlockRegistry.FiredBrickBlock.Value,    0x1F },
            { BlockRegistry.ClearpaneGlass.Value,     0x20 },
            { BlockRegistry.SurfacePebbles.Value,     0x21 },
            { BlockRegistry.FlintyShingle.Value,      0x22 },
            { BlockRegistry.PaletinThread.Value,      0x23 },
            { BlockRegistry.SunmetalFleck.Value,      0x24 },
            { BlockRegistry.NiterstonePocket.Value,   0x25 },
            { BlockRegistry.BrightsaltCrust.Value,    0x26 },
            { BlockRegistry.ShellgritBed.Value,       0x27 },
            { BlockRegistry.ResinKnot.Value,          0x28 },
            { BlockRegistry.Berrybush.Value,          0x29 },
            { BlockRegistry.GrainStalk.Value,         0x2A },
            { BlockRegistry.UmbraliteNode.Value,      0x2B },
            { BlockRegistry.StaropalGeode.Value,      0x2C },
            { BlockRegistry.Campfire.Value,           0x2D },
            { BlockRegistry.ClayKiln.Value,           0x2E },
            { BlockRegistry.BellowsForge.Value,       0x2F },
            { BlockRegistry.PrepBoard.Value,          0x30 },
            { BlockRegistry.MendBench.Value,          0x31 },
            { BlockRegistry.LanternPost.Value, 0x68 },
            { BlockRegistry.Fireplace.Value, 0x69 },
            { BlockRegistry.Chimney.Value, 0x6A },
            { BlockRegistry.Lantern.Value, 0x66 },
            { BlockRegistry.EverlightLantern.Value, 0x67 },
            { BlockRegistry.LumenLamp.Value,          0x32 },
            { BlockRegistry.SparkFlare.Value,         0x33 },
            { BlockRegistry.TendedSoil.Value,         0x34 },
            { BlockRegistry.GrainStalk_S1.Value,      0x35 },
            { BlockRegistry.GrainStalk_S2.Value,      0x36 },
            { BlockRegistry.Berrybush_S1.Value,       0x37 },
            { BlockRegistry.Berrybush_S2.Value,       0x38 },
            { BlockRegistry.Reedgrass_S1.Value,       0x39 },
            { BlockRegistry.Sapling.Value,            0x3A },
            { BlockRegistry.Sapling_S1.Value,         0x3B },
            { BlockRegistry.Sapling_S2.Value,         0x3C },
            { BlockRegistry.GrainStalk_S3.Value,      0x3D },
            { BlockRegistry.GrainStalk_S4.Value,      0x3E },
            { BlockRegistry.Berrybush_S3.Value,       0x3F },
            { BlockRegistry.Berrybush_S4.Value,       0x40 },
            { BlockRegistry.Berrybush_S5.Value,       0x41 },
            { BlockRegistry.Reedgrass_S2.Value,       0x42 },
            { BlockRegistry.Reedgrass_S3.Value,       0x43 },
            { BlockRegistry.SmoothBranchwood.Value,   0x44 },
            { BlockRegistry.PondBasket.Value,         0x61 },
            { BlockRegistry.ReedBasket.Value,         0x45 },
            { BlockRegistry.ToolRack.Value,           0x46 },
            { BlockRegistry.PantryJar.Value,          0x47 },
            { BlockRegistry.DeepLocker.Value,         0x48 },
            { BlockRegistry.Freshwater.Value,         0x49 },
            { BlockRegistry.Brine.Value,              0x4A },
            { BlockRegistry.Emberflow.Value,          0x4B },
            { BlockRegistry.Bedroll.Value,            0x4C },
            // Composite fixtures use wood and bedding tiles from the active pack.
            // The catalog square uses the predominant material of each fixture.
            { BlockRegistry.Doorleaf.Value, 0x1D },
            { BlockRegistry.TrapHatch.Value, 0x1D },
            { BlockRegistry.WoodenBed.Value, 0x4C },
            { BlockRegistry.Stool.Value, 0x1D },
            { BlockRegistry.Bench.Value, 0x1D },
            { BlockRegistry.Table.Value, 0x1D },
            { BlockRegistry.Shelf.Value, 0x1D },
            { BlockRegistry.WoodenBedFoot.Value, 0x4C },
            { BlockRegistry.DoorleafUpper.Value, 0x1D },
            { BlockRegistry.DoorleafOpen.Value, 0x1D },
            { BlockRegistry.DoorleafUpperOpen.Value, 0x1D },
            { BlockRegistry.TrapHatchOpen.Value, 0x1D },
            { BlockRegistry.MirrorPane.Value,         0x4D },
            // Vegetation additions. Indices mirror the BLOCKS list in generate-art-assets.py; the
            // two lists are hand-maintained mirrors of each other, so they drift silently.
            { BlockRegistry.DrygrassTuft.Value,       0x4E },
            { BlockRegistry.MeadowTuft.Value,         0x4F },
            { BlockRegistry.WildflowerCluster.Value,  0x50 },
            { BlockRegistry.DuneSage.Value,           0x51 },
            { BlockRegistry.SaltReed.Value,           0x52 },
            { BlockRegistry.FrostFern.Value,          0x53 },
            { BlockRegistry.WindrootShrub.Value,      0x54 },
            { BlockRegistry.HangingReed.Value,        0x55 },
            { BlockRegistry.MossCarpet.Value,         0x56 },
            { BlockRegistry.SnowLichen.Value,         0x57 },
            { BlockRegistry.FallenLeaves.Value,       0x58 },
            { BlockRegistry.CharredLog.Value,         0x59 },
            { BlockRegistry.SnowBlock.Value,          0x5A },
            // Flowing cells render with their family's source tile.
            { BlockRegistry.FreshwaterFlow.Value,     0x49 },
            { BlockRegistry.BrineFlow.Value,          0x4A },
            { BlockRegistry.EmberflowFlow.Value,      0x4B },
        };

        // Per-face tile overrides (vegetation ruleset §4a.5). Without these a turf block samples
        // the same tile on all six faces and reads as uniformly green from every angle, which is a
        // primary reason the world looks flat and over-clean — the classic voxel look is a grass
        // top over dirt sides.
        //
        // Only the two axes that differ are stored. `Side` replaces the four vertical faces;
        // `Bottom` replaces the downward face. A block absent from this map, or a face with no
        // override, falls back to the block's single tile, so every other block is unaffected.
        readonly struct BlockFaceTiles
        {
            public BlockFaceTiles(int side, int bottom)
            {
                Side = side;
                Bottom = bottom;
            }

            public readonly int Side;
            public readonly int Bottom;
        }

        // Indices mirror the BLOCKS list in generate-art-assets.py, same hand-maintained pairing as
        // TileIndexByBlockId above.
        static readonly Dictionary<int, BlockFaceTiles> FaceTilesByBlockId = new()
        {
            // Turf: grass on top (the block's own tile), dirt-with-fringe on the sides, plain loam
            // underneath — reusing loose_loam's tile rather than authoring a fourth.
            { BlockRegistry.Chimney.Value,      new BlockFaceTiles(side: 0x1F, bottom: 0x6A) },
            { BlockRegistry.MeadowTurf.Value,   new BlockFaceTiles(side: 0x5B, bottom: 0x01) },
            { BlockRegistry.DryTurf.Value,      new BlockFaceTiles(side: 0x5C, bottom: 0x01) },
            { BlockRegistry.SnowcapTurf.Value,  new BlockFaceTiles(side: 0x5D, bottom: 0x01) },
            { BlockRegistry.Rootsoil.Value,     new BlockFaceTiles(side: 0x5E, bottom: 0x01) },

            // Logs: bark around the sides, end grain on both cut ends. Bottom and top share it.
            { BlockRegistry.BranchwoodLog.Value,    new BlockFaceTiles(side: -1, bottom: 0x5F) },
            { BlockRegistry.SmoothBranchwood.Value, new BlockFaceTiles(side: -1, bottom: 0x60) },
        };

        // Face-aware overload. `faceIndex` is a ChunkMeshBuilder face index; -1 means "no
        // particular face", which is what cross quads and decals pass.
        // A zero-area UV rect over a near-white fully-opaque texel, carried by sky geometry (the
        // cloud deck and the horizon skirt) so their meshes have valid UVs.
        //
        // NO LONGER LOAD-BEARING, and the reason is worth keeping. The deck used to be tinted by
        // this texel, on the assumption that one measured pixel is white in the atlas. Measured
        // across all four generated texture sets at texel (302, 345), when the atlas was 576x480:
        //
        //   enhanced (248,255,255)  ai (248,255,255)  ai_simplified (248,255,255)
        //   original (194,204,209)  <-- 20% dark and blue
        //
        // So selecting the `original` texture set tinted the entire sky, and would have put a
        // visible line all the way round the horizon skirt, whose rim has to land on EXACTLY the
        // aerial colour to disappear. The sky shader variant now samples no texture at all, which
        // makes the atlas irrelevant to the sky rather than making this one texel a shared
        // dependency of four independently generated art sets. Pinned by
        // BlockiverseHorizonSkirtEditModeTests.TheSkyVariantNeverSamplesTheAtlas.
        //
        // The grid is now 16x10, so BOTH the pixel and the UV this resolves to have moved: the
        // texel that used to sit at (302, 345) of a 12-column atlas belongs to a different tile
        // entirely at 16 columns. Harmless only because nothing samples it. If the sky ever
        // samples the atlas again, re-measure -- do not trust the four values above.
        public static readonly Rect WhiteTexelUv = new(
            (302.0f + 0.5f) / AtlasWidthPixels,
            1.0f - ((345.0f + 0.5f) / AtlasHeightPixels),
            0.0f,
            0.0f);

        // Geometry uses the same tile coordinates for every texture set. Resolve the
        // side and two cap variants once before any mesh worker reads the table.
        static readonly Rect[] faceRects = BuildFaceRects();

        static Rect[] BuildFaceRects()
        {
            int highest = 0;
            foreach (int id in TileIndexByBlockId.Keys) highest = Math.Max(highest, id);
            var rects = new Rect[(highest + 1) * 3];
            foreach (int id in TileIndexByBlockId.Keys)
            {
                var block = new BlockId(id);
                rects[id * 3] = BuildTileRect(ResolveTileIndex(block, 0));
                rects[id * 3 + 1] = BuildTileRect(ResolveTileIndex(block, ChunkMeshBuilder.TopFaceIndex));
                rects[id * 3 + 2] = BuildTileRect(ResolveTileIndex(block, ChunkMeshBuilder.BottomFaceIndex));
            }
            return rects;
        }

        public static Rect GetTileRect(BlockId blockId, int faceIndex)
        {
            if (faceIndex >= 0 && (uint)blockId.Value < faceRects.Length / 3)
            {
                int offset = faceIndex == ChunkMeshBuilder.TopFaceIndex ? 1 :
                    faceIndex == ChunkMeshBuilder.BottomFaceIndex ? 2 : 0;
                Rect rect = faceRects[blockId.Value * 3 + offset];
                if (rect.width > 0) return rect;
            }
            return GetTileRect(blockId);
        }

        static int ResolveTileIndex(BlockId blockId, int faceIndex)
        {
            int tileIndex = GetTileIndex(blockId);

            if (faceIndex < 0 || !FaceTilesByBlockId.TryGetValue(blockId.Value, out BlockFaceTiles faces))
                return tileIndex;

            // Logs want end grain on BOTH caps, so top uses the bottom override too. Turf leaves
            // Side at -1 for neither cap, so its top keeps the block's own grass tile.
            bool isTop = faceIndex == ChunkMeshBuilder.TopFaceIndex;
            bool isBottom = faceIndex == ChunkMeshBuilder.BottomFaceIndex;

            if (isBottom || (isTop && faces.Side < 0))
                return faces.Bottom >= 0 ? faces.Bottom : tileIndex;

            if (isTop)
                return tileIndex;

            return faces.Side >= 0 ? faces.Side : tileIndex;
        }

        public static Rect GetTileRect(BlockId blockId)
        {
            return BuildTileRect(GetTileIndex(blockId));
        }

        // Two dyed variants share the selected pack's original bedding weave.
        internal const int BeddingTile = 0x4C, FirstDyedTile = 0x64;
        public static Rect BedFabric(int seed, BlockPosition cell, BlockId half, int state = BlockState.Default)
        {
            var p = Furniture.Anchor(cell, half, state);
            int style = (int)(DeterministicHash.Hash(seed, p.X, p.Y, p.Z, 0x426564) % 3);
            return BuildTileRect(style == 0 ? BeddingTile : FirstDyedTile + style - 1);
        }

        static Rect BuildTileRect(int tileIndex)
        {
            int column = tileIndex % Columns;
            int row = tileIndex / Columns;
            float minX = column * TileStridePixels + TilePaddingPixels + UvInsetPixels;
            float maxX = column * TileStridePixels + TilePaddingPixels + TilePixels - UvInsetPixels;
            float minY = row * TileStridePixels + TilePaddingPixels + UvInsetPixels;
            float maxY = row * TileStridePixels + TilePaddingPixels + TilePixels - UvInsetPixels;

            return new Rect(
                minX / AtlasWidthPixels,
                1.0f - maxY / AtlasHeightPixels,
                (maxX - minX) / AtlasWidthPixels,
                (maxY - minY) / AtlasHeightPixels);
        }

        // The same surface seen through water. Only faces that touch water use it. Opaque wet faces
        // draw straight after every dry face of their kind. Sharing one queue sorts the two shader
        // variants together by distance, and switching between them for each chunk cost 1.8 to 7 ms
        // of GPU time on Quest 3. Transparent glass keeps its queue and its distance sorting.
        public static Material CreateSubmergedMaterial(Material dry)
        {
            var material = new Material(dry) { name = dry.name + " Submerged" };
            material.EnableKeyword(SubmergedShaderKeyword);
            if (dry.renderQueue < (int)RenderQueue.GeometryLast)
                material.renderQueue = dry.renderQueue + 1;
            return material;
        }

        // The solid far look of terrain or water, for DistantChunkMesh. It draws after everything
        // nearer that is solid, so most of what hills hide is never shaded.
        public static Material CreateDistantMaterial(Material near)
        {
            var material = new Material(near) { name = near.name + " Distant" };
            ApplySurfaceState(material, "Opaque", DistantRenderQueue, BlendMode.One, BlendMode.Zero, 1, CullMode.Back);
            material.EnableKeyword(DistantShaderKeyword);
            Rect tile = GetTileRect(BlockRegistry.Freshwater);
            material.SetVector("_FluidAtlasGrid", new Vector4(Columns, Rows, tile.width * Columns, tile.height * Rows));
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            return material;
        }

        public static Material CreateGlassMaterial(Material sourceMaterial, Texture2D selectedAtlas, string textureSetId)
        {
            Material material = CreateMaterial(sourceMaterial, selectedAtlas, textureSetId);
            material.name = "Blockiverse Clearpane";
            ApplySurfaceState(material, "Transparent", (int)RenderQueue.Transparent + 1,
                BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 0, CullMode.Back);
            material.DisableKeyword(CutoutShaderKeyword);
            material.EnableKeyword(GlassShaderKeyword);
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);
            return material;
        }

        public static Material CreateMaterial(Material sourceMaterial)
        {
            return CreateMaterial(sourceMaterial, selectedAtlas: null, textureSetId: BlockTextureSetIds.Default);
        }

        public static Material CreateMaterial(Material sourceMaterial, Texture2D selectedAtlas, string textureSetId)
        {
            Material material = CreateBaseMaterial(sourceMaterial);

            if (selectedAtlas != null)
                SetBaseTexture(material, selectedAtlas);

            if (!TryGetBaseTexture(material, out Texture texture))
            {
                string message =
                    $"Authored block atlas is missing from the source material. Assign {AtlasPathForTextureSet(textureSetId)} to the block material.";
                BlockiverseLog.Warning(BlockiverseLogCategory.Assets, message);
                throw new InvalidOperationException(message);
            }

            if (!IsAuthoredAtlasTexture(texture))
            {
                string message =
                    $"Block material texture '{texture.name}' is not the expected authored atlas. Assign {AtlasPathForTextureSet(textureSetId)} ({AtlasWidthPixels}x{AtlasHeightPixels}).";
                BlockiverseLog.Warning(BlockiverseLogCategory.Assets, message);
                throw new InvalidOperationException(message);
            }

            SetBaseColor(material, Color.white);

            // Re-asserted, not inherited: the material is cloned from the authored URP Lit source
            // asset, so whatever surface state that asset happens to carry would otherwise ride
            // along into terrain rendering.
            ApplySurfaceState(
                material,
                renderType: "Opaque",
                queue: (int)RenderQueue.Geometry,
                srcBlend: BlendMode.One,
                dstBlend: BlendMode.Zero,
                zWrite: 1.0f);
            material.DisableKeyword(WaterShaderKeyword);
            material.DisableKeyword(GlassShaderKeyword);
            material.SetShaderPassEnabled(WaterDepthPrimePassName, false);
            material.SetShaderPassEnabled(ForwardPassName, true);

            material.name = BlockMaterialName;
            return material;
        }

        // The water material is a runtime clone of the same authored atlas material, built on the
        // path CreativeWorldManager.ConfigureWorldRuntime already drives, so texture-set switching
        // and world reload need no extra wiring and no new .mat asset ships.
        public static Material CreateFluidMaterial(Material sourceMaterial, Texture2D selectedAtlas, string textureSetId)
        {
            Material material = CreateMaterial(sourceMaterial, selectedAtlas, textureSetId);

            // ZWrite is OFF here because CreateFluidDepthPrimeMaterial already wrote the depth:
            // the nearest water fragment claims each pixel and every farther one is rejected before
            // it can blend, so exactly one layer of tint lands from every angle. Writing depth here
            // as well would be redundant, and it was never enough on its own -- ZWrite decides
            // which fragments survive, not how many blend.
            ApplySurfaceState(
                material,
                renderType: "Transparent",
                queue: (int)RenderQueue.Transparent,
                srcBlend: BlendMode.SrcAlpha,
                dstBlend: BlendMode.OneMinusSrcAlpha,
                zWrite: 0.0f,
                // Every fluid quad winds outward and same-family faces are merged away, so from
                // underneath a lake the surface was back-facing and culled -- you looked up at a
                // hole in the world. Cull Off costs nothing here: only one side of a quad ever
                // faces the camera, so it still rasterises once per pixel.
                cull: CullMode.Off);
            material.EnableKeyword(WaterShaderKeyword);
            material.SetShaderPassEnabled(WaterDepthPrimePassName, false);
            material.SetShaderPassEnabled(ForwardPassName, true);

            // The fluid shader mirrors the animated coordinates inside the
            // exact inset tile for both bundled and imported atlas scales.
            if (material.HasProperty("_FluidAtlasGrid"))
            {
                Rect tile = GetTileRect(BlockRegistry.Freshwater);
                material.SetVector("_FluidAtlasGrid", new Vector4(Columns, Rows,
                    tile.width * Columns, tile.height * Rows));
            }
            material.name = FluidMaterialName;
            return material;
        }

        // Alpha-cutout foliage: leaf canopies and cross-quad plants. Another runtime clone of the
        // authored atlas material, so no new .mat asset ships and texture-set switching keeps
        // working unchanged.
        public static Material CreateCutoutMaterial(Material sourceMaterial, Texture2D selectedAtlas, string textureSetId)
        {
            Material material = CreateMaterial(sourceMaterial, selectedAtlas, textureSetId);

            // Opaque blending with ZWrite on — this is alpha TEST, not alpha blend. The queue sits
            // in URP's AlphaTest band, after all opaque geometry, so the opaque depth buffer can
            // still reject hidden foliage before it is shaded. That ordering matters more here
            // than usual: clip() disables early-Z for the draw on a tile GPU, so anything not
            // rejected by prior depth gets fully shaded.
            ApplySurfaceState(
                material,
                renderType: "TransparentCutout",
                queue: CutoutRenderQueue,
                srcBlend: BlendMode.One,
                dstBlend: BlendMode.Zero,
                zWrite: 1.0f,
                // Two-sided for two reasons: a cross quad is viewed from both sides by definition,
                // and on a cutout cube the gaps expose the inside of the far shell, which is what
                // gives a canopy depth without adding a single triangle.
                cull: CullMode.Off);
            material.EnableKeyword(CutoutShaderKeyword);
            material.DisableKeyword(WaterShaderKeyword);
            material.DisableKeyword(GlassShaderKeyword);
            material.SetShaderPassEnabled(WaterDepthPrimePassName, false);
            material.SetShaderPassEnabled(ForwardPassName, true);
            SetFloatIfPresent(material, "_Cutoff", DefaultAlphaCutoff);

            material.name = CutoutMaterialName;
            return material;
        }

        // Plant models. They are real geometry, so nothing is cut out and the tile GPU keeps its early
        // depth test. Their colours come from the plant palette, which no texture set replaces.
        public static Material CreatePlantMaterial(
            Material sourceMaterial, Texture2D selectedAtlas = null, string textureSetId = BlockTextureSetIds.Default)
        {
            Material material = CreateMaterial(sourceMaterial, selectedAtlas, textureSetId);
            // A leaf is one sheet of triangles and shows both of its sides.
            ApplySurfaceState(material, "Opaque", (int)RenderQueue.Geometry, BlendMode.One, BlendMode.Zero, 1.0f, CullMode.Off);
            material.DisableKeyword(CutoutShaderKeyword);
            SetBaseTexture(material, PlantModels.Palette);
            material.name = PlantMaterialName;
            return material;
        }

        // Sky geometry: the cloud deck overhead and the horizon skirt at sea level. A third
        // runtime clone of the same authored atlas material, for the same reasons as the other two
        // — no new .mat asset, no Shader.Find, and texture-set switching keeps working.
        //
        // What makes it its own material rather than the block one with a different mesh is the
        // keyword. Both surfaces have to be able to take an EXACT colour, because both exist to
        // stop being distinguishable from the sky at their outer edge, and the lit path cannot
        // deliver one: vertex colour there is baked light data, and self emission is a scalar, so
        // a pale blue vertex colour renders as a dimmer white rather than as pale blue.
        public static Material CreateSkyMaterial(Material sourceMaterial, Texture2D selectedAtlas, string textureSetId)
        {
            Material material = CreateMaterial(sourceMaterial, selectedAtlas, textureSetId);

            // Plain opaque geometry, but drawn AFTER terrain.
            //
            // The skirt is a large and frequently occluded surface — standing on the island looking
            // out, the terrain in front hides most of it — and at terrain's own queue the opaque
            // front-to-back sort decides the order from bounds, which for the skirt is centred on
            // the world rather than on the player. One queue later lets terrain depth reject those
            // pixels before they are shaded, which on a tile GPU is the difference that matters.
            // The deck neither gains nor loses (nothing occludes the sky) and shares the material.
            //
            // Still inside the documented ordering: terrain 2000 < sky 2050 < cutout 2450 < water.
            ApplySurfaceState(
                material,
                renderType: "Opaque",
                queue: SkyRenderQueue,
                srcBlend: BlendMode.One,
                dstBlend: BlendMode.Zero,
                zWrite: 1.0f,
                // The deck's cells are closed boxes and the skirt is a single-sided plane meant to
                // be seen from above, so back-face culling is free on both.
                cull: CullMode.Back);
            material.EnableKeyword(SkyShaderKeyword);
            material.DisableKeyword(WaterShaderKeyword);
            material.DisableKeyword(GlassShaderKeyword);
            material.DisableKeyword(CutoutShaderKeyword);
            material.SetShaderPassEnabled(WaterDepthPrimePassName, false);
            material.SetShaderPassEnabled(ForwardPassName, true);

            material.name = SkyMaterialName;
            return material;
        }

        // The depth half of the water pair. Rendered from the same fluid mesh through a second
        // entry in the renderer's shared materials, one queue earlier, writing depth and no colour.
        // It carries the water keyword and the same authored atlas so its vertex program is the
        // same variant as the shading pass's, which is what keeps the two depths in agreement.
        public static Material CreateFluidDepthPrimeMaterial(Material sourceMaterial, Texture2D selectedAtlas, string textureSetId)
        {
            Material material = CreateMaterial(sourceMaterial, selectedAtlas, textureSetId);

            ApplySurfaceState(
                material,
                renderType: "Transparent",
                queue: FluidDepthPrimeRenderQueue,
                srcBlend: BlendMode.One,
                dstBlend: BlendMode.Zero,
                zWrite: 1.0f,
                // MUST match the shading material. If only that one un-culled, the prime would
                // write no depth at the underside and the double-blend ADR 0007 section 4 exists
                // to eliminate would come straight back for anyone looking up through water.
                cull: CullMode.Off);
            material.EnableKeyword(WaterShaderKeyword);
            material.SetShaderPassEnabled(WaterDepthPrimePassName, true);
            material.SetShaderPassEnabled(ForwardPassName, false);

            material.name = FluidDepthPrimeMaterialName;
            return material;
        }

        // cull is a parameter rather than a constant because terrain and water want different
        // answers: opaque terrain never needs its backfaces and pays for culling them, while a
        // water surface has to be visible from BELOW -- swimming under a lake and looking up at a
        // hole in the world was the whole reason this became a parameter.
        static void ApplySurfaceState(
            Material material,
            string renderType,
            int queue,
            BlendMode srcBlend,
            BlendMode dstBlend,
            float zWrite,
            CullMode cull = CullMode.Back)
        {
            material.SetOverrideTag("RenderType", renderType);
            material.renderQueue = queue;
            SetFloatIfPresent(material, "_SrcBlend", (float)srcBlend);
            SetFloatIfPresent(material, "_DstBlend", (float)dstBlend);
            SetFloatIfPresent(material, "_ZWrite", zWrite);
            SetFloatIfPresent(material, "_Cull", (float)cull);
        }

        public static void ConfigureTransparentUnlit(Material material, int priority)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent + priority;
            SetFloatIfPresent(material, "_QueueOffset", priority);

            SetFloatIfPresent(material, "_Surface", 1.0f);
            SetFloatIfPresent(material, "_Blend", 0.0f);
            SetFloatIfPresent(material, "_AlphaClip", 0.0f);
            SetFloatIfPresent(material, "_SrcBlend", (float)BlendMode.SrcAlpha);
            SetFloatIfPresent(material, "_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            SetFloatIfPresent(material, "_SrcBlendAlpha", (float)BlendMode.One);
            SetFloatIfPresent(material, "_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            SetFloatIfPresent(material, "_ZWrite", 0.0f);

            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        }

        // The fallback shaders CreateBaseMaterial can land on (URP Lit, Standard, Sprites/Default)
        // do not all declare these, and SetFloat on a missing property is a silent no-op that
        // would leave the state question unanswered.
        static void SetFloatIfPresent(Material material, string propertyName, float value)
        {
            if (material != null && material.HasProperty(propertyName))
                material.SetFloat(propertyName, value);
        }

        public static string AtlasPathForTextureSet(string textureSetId) =>
            $"Assets/Blockiverse/Art/Textures/Blocks/TextureSets/{BlockTextureSetIds.Normalize(textureSetId)}/blockiverse_block_atlas.png";

        /// <summary>
        /// The atlas slot a block draws from, ignoring per-face overrides. Public because the
        /// texture-pack compositor and the tile-name drift tests both need to compare this table
        /// against the other two copies of the same mapping.
        /// </summary>
        public static int GetTileIndex(BlockId blockId)
        {
            if (TileIndexByBlockId.TryGetValue(blockId.Value, out int tileIndex))
                return tileIndex;

            throw new ArgumentException($"No visual atlas tile is registered for block ID {blockId}.", nameof(blockId));
        }

        public static bool HasAuthoredTile(BlockId blockId)
        {
            return TileIndexByBlockId.ContainsKey(blockId.Value);
        }

        public static void ValidateRenderableBlockCoverage(BlockRegistry registry)
        {
            if (registry == null)
                throw new ArgumentNullException(nameof(registry));

            var missingTiles = new List<string>();
            foreach (BlockDefinition block in registry.All)
            {
                if (block.IsRenderable && !HasAuthoredTile(block.Id))
                    missingTiles.Add($"{block.Name} ({block.Id})");
            }

            if (missingTiles.Count > 0)
            {
                string message =
                    $"Renderable blocks are missing visual atlas tile mappings: {string.Join(", ", missingTiles)}.";
                BlockiverseLog.Warning(BlockiverseLogCategory.Assets, message);
                throw new InvalidOperationException(message);
            }
        }

        public static bool TryGetBaseTexture(Material material, out Texture texture)
        {
            texture = null;

            if (material == null)
                return false;

            if (material.HasProperty("_BaseMap"))
            {
                texture = material.GetTexture("_BaseMap");

                if (texture != null)
                    return true;
            }

            if (material.HasProperty("_MainTex"))
            {
                texture = material.GetTexture("_MainTex");
                return texture != null;
            }

            return false;
        }

        /// <summary>
        /// Whether a texture is an atlas this shader can address: the authored grid, or an integer
        /// aspect-preserving multiple of it (a composited texture-pack atlas).
        ///
        /// Admitting multiples is what lets a 64px pack bind at all, while still catching the case
        /// this check exists for -- somebody assigning an unrelated texture to the block material.
        /// </summary>
        public static bool IsAuthoredAtlasTexture(Texture texture)
        {
            if (texture is not Texture2D texture2D || texture2D.name != AuthoredAtlasName)
                return false;

            if (texture2D.width % AtlasWidthPixels != 0 || texture2D.height % AtlasHeightPixels != 0)
                return false;

            int scaleX = texture2D.width / AtlasWidthPixels;
            int scaleY = texture2D.height / AtlasHeightPixels;

            return scaleX == scaleY && scaleX >= 1 && scaleX <= MaxAtlasScale;
        }

        /// <summary>
        /// Swaps the atlas on an already-built material.
        ///
        /// This is what makes changing textures mid-session cheap. Nothing in a chunk mesh depends
        /// on which atlas is bound -- UVs come from GetTileRect, whose inputs are only the block
        /// and the face -- so rebinding the texture repaints every chunk with no re-mesh, whereas
        /// the only pre-existing path (VoxelWorldRenderer.Configure) destroys and rebuilds every
        /// chunk GameObject in the world.
        /// </summary>
        public static bool TryRebindAtlas(Material material, Texture2D atlas)
        {
            if (material == null || atlas == null || !IsAuthoredAtlasTexture(atlas))
                return false;

            SetBaseTexture(material, atlas);
            return true;
        }

        static Material CreateBaseMaterial(Material sourceMaterial)
        {
            sourceMaterial = ResolveSourceMaterial(sourceMaterial);
            Shader voxelShader = Shader.Find(VoxelLitShaderName);
            Shader shader = voxelShader != null
                ? voxelShader
                : sourceMaterial != null
                ? sourceMaterial.shader
                : Shader.Find("Universal Render Pipeline/Lit") ??
                  Shader.Find("Standard") ??
                  Shader.Find("Sprites/Default");

            TryGetBaseTexture(sourceMaterial, out Texture sourceTexture);
            Material material = sourceMaterial != null ? new Material(sourceMaterial) : new Material(shader);

            if (voxelShader != null)
                material.shader = voxelShader;

            if (sourceTexture != null)
                SetBaseTexture(material, sourceTexture);

            return material;
        }

        static void SetBaseTexture(Material material, Texture texture)
        {
            if (material.HasProperty("_BaseMap"))
                material.SetTexture("_BaseMap", texture);
            if (material.HasProperty("_MainTex"))
                material.SetTexture("_MainTex", texture);
        }

        static Material ResolveSourceMaterial(Material sourceMaterial)
        {
            if (sourceMaterial != null)
                return sourceMaterial;

#if UNITY_EDITOR
            return AssetDatabase.LoadAssetAtPath<Material>(BlockiverseProject.ChunkAtlasMaterialPath);
#else
            return null;
#endif
        }

        static void SetBaseColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            else if (material.HasProperty("_Color"))
                material.SetColor("_Color", color);
        }
    }
}
