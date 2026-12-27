using System;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // The UI assembly and the VR bridge share only this view. UI never
    // re-runs a physics query to decide what the buttons mean.
    public interface IInteractionAim
    {
        InteractionAim ReadAim(BlockiverseControllerRole hand);
        event Action<InteractionAim> AimFeedback;
    }

    public struct InteractionAim
    {
        public UseContext Context;
        public UseDecision Decision;
        public CreativeTool Tool;
        // The same resolved contact drives the reticle on every surface. Point
        // can also be a floating prompt when no pointer contact exists.
        public Vector3? HitPoint;
        // Optional model socket for a passive label. Never a ray contact.
        public Vector3? FoodContact;
        public Vector3 Point, Normal;
        public bool Visible;
        public string Response;
        public bool Refused;
        public BlockHarvestResult Harvest;
        public BlockId? Ghost;
        public int PlacementState;
        public ItemId Pickup;
        // The stack can be beside the palm or off the centre of the ray.
        public Vector3 PickupOrigin;
        public BlockPosition? Contact;
        public float Progress;

        // XRI supplies the nearest physical obstruction. Logical targets can
        // only shorten that segment. PhysX misses a collider enclosing the
        // controller and Bounds.IntersectRay can return a negative entry there.
        // Use the midpoint of the visible interior, never a hit behind the hand.
        public static bool TryVolumeHit(in Bounds volume, Ray ray, float limit, out float distance)
        {
            if (!volume.Contains(ray.origin))
                return volume.IntersectRay(ray, out distance) && distance > 0 && distance < limit;

            float outside = volume.size.magnitude + .01f;
            var reverse = new Ray(ray.GetPoint(outside), -ray.direction);
            distance = 0;
            if (!volume.IntersectRay(reverse, out float back)) return false;
            distance = .5f * Mathf.Min(outside - back, limit);
            return distance > 0;
        }

        public BlockPosition? Outline => Contact ??
            (Context.Solid.HasValue && Context.Drop == 0 ? Context.TakeTarget : (BlockPosition?)null);

        public bool SameTarget(in InteractionAim other)
        {
            if (!Visible || !other.Visible) return false;
            if (Context.Drop != 0 || other.Context.Drop != 0)
                return Context.Drop == other.Context.Drop;
            if (Context.Actor.HasValue || other.Context.Actor.HasValue)
                return Context.Actor?.Id == other.Context.Actor?.Id;
            if (Context.Site != UseVerb.None || other.Context.Site != UseVerb.None)
                return Context.Site == other.Context.Site;
            if (Contact.HasValue || other.Contact.HasValue)
                return Outline.HasValue && Outline == other.Outline;
            if (Context.Block.HasValue || other.Context.Block.HasValue)
                return Context.Block == other.Context.Block && Context.Target == other.Context.Target;
            return Context.PanelOpen && other.Context.PanelOpen;
        }
    }
}
