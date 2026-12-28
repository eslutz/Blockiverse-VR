using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // One channel per pooled 3D emitter. Unity owns panning, distance and the
    // native filter. The channel keeps the authored/mixer gain separate from
    // obstruction so a slider update can never compound the attenuation.
    [DisallowMultipleComponent]
    public sealed class SpatialSoundObstruction : MonoBehaviour
    {
        public const int MaxQueries = 4;
        public const float OpenHz = 22000f;
        static readonly Dictionary<AudioSource, SpatialSoundObstruction> Channels = new();
        static int frame = -1;
        public static int QueriesLastFrame { get; private set; }

        AudioSource source;
        AudioLowPassFilter filter;
        AudioClip clip;
        float gain, amount, nextCheck, baseCutoff = OpenHz;
        Vector3 listenerAtProbe, sourceAtProbe;
        float obstructionTarget;

#if UNITY_EDITOR
        public float DryGain => gain;
        public float Obstruction => amount;
#endif

        internal static void Register(AudioSource emitter)
        {
            if (!Application.isPlaying || Channels.ContainsKey(emitter)) return;
            if (!emitter.TryGetComponent(out SpatialSoundObstruction channel))
                channel = emitter.gameObject.AddComponent<SpatialSoundObstruction>();
            channel.source = emitter;
            channel.gain = emitter.volume;
            Channels.Add(emitter, channel);
        }

        void OnDestroy()
        {
            if (!ReferenceEquals(source, null)) Channels.Remove(source);
        }

        internal static void SetGain(AudioSource emitter, float dry)
        {
            if (Channels.TryGetValue(emitter, out var channel))
            {
                channel.gain = dry;
                emitter.volume = dry * channel.Gain;
            }
            else emitter.volume = dry;
        }

        internal static void SetCutoff(AudioSource emitter, AudioLowPassFilter existing, float hz)
        {
            if (!Channels.TryGetValue(emitter, out var channel))
            {
                ApplyCutoff(existing, hz);
                return;
            }
            channel.filter = existing;
            channel.baseCutoff = hz;
            channel.Mix();
        }

        static void ApplyCutoff(AudioLowPassFilter target, float hz)
        {
            bool active = hz < OpenHz;
            if (target.enabled != active) target.enabled = active;
            if (active) target.cutoffFrequency = hz;
        }

        // Urgent cues and speech retain more intelligibility, at any user gain.
        bool Important => source.priority <= 32;
        float Blend => amount * amount * (3f - 2f * amount);
        float Gain => Mathf.Lerp(1f, Important ? .76f : .52f, Blend);

        void Mix()
        {
            source.volume = gain * Gain;
            if (filter == null && amount > 0f && !TryGetComponent(out filter))
                filter = gameObject.AddComponent<AudioLowPassFilter>();
            if (filter != null)
            {
                // Equal pitch intervals along the sweep prevent most of the
                // audible change from landing in the last low-frequency step.
                float closed = Important ? 4200f : 1750f;
                float hz = amount <= 0 ? OpenHz : amount >= 1 ? closed : OpenHz * Mathf.Pow(closed / OpenHz, Blend);
                ApplyCutoff(filter, Mathf.Min(baseCutoff, hz));
            }
        }

        internal static void ResetChannel(AudioSource emitter)
        {
            if (!Channels.TryGetValue(emitter, out var channel)) return;
            channel.clip = null;
            channel.obstructionTarget = 0f;
            channel.amount = channel.nextCheck = 0;
            channel.baseCutoff = OpenHz;
            channel.Mix();
        }

        public static float Barrier(BlockId block)
        {
            if (block == BlockRegistry.Leafmoss) return .28f;
            if (block == BlockRegistry.ClearpaneGlass || block == BlockRegistry.Frostglass) return .66f;
            if (BlockRegistry.Default.TryGet(block, out var material) && block != BlockRegistry.Air)
            {
                if (material.Category == BlockCategory.Organic) return .55f;
                if (material.HardnessClass < BlockHardnessClass.Hard) return .78f;
            }
            return 1f;
        }

        // Actor contact proxies share the terrain layer for physics and
        // teleport. Keep the nearest structural hit even behind a crowd.
        static readonly RaycastHit[] hits = new RaycastHit[96];
        static float Probe(VoxelWorld world, Vector3 source, Vector3 ear)
        {
            Vector3 delta = ear - source;
            float length = delta.magnitude;
            if (length < .001f) return 0f;
            int count = Physics.RaycastNonAlloc(source, delta / length, hits, length,
                BlockiverseProject.VoxelGroundLayerMask, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            RaycastHit hit = default;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].distance >= closest) continue;
                Collider collider = hits[i].collider;
                if (collider is CharacterController || collider.TryGetComponent<NpcContactBody>(out _)) continue;
                closest = hits[i].distance;
                hit = hits[i];
            }
            if (float.IsPositiveInfinity(closest)) return 0f;
            if (world == null) return 1f;
            Vector3 p = hit.point - hit.normal * .025f;
            var cell = new BlockPosition(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.y), Mathf.FloorToInt(p.z));
            return world.Contains(cell) ? Barrier(world.GetBlock(cell)) : 1f;
        }

        internal static void Tick(Transform listener, float delta, VoxelWorld world = null)
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            QueriesLastFrame = 0;
            float now = Time.unscaledTime;
            Vector3 ear = listener != null ? listener.position : default;
            foreach (var pair in Channels)
            {
                AudioSource emitter = pair.Key;
                var channel = pair.Value;
                if (emitter == null) continue;
                if (listener == null || !emitter.isPlaying || emitter.spatialBlend == 0f ||
                    emitter.mute || emitter.clip == null)
                {
                    if (channel.clip != null) ResetChannel(emitter);
                    continue;
                }
                if (channel.clip != emitter.clip)
                {
                    channel.clip = emitter.clip;
                    channel.nextCheck = now;
                }
                else if ((ear - channel.listenerAtProbe).sqrMagnitude > .09f ||
                    (channel.transform.position - channel.sourceAtProbe).sqrMagnitude > .09f)
                    channel.nextCheck = Mathf.Min(channel.nextCheck, now);
            }

            // Oldest deadlines first. Speech, warnings and nearby sources win
            // close ties. Refresh stationary paths too so opening a door works.
            for (; QueriesLastFrame < MaxQueries; QueriesLastFrame++)
            {
                SpatialSoundObstruction chosen = null;
                float earliest = float.MaxValue;
                foreach (var channel in Channels.Values)
                {
                    if (channel.clip == null || channel.nextCheck > now || channel.source == null) continue;
                    float distance = (channel.transform.position - ear).sqrMagnitude;
                    float deadline = channel.nextCheck + Mathf.Min(.04f, distance * .0004f)
                        - (channel.Important ? .04f : 0f);
                    if (deadline >= earliest) continue;
                    earliest = deadline;
                    chosen = channel;
                }
                if (chosen == null) break;
                chosen.sourceAtProbe = chosen.transform.position;
                chosen.listenerAtProbe = ear;
                chosen.nextCheck = now + (chosen.Important ? .075f : .14f);
                // Start within the source so a footfall or stove does not occlude
                // itself. Terrain, fixtures and doors share the collision layer.
                chosen.obstructionTarget = Probe(world, chosen.sourceAtProbe, ear);
                // For a grazing hit, sample the width of the opening within
                // the same global query budget. Keep the central path dominant.
                if (world != null && chosen.obstructionTarget > 0 && QueriesLastFrame + 2 < MaxQueries)
                {
                    var offset = Vector3.Cross(Vector3.up, ear - chosen.sourceAtProbe).normalized * .32f;
                    chosen.obstructionTarget = chosen.obstructionTarget * .5f +
                        .25f * (Probe(world, chosen.sourceAtProbe, ear + offset) +
                                Probe(world, chosen.sourceAtProbe, ear - offset));
                    QueriesLastFrame += 2;
                }
            }

            foreach (var channel in Channels.Values)
            {
                if (channel.clip == null || channel.source == null) continue;
                // A long frame should not toggle directly between open and
                // closed. Spread material changes over a short audible fade.
                float next = Mathf.MoveTowards(channel.amount, channel.obstructionTarget,
                    Mathf.Min(.25f, delta / .28f));
                if (next == channel.amount) continue;
                channel.amount = next;
                channel.Mix();
            }
        }
    }
}
