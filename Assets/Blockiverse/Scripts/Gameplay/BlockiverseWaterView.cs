using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Clear the camera to the water colour and add bubbles in world space.
    // Keep the pause menu, HUD and other world-space UI clear of overlays.
    //
    // This component owns the sampling and the camera clear. The fog write lives in
    // BlockiverseLightingCycleController because that is the one place RenderSettings.fog is
    // written, and two writers would fight for it every frame.
    [DisallowMultipleComponent]
    public sealed class BlockiverseWaterView : MonoBehaviour
    {
        // Long enough not to snap, short enough that surfacing for air feels responsive.
        public const float SubmergeBlendSeconds = 0.25f;

        // The eye must cross this far past a cell boundary before the state flips, so bobbing
        // exactly at the waterline cannot strobe the whole screen.
        public const float SubmergeHysteresisMeters = FluidSubmersion.EyeHysteresisMeters;

        [SerializeField] CreativeWorldManager worldManager;
        SceneBinding<CreativeWorldManager> worldBinding;
        [SerializeField] Camera headCamera;

        Camera overriddenCamera;
        CameraClearFlags cachedClearFlags;
        Color cachedBackgroundColor;
        BlockiverseBubbleVolume bubbleVolume;
        BlockiverseSurfaceRipples ripples;
        public int RippleCount => ripples?.Count ?? 0;
        BlockiverseFeedbackSettings feedback;
        VoxelWorld observedWorld;
        Camera observedCamera;
        public bool EyeUnderwater { get; private set; }
        bool clearFlagsOverridden;

        // 0 = fully above water, 1 = fully submerged. Fades across SubmergeBlendSeconds.
        public float SubmergedBlend { get; private set; }

        // The family being blended toward or away from; meaningful whenever SubmergedBlend > 0.
        public FluidFamily SubmergedFamily { get; private set; }

        public bool IsSubmerged => SubmergedBlend > 0.0f;

        public BlockiverseBubbleVolume BubbleVolume => bubbleVolume;

        WorldMediumSample environment = WorldMediumSample.Daylight;

        public Color UnderwaterFogColor => environment.WaterColor(SubmergedFamily);
        public float UnderwaterFogDensity => FogDensityFor(SubmergedFamily);

        // The eye-side plane is needed for dry faces viewed through water.
        // UV1 describes the far end of the ray only for submerged surfaces.
        public Vector4 EyeWaterParameters => IsSubmerged && FluidBlocks.IsWater(SubmergedFamily)
            ? new Vector4(EyeDepthMeters, UnderwaterFogDensity * SubmergedBlend, 0f, 0f)
            : Vector4.zero;

        internal void SetEnvironment(WorldMediumSample sample)
        {
            environment = sample;
            if (clearFlagsOverridden && overriddenCamera != null)
                overriddenCamera.backgroundColor = UnderwaterFogColor;
        }

        // A family has one extinction coefficient in metres. The distance
        // that light travels in this water varies with the viewer's position.
        public static Color FogColorFor(FluidFamily family) => family switch
        {
            FluidFamily.Brine => new Color(0.08f, 0.26f, 0.26f),
            FluidFamily.Emberflow => new Color(0.45f, 0.10f, 0.03f),
            _ => new Color(0.12f, 0.30f, 0.42f)
        };

        public static float FogDensityFor(FluidFamily family) => family switch
        {
            FluidFamily.Brine => 0.116f,
            FluidFamily.Emberflow => 1.20f,
            _ => 0.092f
        };

        // Null-tolerant on both arguments: the bootstrapper wires this at scene-generation time,
        // when the world manager may not exist in the scene yet, and Awake resolves what is missing.
        public void Configure(CreativeWorldManager manager, Camera camera)
        {
            if (manager != null)
                worldBinding.Assign(ref worldManager, manager);

            if (camera != null)
                headCamera = camera;
        }

        void Awake()
        {
            feedback = GetComponent<BlockiverseFeedbackSettings>();
            ResolveDependencies();
        }

        // Update, not LateUpdate: BlockiverseLightingCycleController reads SubmergedBlend from its
        // own LateUpdate, and Update always runs first, so fog never lags the sample by a frame.
        void Update()
        {
            ResolveDependencies();

            // Boot.unity never unloads, so New World, Load and Return-to-Title do not fire
            // OnDisable or OnDestroy here -- the world simply goes away underneath this component.
            // Fading out over a quarter second there would tint the title menu on the way back, so
            // losing the world snaps the view clear in the same frame.
            if (observedWorld != (worldManager != null ? worldManager.World : null) || observedCamera != headCamera)
                ResetView();
            if (!HasWorld() || headCamera == null || !headCamera.isActiveAndEnabled || BlockiverseRuntimeState.InTitleWorld)
            {
                ResetView();
                return;
            }

            observedCamera = headCamera;
            observedWorld = worldManager.World;
            EyeUnderwater = EvaluateSubmergedTarget() > 0f;
            SubmergedBlend = Mathf.MoveTowards(SubmergedBlend, EyeUnderwater ? 1f : 0f, Time.deltaTime / SubmergeBlendSeconds);
            if (!IsSubmerged)
                EyeDepthMeters = 0f;
            ApplyCameraClear();
            UpdateBubbles();
            if (!CanShowRipples)
                ripples?.Clear();
        }

        void UpdateBubbles()
        {
            if (!EyeUnderwater || !BlockiverseRuntimeState.WorldRunning)
            {
                if (bubbleVolume != null)
                    bubbleVolume.StopImmediately();
                return;
            }
            if (bubbleVolume == null)
                bubbleVolume = new GameObject("Bubble Volume").AddComponent<BlockiverseBubbleVolume>();
            if (bubbleVolume.CurrentEmissionRate == 0f)
            {
                var pool = GetComponent<BlockiverseVfxPool>();
                if (feedback == null)
                    feedback = GetComponent<BlockiverseFeedbackSettings>();
                bubbleVolume.Configure(headCamera.transform, pool != null ? pool.ParticleMaterial : null, worldManager);
            }
            bubbleVolume.SetSubmerged(SubmergedBlend, SubmergedFamily, feedback != null && feedback.ReduceEffects);
        }

        public void EmitStroke()
        {
            if (EyeUnderwater && bubbleVolume != null && BlockiverseRuntimeState.WorldRunning)
                bubbleVolume.Stroke();
            else
                EmitEntrySplash();
        }

        public void EmitEntrySplash()
        {
            if (!TryGetComponent(out CharacterController capsule))
                return;
            var bounds = capsule.bounds;
            EmitSurfaceContact(new Vector3(bounds.center.x, bounds.min.y + .1f, bounds.center.z));
        }

        bool CanShowRipples => !EyeUnderwater && BlockiverseRuntimeState.WorldRunning && (feedback == null || !feedback.ReduceEffects);

        // Return true even for molten or sheltered cells. A drop is spent
        // when it hits fluid and must never make a second splash on the bed.
        public bool EmitSurfaceContact(Vector3 contact, bool rain = false, ParticleSystem spray = null)
        {
            if (!isActiveAndEnabled || !HasWorld() || !worldManager.TryGetFluidFamilyAt(contact, out var family))
                return false;
            if (feedback == null)
                TryGetComponent(out feedback);
            if (family == FluidFamily.Emberflow || !CanShowRipples)
                return true;

            VoxelWorld world = worldManager.World;
            var cell = VoxelWorldCoordinates.ToBlockPosition(contact);
            if (!FluidSubmersion.TryFindSurfaceCellY(world, cell, family, 3, out int y))
                return true;
            var air = new BlockPosition(cell.X, y + 1, cell.Z);
            if (!world.Contains(air) || world.GetBlock(air) != BlockRegistry.Air ||
                (rain && !WeatherExposure.Sample(world, air).IsOpen))
                return true;

            if (ripples == null)
            {
                var pool = GetComponent<BlockiverseVfxPool>();
                if (pool == null || pool.ParticleMaterial == null)
                    return true;
                ripples = new BlockiverseSurfaceRipples(transform, pool.ParticleMaterial);
            }
            var top = new BlockPosition(cell.X, y, cell.Z);
            float exposure = worldManager.SkyLight?.SkyTransmittance(air) ?? 1f;
            ripples.Emit(contact, FluidSurface.WorldY(world, top, contact.x, contact.z),
                environment.SurfaceTint(family, exposure, rain), rain, spray);
            return true;
        }

        bool HasWorld() => worldManager != null && worldManager.World != null;

        // Same ownership problem as the weather volume: created at runtime, parented to nothing so
        // a snap turn cannot drag it round, and therefore owned by nobody unless this says so.
        void OnDestroy()
        {
            ripples?.Release();
            ripples = null;
            if (bubbleVolume == null)
                return;

            GameObject host = bubbleVolume.gameObject;
            bubbleVolume = null;

            if (Application.isPlaying)
                Destroy(host);
            else
                DestroyImmediate(host);
        }

        void OnDisable() => ResetView();

        void ResetView()
        {
            ripples?.Clear();
            observedCamera = null;
            observedWorld = null;
            EyeUnderwater = false;
            EyeDepthMeters = 0f;
            SubmergedBlend = 0f;
            SubmergedFamily = default;
            if (bubbleVolume != null)
                bubbleVolume.StopImmediately();
            RestoreCameraClear();
        }

        void ResolveDependencies()
        {
            worldBinding.Resolve(this, ref worldManager);

            if (headCamera == null)
                headCamera = BlockiverseWorldPresentation.ResolveLocalViewer(worldManager);
        }

        float EvaluateSubmergedTarget()
        {
            if (headCamera == null)
                return 0.0f;

            // Asymmetric probe, and the sign matters: while dry the probe sits ABOVE the eye, so
            // the eye must be a full hysteresis under the surface before it reads as water; while
            // submerged it sits BELOW, so the eye must clear the surface by the same margin before
            // it reads as air. Biasing the other way overlaps the two thresholds instead of
            // separating them, which turns a head bobbing at the waterline into a screen-wide
            // strobe -- the opposite of what the hysteresis is for.
            Vector3 eye = headCamera.transform.position;
            if (!FluidSubmersion.TrySampleEye(worldManager.World, eye.x, eye.y, eye.z, EyeUnderwater, out FluidFamily family))
                return 0.0f;

            SubmergedFamily = family;
            EyeDepthMeters = EvaluateEyeDepth(headCamera.transform.position);
            return 1.0f;
        }

        public float EyeDepthMeters { get; private set; }

        float EvaluateEyeDepth(Vector3 eye)
        {
            var cell = VoxelWorldCoordinates.ToBlockPosition(eye);
            if (!FluidSubmersion.TryGetOpticalSurface(worldManager.World, cell, eye.x, eye.z,
                out _, out float surface)) return 0f;
            return Mathf.Clamp(surface - eye.y, 0f, FluidSubmersion.OpticalScanCells);
        }

        void ApplyCameraClear()
        {
            if (headCamera == null)
            {
                RestoreCameraClear();
                return;
            }

            if (!IsSubmerged)
            {
                RestoreCameraClear();
                return;
            }

            if (!clearFlagsOverridden || overriddenCamera != headCamera)
            {
                RestoreCameraClear();
                overriddenCamera = headCamera;
                cachedClearFlags = headCamera.clearFlags;
                cachedBackgroundColor = headCamera.backgroundColor;
                clearFlagsOverridden = true;
            }

            // URP does not fog the skybox, so a skybox clear would leave a crisp horizon visible
            // from the bottom of a lake. Clearing to the fog colour is what closes the world off.
            //
            // The colour is set outright rather than faded up from the cached background: that
            // cached value is whatever the camera happens to carry behind a skybox clear, has never
            // been on screen, and fading through it would pop the sky to an arbitrary colour on the
            // first submerged frame. The clear swap is tied to crossing the surface, which is the
            // moment the player expects the view to change.
            headCamera.clearFlags = CameraClearFlags.SolidColor;
            headCamera.backgroundColor = UnderwaterFogColor;
        }

        void RestoreCameraClear()
        {
            if (!clearFlagsOverridden)
                return;

            if (overriddenCamera != null)
            {
                overriddenCamera.clearFlags = cachedClearFlags;
                overriddenCamera.backgroundColor = cachedBackgroundColor;
            }

            overriddenCamera = null;
            clearFlagsOverridden = false;
        }
    }
}
