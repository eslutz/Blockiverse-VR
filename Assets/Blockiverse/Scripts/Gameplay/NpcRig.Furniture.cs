using Blockiverse.Npc;
using Blockiverse.Voxel;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        // Keep exactly one copy of each authored prop in the pooled actor.
        // Its rigid mesh is wrist-local when held and world-aligned when set down.
        sealed class Grip
        {
            public Transform wrist;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public float placed;
            public Vector3 ground;
        }

        readonly Grip[] grips = new Grip[2];
        bool setDown;
        Vector3 surface;

        void ClearGrips()
        {
            setDown = false;
            foreach (var g in grips)
            {
                if (g == null) continue;
                g.filter.sharedMesh = null;
                g.renderer.sharedMaterial = null;
                g.renderer.enabled = false;
                g.placed = 0;
            }
        }

        void BindGrips()
        {
            for (int i = 0; i < grips.Length; i++)
            {
                var mesh = i == 0 ? rig.LeftGrip : rig.RightGrip;
                if (mesh == null && grips[i] == null) continue;
                if (grips[i] == null)
                {
                    var bone = joints[(int)(i == 0 ? Joint.LeftWrist : Joint.RightWrist)];
                    var go = new GameObject("Hand prop");
                    go.transform.SetParent(bone, false);
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    grips[i] = new Grip { filter = go.AddComponent<MeshFilter>(), renderer = renderer, wrist = bone };
                }
                var g = grips[i];
                g.renderer.enabled = mesh != null;
                g.renderer.sharedMaterial = rig.Surface;
                g.filter.sharedMesh = mesh;
                g.filter.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            }
        }

        void ResolveFurniture(NpcView actor, VoxelWorld world, ref Vector3 point, ref Quaternion rotation)
        {
            setDown = false;
            if (world == null || actor.Furniture == 0 || actor.Action is not (NpcAction.Sleep or NpcAction.Sit)) return;
            var p = RestPlace.At(actor.Feet, actor.Furniture & 15);
            bool sleep = actor.Action == NpcAction.Sleep;
            if (!RestPlace.Usable(world, p, sleep)) return;
            point = new Vector3(p.X + .5f, p.Y, p.Z + .5f);
            if (sleep)
            {
                bool roll = world.GetBlock(p) == BlockRegistry.Bedroll;
                point.y += roll ? .29f : .73f;
                float height = NpcCatalog.Get(actor.Kind).Height * (actor.Young ? .62f : 1);
                // Anchor the head at the pillow, including for shorter residents.
                point.z += roll ? height * .5f : height - .36f;
                rotation = Quaternion.Euler(-90, 0, 0);
            }
            int side = actor.Furniture >> 4;
            var desk = RestPlace.At(actor.Feet, side);
            if (!world.Bounds.Contains(desk)) return;
            var id = world.GetBlock(desk);
            if (side == 0 ? id != BlockRegistry.Air : !Furniture.IsSurface(id)) return;
            surface = new Vector3(desk.X + .5f, desk.Y + (side == 0 ? .01f : id == BlockRegistry.Table ? .79f : .95f), desk.Z + .5f);
            setDown = true;
        }

        void AnimateGrips(float delta)
        {
            for (int i = 0; i < grips.Length; i++)
            {
                var g = grips[i];
                if (g == null || !g.renderer.enabled || !setDown && g.placed == 0) continue;
                if (setDown)
                {
                    var bounds = g.filter.sharedMesh.bounds;
                    g.ground = surface + new Vector3((i == 0 ? .16f : -.16f) - bounds.center.x, -bounds.min.y, -bounds.center.z);
                }
                g.placed = Mathf.MoveTowards(g.placed, setDown ? 1 : 0, delta * 2.8f);
                float t = Mathf.SmoothStep(0, 1, g.placed);
                if (t > 0 && t < 1)
                    ReachForProp(g.wrist, g.ground, 4 * t * (1 - t));
                var arc = Vector3.up * (.48f * t * (1 - t));
                g.filter.transform.SetPositionAndRotation(Vector3.Lerp(g.wrist.position, g.ground, t) + arc,
                    Quaternion.Slerp(g.wrist.rotation, Quaternion.identity, t));
            }
        }

        // A two-bone reach, keeping the existing elbow bend plane. Clamp the
        // wrist to the arm's real length even if a fixture is removed mid-gesture.
        static void ReachForProp(Transform wrist, Vector3 target, float weight)
        {
            var elbow = wrist.parent;
            var shoulder = elbow.parent;
            var upper = elbow.position - shoulder.position;
            var lower = wrist.position - elbow.position;
            var ray = target - shoulder.position;
            float a = upper.magnitude, b = lower.magnitude;
            if (Mathf.Min(a, b) < .01f || ray.sqrMagnitude < .0001f) return;
            float reach = Mathf.Clamp(ray.magnitude, Mathf.Abs(a - b) + .001f, a + b - .001f);
            var direction = ray.normalized;
            var bend = Vector3.ProjectOnPlane(upper, direction);
            if (bend.sqrMagnitude < .0001f) return;
            float along = (a * a - b * b + reach * reach) / (2 * reach);
            var middle = direction * along + bend.normalized * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            var oldWrist = wrist.rotation;
            var q = Quaternion.FromToRotation(upper, middle);
            shoulder.rotation = Quaternion.Slerp(Quaternion.identity, q, weight) * shoulder.rotation;
            q = Quaternion.FromToRotation(wrist.position - elbow.position, target - elbow.position);
            elbow.rotation = Quaternion.Slerp(Quaternion.identity, q, weight) * elbow.rotation;
            wrist.rotation = oldWrist;
        }
    }
}
