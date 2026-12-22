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
        double lastFieldSample;
        Vector3 fieldPoint;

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
                if (!new Bounds(center, extent).IntersectRay(ray, out float distance) ||
                    distance >= limit) continue;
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

        bool SampleFieldGear(double now)
        {
            if (FieldGear.Power(survivalSync.EquippedItem.ItemId) == 0) return false;
            if (!For(inputRig.ActingHand).Ready) { lastFieldSample = 0; return true; }
            var hand = inputRig.AnchorFor(inputRig.ActingHand);
            if (hand == null || !hand.IsTracked || hand.transform.parent == null)
            {
                lastFieldSample = 0;
                return true;
            }
            Vector3 point = hand.transform.localPosition + hand.transform.localRotation * Vector3.forward * .22f;
            Vector3 travel = point - fieldPoint;
            double elapsed = now - lastFieldSample;
            fieldPoint = point;
            lastFieldSample = now;
            if (elapsed <= 0 || elapsed > .075 || travel.magnitude > .35f || travel.magnitude / elapsed < 1.1 ||
                now < nextSwing) return true;
            Transform space = hand.transform.parent;
            var ray = new Ray(space.TransformPoint(point - travel), space.TransformDirection(travel.normalized));
            if (!FindNpc(survivalSync.VisibleNpcs, ray, travel.magnitude + .22f, true, out var target)) return true;
            var context = survivalSync.DescribeUse(null, default, target);
            if (UseVerbResolver.Resolve(context).Trigger == UseVerb.Strike &&
                SubmitNpc(new Press(inputRig, inputRig.ActingHand, ++pressOrder, UseVerb.Strike, actor: target.Id), NpcRequest.Strike))
            {
                inputRig.ReportSwing(inputRig.ActingHand);
                nextSwing = now + .6;
            }
            return true;
        }
    }
}
