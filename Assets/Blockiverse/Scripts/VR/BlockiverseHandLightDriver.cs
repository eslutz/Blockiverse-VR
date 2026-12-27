using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    // One receiver per grip, including the visible fallback and the carried model.
    // Probe the sky and local lamp independently. Multiplying the albedo alone
    // cannot restore indoor lighting where the shared night ambient is low.
    [DisallowMultipleComponent]
    public sealed class BlockiverseHandLightDriver : MonoBehaviour
    {
        // Hands never go fully black. Losing sight of your own hands in a dark cave is
        // disorienting in a way the world going dark is not -- they are the player's only body.
        public const float MinimumHandLight = 0.08f;

        // The emitter index and visibility rays are sampled at a bounded rate instead of per-frame,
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
            public float Pool, TargetPool;
            public Renderer Held;
            public bool HeldDirty;
            public MaterialPropertyBlock Original, HeldOriginal;
            public float Target = 1f;
            public float Light = 1f;

            public void RestoreHeld()
            {
                if (Held != null && HeldOriginal != null)
                    Held.SetPropertyBlock(HeldOriginal.isEmpty ? null : HeldOriginal);
                HeldOriginal = null;
                HeldDirty = true;
            }

            public void Release()
            {
                RestoreHeld();
                if (Renderer != null && Original != null)
                    Renderer.SetPropertyBlock(Original.isEmpty ? null : Original);
                Anchor = null;
                Renderer = null;
                Original = null;
                Target = Light = 1f;
                Pool = TargetPool = 0f;
                HeldDirty = true;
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

        public void BindHeld(bool isLeft, Renderer model)
        {
            Hand hand = isLeft ? left : right;
            if (hand.Held == model) return;
            hand.RestoreHeld();
            hand.Held = model;
            nextSampleTime = 0;
        }

        void OnDisable()
        {
            if (avatarRig != null) avatarRig.SetGripExposure(1f, 0f);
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
            if (avatarRig != null)
                avatarRig.SetGripExposure((left.Light + right.Light) * .5f, Mathf.Max(Mathf.Abs(left.Pool), Mathf.Abs(right.Pool)),
                    (LocalRadiance(left.Pool) + LocalRadiance(right.Pool)) * .5f);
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
                Vector2 terms = worldManager != null
                    ? worldManager.PresentationLight(CreativeInteractionController.ToBlockPosition(anchor.position))
                    : Vector2.right;
                hand.Target = Mathf.Max(terms.x, MinimumHandLight);
                hand.TargetPool = terms.y;
            }

            if (hand.Light == hand.Target && hand.Pool == hand.TargetPool && !hand.HeldDirty)
                return;

            hand.Light = BlendLight(hand.Light, hand.Target, deltaSeconds);
            hand.Pool = BlendLight(hand.Pool, hand.TargetPool, deltaSeconds);
            hand.HeldDirty = false;
            if (hand.Renderer != null) ApplyTint(hand);
            if (hand.Held != null)
            {
                tint ??= new MaterialPropertyBlock();
                if (hand.HeldOriginal == null)
                {
                    hand.HeldOriginal = new MaterialPropertyBlock();
                    hand.Held.GetPropertyBlock(hand.HeldOriginal);
                }
                hand.Held.GetPropertyBlock(tint);
                tint.SetVector(MovingLight, new Vector4(1f - hand.Light, hand.Pool, 0f, 0f));
                var material = hand.Held.sharedMaterial;
                if (material != null && material.HasProperty(Emission))
                {
                    tint.SetColor(Emission, material.GetColor(Emission) + LocalRadiance(hand.Pool));
                    if (material.HasProperty(BaseColorId))
                    {
                        Color albedo = material.GetColor(BaseColorId);
                        Color lit = albedo * hand.Light;
                        lit.a = albedo.a;
                        tint.SetColor(BaseColorId, lit);
                    }
                }
                hand.Held.SetPropertyBlock(tint);
            }
        }

        static Color LocalRadiance(float pool) => Mathf.Abs(pool) *
            (pool < 0f ? new Color(.53f, .83f, 1f, 0f) : new Color(1f, .47f, .13f, 0f));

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
            tint.SetColor(Emission, hand.BaseColor * LocalRadiance(hand.Pool));
            hand.Renderer.SetPropertyBlock(tint);
        }

        static readonly int MovingLight = Shader.PropertyToID("_MovingLight");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
    }
}
