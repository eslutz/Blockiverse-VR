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
            public float refreshLightAt;
            public bool audible;
            public NpcSoundscape.Incidental incidental;
            public bool casting;
            public float sky;
            public float nextPose, posedAt;
            public long sample;
            public int attentionFrame = -10;
            public float attentionStart;
            public bool hearing, thinking;
        }

        readonly Dictionary<int, Actor> actors = new();
        readonly Stack<Actor> pool = new();
        readonly List<int> stale = new();
        sealed class Model
        {
            public NpcAsset<FieldModel> asset;
            public NpcAsset<AudioClip> warning;
            public readonly NpcRigArt[] tiers = new NpcRigArt[3];
            public bool waiting, failed;
            public long seen;
        }

        readonly Dictionary<(NpcKind, int), Model> models = new();
        readonly List<(NpcKind, int)> obsolete = new();
        int waitingModels;
        public int ResidentModelCount => models.Count;
        public static int ResidentResourceCount => NpcAsset<FieldModel>.ResourceCount +
            NpcAsset<AudioClip>.ResourceCount + NpcAsset<TextAsset>.ResourceCount;
        MultiplayerSurvivalSync sync;
        CreativeWorldManager world;
        Camera viewer;
        Material markerMaterial;
        NpcSoundscape audioField;
        public (NpcKind Kind, string Text, float Progress) Caption =>
            speaker == 0 && audioField != null ? audioField.AmbientCaption : Speech;
        NpcWaymarks marks;
        GardenPresentation gardens;
        GlowwickLightManager lights;
        NpcContactShadows shadows;
        // Rank only on replicated samples, never per eye or per rendered frame.
        // Keep close ties stable when a crowd is moving around the viewer.
        public const int MaxNearbyCasters = 4;
        readonly Actor[] casters = new Actor[MaxNearbyCasters];
        readonly float[] casterScores = new float[MaxNearbyCasters];
        long last = -1;
        long lastViewRevision, refreshPass;
        float clock;

        public int VisibleCount => actors.Count;
        public int ShadowCasterCount
        {
            get
            {
                int count = 0;
                foreach (var actor in actors.Values) if (actor.casting) count++;
                return count;
            }
        }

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
            lights = GetComponent<GlowwickLightManager>();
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

            if (lights != null) lights.RefreshStakes(sync.GardenRevision, sync.VisibleBeds);
            long sample = sync.ActorSample;
            if (sample != last || lastViewRevision != sync.LocalViewRevision || ModelCompleted())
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
            if (!actors.TryGetValue(actor, out var person) || person.state.Action == NpcAction.Sleep) return;
            int frame = Time.frameCount;
            if (person.attentionFrame == frame && !speechDetected && !waiting) return;
            if (person.hearing != speechDetected || person.thinking != waiting || person.attentionFrame < frame - 1)
                person.attentionStart = clock;
            person.attentionFrame = frame;
            person.hearing = speechDetected;
            person.thinking = waiting;
        }

        static readonly ProfilerMarker SyncMarker = new("Blockiverse.Npc.SyncViews");
        static readonly ProfilerMarker SpeakerMarker = new("Blockiverse.Npc.Speaker");
        static readonly ProfilerMarker PoseMarker = new("Blockiverse.Npc.Present");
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
            using (SyncMarker.Auto())
                if (!SyncViews()) return;
            if (!BlockiverseRuntimeState.IsGamePaused) clock += Time.deltaTime;
#if ENABLE_PROFILER
            poseAge.Value = movement.Value = contacts.Value = speechDrift.Value = 0;
#endif
            using (SpeakerMarker.Auto()) AnimateSpeaker();
            if (BlockiverseRuntimeState.IsGamePaused) return;
            Vector3 eye = viewer.transform.position;
            foreach (var entry in actors)
            {
                var actor = entry.Value;
                if (entry.Key != speaker || waitingForLine)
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
                        (actor.rig.Root.position - eye).sqrMagnitude <
                        NpcSoundscape.FootfallRange * NpcSoundscape.FootfallRange)
                        audioField.Footfall(actor.state, actor.rig.Root.position, world.World);
                }
                if (actor.nextPose <= clock && (entry.Key != speaker || waitingForLine))
                {
                    float interval = actor.lod == 0 ? 0 : actor.lod == 1 ? 1 / 24f : 1 / 10f;
                    float poseDelta = Mathf.Max(clock - actor.posedAt, Time.deltaTime);
                    actor.posedAt = clock;
                    if (actor.state.Kind == NpcKind.Tuftback && actor.state.Action == NpcAction.Rest)
                        actor.rig.ObserveWhileResting(eye, poseDelta);
                    NpcMood? mood = actor.lod == 0 && actor.state.Kind.Named() && sync.Journal != null &&
                        actor.state.Action != NpcAction.Sleep ? sync.Journal.Feelings(actor.state.Kind).mood : null;
                    if (actor.attentionFrame == Time.frameCount && mood.HasValue)
                        actor.rig.Attend(actor.state.Kind, eye, clock, clock - actor.attentionStart,
                            mood.Value, actor.hearing, actor.thinking, poseDelta);
                    else
                    {
                        actor.rig.PoseBody(clock, poseDelta, mood);
                        if (actor.audible && audioField != null && speaker == 0)
                            audioField.AnimateCall(actor.state, actor.rig,
                                (actor.rig.Root.position - eye).sqrMagnitude);
                    }
                    // Preserve fractional cadence through ordinary frame jitter.
                    actor.nextPose = actor.nextPose > 0 && actor.nextPose + interval > clock
                        ? actor.nextPose + interval : clock + interval;
                }
                if (actor.lod == 0 && gardens != null)
                    gardens.Pass(actor.rig.Root, actor.state.Kind, clock);
                if (actor.lod < 2 && !actor.casting)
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

        // Feet remains in the aisle. A nearby lantern can reach the lower
        // half of a bed while the pillow is occluded by the headboard.
        public static Vector2 ActorLight(CreativeWorldManager world, NpcView actor)
        {
            if (actor.Action != NpcAction.Sleep || actor.Furniture == 0 ||
                !RestPlace.Usable(world.World, actor.InteractionCell, true))
                return world.PresentationLight(actor.Feet);
            var head = actor.InteractionCell;
            var foot = Furniture.SleepFoot(head, world.World.GetBlock(head));
            var light = world.PresentationLight(head);
            Include(head + new BlockPosition(0, 1, 0));
            Include(foot);
            Include(foot + new BlockPosition(0, 1, 0));
            return light;

            void Include(BlockPosition cell)
            {
                Vector2 sample = world.PresentationLight(cell);
                light.x = Mathf.Max(light.x, sample.x);
                if (Mathf.Abs(sample.y) > Mathf.Abs(light.y)) light.y = sample.y;
            }
        }

        public static bool CanCastShadow(NpcKind kind, int lod, float sky) =>
            lod == 0 && sky > VoxelLightSampler.CaveEntranceLight &&
            (kind.Named() || kind.Worker() || kind.Motion() == NpcMotion.Walk &&
            NpcCatalog.Get(kind).Height >= .5f);

        void RankCaster(Actor actor, float distanceSquared)
        {
            if (!CanCastShadow(actor.state.Kind, actor.lod, actor.sky)) return;
            float score = distanceSquared * (actor.casting ? .90f : 1f);
            int slot = casters.Length;
            while (slot > 0 && (casters[slot - 1] == null || score < casterScores[slot - 1]))
            {
                if (slot < casters.Length)
                {
                    casters[slot] = casters[slot - 1];
                    casterScores[slot] = casterScores[slot - 1];
                }
                slot--;
            }
            if (slot == casters.Length) return;
            casters[slot] = actor;
            casterScores[slot] = score;
        }

        void Refresh(long sample)
        {
            System.Array.Clear(casters, 0, casters.Length);
            // At twilight and on a dark moon the lighting cycle can turn the
            // shared map off. Keep the contact mark while the map is absent.
            var keyLight = RenderSettings.sun;
            bool sharedShadow = keyLight != null && keyLight.isActiveAndEnabled &&
                keyLight.shadows != LightShadows.None && keyLight.shadowStrength > 0;
            var views = sync.VisibleNpcs;
            var eye = viewer.transform.position;
            NpcKind? closest = null;
            float closestSquared = NearDetailRange * NearDetailRange;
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
                gardens.Refresh(sync.GardenRevision, sync.VisibleBeds, world.Sites, world);
            }
            for (int i = 0; i < views.Count; i++)
            {
                var state = views[i];
                Vector3 center = new(state.Feet.X + .5f, state.Feet.Y + .8f, state.Feet.Z + .5f);
                float d = (center - eye).sqrMagnitude;
                if (d > NpcCatalog.ViewRadius * NpcCatalog.ViewRadius) continue;
                if (state.Kind.Named() && d < closestSquared)
                {
                    closest = state.Kind;
                    closestSquared = d;
                }
                bool known = actors.TryGetValue(state.Id, out var actor);
                int lod = DetailLevel(d, known && actor.state.Id == state.Id ? actor.lod : -1);
                // Resolve the field model before activating anything, so a missing
                // or invalid asset skips this actor instead of showing a rig with no
                // mesh. A known actor that fails is left unsampled and recycled below.
                var model = ResolveModel(state.Kind, state.Variant, lod, sample);
                if (model == null) continue;
                if (known && actor.state.Kind != state.Kind)
                {
                    if (actor.audible && audioField != null) audioField.Silence(state.Id);
                    actor.incidental = default;
                    actor.audible = false;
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
                    actor.incidental = default;
                    actors.Add(state.Id, actor);
                }
                if (!known || actor.state.Id != state.Id || actor.lod != lod || actor.state.Kind != state.Kind ||
                    actor.state.Variant != state.Variant)
                {
                    actor.rig.SetModel(model);
                    actor.lod = lod;
                    // SetModel returns the joints to the bind pose. Pose on this frame.
                    actor.nextPose = 0;
                }
                actor.rig.UpdateView(state, clock, world.World, sync.ActorSample);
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
                        if (speaker == 0 && actor.attentionFrame < Time.frameCount - 1)
                            audioField.Consider(state, source, d, ref actor.incidental, actor.rig.Ashore);
                    }
                    else if (actor.audible && audioField != null) audioField.Silence(state.Id);
                    actor.audible = audible;
                }
#if ENABLE_PROFILER
                if (actor.rig.Corrected) corrections.Value++;
#endif
                actor.body.Bind(state);
                // Perception has its own discrete darkness threshold. Rendering
                // must use current URP daylight and separately occluded local pools.
                if (actor.state.Id != state.Id || actor.state.Light != state.Light || actor.state.Action != state.Action ||
                    actor.state.Furniture != state.Furniture || !actor.state.Feet.Equals(state.Feet) || clock >= actor.refreshLightAt)
                {
                    Vector2 local = ActorLight(world, state);
                    actor.sky = local.x;
                    actor.rig.SetLight(local.x, local.y);
                    actor.refreshLightAt = clock + .65f + (i % 5) * .08f;
                }
                actor.state = state;
                actor.sample = sample;
                if (sharedShadow) RankCaster(actor, d);
            }
            stale.Clear();
            foreach (var pair in actors)
            {
                var actor = pair.Value;
                if (actor.sample != sample) stale.Add(pair.Key);
                else
                {
                    bool selected = System.Array.IndexOf(casters, actor) >= 0;
                    if (selected == actor.casting) continue;
                    actor.casting = selected;
                    actor.rig.Skin.shadowCastingMode = selected
                        ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
            foreach (var id in stale)
            {
                Recycle(actors[id]);
                actors.Remove(id);
            }
            TrimModels(sample);
            PrepareSpeech(closest);
        }

        bool ModelCompleted()
        {
            if (waitingModels == 0) return false;
            foreach (var entry in models.Values)
                if (entry.waiting && entry.asset.Ready) return true;
            return false;
        }

        void TrimModels(long keep)
        {
            obsolete.Clear();
            foreach (var pair in models)
                if (pair.Value.seen != keep) obsolete.Add(pair.Key);
            foreach (var key in obsolete)
            {
                var entry = models[key];
                if (entry.waiting) waitingModels--;
                entry.warning?.Dispose();
                entry.asset.Dispose();
                models.Remove(key);
            }
        }

        // One imported resource owns all three distance tiers. A completion
        // causes a fresh view lookup, never a callback into a recycled rig.
        NpcRigArt ResolveModel(NpcKind kind, int variant, int lod, long sample)
        {
            var key = (kind, variant % kind.AppearanceCount());
            if (!models.TryGetValue(key, out var entry))
            {
                var path = NpcRigArt.ModelPath(kind, key.Item2);
                entry = new Model { asset = new NpcAsset<FieldModel>(path), waiting = true };
                // Warm urgent sounds at sight range, before the shorter hearing
                // range. Nearby appearances lease the same imported recording.
                if (kind.Hostile())
                    entry.warning = new NpcAsset<AudioClip>(NpcSoundscape.Recording(kind, NpcAction.Telegraph));
                models.Add(key, entry);
                waitingModels++;
            }
            entry.seen = sample;
            if (entry.failed || !entry.asset.Ready) return null;
            if (entry.waiting)
            {
                waitingModels--;
                entry.waiting = false;
            }
            try
            {
                return entry.tiers[lod] ??= new NpcRigArt(kind, key.Item2, lod, entry.asset.Value);
            }
            catch (System.Exception exception)
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Assets,
                    $"NPC field model for {kind} style {key.Item2} LOD {lod} could not be loaded; skipping actors that use it.",
                    exception, this);
                entry.failed = true;
                return null;
            }
        }

        void Recycle(Actor actor)
        {
            actor.casting = false;
            actor.rig.Skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (actor.audible && audioField != null) audioField.Silence(actor.state.Id);
            actor.attentionFrame = -10;
            actor.rig.ReturnToPool();
            pool.Push(actor);
        }

        void RecycleAll()
        {
            StopLine();
            PrepareSpeech(null);
            marks?.Hide();
            gardens?.Hide();
            if (lights != null) lights.ClearStakes();
            gardens?.Sway(clock);
            shadows?.Draw();
            foreach (var pair in actors) Recycle(pair.Value);
            actors.Clear();
            TrimModels(-1);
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
            if (markerMaterial != null) Destroy(markerMaterial);
            while (pool.Count > 0)
            {
                var actor = pool.Pop();
                if (actor.rig.Root != null) Destroy(actor.rig.Root.gameObject);
            }
        }
    }
}
