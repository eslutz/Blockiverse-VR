using System;
using Blockiverse.Core;
using Blockiverse.MetaAvatars;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // The presentation half of the world root: chunk rendering, scene lighting, emitter lights, the
    // mirror-pane avatar surface, the void safety floor, and the interaction/placement rig.
    // CreativeWorldManager owns the simulation and drives this through IWorldPresentation, so the
    // simulation never names a type that depends on XRI, TextMeshPro, uGUI, or Meta Avatars.
    //
    // Lives on the same GameObject as CreativeWorldManager. Absent by construction on a dedicated
    // server, where this whole assembly is excluded from the build (ADR 0007) — the mirror (issue
    // #340) is presentation-only for the same reason the void floor and glowwick lights are: none
    // of them mean anything with no renderer or local player.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-8900)]
    public sealed class BlockiverseWorldPresentation : MonoBehaviour, IWorldPresentation
    {
        [SerializeField] Material chunkMaterial;
        [SerializeField] string[] blockTextureSetIds;
        [SerializeField] Texture2D[] blockTextureSetAtlases;
        [SerializeField] int interactionLayer = -1;
        [SerializeField] CreativeInteractionController interactionController;
        [SerializeField] CreativeHotbar hotbar;
        [SerializeField] BlockiverseLightingCycleController sceneLighting;
        [SerializeField] Camera localViewer;
        [SerializeField] PlacementPreview placementPreview;
        [SerializeField] BlockiverseVoidSafetyFloor voidSafetyFloor;

        VoxelWorldRenderer worldRenderer;
        GlowwickLightManager glowwickLightManager;
        BlockiverseMirrorSurfaceManager mirrorSurfaceManager;
        VoxelWorld world;
        BlockRegistry registry;
        WorldGenerationSettings settings;
        MultiplayerChunkAuthoritySync authoritySync;

        public WorldTimeClock LightingClock { get; private set; }
        public VoxelWorldRenderer Renderer => worldRenderer;
        public TerrainWorkBudget TerrainBudget => worldRenderer != null ? worldRenderer.TerrainBudget : null;
        public GlowwickLightManager Lights => glowwickLightManager;
        public bool HasActiveMirror => mirrorSurfaceManager != null && mirrorSurfaceManager.HasActiveMirror;
        public bool SpawnRegionReady => worldRenderer != null && worldRenderer.SpawnRegionReady;
        public bool InitialViewReady => worldRenderer != null && worldRenderer.InitialViewReady;

        // A spectator, preview or second scene may also have a MainCamera.
        // A disabled player view must remain bound until it comes back.
        public static Camera ResolveLocalViewer(CreativeWorldManager manager)
        {
            if (manager != null && manager.Presentation is BlockiverseWorldPresentation presentation &&
                presentation.localViewer != null)
                return presentation.localViewer;
            return Camera.main;
        }

        public void Configure(
            Material material,
            int layer,
            CreativeInteractionController controller = null,
            CreativeHotbar creativeHotbar = null,
            PlacementPreview preview = null)
        {
            chunkMaterial = material;
            interactionLayer = layer;
            interactionController = controller;
            hotbar = creativeHotbar;
            placementPreview = preview;
        }

        // Attaches (or reuses) the presentation on a world root and configures it in one step.
        // The presentation must live on the same GameObject as the manager, which finds it by
        // interface; this keeps that requirement in one place for the bootstrapper and for tests
        // that build a world root by hand. Idempotent, so repeated setup calls are safe.
        public static BlockiverseWorldPresentation Attach(
            CreativeWorldManager manager,
            Material material,
            int layer,
            CreativeInteractionController controller = null,
            CreativeHotbar creativeHotbar = null,
            PlacementPreview preview = null)
        {
            if (manager == null)
                throw new ArgumentNullException(nameof(manager));

            BlockiverseWorldPresentation presentation = manager.GetComponent<BlockiverseWorldPresentation>();
            if (presentation == null)
                presentation = manager.gameObject.AddComponent<BlockiverseWorldPresentation>();

            presentation.Configure(material, layer, controller, creativeHotbar, preview);
            return presentation;
        }

        public void ConfigureBlockTextureAtlases(string[] textureSetIds, Texture2D[] atlasTextures)
        {
            blockTextureSetIds = textureSetIds ?? Array.Empty<string>();
            blockTextureSetAtlases = atlasTextures ?? Array.Empty<Texture2D>();
        }

        public void ConfigureForWorld(
            VoxelWorld voxelWorld,
            BlockRegistry blockRegistry,
            VoxelSkyLightMap skyLight,
            WorldGenerationSettings generationSettings,
            string textureSetId,
            MultiplayerChunkAuthoritySync sync,
            bool deferInitialRebuild)
        {
            world = voxelWorld ?? throw new ArgumentNullException(nameof(voxelWorld));
            registry = blockRegistry ?? throw new ArgumentNullException(nameof(blockRegistry));
            settings = generationSettings;
            authoritySync = sync;

            sceneLighting = BlockiverseLightingRuntime.EnsureSceneLighting(GetComponent<CreativeWorldManager>(), sceneLighting);
            LightingClock = sceneLighting.Clock;

            if (worldRenderer == null)
                worldRenderer = GetComponent<VoxelWorldRenderer>();
            if (worldRenderer == null)
                worldRenderer = gameObject.AddComponent<VoxelWorldRenderer>();

            var manager = GetComponent<CreativeWorldManager>();
            var sharedEmitters = manager != null && manager.World == world ? manager.Emitters : null;
            worldRenderer.Configure(
                world,
                registry,
                chunkMaterial,
                interactionLayer,
                ResolveAtlasForToken(textureSetId),
                textureSetId,
                deferInitialRebuild,
                skyLight,
                sharedEmitters,
                localViewer != null ? localViewer.transform : null,
                manager != null && manager.World == world && manager.StreamFrontier
                    ? manager.Frontier?.ViewChunks ?? 0 : 0);

            ConfigureGlowwickLights(sharedEmitters);
            if (Application.isPlaying)
            {
                var people = GetComponent<NpcWorldPresenter>();
                if (people == null) people = gameObject.AddComponent<NpcWorldPresenter>();
                people.Bind(manager);
            }
            ConfigureMirrorSurfaces();
            ConfigureVoidSafetyFloor();
            ConfigureInteractionController();
            ConfigureCloudDeck(world, chunkMaterial, textureSetId, sceneLighting);
        }

        // The blocky cloud layer. Render-only: it is never a voxel, never saved, never collided
        // with, and is a pure function of (seed, clock) so every peer draws the same sky with
        // nothing on the wire.
        void ConfigureCloudDeck(
            VoxelWorld world, Material chunkMaterial, string textureSetId, BlockiverseLightingCycleController lighting)
        {
            if (cloudDeck == null)
            {
                Transform existing = transform.Find(CloudDeckObjectName);
                GameObject host;

                if (existing != null)
                {
                    host = existing.gameObject;
                }
                else
                {
                    host = new GameObject(CloudDeckObjectName);
                    host.transform.SetParent(transform, worldPositionStays: false);
                }

                cloudDeck = host.GetComponent<BlockiverseCloudDeck>();
                if (cloudDeck == null)
                    cloudDeck = host.AddComponent<BlockiverseCloudDeck>();
            }

            // Borrows the chunk material rather than minting a shader. GraphicsSettings'
            // always-included list carries the voxel shader alone, so anything reached through
            // Shader.Find is stripped from the Android player and renders magenta on device while
            // looking correct in the editor. The sky variant of that one shader is UNLIT and reads
            // vertex colour as a colour, which is what lets the deck and the skirt fade their far
            // edges into the sky; it is also still fogged like everything else.
            // Destroyed and re-minted, never accumulated. ConfigureForWorld runs on world load,
            // texture-set switch, multiplayer join and every return to the title mini-world, so a
            // clone that is only ever created leaks one material per world entered.
            // VoxelWorldRenderer already does this correctly for its four clones; this did not.
            DestroyGenerated(skyMaterial);
            skyMaterial = chunkMaterial != null
                ? BlockVisualAtlas.CreateSkyMaterial(chunkMaterial, ResolveAtlasForToken(textureSetId), textureSetId)
                : null;
            Material deckMaterial = skyMaterial;

            // Valid UVs for the sky meshes, and nothing more: the sky shader variant samples no
            // texture at all. It used to tint itself by this one "white" texel, which is white in
            // the shipped sets and (194, 204, 209) in the archived `original` — see the comment
            // on WhiteTexelUv for why that had to go.
            Rect cloudTile = BlockVisualAtlas.WhiteTexelUv;

            // Follows the head so the deck stays overhead wherever the player walks, the same
            // window-that-travels-with-you pattern the precipitation volume uses. Falls back to
            // this transform outside play mode, where there is no main camera.
            Camera headCamera = localViewer != null ? localViewer : Camera.main;
            Transform followTransform = headCamera != null ? headCamera.transform : transform;

            cloudDeck.Configure(followTransform, deckMaterial, cloudTile, world.Seed);
            lighting.ConfigureCloudDeck(cloudDeck);

            ConfigureHorizonSkirt(world, deckMaterial, cloudTile, lighting);
        }

        // The sea-level plane that hides the world's own edge. Same material, same white texel and
        // the same render-only contract as the deck — it is the deck's mirror image, one lid over
        // the void above and one below.
        void ConfigureHorizonSkirt(
            VoxelWorld world,
            Material skirtMaterial,
            Rect tile,
            BlockiverseLightingCycleController lighting)
        {
            // Only worlds that HAVE a sea level get a sea. Builder canvases are 64 blocks tall
            // (WorldSaveGeneration.BuilderWorldHeight) against a sea level of 64, so a plane at sea
            // level would float above the entire world rather than meeting anything — and a void
            // builder is deliberately a void, which a floor to the horizon would quietly undo.
            // ADR 0013: a streamed world has real land past its core, so no sea plane rings it.
            var manager = GetComponent<CreativeWorldManager>();
            bool streamed = manager != null && manager.World == world && manager.Frontier != null && manager.StreamFrontier;
            if (streamed || !BlockiverseHorizonSkirt.SuitsWorld(world.Bounds))
            {
                if (horizonSkirt != null)
                    horizonSkirt.gameObject.SetActive(false);

                lighting.ConfigureHorizonSkirt(null);
                return;
            }

            if (horizonSkirt == null)
            {
                Transform existing = transform.Find(HorizonSkirtObjectName);
                GameObject host;

                if (existing != null)
                {
                    host = existing.gameObject;
                }
                else
                {
                    host = new GameObject(HorizonSkirtObjectName);
                    host.transform.SetParent(transform, worldPositionStays: false);
                }

                horizonSkirt = host.GetComponent<BlockiverseHorizonSkirt>();
                if (horizonSkirt == null)
                    horizonSkirt = host.AddComponent<BlockiverseHorizonSkirt>();
            }

            // World-space and static: unlike the deck it does NOT follow the head, because it is
            // pinned to the world's actual bounds rather than to a radius around the player.
            horizonSkirt.gameObject.SetActive(true);
            horizonSkirt.transform.localPosition = Vector3.zero;
            horizonSkirt.transform.localRotation = Quaternion.identity;
            horizonSkirt.Configure(world.Bounds, skirtMaterial, tile);
            lighting.ConfigureHorizonSkirt(horizonSkirt);
        }

        const string CloudDeckObjectName = "Blockiverse Cloud Deck";
        const string HorizonSkirtObjectName = "Blockiverse Horizon Skirt";
        BlockiverseCloudDeck cloudDeck;
        BlockiverseHorizonSkirt horizonSkirt;
        Material skyMaterial;

        // The composited pack atlas is OWNED by this component: it is created at runtime and has
        // no asset behind it, so nothing else will ever free it. The file already learned this
        // lesson with skyMaterial, where failing to destroy-and-remint leaked one material per
        // world entered.
        Texture2D composedPackAtlas;
        string composedPackAtlasKey;
        IBlockiverseAtlasPixelSource atlasPixelSource;

        /// <summary>Test seam: substitutes the GPU/PNG boundary so compositing runs headlessly.</summary>
        public void SetAtlasPixelSourceForTesting(IBlockiverseAtlasPixelSource source) =>
            atlasPixelSource = source;

        void OnDestroy()
        {
            DestroyGenerated(skyMaterial);
            skyMaterial = null;
            DestroyGenerated(composedPackAtlas);
            composedPackAtlas = null;
            composedPackAtlasKey = null;
        }

        static void DestroyGenerated(UnityEngine.Object target)
        {
            if (target == null)
                return;

            if (Application.isPlaying)
                Destroy(target);
            else
                DestroyImmediate(target);
        }

        public void ConfigureAuthority(MultiplayerChunkAuthoritySync sync)
        {
            authoritySync = sync;
            if (world != null && registry != null)
                ConfigureInteractionController();
        }

        public void PositionRigAtSpawn(BlockPosition spawnPosition) =>
            BlockiverseRigPlacement.PositionAtSpawn(spawnPosition);

        public bool TryGetViewerPosition(out Vector3 position)
        {
            Camera viewer = localViewer != null ? localViewer : Camera.main;
            position = viewer != null ? viewer.transform.position : default;
            return viewer != null;
        }

        public void FrontierColumnLoaded(int chunkX, int chunkZ)
        {
            if (worldRenderer != null)
                worldRenderer.FrontierColumnLoaded(chunkX, chunkZ);
            if (glowwickLightManager != null)
                glowwickLightManager.LoadColumn(chunkX, chunkZ);
            if (mirrorSurfaceManager != null)
                mirrorSurfaceManager.LoadColumn(chunkX, chunkZ);
        }

        public void FrontierColumnUnloaded(int chunkX, int chunkZ)
        {
            if (glowwickLightManager != null)
                glowwickLightManager.UnloadColumn(chunkX, chunkZ);
            if (mirrorSurfaceManager != null)
                mirrorSurfaceManager.UnloadColumn(chunkX, chunkZ);
            if (worldRenderer != null)
                worldRenderer.FrontierColumnUnloaded(chunkX, chunkZ);
        }

        public void SetSimulating(bool simulating)
        {
            if (worldRenderer != null)
                worldRenderer.SetSimulating(simulating);
        }

        public void RebuildDirty()
        {
            if (worldRenderer != null)
                worldRenderer.RebuildDirty();
        }

        public void RebuildAll()
        {
            if (worldRenderer != null)
                worldRenderer.RebuildAll();
        }

        public void RebuildSpawnRegion(BlockPosition spawn, int radiusChunks = 1)
        {
            if (worldRenderer != null)
                worldRenderer.RebuildSpawnRegion(spawn, radiusChunks);
        }

        /// <summary>
        /// The atlas to bind for a token: a shipped one for a built-in, or a composited one for an
        /// installed pack. Falls back to the built-in atlas whenever a pack cannot be honoured, so
        /// this never returns null for a resolvable selection.
        /// </summary>
        Texture2D ResolveAtlasForToken(string token)
        {
            BlockiverseTextureResolution resolution = BlockiverseTexturePackLibrary.Resolve(token);
            return ResolveAtlasForResolution(resolution);
        }

        Texture2D ResolveAtlasForResolution(BlockiverseTextureResolution resolution)
        {
            if (resolution.Status != BlockiverseTextureSelectionStatus.PackInstalled)
                return ResolveBuiltInBlockAtlas(resolution.EffectiveToken);

            BlockiverseTexturePackManifest manifest =
                BlockiverseTexturePackLibrary.TryGetManifest(resolution.RequestedPackId);

            // The pack composites OVER a built-in set, so a partial pack blends with a chosen base
            // look rather than leaving holes.
            Texture2D baseAtlas = ResolveBuiltInBlockAtlas(manifest?.baseTextureSet);
            if (manifest == null || baseAtlas == null)
                return baseAtlas;

            if (composedPackAtlasKey == BuildPackCacheKey(resolution.RequestedPackId, manifest)
                && composedPackAtlas != null)
            {
                return composedPackAtlas;   // Re-selecting the same pack is free.
            }

            Texture2D composed = BlockiverseTexturePackAtlasBuilder.Compose(
                baseAtlas,
                resolution.RequestedPackId,
                BlockiverseTexturePackLibrary.ListTileNames(resolution.RequestedPackId),
                manifest.tilePixels,
                atlasPixelSource ??= new BlockiverseAtlasPixelSource());

            if (composed == null)
                return baseAtlas;

            // Bind order matters at the call site, not here: the caller must rebind BEFORE the old
            // texture is destroyed. See ApplyTextureSelection.
            ReplaceComposedAtlas(composed, BuildPackCacheKey(resolution.RequestedPackId, manifest));
            return composed;
        }

        static string BuildPackCacheKey(string packId, BlockiverseTexturePackManifest manifest) =>
            $"{packId}|{manifest.baseTextureSet}|{manifest.tilePixels}|{manifest.packVersion}";

        void ReplaceComposedAtlas(Texture2D composed, string key)
        {
            if (composedPackAtlas != null && composedPackAtlas != composed)
                DestroyGenerated(composedPackAtlas);

            composedPackAtlas = composed;
            composedPackAtlasKey = key;
        }

        /// <summary>
        /// Changes textures on a live world without reloading it.
        ///
        /// This is the whole reason the rebind path exists: the only pre-existing way to change
        /// atlas was VoxelWorldRenderer.Configure, which destroys and re-meshes every chunk, so a
        /// settings-screen texture change would have cost a full world rebuild.
        /// </summary>
        public void ApplyTextureSelection(string token)
        {
            if (worldRenderer == null)
                return;   // Not configured yet; ConfigureForWorld will pick the selection up.

            Texture2D atlas = ResolveAtlasForToken(token);
            if (atlas == null)
                return;   // Keep drawing whatever is bound rather than blanking the world.

            // Rebind BEFORE anything is destroyed. Destroying a Texture2D that is still bound to a
            // live material gives black or magenta chunks for a frame on some backends.
            worldRenderer.RebindAtlas(atlas, token ?? BlockTextureSetIds.Default);
            BlockVisualAtlas.TryRebindAtlas(skyMaterial, atlas);
        }

        Texture2D ResolveBuiltInBlockAtlas(string textureSetId)
        {
            // BlockTextureSetIds.Normalize, NOT NormalizeToken, and deliberately so: this method
            // answers "which of the shipped atlases do I bind", and only built-ins ship in
            // the serialized array. A `pack:` token therefore lands on the default set here, which
            // is the correct fallback whenever a pack cannot be composited.
            string selected = BlockTextureSetIds.Normalize(textureSetId);
            // Keep archived choices round-trippable in old saves and use Grove for rendering.
            if (BlockTextureSetIds.IsArchived(selected))
                selected = BlockTextureSetIds.Default;
            int count = Math.Min(blockTextureSetIds?.Length ?? 0, blockTextureSetAtlases?.Length ?? 0);
            for (int i = 0; i < count; i++)
            {
                if (string.Equals(BlockTextureSetIds.Normalize(blockTextureSetIds[i]), selected, StringComparison.OrdinalIgnoreCase))
                    return blockTextureSetAtlases[i];
            }

            return null;
        }

        void ConfigureGlowwickLights(VoxelEmitterIndex sharedEmitters)
        {
            if (glowwickLightManager == null)
                glowwickLightManager = GetComponent<GlowwickLightManager>();

            if (glowwickLightManager == null)
                glowwickLightManager = gameObject.AddComponent<GlowwickLightManager>();

            glowwickLightManager.Configure(world, registry, localViewer, sharedEmitters);
        }

        void ConfigureMirrorSurfaces()
        {
            if (mirrorSurfaceManager == null)
                mirrorSurfaceManager = GetComponent<BlockiverseMirrorSurfaceManager>();

            if (mirrorSurfaceManager == null)
                mirrorSurfaceManager = gameObject.AddComponent<BlockiverseMirrorSurfaceManager>();

            mirrorSurfaceManager.Configure(world, registry, localViewer);
        }

        void ConfigureVoidSafetyFloor()
        {
            if (voidSafetyFloor == null)
                voidSafetyFloor = GetComponentInChildren<BlockiverseVoidSafetyFloor>(true);

            if (voidSafetyFloor == null)
            {
                var floorObject = new GameObject("Void Safety Floor");
                floorObject.transform.SetParent(transform, false);
                voidSafetyFloor = floorObject.AddComponent<BlockiverseVoidSafetyFloor>();
            }

            voidSafetyFloor.Configure(
                world.Bounds,
                BlockiverseVoidSafetyFloor.DefaultFallAllowanceMeters,
                BlockiverseVoidSafetyFloor.DefaultThicknessMeters,
                BlockiverseVoidSafetyFloor.DefaultHorizontalMarginMeters,
                interactionLayer,
                ResolveVoidRecoverySpawnPosition());
        }

        BlockPosition ResolveVoidRecoverySpawnPosition()
        {
            if (settings != null)
                return settings.SpawnPosition;

            int x = world.Bounds.Width / 2;
            int z = world.Bounds.Depth / 2;
            int surfaceY = StructureService.FindSurfaceY(world, x, z);
            return new BlockPosition(x, surfaceY >= 0 ? surfaceY + 1 : 1, z);
        }

        void ConfigureInteractionController()
        {
            if (interactionController == null)
                return;

            if (hotbar == null)
                hotbar = FindAnyObjectByType<CreativeHotbar>();

            if (placementPreview == null)
                placementPreview = FindAnyObjectByType<PlacementPreview>();

            if (placementPreview == null)
                placementPreview = CreatePlacementPreview();

            interactionController.Configure(
                world,
                registry,
                hotbar,
                placementPreview,
                settings != null
                    ? new Bounds(new Vector3(settings.SpawnPosition.X + 0.5f, settings.SpawnPosition.Y + 0.5f, settings.SpawnPosition.Z + 0.5f), Vector3.one)
                    : null,
                worldRenderer,
                authoritySync: authoritySync);
        }

        PlacementPreview CreatePlacementPreview()
        {
            GameObject previewObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
            previewObject.name = "Placement Preview";
            previewObject.transform.SetParent(transform, false);

            Collider collider = previewObject.GetComponent<Collider>();

            if (collider != null)
            {
                collider.enabled = false;
                if (Application.isPlaying)
                    Destroy(collider);
                else
                    DestroyImmediate(collider);
            }

            MeshRenderer meshRenderer = previewObject.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = CreatePreviewMaterial();
            // CreatePrimitive defaults to casting shadows. URP/Unlit happens to ship no ShadowCaster
            // pass today, so this is belt-and-braces rather than load-bearing — but the aim ghost
            // must never throw a solid block shadow if this material is ever swapped for a lit one.
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;

            PlacementPreview preview = previewObject.AddComponent<PlacementPreview>();
            preview.Configure(meshRenderer, ownsMaterial: true);
            return preview;
        }

        static Material CreatePreviewMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader == null)
                shader = Shader.Find("Standard");
            var material = new Material(shader) { name = "Blockiverse placement preview" };
            BlockVisualAtlas.ConfigureTransparentUnlit(material, priority: 1);

            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", new Color(0.34f, 0.84f, 0.52f, 0.42f));
            else
                material.color = new Color(0.34f, 0.84f, 0.52f, 0.42f);

            return material;
        }
    }
}
