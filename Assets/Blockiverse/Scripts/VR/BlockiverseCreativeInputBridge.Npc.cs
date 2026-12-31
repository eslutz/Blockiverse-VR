using System.Collections.Generic;
using Blockiverse.Networking;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Survival;
using UnityEngine;

namespace Blockiverse.VR
{
    public sealed partial class BlockiverseCreativeInputBridge
    {
        struct StrikeSample
        {
            public double Time;
            public Vector3 Point;
        }
        StrikeSample leftStrike, rightStrike;

        public static bool FindNpc(IReadOnlyList<NpcView> views, Ray ray, float limit, bool hostileOnly, out NpcView found) =>
            FindNpc(views, ray, limit, hostileOnly, out found, out _);

        static bool FindNpc(IReadOnlyList<NpcView> views, Ray ray, float limit, bool hostileOnly,
            out NpcView found, out Vector3 point, bool includeWorkers = false)
        {
            found = default;
            point = default;
            for (int i = 0; i < views.Count; i++)
            {
                var actor = views[i];
                float h = NpcCatalog.Get(actor.Kind).Height * (actor.Young ? .62f : 1);
                var p = actor.InteractionCell;
                if (actor.Action == NpcAction.Sit) h -= .35f;
                var center = new Vector3(p.X + .5f, p.Y + h / 2, p.Z + .5f);
                float width = actor.Kind.Named() ? .66f : .94f;
                var extent = new Vector3(width, h, width);
                if (actor.Action == NpcAction.Sleep)
                {
                    center.y = p.Y + .6f;
                    center.z += .25f;
                    extent = new Vector3(width, .85f, h);
                }
                if (!InteractionAim.TryVolumeHit(new Bounds(center, extent), ray, limit, out float distance)) continue;
                limit = distance;
                found = actor;
            }
            if (found.Id != 0 && (includeWorkers || !found.Kind.Worker()) && (!hostileOnly || found.Kind.Hostile()))
            {
                point = ray.GetPoint(limit);
                return true;
            }
            found = default;
            return false;
        }

        void SampleFieldGear(Blockiverse.Core.BlockiverseControllerRole role, Transform hand, double now)
        {
            bool left = role == Blockiverse.Core.BlockiverseControllerRole.Left;
            ref var sample = ref (left ? ref leftStrike : ref rightStrike);
            if (hand.parent == null) { sample = default; return; }
            Vector3 point = hand.transform.localPosition + hand.transform.localRotation * Vector3.forward * .22f;
            Vector3 travel = point - sample.Point;
            double elapsed = now - sample.Time;
            sample.Point = point;
            sample.Time = now;
            if (elapsed <= 0 || elapsed > .075 || travel.magnitude > .35f || travel.magnitude / elapsed < 1.1 ||
                now < nextSwing) return;
            Transform space = hand.transform.parent;
            var ray = new Ray(space.TransformPoint(point - travel), space.TransformDirection(travel.normalized));
            if (!FindNpc(survivalSync.VisibleNpcs, ray, travel.magnitude + .22f, true, out var target)) return;
            var context = survivalSync.DescribeUse(null, default, target, left);
            if (UseVerbResolver.Resolve(context).Trigger == UseVerb.Strike &&
                SubmitNpc(new Press(inputRig, role, ++pressOrder, UseVerb.Strike, actor: target.Id), NpcRequest.Strike))
            {
                inputRig.ReportSwing(role);
                nextSwing = now + .6;
            }
        }
    }
}
