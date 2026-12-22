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
        public Vector3 Point, Normal;
        public bool Visible;
        public string Response;
        public bool Refused;
        public BlockHarvestResult Harvest;
        public BlockId? Ghost;
        public ItemId Pickup;
        // The stack can be beside the palm or off the centre of the ray.
        public Vector3 PickupOrigin;
        public BlockPosition? Contact;
        public float Progress;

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
