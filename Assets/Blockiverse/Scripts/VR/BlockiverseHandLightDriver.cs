using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    // Lights the first-person hands from the world they are actually standing in.
    //
    // "Sealed rooms are black" is a property of ONE shader plus baked vertex colour, not of the
    // scene lighting: BlockiverseLightingCycleController never dims the directional light or ambient
    // for enclosure, it just gates them per face in the voxel shader. So any lit renderer that is
    // NOT on the voxel shader ignores caves entirely -- which is why the hands stayed brightly lit,
    // with visible directional shading on their top faces, inside a pitch-black room.
    //
    // The fix is to scale the hands' ALBEDO by the same light the voxel world uses. Multiplying
    // the albedo rather than replacing the shading keeps the lit material's directional gradient --
    // which is what makes the hands read as objects rather than flat cut-outs -- while still
    // driving them dark in a sealed room, because a near-black albedo stays near black however
    // bright the scene's directional light is.
    //
    // This lives in VR rather than beside the hands because BlockiverseNetworkAvatarRig is in the
    // Networking assembly, which does not reference Gameplay where VoxelLightSampler lives. It
    // reaches the hands through the rig's already-public anchors.
    [DisallowMultipleComponent]
    public sealed class BlockiverseHandLightDriver : MonoBehaviour
    {
        // Hands never go fully black. Losing sight of your own hands in a dark cave is
        // disorienting in a way the world going dark is not -- they are the player's only body.
        public const float MinimumHandLight = 0.08f;

        // SampleAirLight walks up to six directions for several steps, so it is not a per-frame,
        // per-hand cost worth paying. A tenth of a second is far finer than a hand can cross a
        // lighting boundary.
        public const float SampleIntervalSeconds = 0.1f;

        // Seconds to cross most of the way to a newly sampled level. Without this, stepping over a
        // cave threshold pops both hands between two brightnesses in a single frame.
        public const float BlendSeconds = 0.15f;

        sealed class Hand
        {
            public Transform Anchor;
            public Renderer Renderer;
            public Color BaseColor;
            public MaterialPropertyBlock Original;
            public float Target = 1f;
            public float Light = 1f;

            public void Release()
            {
                if (Renderer != null && Original != null)
                    Renderer.SetPropertyBlock(Original.isEmpty ? null : Original);
                Anchor = null;
                Renderer = null;
                Original = null;
                Target = Light = 1f;
            }
        }

        BlockiverseNetworkAvatarRig avatarRig;
        [SerializeField] CreativeWorldManager worldManager;
        SceneBinding<CreativeWorldManager> worldBinding;
        readonly Hand left = new();
        readonly Hand right = new();
        MaterialPropertyBlock tint;
        VoxelWorld sampledWorld;
        float nextSampleTime;
        float nextLookup;

        public float LeftHandLight => left.Light;
        public float RightHandLight => right.Light;

        public void Configure(BlockiverseNetworkAvatarRig rig, CreativeWorldManager manager)
        {
            if (rig != null)
                avatarRig = rig;
            if (manager != null)
                worldBinding.Assign(ref worldManager, manager);
            nextSampleTime = 0f;
        }

        void OnDisable()
        {
            left.Release();
            right.Release();
            sampledWorld = null;
            nextSampleTime = nextLookup = 0f;
        }

        void LateUpdate()
        {
            float now = Time.unscaledTime;
            worldBinding.Resolve(this, ref worldManager, FindObjectsInactive.Include);
            if (avatarRig == null && now >= nextLookup)
            {
                nextLookup = now + 1f;
                avatarRig = GetComponentInParent<BlockiverseNetworkAvatarRig>();
            }

            VoxelWorld world = worldManager != null ? worldManager.World : null;
            bool sample = now >= nextSampleTime || !ReferenceEquals(sampledWorld, world);
            if (sample)
            {
                nextSampleTime = now + SampleIntervalSeconds;
                sampledWorld = world;
            }
            Advance(left, avatarRig != null ? avatarRig.LeftHandAnchor : null, sample, Time.unscaledDeltaTime);
            Advance(right, avatarRig != null ? avatarRig.RightHandAnchor : null, sample, Time.unscaledDeltaTime);
        }

        // Approach 90% of the sampled change in BlendSeconds at any refresh rate.
        public static float BlendLight(float current, float target, float deltaSeconds)
        {
            if (current == target || !(deltaSeconds > 0f))
                return current;
            float next = Mathf.Lerp(current, target, 1f - Mathf.Exp(-2.302585f * deltaSeconds / BlendSeconds));
            return Mathf.Abs(next - target) < 0.001f ? target : next;
        }

        void Advance(Hand hand, Transform anchor, bool sample, float deltaSeconds)
        {
            if (hand.Anchor != anchor || (hand.Renderer == null && hand.Original != null))
            {
                hand.Release();
                sample = true;
            }

            if (anchor == null)
                return;

            if (sample)
            {
                hand.Anchor = anchor;
                if (hand.Renderer == null)
                    hand.Renderer = anchor.GetComponentInChildren<Renderer>(includeInactive: true);
                if (hand.Renderer != null)
                    hand.Target = SampleLightAt(anchor.position);
            }

            if (hand.Renderer == null || hand.Light == hand.Target)
                return;

            hand.Light = BlendLight(hand.Light, hand.Target, deltaSeconds);
            ApplyTint(hand);
        }

        float SampleLightAt(Vector3 worldPosition)
        {
            VoxelWorld world = worldManager != null ? worldManager.World : null;

            // No world means the title screen or a scene without one; full brightness is the
            // honest answer there rather than black hands.
            if (world == null || worldManager.Registry == null)
                return 1.0f;

            BlockPosition cell = CreativeInteractionController.ToBlockPosition(worldPosition);

            if (!world.Bounds.Contains(cell))
                return 1.0f;

            // Sky occlusion is owned by the simulation, not the renderer, so this no longer
            // reaches through a component that does not exist on a headless build.
            float light = VoxelLightSampler.SampleAirLight(world, worldManager.Registry, cell, skyLight: worldManager.SkyLight);

            return Mathf.Max(light, MinimumHandLight);
        }

        void ApplyTint(Hand hand)
        {
            if (hand.Original == null)
            {
                hand.Original = new MaterialPropertyBlock();
                hand.Renderer.GetPropertyBlock(hand.Original);
                Material shared = hand.Renderer.sharedMaterial;
                hand.BaseColor = shared == null ? Color.white
                    : shared.HasProperty(BaseColorId) ? shared.GetColor(BaseColorId) : shared.color;
            }

            tint ??= new MaterialPropertyBlock();
            hand.Renderer.GetPropertyBlock(tint);
            Color color = hand.BaseColor * hand.Light;
            color.a = hand.BaseColor.a;
            tint.SetColor(BaseColorId, color);
            tint.SetColor(ColorId, color);
            hand.Renderer.SetPropertyBlock(tint);
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
    }
}
