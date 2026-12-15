using System;
using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class BlockiverseVfxCuePlayer : MonoBehaviour
    {
        [SerializeField] CreativeInteractionController interactionController;
        SceneBinding<CreativeInteractionController> controllerBinding;
        [SerializeField] BlockiverseVfxPool pool;
        [SerializeField] BlockiverseFeedbackSettings feedbackSettings;

        bool subscribed;

        public CreativeInteractionController InteractionController => interactionController;
        public BlockiverseVfxPool Pool => pool;
        public BlockiverseFeedbackSettings FeedbackSettings => feedbackSettings;
        public event Action<BlockiverseVfxCue, Vector3> CuePlayed;

        public void Configure(BlockiverseVfxPool targetPool, BlockiverseFeedbackSettings settings)
        {
            pool = targetPool;
            feedbackSettings = settings;
        }

        public void Configure(CreativeInteractionController controller, BlockiverseVfxPool targetPool, BlockiverseFeedbackSettings settings)
        {
            Unsubscribe();
            controllerBinding.Assign(ref interactionController, controller);
            pool = targetPool;
            feedbackSettings = settings;
            Subscribe();
        }

        // Whether a cue is a full-field brightness event, which is what the Reduced Flash comfort
        // setting exists to suppress. The single source of truth: the sky flash and the bolt mesh
        // do not route through PlayCue, so without one shared predicate the setting would be
        // enforced in three places and drift.
        public static bool IsFlashCue(BlockiverseVfxCue cue) => cue == BlockiverseVfxCue.LightningFlash;

        // Consulted by anything that produces a flash, cue or not -- see
        // WeatherFeedbackController.OnLightningStruck, which gates both the bolt and the sky
        // flash on this.
        public bool AllowFlashEffects
        {
            get
            {
                EnsureReferences();
                return feedbackSettings == null || !feedbackSettings.ReducedFlash;
            }
        }

        public float ParticleIntensityScale
        {
            get
            {
                EnsureReferences();
                return feedbackSettings != null && feedbackSettings.ReducedParticles ? 0.5f : 1.0f;
            }
        }

        public void PlayCue(BlockiverseVfxCue cue, Vector3 position) => PlayCue(cue, position, 1f);

        public void PlayCue(BlockiverseVfxCue cue, Vector3 position, float scale)
        {
            EnsureReferences();
            if (!isActiveAndEnabled || pool == null)
                return;

            if (IsFlashCue(cue) && !AllowFlashEffects)
                return;

            pool.Play(cue, position, TintForCue(cue), ParticleIntensityScale * Mathf.Clamp01(scale));
            CuePlayed?.Invoke(cue, position);
        }

        void OnEnable()
        {
            EnsureReferences();
            Subscribe();
        }

        void OnDisable()
        {
            Unsubscribe();
        }

        void EnsureReferences()
        {
            if (pool == null)
                pool = GetComponent<BlockiverseVfxPool>();
            if (feedbackSettings == null)
                feedbackSettings = GetComponent<BlockiverseFeedbackSettings>();
            controllerBinding.Resolve(this, ref interactionController);
        }

        void Subscribe()
        {
            if (!isActiveAndEnabled || subscribed || interactionController == null)
                return;

            interactionController.BlockMutationApplied += OnBlockMutationApplied;
            subscribed = true;
        }

        void Unsubscribe()
        {
            if (subscribed && interactionController != null)
                interactionController.BlockMutationApplied -= OnBlockMutationApplied;
            subscribed = false;
        }

        void OnBlockMutationApplied(BlockChange change)
        {
            Vector3 center = new(change.Position.X + 0.5f, change.Position.Y + 0.5f, change.Position.Z + 0.5f);
            PlayCue(
                change.NewBlock == BlockRegistry.Air ? BlockiverseVfxCue.BlockBreakDust : BlockiverseVfxCue.BlockPlacePuff,
                center);
        }

        static Color TintForCue(BlockiverseVfxCue cue)
        {
            return cue switch
            {
                BlockiverseVfxCue.ResourceSpark => new Color(0.45f, 0.95f, 1.0f),
                BlockiverseVfxCue.CraftSuccessSpark => new Color(1.0f, 0.78f, 0.28f),
                BlockiverseVfxCue.CraftFailPuff => new Color(0.55f, 0.55f, 0.55f),
                BlockiverseVfxCue.RainSplash => new Color(0.55f, 0.85f, 1.0f),
                BlockiverseVfxCue.SnowflakeDrift => Color.white,
                BlockiverseVfxCue.FogWisp => new Color(0.75f, 0.82f, 0.82f),
                // Had no entry at all and fell through to the dull tan default below -- which was
                // invisible while vertex tint was being discarded, and would have been obviously
                // wrong the moment it started working.
                BlockiverseVfxCue.LightningFlash => new Color(0.85f, 0.92f, 1.0f),
                BlockiverseVfxCue.TorchSpark or BlockiverseVfxCue.CampfireEmber => new Color(1.0f, 0.48f, 0.15f),
                _ => new Color(0.75f, 0.68f, 0.55f)
            };
        }
    }
}
