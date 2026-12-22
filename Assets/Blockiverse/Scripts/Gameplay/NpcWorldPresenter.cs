using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Unity.Profiling;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    [DisallowMultipleComponent]
    public sealed partial class NpcWorldPresenter : MonoBehaviour
    {
        sealed class Actor
        {
            public NpcRig rig;
            public NpcContactBody body;
            public NpcView state;
            public int lod;
            public bool audible;
            public float nextPose, posedAt;
            public long sample;
            public int attentionFrame = -10;
            public float attentionStart;
            public bool hearing, thinking;
        }

        readonly Dictionary<int, Actor> actors = new();
        readonly Stack<Actor> pool = new();
        readonly List<int> stale = new();
        readonly Dictionary<(NpcKind, int, int), NpcRigArt> models = new();
        MultiplayerSurvivalSync sync;
        CreativeWorldManager world;
        Camera viewer;
        Material markerMaterial;
        NpcSoundscape audioField;
        NpcWaymarks marks;
        GardenPresentation gardens;
        NpcContactShadows shadows;
        long last = -1;
        long lastViewRevision, refreshPass;
        float clock;

        public int VisibleCount => actors.Count;

        public bool TryAimAtSite(Ray ray, float limit, out UseVerb action, out BlockPosition cell, out Vector3 point)
        {
            action = UseVerb.None;
            cell = default;
            point = default;
            return isActiveAndEnabled && marks != null && marks.Aim(ray, limit, out action, out cell, out point);
        }

        public void Bind(CreativeWorldManager context)
        {
            world = context;
            last = -1;
            viewer = null;
            RecycleAll();
        }

        bool SyncViews()
        {
            if (world == null || BlockiverseRuntimeState.InTitleWorld || world.GameMode != WorldGameMode.Survival)
            {
                if (last >= 0 || actors.Count != 0) RecycleAll();
                return false;
            }
            if (sync != world.SurvivalSession)
            {
                RecycleAll();
                sync = world.SurvivalSession;
            }
            if (sync == null)
            {
                if (last >= 0 || actors.Count != 0) RecycleAll();
                return false;
            }
            if (viewer == null) viewer = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            if (viewer == null) return false;

            long sample = sync.ActorSample;
            if (sample != last || lastViewRevision != sync.LocalViewRevision)
            {
                last = sample;
                lastViewRevision = sync.LocalViewRevision;
                // An independent mark also retires stale rigs on a paused tick.
                Refresh(++refreshPass);
            }
            return true;
        }

        public void Attend(int actor, bool speechDetected, bool waiting)
        {
            if (!actors.TryGetValue(actor, out var person)) return;
            int frame = Time.frameCount;
            if (person.attentionFrame == frame && !speechDetected && !waiting) return;
            if (person.hearing != speechDetected || person.thinking != waiting || person.attentionFrame < frame - 1)
                person.attentionStart = clock;
            person.attentionFrame = frame;
            person.hearing = speechDetected;
            person.thinking = waiting;
        }

        static readonly Unity.Profiling.ProfilerMarker PoseMarker = new("Blockiverse.Npc.Present");
#if ENABLE_PROFILER
        static ProfilerCounterValue<int> contacts = new("Blockiverse.Npc.FootContacts");
        static ProfilerCounterValue<int> poseAge = new("Blockiverse.Npc.MaxPoseAgeMs");
        static ProfilerCounterValue<int> movement = new("Blockiverse.Npc.MaxMovementMm");
        static ProfilerCounterValue<int> corrections = new(ProfilerCategory.Scripts, "Blockiverse.Npc.Corrections",
            ProfilerMarkerDataUnit.Count, ProfilerCounterOptions.FlushOnEndOfFrame | ProfilerCounterOptions.ResetToZeroOnFlush);
        static ProfilerCounterValue<int> speechDrift = new("Blockiverse.Npc.SpeechDriftMs");
#endif

        void LateUpdate()
        {
            using var marker = PoseMarker.Auto();
            if (!SyncViews()) return;
            if (!BlockiverseRuntimeState.IsGamePaused) clock += Time.deltaTime;
#if ENABLE_PROFILER
            poseAge.Value = movement.Value = contacts.Value = speechDrift.Value = 0;
#endif
            AnimateSpeaker();
            if (BlockiverseRuntimeState.IsGamePaused) return;
            foreach (var entry in actors)
            {
                var actor = entry.Value;
                if (entry.Key != speaker)
                {
#if ENABLE_PROFILER
                    Vector3 previous = actor.rig.Root.position;
                    poseAge.Value = Mathf.Max(poseAge.Value, Mathf.RoundToInt(1000 * (clock - actor.posedAt)));
#endif
                    actor.rig.Move(clock, Time.deltaTime);
#if ENABLE_PROFILER
                    movement.Value = Mathf.Max(movement.Value,
                        Mathf.RoundToInt(1000 * Vector3.Distance(previous, actor.rig.Root.position)));
                    if (actor.rig.StepContact) contacts.Value++;
#endif
                    if (actor.audible && actor.rig.StepContact && audioField != null &&
                        (actor.rig.Root.position - viewer.transform.position).sqrMagnitude <
                        NpcSoundscape.FootfallRange * NpcSoundscape.FootfallRange)
                        audioField.Footfall(actor.state, actor.rig.Root.position, world.World);
                }
                if (actor.nextPose <= clock && entry.Key != speaker)
                {
                    float interval = actor.lod == 0 ? 0 : actor.lod == 1 ? 1 / 24f : 1 / 10f;
                    actor.rig.PoseBody(clock, Mathf.Max(clock - actor.posedAt, Time.deltaTime));
                    actor.posedAt = clock;
                    if (actor.lod == 0 && actor.state.Kind.Named() && sync.Journal != null)
                    {
                        var mood = sync.Journal.Feelings(actor.state.Kind).mood;
                        if (actor.attentionFrame == Time.frameCount)
                            actor.rig.Attend(actor.state.Kind, viewer.transform.position, clock, clock - actor.attentionStart,
                                mood, actor.hearing, actor.thinking, Time.deltaTime);
                        else actor.rig.Express(mood);
                    }
                    // Preserve fractional cadence through ordinary frame jitter.
                    actor.nextPose = actor.nextPose > 0 && actor.nextPose + interval > clock
                        ? actor.nextPose + interval : clock + interval;
                }
                if (actor.lod == 0 && gardens != null)
                    gardens.Pass(actor.rig.Root, actor.state.Kind, clock);
                if (actor.lod < 2)
                {
                    shadows ??= new NpcContactShadows(transform);
                    shadows.Add(world, actor.state, actor.rig.Root.position);
                }
            }
            gardens?.Sway(clock);
            shadows?.Draw();
        }

        // LOD tier boundaries in metres. A one-metre dead band at each tier stops
        // a rig that stands on a boundary from swapping meshes back and forth.
        public const float NearDetailRange = 8, FarDetailRange = 20, DetailDeadBand = 1;

        public static int DetailLevel(float distanceSquared, int current)
        {
            float near = current == 0 ? NearDetailRange + DetailDeadBand :
                current > 0 ? NearDetailRange - DetailDeadBand : NearDetailRange;
            float far = current == 2 ? FarDetailRange - DetailDeadBand :
                current == 1 ? FarDetailRange + DetailDeadBand : FarDetailRange;
            return distanceSquared <= near * near ? 0 : distanceSquared <= far * far ? 1 : 2;
        }

        void Refresh(long sample)
        {
            var views = sync.VisibleNpcs;
            var eye = viewer.transform.position;
            if (markerMaterial == null && (sync.Journal?.accepted > 0 || sync.VisibleBeds.Count > 0))
            {
                var shader = Resources.Load<Shader>("LivingPalette");
                if (shader != null) markerMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            if (markerMaterial != null && (marks != null || sync.Journal?.accepted > 0))
            {
                marks ??= new NpcWaymarks(transform, markerMaterial);
                marks.Refresh(world, sync.Journal, eye, sync.SurveyPoint);
            }
            if (markerMaterial != null && (gardens != null || sync.VisibleBeds.Count != 0))
            {
                gardens ??= new GardenPresentation(transform, markerMaterial);
                gardens.Refresh(sync.GardenRevision, sync.VisibleBeds, world.Sites);
            }
            for (int i = 0; i < views.Count; i++)
            {
                var state = views[i];
                Vector3 center = new(state.Feet.X + .5f, state.Feet.Y + .8f, state.Feet.Z + .5f);
                float d = (center - eye).sqrMagnitude;
                if (d > NpcCatalog.ViewRadius * NpcCatalog.ViewRadius) continue;
                bool known = actors.TryGetValue(state.Id, out var actor);
                int lod = DetailLevel(d, known && actor.state.Id == state.Id ? actor.lod : -1);
                // Resolve the field model before activating anything, so a missing
                // or invalid asset skips this actor instead of showing a rig with no
                // mesh. A known actor that fails is left unsampled and recycled below.
                NpcRigArt model = null;
                if (!known || actor.state.Id != state.Id || actor.lod != lod || actor.state.Kind != state.Kind ||
                    actor.state.Variant != state.Variant)
                {
                    model = ResolveModel(state.Kind, state.Variant, lod);
                    if (model == null) continue;
                }
                if (!known)
                {
                    actor = pool.Count != 0 ? pool.Pop() : new Actor { rig = new NpcRig(transform) };
                    if (actor.body == null) actor.body = NpcContactBody.Attach(actor.rig.Root);
                    actor.rig.Root.gameObject.SetActive(true);
                    actor.nextPose = 0;
                    actor.posedAt = clock;
                    actor.audible = false;
                    actor.state = default;
                    actors.Add(state.Id, actor);
                }
                if (model != null)
                {
                    actor.rig.SetModel(model);
                    actor.lod = lod;
                    // SetModel returns the joints to the bind pose. Pose on this frame.
                    actor.nextPose = 0;
                }
                if (!state.Kind.Named())
                {
                    float radius = NpcSoundscape.ReactionRange(state.Kind, state.Action);
                    bool audible = d < radius * radius;
                    if (audible)
                    {
                        if (audioField == null) audioField = gameObject.AddComponent<NpcSoundscape>();
                        var source = center;
                        source.y = state.Feet.Y + NpcCatalog.Get(state.Kind).Height *
                            (state.Kind.Worker() && state.Action == NpcAction.Warn ? .91f : .57f);
                        audioField.React(state, source, !actor.audible || actor.state.Action != state.Action);
                    }
                    else if (actor.audible && audioField != null) audioField.Silence(state.Id);
                    actor.audible = audible;
                }
                actor.rig.UpdateView(state, clock, world.World);
#if ENABLE_PROFILER
                if (actor.rig.Corrected) corrections.Value++;
#endif
                actor.body.Bind(state);
                if (actor.state.Id != state.Id || actor.state.Light != state.Light)
                    actor.rig.SetLight(.16f + .84f * state.Light / 15f);
                actor.state = state;
                actor.sample = sample;
            }
            stale.Clear();
            foreach (var pair in actors)
                if (pair.Value.sample != sample) stale.Add(pair.Key);
            foreach (var id in stale)
            {
                Recycle(actors[id]);
                actors.Remove(id);
            }
        }

        // Returns null when the asset is missing or invalid. The failure is cached
        // so it is logged once per appearance and LOD, not on every refresh.
        NpcRigArt ResolveModel(NpcKind kind, int variant, int lod)
        {
            var key = (kind, variant % kind.AppearanceCount(), lod);
            if (models.TryGetValue(key, out var model)) return model;
            try
            {
                model = new NpcRigArt(key.Item1, key.Item2, lod);
            }
            catch (System.Exception exception)
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Assets,
                    $"NPC field model for {kind} style {key.Item2} LOD {lod} could not be loaded; skipping actors that use it.",
                    exception, this);
                model = null;
            }
            models.Add(key, model);
            return model;
        }

        void Recycle(Actor actor)
        {
            if (actor.audible && audioField != null) audioField.Silence(actor.state.Id);
            actor.attentionFrame = -10;
            actor.rig.ReturnToPool();
            pool.Push(actor);
        }

        void RecycleAll()
        {
            StopLine();
            marks?.Hide();
            gardens?.Hide();
            gardens?.Sway(clock);
            shadows?.Draw();
            foreach (var pair in actors) Recycle(pair.Value);
            actors.Clear();
            last = -1;
        }

        void OnDisable() => RecycleAll();

        void OnDestroy()
        {
            RecycleAll();
            if (dialogue != null) Destroy(dialogue.gameObject);
            marks?.Dispose();
            gardens?.Dispose();
            shadows?.Dispose();
            models.Clear();
            if (markerMaterial != null) Destroy(markerMaterial);
            while (pool.Count > 0)
            {
                var actor = pool.Pop();
                if (actor.rig.Root != null) Destroy(actor.rig.Root.gameObject);
            }
        }
    }
}
