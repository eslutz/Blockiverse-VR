using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.VR
{
    // One history per hand. All samples are relative to Camera Offset. Reproject
    // through the current parent so turning, glide and crouch contribute no speed.
    public sealed class MiningSwing
    {
        public readonly struct Hit
        {
            public readonly BlockPosition Cell;
            public readonly Vector3 Point, Previous, Normal;
            public readonly int Work;

            public Hit(BlockPosition cell, Vector3 point, Vector3 travel, Vector3 normal)
            {
                Cell = cell;
                Point = point;
                Previous = point - travel;
                Normal = normal;
                Work = MiningFormula.SwingWork(-Vector3.Dot(travel, normal) / .04f);
            }
        }

        const int Mask = BlockiverseProject.InteractionLayerMask | BlockiverseProject.PassableLayerMask;
        readonly (double time, Vector3 point)[] history = new (double, Vector3)[32];
        int count;
        bool locked;
        Vector3 impact, outward;

        public void Reset()
        {
            count = 0;
            locked = false;
        }

        // Working edges in imported mesh coordinates. Use the same rotation as
        // the equipped presenter, independent of Addressables load timing.
        public static Vector3 Offset(string tool, out float radius)
        {
            radius = .08f;
            if (string.IsNullOrEmpty(tool) || !ItemRegistry.Default.TryGetByCanonicalId(tool, out var item))
                return Vector3.zero;
            (Vector3 point, float size) = item.ToolClass switch
            {
                HarvestToolKind.Pickaxe => (new Vector3(-.206f, .31f, 0), .031f),
                HarvestToolKind.Axe => (new Vector3(-.108f, .375f, 0), .052f),
                HarvestToolKind.Sickle => (new Vector3(-.177f, .418f, 0), .043f),
                HarvestToolKind.Mallet => (new Vector3(-.08f, .385f, 0), .06f),
                HarvestToolKind.Spade => (new Vector3(0, .503f, 0), .055f),
                HarvestToolKind.Knife => (new Vector3(-.014f, .53f, 0), .025f),
                HarvestToolKind.Tiller => (new Vector3(0, .39f, 0), .075f),
                _ => (Vector3.zero, .08f)
            };
            radius = size;
            return HeldItemGeometry.ToolGripRotation(tool) * point;
        }

        public bool Sample(Transform grip, string tool, double now, out Hit hit)
        {
            hit = default;
            Transform space = grip.parent;
            Vector3 point = grip.localPosition + grip.localRotation * Offset(tool, out float radius);
            if (!float.IsFinite(point.sqrMagnitude) || space == null)
            {
                Reset();
                return false;
            }
            if (count > 0 && (now <= history[count - 1].time || now - history[count - 1].time > .075 ||
                (point - history[count - 1].point).sqrMagnitude > .35f * .35f))
                Reset();

            if (count == history.Length)
            {
                System.Array.Copy(history, 1, history, 0, --count);
            }
            history[count++] = (now, point);
            Vector3 end = space.TransformPoint(point);
            if (locked)
            {
                if (Vector3.Dot(point - impact, outward) >= .06f && !Physics.CheckSphere(end, radius, Mask, QueryTriggerInteraction.Ignore))
                    locked = false;
                return false;
            }
            if (count < 2 || now - history[0].time < .04)
                return false;

            Vector3 start = space.TransformPoint(history[count - 2].point);
            Vector3 delta = end - start;
            if (delta.sqrMagnitude < .000001f ||
                !Physics.SphereCast(start, radius, delta.normalized, out var contact, delta.magnitude, Mask, QueryTriggerInteraction.Ignore))
                return false;

            locked = true;
            impact = space.InverseTransformPoint(start + delta.normalized * contact.distance);
            outward = space.InverseTransformDirection(contact.normal);
            var chunk = contact.collider.GetComponentInParent<VoxelChunkTarget>();
            if (chunk == null || !chunk.TryGetHitBlock(contact, out var cell))
                return false;

            double when = history[count - 2].time + (now - history[count - 2].time) * contact.distance / delta.magnitude;
            bool deliberate = false;
            int window = count - 2;
            while (window > 0 && when - history[window].time < .04) --window;
            for (int i = count - 2; i >= 0 && when - history[i].time <= .18; --i)
            {
                if ((impact - history[i].point).sqrMagnitude >= .08f * .08f)
                    deliberate = true;
                if (when - history[i].time < .04)
                    continue;
                if (deliberate)
                {
                    var a = history[window];
                    var b = history[window + 1];
                    Vector3 before = Vector3.Lerp(a.point, b.point, (float)((when - .04 - a.time) / (b.time - a.time)));
                    hit = new Hit(cell, contact.point, space.TransformVector(impact - before), contact.normal);
                    return hit.Work > 0;
                }
            }
            return false;
        }
    }
}
