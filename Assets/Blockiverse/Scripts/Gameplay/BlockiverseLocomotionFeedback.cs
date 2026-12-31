using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Glide-locomotion footsteps and landing feedback. Footstep cues come from the shared
    // BlockiverseGaitCycle so they land on the same walk cycle the camera bob is drawn from; the
    // landing cue is this component's own, fired when the rig touches down after a fall. Lives on
    // the XR rig next to the CharacterController.
    [DisallowMultipleComponent]
    public sealed class BlockiverseLocomotionFeedback : MonoBehaviour
    {
        // Falls shorter than this land silently (stepping off a single block stays quiet).
        public const float LandingMinFallSpeed = 3.0f;

        // How far below the capsule base to sample for the surface being walked on.
        const float GroundSampleDepthMeters = 0.20f;

        // How far ABOVE the capsule base to check for standing water. Matches the feet probe in
        // SurvivalVitalsRuntime so both agree on what "feet are wet" means.
        const float FeetSampleHeightMeters = 0.10f;

        [SerializeField] CharacterController characterController;
        [SerializeField] BlockiverseAudioCuePlayer audioCuePlayer;
        SceneBinding<BlockiverseAudioCuePlayer> audioBinding;
        [SerializeField] BlockiverseGaitCycle gaitCycle;
        [SerializeField] CreativeWorldManager worldManager;
        SceneBinding<CreativeWorldManager> worldBinding;

        BlockiverseWaterView waterView;
        Vector3 lastPosition;
        bool wasGrounded;
        float peakFallSpeed;
        bool subscribed;

        public void Configure(CharacterController controller, BlockiverseAudioCuePlayer cuePlayer,
                              BlockiverseGaitCycle gait = null, CreativeWorldManager world = null)
        {
            Unsubscribe();
            characterController = controller;
            audioCuePlayer = cuePlayer;

            if (gait != null)
                gaitCycle = gait;

            if (world != null)
                worldBinding.Assign(ref worldManager, world);

            if (isActiveAndEnabled)
                Subscribe();
        }

        void OnEnable()
        {
            ResolveReferences();
            ResetLanding();
            Subscribe();
        }

        public void ResetLanding()
        {
            lastPosition = transform.position;
            peakFallSpeed = 0f;
            wasGrounded = gaitCycle != null && gaitCycle.IsGrounded;
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void ResolveReferences()
        {
            waterView = GetComponent<BlockiverseWaterView>();
            if (characterController == null)
                characterController = GetComponent<CharacterController>() ?? GetComponentInParent<CharacterController>();

            audioBinding.Resolve(this, ref audioCuePlayer);

            if (gaitCycle == null)
                gaitCycle = GetComponent<BlockiverseGaitCycle>() ?? GetComponentInParent<BlockiverseGaitCycle>();

            worldBinding.Resolve(this, ref worldManager);

            // Rigs generated before the gait cycle existed still need one; the bootstrapper puts it
            // on the prefab, this only covers a stale prefab at runtime.
            if (gaitCycle == null && Application.isPlaying)
            {
                gaitCycle = gameObject.AddComponent<BlockiverseGaitCycle>();
                gaitCycle.Configure(characterController);
            }
        }

        void Subscribe()
        {
            if (subscribed || gaitCycle == null)
                return;

            gaitCycle.Footfall += PlaySurfaceStep;
            subscribed = true;
        }

        void Unsubscribe()
        {
            if (!subscribed)
                return;

            // Clear the flag even when the gait is gone (destroyed components read as null), or a
            // later Configure with a fresh gait would see subscribed still true and silently never
            // resubscribe.
            subscribed = false;

            if (gaitCycle != null)
                gaitCycle.Footfall -= PlaySurfaceStep;
        }

        // The server already relays the accepted pose to other authorized
        // players. One tracker per rendered peer avoids a step RPC and any
        // dependence on how quickly its avatar interpolates toward that pose.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ListenForRemotePlayers()
        {
            BlockiverseNetworkAvatarRig.RemoteClientRigSpawned -= TrackRemote;
            BlockiverseNetworkAvatarRig.RemoteClientRigSpawned += TrackRemote;
        }

        static void TrackRemote(BlockiverseNetworkAvatarRig rig)
        {
            var tracker = new RemoteFootstepTracker();
            BlockiverseLocomotionFeedback local = null;
            AudioListener listener = null;

            void OnPose(BlockiverseNetworkAvatarRig.AvatarPose pose)
            {
                if (!BlockiverseRuntimeState.InTitleWorld && !BlockiverseRuntimeState.IsGamePaused &&
                    BlockiversePlayerRigAnchor.TryGetRigTransform(out Transform player))
                {
                    if (local == null || local.transform != player)
                    {
                        local = player.GetComponent<BlockiverseLocomotionFeedback>();
                        listener = player.GetComponentInChildren<AudioListener>();
                    }
                    if (local != null && local.isActiveAndEnabled && listener != null && listener.isActiveAndEnabled &&
                        local.audioCuePlayer != null && local.audioCuePlayer.isActiveAndEnabled && local.worldManager != null)
                    {
                        if (tracker.TryContact(local.worldManager.World, listener.transform.position,
                            pose, Time.unscaledTimeAsDouble, out var surface, out var foot))
                            local.audioCuePlayer.PlayFootstepAt(surface, foot);
                        return;
                    }
                }
                tracker.Reset();
            }

            void Detach()
            {
                rig.RemotePoseAccepted -= OnPose;
                rig.RigDespawned -= Detach;
            }

            rig.RemotePoseAccepted += OnPose;
            rig.RigDespawned += Detach;
        }

        public void PlaySurfaceStep() => PlayContact(false);

        public void PlayTeleportArrival() => PlayContact(true);

        void PlayContact(bool arrived)
        {
            // A late contact can outlive a support collider or arrive after swim entry.
            // Surface banks already handle missing clips. A missing floor is silent.
            if (!isActiveAndEnabled || !TryGetGroundSample(out var surface, out Vector3 footPoint))
                return;

            if (surface == BlockiverseSurfaceFamily.Water)
            {
                if (waterView != null && waterView.isActiveAndEnabled)
                    waterView.EmitSurfaceContact(footPoint + Vector3.up * FeetSampleHeightMeters);
            }
            else if (arrived && TryGetComponent(out BlockiverseVfxCuePlayer effects) && effects.isActiveAndEnabled)
                effects.PlayCue(BlockiverseVfxCue.TeleportArrivalPuff, footPoint);

            if (audioCuePlayer != null && audioCuePlayer.isActiveAndEnabled)
                audioCuePlayer.PlayFootstepAt(surface, footPoint);
        }

        bool TryGetGroundSample(out BlockiverseSurfaceFamily surface, out Vector3 footPoint)
        {
            surface = BlockiverseSurfaceFamily.Soil;
            footPoint = transform.position;

            if (characterController == null || !characterController.enabled || !characterController.gameObject.activeInHierarchy)
                return false;

            Bounds bounds = characterController.bounds;
            footPoint = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

            return TryResolveSurface(worldManager != null ? worldManager.World : null, bounds, out surface);
        }

        /// <summary>Use the nearest actual support inside the capsule's circular footprint.
        /// Resolve on each contact, including the first step after a material boundary.</summary>
        public static bool TryResolveSurface(VoxelWorld world, Bounds capsule, out BlockiverseSurfaceFamily surface)
        {
            surface = BlockiverseSurfaceFamily.Soil;
            if (world == null)
                return false;

            float x = capsule.center.x;
            float z = capsule.center.z;
            int cx = Mathf.FloorToInt(x);
            int cz = Mathf.FloorToInt(z);
            int floorY = Mathf.FloorToInt(capsule.min.y - GroundSampleDepthMeters);
            var contact = new Vector3(x, capsule.min.y + FeetSampleHeightMeters, z);
            float radius = Mathf.Min(capsule.extents.x, capsule.extents.z);
            float best = float.PositiveInfinity;
            var registry = BlockRegistry.Default;

            // Resolve the center first. At an exact boundary two blocks can be
            // equidistant, and whichever is below the new center must win.
            if (TrySampleColumn(world, registry, cx, cz, floorY, contact, out surface))
                return true;

            for (int bx = Mathf.FloorToInt(x - radius); bx <= Mathf.FloorToInt(x + radius); bx++)
            for (int bz = Mathf.FloorToInt(z - radius); bz <= Mathf.FloorToInt(z + radius); bz++)
            {
                if (bx == cx && bz == cz)
                    continue;
                float deltaX = x - Mathf.Clamp(x, bx, bx + 1);
                float deltaZ = z - Mathf.Clamp(z, bz, bz + 1);
                float distance = deltaX * deltaX + deltaZ * deltaZ;
                if (distance > radius * radius || distance >= best)
                    continue;

                if (TrySampleColumn(world, registry, bx, bz, floorY, contact, out var nearby))
                {
                    best = distance;
                    surface = nearby;
                }
            }

            return best < float.PositiveInfinity;
        }

        static bool TrySampleColumn(VoxelWorld world, BlockRegistry registry, int x, int z,
            int floorY, Vector3 contact, out BlockiverseSurfaceFamily surface)
        {
            surface = BlockiverseSurfaceFamily.Soil;
            var ground = new BlockPosition(x, floorY, z);
            if (!world.Contains(ground))
                return false;
            BlockId block = world.GetBlock(ground);
            if (!registry.TryGet(block, out BlockDefinition definition) || !definition.HasGroundCollider)
                return false;

            int feetY = Mathf.FloorToInt(contact.y);
            var feet = new BlockPosition(x, feetY, z);
            if (feetY > floorY && world.Contains(feet))
            {
                BlockId cover = world.GetBlock(feet);
                if (cover == BlockRegistry.FallenLeaves || cover == BlockRegistry.MossCarpet ||
                    cover == BlockRegistry.SnowLichen || BlockRegistry.SnowDepth(cover) > 0 ||
                    (FluidSurface.TrySample(world, feet, contact.x, contact.y, contact.z, out var family) && family != FluidFamily.Emberflow))
                {
                    surface = BlockiverseBlockFeedbackCues.SurfaceForBlock(registry, cover);
                    return true;
                }
            }

            // Path finishes change the walking surface without replacing its host.
            // The same sampler serves local, remote and resident footsteps.
            // Other blocks keep unrelated state in these bits, such as a fireplace's fuel.
            var finish = BlockState.CanSurface(block) ? BlockState.Surface(world.GetBlockState(ground)) : PathSurface.None;
            surface = finish switch
            {
                PathSurface.Dirt => BlockiverseSurfaceFamily.PackedEarth,
                PathSurface.Gravel => BlockiverseSurfaceFamily.GravelSand,
                PathSurface.Stone => BlockiverseSurfaceFamily.Stone,
                _ => BlockiverseBlockFeedbackCues.SurfaceForBlock(registry, block)
            };
            return true;
        }

        void Update()
        {
            if (gaitCycle == null || !gaitCycle.isActiveAndEnabled || gaitCycle.IsSuppressed)
            {
                ResetLanding();
                return;
            }

            Vector3 position = transform.position;
            Vector3 delta = position - lastPosition;
            lastPosition = position;

            bool grounded = gaitCycle.IsGrounded;
            float verticalSpeed = Time.deltaTime > 0f ? delta.y / Time.deltaTime : 0f;

            // Track the fastest downward speed of the whole fall rather than the previous frame's
            // sample: the impact frame's delta is truncated to the remaining gap above the ground,
            // and the grounded flag arrives with a frame of lag that depends on unspecified script
            // order — a single-frame sample misses real landings on both counts.
            if (!grounded && verticalSpeed < 0f)
                peakFallSpeed = Mathf.Max(peakFallSpeed, -verticalSpeed);

            // Landing: grounded after airborne with a meaningful fall behind it. The gait
            // suppression gate keeps creative flight's ground-skimming and menu-focused states
            // silent; footstep cues need no equivalent check because a suppressed gait raises no
            // Footfall events at all.
            // Landing now has its own weightier cue rather than borrowing a footstep.
            if (grounded && !wasGrounded && peakFallSpeed > LandingMinFallSpeed)
            {
                if (audioCuePlayer != null && audioCuePlayer.isActiveAndEnabled &&
                    TryGetGroundSample(out _, out Vector3 landPoint))
                    audioCuePlayer.PlayCueAt(BlockiverseAudioCue.Landing, landPoint);
            }

            if (grounded)
                peakFallSpeed = 0f;

            wasGrounded = grounded;
        }
    }
}
