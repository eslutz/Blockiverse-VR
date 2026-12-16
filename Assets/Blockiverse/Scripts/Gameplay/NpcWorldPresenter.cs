using System.Collections.Generic;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public interface INpcPointer
    {
        NpcView? PointedNpc { get; }
    }

    [DisallowMultipleComponent]
    public sealed class NpcWorldPresenter : MonoBehaviour
    {
        sealed class Actor
        {
            public NpcRig rig;
            public NpcView state;
            public int lod;
            public float nextPose;
            public long sample;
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
        NpcContactShadows shadows;
        long last = -1;
        float clock;

        public int VisibleCount => actors.Count;

        public void Bind(CreativeWorldManager context)
        {
            world = context;
            last = -1;
            viewer = null;
            RecycleAll();
        }

        void LateUpdate()
        {
            if (world == null || BlockiverseRuntimeState.InTitleWorld || world.GameMode != WorldGameMode.Survival)
            {
                if (last >= 0 || actors.Count != 0) RecycleAll();
                return;
            }
            if (sync != world.SurvivalSession)
            {
                RecycleAll();
                sync = world.SurvivalSession;
            }
            if (sync == null)
            {
                if (last >= 0 || actors.Count != 0) RecycleAll();
                return;
            }
            if (viewer == null) viewer = BlockiverseWorldPresentation.ResolveLocalViewer(world);
            if (viewer == null) return;
            if (!BlockiverseRuntimeState.IsGamePaused) clock += Time.deltaTime;

            long sample = sync.ActorSample;
            if (sample != last)
            {
                last = sample;
                Refresh(sample);
            }
            if (BlockiverseRuntimeState.IsGamePaused) return;
            foreach (var entry in actors)
            {
                var actor = entry.Value;
                if (actor.nextPose <= clock)
                {
                    float interval = actor.lod == 0 ? 0 : actor.lod == 1 ? 1 / 24f : 1 / 10f;
                    actor.rig.Animate(clock, Mathf.Max(interval, Time.deltaTime));
                    actor.nextPose = clock + interval;
                }
                if (actor.lod < 2)
                {
                    shadows ??= new NpcContactShadows(transform);
                    shadows.Add(world, actor.state, actor.rig.Root.position);
                }
            }
            shadows?.Draw();
        }

        void Refresh(long sample)
        {
            var views = sync.VisibleNpcs;
            var eye = viewer.transform.position;
            if (markerMaterial == null && sync.Journal?.accepted > 0)
            {
                var shader = Resources.Load<Shader>("LivingPalette");
                if (shader != null) markerMaterial = new Material(shader) { hideFlags = HideFlags.DontSave };
            }
            if (markerMaterial != null && (marks != null || sync.Journal?.accepted > 0))
            {
                marks ??= new NpcWaymarks(transform, markerMaterial);
                marks.Refresh(world, sync.Journal, eye, sync.SurveyPoint);
            }
            for (int i = 0; i < views.Count; i++)
            {
                var state = views[i];
                Vector3 center = new(state.Feet.X + .5f, state.Feet.Y + .8f, state.Feet.Z + .5f);
                float d = (center - eye).sqrMagnitude;
                if (d > 42 * 42) continue;
                int lod = d <= 8 * 8 ? 0 : d <= 20 * 20 ? 1 : 2;
                if (!actors.TryGetValue(state.Id, out var actor))
                {
                    actor = pool.Count != 0 ? pool.Pop() : new Actor { rig = new NpcRig(transform) };
                    actor.rig.Root.gameObject.SetActive(true);
                    actor.nextPose = 0;
                    actor.state = default;
                    actors.Add(state.Id, actor);
                }
                if (actor.state.Id != state.Id || actor.lod != lod || actor.state.Kind != state.Kind ||
                    actor.state.Variant != state.Variant)
                {
                    var key = (state.Kind, state.Variant % state.Kind.AppearanceCount(), lod);
                    if (!models.TryGetValue(key, out var model))
                    {
                        model = new NpcRigArt(key.Item1, key.Item2, lod);
                        models.Add(key, model);
                    }
                    actor.rig.SetModel(model);
                    actor.lod = lod;
                }
                if (actor.state.Action != state.Action && d < 22 * 22)
                {
                    if (audioField == null) audioField = gameObject.AddComponent<NpcSoundscape>();
                    audioField.React(state, center);
                }
                actor.rig.UpdateView(state, clock);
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

        void Recycle(Actor actor)
        {
            actor.rig.ReturnToPool();
            pool.Push(actor);
        }

        void RecycleAll()
        {
            marks?.Hide();
            shadows?.Draw();
            foreach (var pair in actors) Recycle(pair.Value);
            actors.Clear();
            last = -1;
        }

        void OnDisable() => RecycleAll();

        void OnDestroy()
        {
            RecycleAll();
            marks?.Dispose();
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
