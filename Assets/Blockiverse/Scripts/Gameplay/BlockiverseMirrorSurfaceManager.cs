using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.MetaAvatars;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    /// <summary>
    /// Presents placed mirror_pane blocks (issue #340). Tracks every mirror in the world
    /// (full scan on configure, incremental via BlockChanged — the GlowwickLightManager
    /// shape), activates the single nearest mirror the viewer can see, and drives its
    /// surface: a pooled quad on the pane face showing the render texture from
    /// <see cref="BlockiverseMirrorAvatarView"/> — the loopback copy of the player's own
    /// avatar. The texture is sampled X-flipped, which together with the reflected pose
    /// reads as a true mirror. One mirror is ever active: the studio camera is the single
    /// most expensive thing this feature owns, so the budget is explicit and small.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BlockiverseMirrorSurfaceManager : MonoBehaviour
    {
        const float ActivationRangeMeters = 6.0f;
        const float ReselectIntervalSeconds = 0.5f;
        const float PaneInset = 0.002f;
        const float PaneScale = 0.96f;

        VoxelWorld world;
        BlockRegistry registry;
        readonly HashSet<BlockPosition> mirrorPositions = new();
        readonly HashSet<BlockId> mirrorBlockSet = new() { BlockRegistry.MirrorPane };
        readonly List<BlockPosition> scanScratch = new();
        readonly Plane[] leftFrustum = new Plane[6];
        readonly Plane[] rightFrustum = new Plane[6];
        System.Func<BlockPosition, Vector3Int, bool> faceOpen;

        BlockiverseMirrorAvatarView view;
        Camera localViewer;
        Camera poseCamera;
        BlockiverseNetworkAvatarRig localRig;
        GameObject paneObject;
        Renderer paneRenderer;
        Material paneMaterial;

        BlockPosition activeMirror;
        Vector3Int activeFaceNormal;
        bool hasActiveMirror;
        float nextReselectTime;

        public bool HasActiveMirror => hasActiveMirror;
        public int MirrorCount => mirrorPositions.Count;

        public void Configure(VoxelWorld voxelWorld, BlockRegistry blockRegistry, Camera viewer = null)
        {
            if (world != null)
                world.BlockChanged -= OnBlockChanged;

            world = voxelWorld;
            localViewer = viewer;
            registry = blockRegistry;
            faceOpen ??= IsFaceOpen;
            nextReselectTime = 0f;

            mirrorPositions.Clear();
            DeactivateMirror();

            if (world == null || registry == null)
                return;

            world.BlockChanged += OnBlockChanged;

            scanScratch.Clear();
            world.CollectBlockPositions(mirrorBlockSet, scanScratch);
            foreach (BlockPosition position in scanScratch)
                mirrorPositions.Add(position);
            scanScratch.Clear();
        }

        /// <summary>ADR 0013: registers a frontier column's panes when it loads. Its saved edits
        /// reapply without BlockChanged, so a restored pane would otherwise never reflect.</summary>
        public void LoadColumn(int chunkX, int chunkZ)
        {
            if (world == null) return;
            UnloadColumn(chunkX, chunkZ);
            scanScratch.Clear();
            world.CollectColumnBlockPositions(chunkX, chunkZ, mirrorBlockSet, scanScratch);
            foreach (BlockPosition position in scanScratch)
                mirrorPositions.Add(position);
            scanScratch.Clear();
            if (mirrorPositions.Count > 0) nextReselectTime = 0f;
        }

        /// <summary>Forgets a frontier column's panes before it unloads.</summary>
        public void UnloadColumn(int chunkX, int chunkZ)
        {
            int x0 = chunkX * 16, z0 = chunkZ * 16;
            if (hasActiveMirror && activeMirror.X >= x0 && activeMirror.X < x0 + 16 &&
                activeMirror.Z >= z0 && activeMirror.Z < z0 + 16)
                DeactivateMirror();
            mirrorPositions.RemoveWhere(p => p.X >= x0 && p.X < x0 + 16 && p.Z >= z0 && p.Z < z0 + 16);
        }

        void OnBlockChanged(BlockChange change)
        {
            if (change.PreviousBlock == BlockRegistry.MirrorPane)
            {
                mirrorPositions.Remove(change.Position);
                if (hasActiveMirror && change.Position.Equals(activeMirror))
                    DeactivateMirror();
            }

            if (change.NewBlock == BlockRegistry.MirrorPane)
                mirrorPositions.Add(change.Position);

            // Ordinary world simulation can generate hundreds of edits away from
            // any pane. Only a mirror edit or obstruction needs an early reselect.
            if (change.PreviousBlock == BlockRegistry.MirrorPane || change.NewBlock == BlockRegistry.MirrorPane ||
                (hasActiveMirror && change.Position.Y == activeMirror.Y &&
                 Mathf.Abs(change.Position.X - activeMirror.X) + Mathf.Abs(change.Position.Z - activeMirror.Z) == 1))
                nextReselectTime = 0f;
        }

        void OnEnable() => nextReselectTime = 0f;

        void OnDisable() => DeactivateMirror();

        void LateUpdate()
        {
            if (world == null || mirrorPositions.Count == 0)
                return;

            Camera viewerCamera = localViewer != null ? localViewer : Camera.main;
            if (viewerCamera == null || !viewerCamera.isActiveAndEnabled)
            {
                DeactivateMirror();
                return;
            }

            if (Time.unscaledTime >= nextReselectTime)
            {
                nextReselectTime = Time.unscaledTime + ReselectIntervalSeconds;
                SelectMirror(viewerCamera);
            }

            if (hasActiveMirror)
                DriveActiveMirror(viewerCamera);
        }

        void SelectMirror(Camera viewerCamera)
        {
            Vector3 viewerPosition = viewerCamera.transform.position;
            BlockPosition best = default;
            Vector3Int bestNormal = default;
            float bestDistanceSq = ActivationRangeMeters * ActivationRangeMeters;
            bool found = false;

            bool stereo = viewerCamera.stereoEnabled;
            if (stereo)
            {
                CalculateEyePlanes(viewerCamera, Camera.StereoscopicEye.Left, leftFrustum);
                CalculateEyePlanes(viewerCamera, Camera.StereoscopicEye.Right, rightFrustum);
            }
            else
            {
                GeometryUtility.CalculateFrustumPlanes(viewerCamera, leftFrustum);
            }

            foreach (BlockPosition position in mirrorPositions)
            {
                Vector3 center = BlockCenter(position);
                float distanceSq = (center - viewerPosition).sqrMagnitude;
                if (distanceSq > bestDistanceSq)
                    continue;

                var bounds = new Bounds(center, Vector3.one * (1f + 2f * PaneInset));
                if (!GeometryUtility.TestPlanesAABB(leftFrustum, bounds) &&
                    (!stereo || !GeometryUtility.TestPlanesAABB(rightFrustum, bounds)))
                    continue;

                if (!MirrorPoseMath.TryChooseVisibleFace(
                        center, viewerPosition, position, faceOpen, out Vector3Int normal))
                {
                    continue;
                }

                // Distance and an open neighbour only prove the pane COULD show, not that this
                // viewer can currently see it: a nearer pane behind the player, or behind an
                // intervening wall, would otherwise win the single active-mirror slot over a
                // farther pane actually in view.
                if (!IsPaneVisibleToViewer(viewerCamera, SurfaceCenter(position, normal)))
                    continue;

                best = position;
                bestNormal = normal;
                bestDistanceSq = distanceSq;
                found = true;
            }

            if (!found)
            {
                DeactivateMirror();
                return;
            }

            if (!hasActiveMirror || !best.Equals(activeMirror) || bestNormal != activeFaceNormal)
                ActivateMirror(best, bestNormal);
        }

        static void CalculateEyePlanes(Camera viewer, Camera.StereoscopicEye eye, Plane[] planes)
        {
            GeometryUtility.CalculateFrustumPlanes(
                viewer.GetStereoProjectionMatrix(eye) * viewer.GetStereoViewMatrix(eye), planes);
        }

        // Renderable cubes, including non-occluding glass, share the chunk mesh
        // collider. End the query just outside the face so a pane cannot hide itself.
        static Vector3 SurfaceCenter(BlockPosition position, Vector3Int normal) =>
            BlockCenter(position) + (Vector3)normal * (.5f + PaneInset);

        static bool IsPaneVisibleToViewer(Camera viewerCamera, Vector3 paneCenter)
        {
            Transform viewerTransform = viewerCamera.transform;
            Vector3 toPane = paneCenter - viewerTransform.position;
            if (Vector3.Dot(viewerTransform.forward, toPane) <= 0.0f)
                return false;

            return !Physics.Linecast(
                viewerTransform.position, paneCenter, BlockiverseProject.VoxelGroundLayerMask, QueryTriggerInteraction.Ignore);
        }

        bool IsFaceOpen(BlockPosition position, Vector3Int normal)
        {
            var neighbor = new BlockPosition(position.X + normal.x, position.Y + normal.y, position.Z + normal.z);
            if (!world.Contains(neighbor))
                return false;

            BlockDefinition definition = registry.Get(world.GetBlock(neighbor));
            return definition == null || !definition.HasGroundCollider;
        }

        void ActivateMirror(BlockPosition position, Vector3Int faceNormal)
        {
            EnsureView();
            EnsurePane();

            activeMirror = position;
            activeFaceNormal = faceNormal;
            hasActiveMirror = true;

            Vector3 normal = new(faceNormal.x, faceNormal.y, faceNormal.z);
            Vector3 paneCenter = SurfaceCenter(position, faceNormal);

            // Unity's Quad primitive shows its front toward -Z, so +Z points away from
            // the viewer: aim +Z along the inward normal.
            paneObject.transform.SetPositionAndRotation(paneCenter, Quaternion.LookRotation(-normal, Vector3.up));
            paneObject.transform.localScale = new Vector3(PaneScale, PaneScale, 1.0f);
            paneObject.SetActive(true);

            // The studio floats above the pane: close enough that avatar LOD stays high,
            // culled from the main camera by its layer either way.
            view.StudioRoot.SetPositionAndRotation(paneCenter + Vector3.up * 12.0f, Quaternion.identity);
            view.SetMirrorActive(true);
        }

        void DriveActiveMirror(Camera viewerCamera)
        {
            if (poseCamera != viewerCamera)
            {
                poseCamera = viewerCamera;
                localRig = viewerCamera.GetComponentInParent<BlockiverseNetworkAvatarRig>();
            }
            Transform rig = localRig != null ? localRig.transform : viewerCamera.transform.root;
            Vector3 normal = new(activeFaceNormal.x, activeFaceNormal.y, activeFaceNormal.z);
            Vector3 paneCenter = BlockCenter(activeMirror) + normal * 0.5f;
            Quaternion paneBasis = Quaternion.LookRotation(normal, Vector3.up);

            MirrorPoseMath.ReflectIntoPaneFrame(
                paneCenter, paneBasis, rig.position, rig.forward,
                out Vector3 paneLocalPosition, out Vector3 paneLocalForward);
            Vector3 eye = Quaternion.Inverse(paneBasis) * (viewerCamera.transform.position - paneCenter);
            eye.z = -eye.z;
            paneLocalPosition = MirrorPoseMath.FrameBody(
                paneLocalPosition, eye, BlockiverseMirrorAvatarView.CameraFieldOfViewDegrees);
            MirrorPoseMath.ComposeStudioPose(
                view.StudioRoot.position, view.StudioRoot.rotation,
                paneLocalPosition, paneLocalForward,
                out Vector3 studioPosition, out Quaternion studioRotation);

            view.TickMirror(studioPosition, studioRotation, localRig);
        }

        void DeactivateMirror()
        {
            hasActiveMirror = false;

            if (paneObject != null)
                paneObject.SetActive(false);

            if (view != null)
                view.SetMirrorActive(false);
        }

        void EnsureView()
        {
            if (view != null)
                return;

            view = BlockiverseMirrorAvatarView.Create(BlockiverseProject.MirrorAvatarLayerIndex);
        }

        void EnsurePane()
        {
            if (paneObject != null)
                return;

            paneObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paneObject.name = "Mirror Surface";
            paneObject.transform.SetParent(transform, false);

            Collider paneCollider = paneObject.GetComponent<Collider>();
            if (paneCollider != null)
            {
                if (Application.isPlaying)
                    Destroy(paneCollider);
                else
                    DestroyImmediate(paneCollider);
            }

            paneRenderer = paneObject.GetComponent<MeshRenderer>();
            paneMaterial = CreatePaneMaterial(view.Texture);
            paneRenderer.sharedMaterial = paneMaterial;
            paneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            paneRenderer.receiveShadows = false;
            paneObject.SetActive(false);
        }

        static Material CreatePaneMaterial(Texture texture)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            var material = new Material(shader)
            {
                mainTexture = texture,
                // A camera view of the loopback avatar is the "another person" image;
                // sampling it X-flipped completes the reflection's handedness.
                mainTextureScale = new Vector2(-1.0f, 1.0f),
                mainTextureOffset = new Vector2(1.0f, 0.0f),
            };
            return material;
        }

        static Vector3 BlockCenter(BlockPosition position)
        {
            return new Vector3(position.X + 0.5f, position.Y + 0.5f, position.Z + 0.5f);
        }

        void OnDestroy()
        {
            if (world != null)
                world.BlockChanged -= OnBlockChanged;

            if (paneMaterial != null)
                Destroy(paneMaterial);

            if (view != null)
                Destroy(view.gameObject);
        }
    }
}
