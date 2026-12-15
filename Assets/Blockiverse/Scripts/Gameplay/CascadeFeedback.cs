using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    /// <summary>One spatial wash per fluid type. Each pop and its visible
    /// shower share the landing position and simulation frame.</summary>
    public sealed class CascadeFeedback
    {
        readonly System.Random random = new(8141);
        public CascadeImpacts Impacts { get; } = new();
        Vector3? shore;
        float nextPop;
        int cursor;

        public void Sample(VoxelWorld world, Vector3 listener, Vector3? molten, BlockiverseAudioCuePlayer player)
        {
            Impacts.Sample(world, listener);
            shore = world == null ? null : molten;
            var water = Impacts.Water.Nearest;
            var embers = Impacts.Embers.Nearest;
            if (player != null)
            {
                player.BlendLoop(BlockiverseAudioCue.WaterfallLoop, water.HasValue ? .94f : 0,
                    worldPosition: water?.Point);
                player.BlendLoop(BlockiverseAudioCue.EmberfallLoop, embers.HasValue ? .90f : 0,
                    worldPosition: embers?.Point);
                // Shore and immersion use the same recording. A falling stream
                // has a separate bed of hot impacts, so don't double that either.
                if (player.IsLoopActive(BlockiverseAudioCue.EmberflowLoop))
                    player.StopLoop(BlockiverseAudioCue.MoltenShore);
                else
                    player.BlendLoop(BlockiverseAudioCue.MoltenShore,
                        shore.HasValue && !embers.HasValue ? .48f : 0, worldPosition: shore);
            }
            if (!embers.HasValue && !shore.HasValue)
            {
                if (player != null) player.StopEmberPop();
                nextPop = 0;
                cursor = 0;
            }
        }

        public void Tick(float now, BlockiverseAudioCuePlayer player, BlockiverseLocalAtmosphere air)
        {
            var hits = Impacts.Embers;
            if (now < nextPop || (hits.Count == 0 && !shore.HasValue)) return;
            bool falling = hits.Count != 0;
            if (cursor >= hits.Count) cursor = 0;
            CascadeImpact hit = falling ? hits[cursor++] : default;
            if (falling && air != null) air.EmitSparkBurst(hit);
            float level = Mathf.Lerp(.72f, 1f, (float)random.NextDouble());
            if (player != null)
                player.PlayCueAt(BlockiverseAudioCue.EmberPop, falling ? hit.Point : shore.Value,
                    falling ? level : level * .52f);
            // Even the shortest interval outlasts the longest take.
            nextPop = now + (falling ? Mathf.Lerp(.34f, .88f, (float)random.NextDouble()) :
                Mathf.Lerp(1.25f, 2.85f, (float)random.NextDouble()));
        }

        public void Stop(BlockiverseAudioCuePlayer player)
        {
            Impacts.Sample(null, default);
            shore = null;
            nextPop = 0;
            cursor = 0;
            if (player == null) return;
            player.StopLoop(BlockiverseAudioCue.WaterfallLoop);
            player.StopLoop(BlockiverseAudioCue.EmberfallLoop);
            player.StopLoop(BlockiverseAudioCue.MoltenShore);
            player.StopEmberPop();
        }
    }
}
