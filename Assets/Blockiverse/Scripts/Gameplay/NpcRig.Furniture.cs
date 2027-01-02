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
            public Quaternion resting;
        }

        readonly Grip[] grips = new Grip[2];
        bool setDown;
        Vector3 surface;
        bool reclined, bedTransition;
        const float HipSupport = .113f;
        float pillowRise;
        float bedProgress, startProgress;
        Vector3 bedAnchor, approachAnchor;
        Quaternion bedRotation, approachRotation;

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
            reclined = false;
            if (world == null || actor.Furniture == 0 || actor.Action is not (NpcAction.Sleep or NpcAction.Sit)) return;
            var p = RestPlace.At(actor.Feet, actor.Furniture & 15);
            bool sleep = actor.Action == NpcAction.Sleep;
            if (!RestPlace.Usable(world, p, sleep)) return;
            point = new Vector3(p.X + .5f, p.Y, p.Z + .5f);
            if (sleep)
            {
                bool roll = world.GetBlock(p) == BlockRegistry.Bedroll;
                reclined = true;
                pillowRise = (roll ? FurnitureGeometry.RollPillowRise : FurnitureGeometry.PillowRise) / 16f;
                point.y += (roll ? FurnitureGeometry.RollTop : FurnitureGeometry.MattressTop) / 16f + HipSupport;
                // Centre the skull, not the crown, over the pillow. Allow room for
                // the headboard and foot rail even on taller rigs.
                float height = NpcCatalog.Get(actor.Kind).Height;
                float crown = .5f * (height - rig.Pivots[(int)Joint.Head].y);
                float center = (roll ? FurnitureGeometry.RollPillowCenter : FurnitureGeometry.PillowCenter) / 16f;
                float offset = center - .5f + (roll ? -1 : 1) * (height - crown) * (actor.Young ? .62f : 1);
                int facing = world.GetBlockState(p) & BlockState.StairMask;
                var axis = BlockState.StairDirection(facing);
                point += new Vector3(axis.X * offset, 0, axis.Z * offset);
                rotation = Quaternion.Euler(0, facing * 45 + (roll ? 180 : 0), 0) * Quaternion.Euler(-90, 0, 0);
            }
            int side = actor.Furniture >> 4;
            var desk = RestPlace.At(actor.Feet, side);
            if (!world.Contains(desk)) return;
            var id = world.GetBlock(desk);
            if (side == 0 ? id != BlockRegistry.Air : !Furniture.IsSurface(id)) return;
            surface = new Vector3(desk.X + .5f, desk.Y + (side == 0 ? .01f : id == BlockRegistry.Table ? .79f : .95f), desk.Z + .5f);
            setDown = true;
        }

        void BeginBedMotion(bool immediate, bool wasReclined)
        {
            if (reclined)
            {
                bedAnchor = to;
                bedRotation = look;
            }
            if (immediate)
            {
                bedProgress = reclined ? 1 : 0;
                bedTransition = false;
                foreach (var g in grips)
                    if (g != null) g.placed = setDown ? 1 : 0;
                return;
            }
            if (!reclined && !wasReclined && !bedTransition) return;
            // A changed destination while waking still starts at the current
            // mattress pose, never at a fully upright pose through the headboard.
            if (!bedTransition || !reclined)
            {
                approachAnchor = reclined ? from : to;
                approachRotation = reclined ? Root.rotation : look;
            }
            startProgress = bedProgress;
            bedTransition = true;
            moveTime = Mathf.Max(.12f, (reclined ? .76f : .48f) *
                (reclined ? 1 - startProgress : startProgress));
        }

        void MoveToBedEdge(float t)
        {
            bedProgress = Mathf.Lerp(startProgress, reclined ? 1 : 0, t);
            float sit = Mathf.SmoothStep(0, 1, bedProgress / .46f);
            float lie = Mathf.SmoothStep(0, 1, (bedProgress - .46f) / .54f);
            Quaternion upright = bedRotation * Quaternion.Euler(90, 0, 0);
            Quaternion facing = Quaternion.Slerp(approachRotation, upright, sit);
            Quaternion pose = Quaternion.Slerp(facing, bedRotation, lie);
            // Pivot around the pelvis so the upper body stays inside the clear
            // volume between the headboard and foot of the bed.
            Vector3 hip = Vector3.up * (rig.Pivots[(int)Joint.LeftLeg].y * Root.localScale.x);
            Vector3 pelvis = bedAnchor + bedRotation * hip;
            Vector3 edge = Vector3.ProjectOnPlane(approachAnchor - pelvis, Vector3.up);
            pelvis += Vector3.ClampMagnitude(edge, .25f) * (1 - lie);
            Vector3 point = Vector3.Lerp(approachAnchor, pelvis - pose * hip, sit);
            Root.SetPositionAndRotation(point, pose);
            if (t >= 1) bedTransition = false;
        }

        void PoseReclining(float progress, float time)
        {
            float sit = Mathf.SmoothStep(0, 1, progress / .46f);
            float lie = Mathf.SmoothStep(0, 1, (progress - .46f) / .54f);
            float bend = 86 * sit * (1 - lie);
            joints[(int)Joint.Root].localPosition = Vector3.zero;
            float tuck = Mathf.Lerp(7, 32, Mathf.InverseLerp(1.64f, 1.88f, rig.Mesh.bounds.size.y)) * lie;
            RestLeg(Joint.LeftLeg, Joint.LeftFoot, Joint.LeftAnkle, -3 * sit, bend, tuck, lie);
            RestLeg(Joint.RightLeg, Joint.RightFoot, Joint.RightAnkle, 3 * sit, bend, tuck * .9f, lie);
            // In the reclined frame local +Z is up. Lift the shoulder girdle
            // toward the pillow so the neck supports the skull without stretching.
            var back = rig.Pivots[(int)Joint.Back];
            var neck = BindOffset(Joint.Head);
            // Hair support is measured in mesh space, while the neck
            // rotation moves the head pivot. Include that authored offset.
            float rise = pillowRise - HipSupport + NpcRigArt.HeadSupport +
                rig.Pivots[(int)Joint.Head].z - back.z;
            float radius = Mathf.Max(.2f, new Vector2(neck.y, neck.z).magnitude);
            float incline = lie * (Mathf.Asin(Mathf.Clamp(rise / radius, -.9f, .9f)) -
                Mathf.Atan2(neck.z, neck.y)) * Mathf.Rad2Deg;
            // Let the chest and its weighted blanket rise together. Keep
            // the skull still at the pillow as the shoulders move.
            float breath = .008f * lie * (.5f + .5f * Mathf.Sin(time * 1.39f));
            Rotate(Joint.Back, incline);
            joints[(int)Joint.Back].localPosition = BindOffset(Joint.Back) + Vector3.forward * breath;
            joints[(int)Joint.Head].localPosition = neck - Quaternion.Euler(-incline, 0, 0) * Vector3.forward * breath;
            Rotate(Joint.Trim, (rig.Pivots[(int)Joint.Trim].z < 0 ? 3 : -2) * lie);
            Rotate(Joint.Head, -incline, 0, 4 * lie);
            RelaxArm(true, 0, sit);
            RelaxArm(false, 0, sit);
            if (lie > 0)
            {
                RestArm(true, lie);
                RestArm(false, lie);
            }
            joints[(int)Joint.Eyes].localScale = new Vector3(1, Mathf.Lerp(1, .04f, lie), 1);
        }

        // In a supine pose local Z is height above the mattress. Mirroring
        // the thigh angle at the shin leaves the heels suspended at hip height.
        // Solve the actual bind chain to put the heel on the bedding.
        void RestLeg(Joint thigh, Joint shin, Joint ankle, float spread, float bend, float tuck, float lie)
        {
            var knee = rig.Pivots[(int)thigh] + Quaternion.Euler(-tuck, 0, 0) * BindOffset(shin);
            var calf = BindOffset(ankle);
            float heel = rig.Pivots[(int)ankle].y;
            float drop = knee.z + HipSupport - heel;
            float length = Mathf.Sqrt(calf.y * calf.y + calf.z * calf.z);
            float pitch = Mathf.Rad2Deg * (Mathf.Asin(Mathf.Clamp(drop / Mathf.Max(.01f, length), -1, 1))
                + Mathf.Atan2(calf.z, -calf.y)) * lie;
            Rotate(thigh, -bend - tuck, spread);
            Rotate(shin, bend + tuck + pitch);
            Rotate(ankle, -pitch);
        }

        void RestArm(bool left, float weight)
        {
            Joint arm = left ? Joint.LeftArm : Joint.RightArm;
            Joint elbow = left ? Joint.LeftHand : Joint.RightHand;
            Joint wrist = left ? Joint.LeftWrist : Joint.RightWrist;
            var torso = joints[(int)Joint.Back].localRotation;
            var shoulder = rig.Pivots[(int)Joint.Back] + torso * BindOffset(arm);
            // The upper arm rests outside the sleeve. The forearm bends slightly
            // inward. Solve each direction using the actual bind length and keep
            // the hand aligned with the arm, including horizontal carrying grips.
            float side = left ? -1 : 1;
            var upper = Towards(BindOffset(elbow), side * .292f - shoulder.x, -.053f - shoulder.z);
            var lower = Towards(BindOffset(wrist), -side * .041f, -.012f);
            Blend(arm, Quaternion.Inverse(torso) * upper);
            Blend(elbow, Quaternion.Inverse(upper) * lower);
            float held = Mathf.Abs(BindOffset(wrist).normalized.z);
            var relaxed = Quaternion.Slerp(Quaternion.Inverse(lower), Quaternion.identity,
                Mathf.SmoothStep(0, 1, (held - .52f) / .36f));
            Blend(wrist, relaxed * Quaternion.Euler(3, side * 16, -side * 5));

            void Blend(Joint joint, Quaternion pose)
            {
                var bone = joints[(int)joint];
                bone.localRotation = Quaternion.Slerp(bone.localRotation, pose, weight);
            }

            static Quaternion Towards(Vector3 bind, float x, float z)
            {
                float y = -Mathf.Sqrt(Mathf.Max(.001f, bind.sqrMagnitude - x * x - z * z));
                return Quaternion.FromToRotation(bind, new Vector3(x, y, z));
            }
        }

        // Authored carrying, resting-on-hip and tool poses have different bind
        // directions. Solve in the parent's space to keep both forearms relaxed.
        void RelaxArm(bool left, float swing, float weight)
        {
            var arm = left ? Joint.LeftArm : Joint.RightArm;
            var elbow = left ? Joint.LeftHand : Joint.RightHand;
            var wrist = left ? Joint.LeftWrist : Joint.RightWrist;
            var bind = rig.Pivots;
            var down = new Vector3(left ? -.08f : .08f, -1, 0);
            var upper = Quaternion.Euler(swing, 0, 0) *
                Quaternion.FromToRotation(bind[(int)elbow] - bind[(int)arm], down);
            var lower = Quaternion.Euler(swing - 9, 0, 0) *
                Quaternion.FromToRotation(bind[(int)wrist] - bind[(int)elbow], Vector3.down);
            var a = joints[(int)arm];
            var b = joints[(int)elbow];
            a.localRotation = Quaternion.Slerp(a.localRotation, upper, weight);
            b.localRotation = Quaternion.Slerp(b.localRotation, Quaternion.Inverse(upper) * lower, weight);
            joints[(int)wrist].localRotation = Quaternion.Slerp(joints[(int)wrist].localRotation,
                Quaternion.Inverse(lower), weight);
        }

        void FinishPose(float delta, float age)
        {
            AnimateGrips(delta);
            AnimateImplements(age);
        }

        void AnimateGrips(float delta)
        {
            for (int i = 0; i < grips.Length; i++)
            {
                var g = grips[i];
                if (g == null || !g.filter.sharedMesh) continue;
                bool lantern = rig.Kind == NpcKind.Nell && i == 0;
                // Only the lantern is left out while sleeping. Keep the
                // placement transform current on hidden props for waking.
                g.renderer.enabled = !view.Refueling && (lantern || bedProgress < .89f);
                if (!setDown && g.placed == 0) continue;
                if (setDown)
                {
                    var bounds = g.filter.sharedMesh.bounds;
                    bool longTool = !lantern && bounds.size.y > 1.8f * Mathf.Max(bounds.size.x, bounds.size.z);
                    g.resting = longTool ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
                    float support = longTool ? bounds.extents.x : bounds.extents.y;
                    g.ground = surface + new Vector3(longTool ? 0 : i == 0 ? .16f : -.16f, support,
                        longTool ? i == 0 ? .16f : -.16f : 0) - g.resting * bounds.center;
                }
                g.placed = Mathf.MoveTowards(g.placed, setDown ? 1 : 0, delta * 2.8f);
                float t = Mathf.SmoothStep(0, 1, g.placed);
                if (t > 0 && t < 1)
                    ReachForProp(g.wrist, g.ground, 4 * t * (1 - t));
                var arc = Vector3.up * (.48f * t * (1 - t));
                g.filter.transform.SetPositionAndRotation(Vector3.Lerp(g.wrist.position, g.ground, t) + arc,
                    Quaternion.Slerp(g.wrist.rotation, g.resting, t));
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
