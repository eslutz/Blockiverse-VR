using Blockiverse.Core;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public static class BlockiverseUiFeedback
    {
        public static void Play(
            ref BlockiverseAudioCuePlayer audioCuePlayer,
            ref IBlockiverseInteractionHaptics interactionHaptics,
            BlockiverseAudioCue cue,
            bool playAudio = true,
            bool playHaptic = true,
            Component owner = null)
        {
            Resolve(ref audioCuePlayer, ref interactionHaptics, owner);

            if (playAudio)
                audioCuePlayer?.PlayCue(cue);

            if (!playHaptic || interactionHaptics == null)
                return;
            if (cue is BlockiverseAudioCue.CraftSuccess or BlockiverseAudioCue.CraftFail)
                interactionHaptics.PlayCraftResult(cue == BlockiverseAudioCue.CraftSuccess);
            else
                interactionHaptics.PlayUiClick();
        }

        public static void Resolve(
            ref BlockiverseAudioCuePlayer audioCuePlayer,
            ref IBlockiverseInteractionHaptics interactionHaptics,
            Component owner = null)
        {
            // An interface bypasses Unity's destroyed-object equality check.
            if (interactionHaptics is Object receiver && receiver == null)
                interactionHaptics = null;
            if (audioCuePlayer != null && interactionHaptics != null)
                return;

            // Routed screens can move to a wrist or the camera. Keep the menu's
            // original rig even when another scene has the active player.
            var anchor = owner != null ? owner.GetComponentInParent<BlockiversePlayerRigAnchor>(true) : null;
            Component source = anchor != null ? anchor : owner;
            if (source == null && Application.isPlaying && BlockiversePlayerRigAnchor.TryGetRigTransform(out var active))
                source = active;

            if (audioCuePlayer == null)
                audioCuePlayer = source != null ? source.GetComponentInChildren<BlockiverseAudioCuePlayer>(true) : null;
            if (interactionHaptics == null && source != null)
                interactionHaptics = source.GetComponentInChildren<IBlockiverseInteractionHaptics>(true);
        }
    }
}
