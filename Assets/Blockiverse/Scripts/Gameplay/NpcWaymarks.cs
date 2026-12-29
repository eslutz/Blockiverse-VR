using System;
using System.Collections.Generic;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Gameplay
{
    // One locally rendered mesh. No collider, dynamic light, voxel mutation or
    // network actor. Finished lamp designs are personal to the journal owner.
    internal sealed class NpcWaymarks : IDisposable
    {
        enum Mark { Path, Hearth, Survey, Crystal, Garden, Pack, Exit }
        readonly List<(BlockPosition, Mark)> shown = new();
        readonly List<(BlockPosition, Mark)> wanted = new();
        readonly List<BlockPosition> sources = new();
        readonly List<Vector3> points = new(1024);
        readonly List<Color32> pigments = new(1024);
        readonly List<int> indices = new(4096);
        readonly Transform owner;
        readonly Material palette;
        GameObject root;
        Mesh mesh;

        public NpcWaymarks(Transform owner, Material palette)
        {
            this.owner = owner;
            this.palette = palette;
        }

        public void Refresh(CreativeWorldManager manager, NpcProfile profile, Vector3 eye, BlockPosition survey)
        {
            wanted.Clear();
            if (profile == null || manager.Sites == null || manager.World == null) { Hide(); return; }
            var world = manager.World;
            var viewer = new BlockPosition(Mathf.FloorToInt(eye.x), Mathf.FloorToInt(eye.y), Mathf.FloorToInt(eye.z));
            for (int i = 0; i < NpcCatalog.QuestCount; i++)
            {
                var quest = (NpcQuest)i;
                if (!profile.Started(quest) || profile.Achieved(quest) || profile.Done(quest)) continue;
                if (!manager.Sites.TryFind(NpcQuestMarkers.Destination(quest), out var center)) continue;
                if (quest == NpcQuest.Beneath && (profile.trailProgress & 1) != 0 && survey != default)
                {
                    if (Distance2(viewer, survey) <= 24 * 24) wanted.Add((survey, Mark.Survey));
                    continue;
                }
                if (Distance2(viewer, center) > 32 * 32) continue;
                if (quest == NpcQuest.EmptyTable) wanted.Add((center, Mark.Pack));
                if (quest == NpcQuest.Waterline) wanted.Add((center, Mark.Survey));
                if (quest == NpcQuest.Passage && (profile.trailProgress & 2) == 0) wanted.Add((center, Mark.Exit));
                if (quest == NpcQuest.Forge) wanted.Add((Offset(center, 0, 0, -2), Mark.Hearth));
                if (!NpcQuestMarkers.HasLightPath(quest)) continue;
                for (int k = 0; k < NpcSimulation.LightPathCount; k++)
                {
                    var p = NpcQuestMarkers.Marker(center, quest, k);
                    if (world.Contains(p) && !NpcQuestMarkers.MarkerLit(world, p, quest == NpcQuest.Windows ? 0 : 1,
                        manager.SurvivalSession?.VisibleBeds)) wanted.Add((p, Mark.Path));
                }
            }
            if (profile.visit.Active && manager.SurvivalSession?.AdultSoloAvailable == true &&
                Distance2(viewer, profile.visit.At) <= 32 * 32)
                wanted.Add((profile.visit.At, Mark.Garden));
            if (profile.Done(NpcQuest.Light))
            {
                sources.Clear();
                manager.Emitters.CollectInRange(Offset(viewer, -14, -14, -14), Offset(viewer, 14, 14, 14), sources);
                var style = profile.Done(NpcQuest.Lanterns) ? Mark.Garden : Mark.Crystal;
                foreach (var p in sources)
                {
                    if (wanted.Count >= 32) break;
                    if (world.GetBlock(p) == BlockRegistry.LumenLamp && world.HasBlockChange(p) &&
                        (world.GetBlockState(p) & LightSources.Generated) == 0 &&
                        Distance2(p, viewer) <= 196 && p.Y + 1 < world.Bounds.Height &&
                        world.GetBlock(Offset(p, 0, 1, 0)) == BlockRegistry.Air) wanted.Add((p, style));
                }
            }
            bool changed = shown.Count != wanted.Count;
            for (int i = 0; !changed && i < wanted.Count; i++) changed = shown[i] != wanted[i];
            if (!changed) return;
            if (wanted.Count == 0) { Hide(); return; }
            shown.Clear();
            shown.AddRange(wanted);
            if (root == null)
            {
                root = new GameObject("Journal waymarks") { hideFlags = HideFlags.DontSave };
                root.transform.SetParent(owner, false);
                mesh = new Mesh { name = "Journal details", hideFlags = HideFlags.DontSave };
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = root.AddComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sharedMaterial = palette;
            }
            points.Clear();
            pigments.Clear();
            indices.Clear();
            foreach (var (p, mark) in wanted)
            {
                var at = root.transform.InverseTransformPoint(new Vector3(p.X + .5f, p.Y, p.Z + .5f));
                if (mark == Mark.Garden || mark == Mark.Crystal)
                {
                    var crown = at + Vector3.up * 1.08f;
                    Gem(crown, .09f, .15f, 0x5ceadc);
                    if (mark == Mark.Garden)
                        for (int k = 0; k < 6; k++)
                        {
                            var outwards = Quaternion.Euler(0, k * 60, 0) * Vector3.right;
                            Gem(crown + outwards * .14f, .065f, .08f, k % 2 == 0 ? 0xfeaf86 : 0xfbea98);
                        }
                    continue;
                }
                // Point down at the target voxel, leaving the placement ray unobstructed.
                int color = mark == Mark.Hearth ? 0xf08b62 :
                    mark is Mark.Survey or Mark.Pack or Mark.Exit ? 0x80cfe6 : 0xffdf70;
                Gem(at + Vector3.up * 1.45f, .15f, .25f, color);
                Gem(at + Vector3.up * 1.07f, .055f, .075f, color);
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetColors(pigments);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            root.SetActive(true);
        }

        public bool Aim(Ray ray, float limit, out UseVerb action, out BlockPosition cell, out Vector3 point)
        {
            action = UseVerb.None;
            cell = default;
            point = default;
            foreach (var (at, mark) in shown)
            {
                var verb = mark switch
                {
                    Mark.Pack => UseVerb.RecoverPack,
                    Mark.Exit => UseVerb.MarkExit,
                    Mark.Hearth => UseVerb.RestoreHearth,
                    _ => UseVerb.None
                };
                if (verb == UseVerb.None) continue;
                var center = new Vector3(at.X + .5f, at.Y + 1.35f, at.Z + .5f);
                var bounds = new Bounds(center, new Vector3(.36f, .72f, .36f));
                if (!InteractionAim.TryVolumeHit(bounds, ray, limit, out float distance)) continue;
                limit = distance;
                action = verb;
                cell = at;
                point = ray.GetPoint(distance);
            }
            return action != UseVerb.None;
        }

        void Gem(Vector3 center, float r, float h, int color)
        {
            int n = points.Count;
            points.Add(center + Vector3.up * h);
            points.Add(center - Vector3.up * h);
            points.Add(center + Vector3.right * r);
            points.Add(center + Vector3.forward * r);
            points.Add(center - Vector3.right * r);
            points.Add(center - Vector3.forward * r);
            var glow = new Color32((byte)(color >> 16), (byte)(color >> 8), (byte)color, 60);
            for (int i = 0; i < 6; i++) pigments.Add(glow);
            for (int i = 0; i < 4; i++)
            {
                int a = n + 2 + i, b = n + 2 + (i + 1) % 4;
                indices.Add(n); indices.Add(b); indices.Add(a);
                indices.Add(n + 1); indices.Add(a); indices.Add(b);
            }
        }

        public void Hide()
        {
            shown.Clear();
            if (root != null) root.SetActive(false);
        }

        public void Dispose()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
        }
    }
}
