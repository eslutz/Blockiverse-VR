using System;
using System.Collections.Generic;
using UnityEngine;

namespace Blockiverse.Core
{
    // A temporary rig takes control while enabled. Return control to the previous
    // player when an additive scene or preview leaves.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10000)]
    public sealed class BlockiversePlayerRigAnchor : MonoBehaviour
    {
        static readonly List<BlockiversePlayerRigAnchor> Active = new();

        public event Action Relocated;

        public static bool TryGetRigTransform(out Transform rigTransform)
        {
            while (Active.Count > 0)
            {
                var anchor = Active[Active.Count - 1];
                if (anchor != null && anchor.isActiveAndEnabled)
                {
                    rigTransform = anchor.transform;
                    return true;
                }
                Active.RemoveAt(Active.Count - 1);
            }

            rigTransform = null;
            return false;
        }

        public void NotifyRelocation() => Relocated?.Invoke();

        void OnEnable()
        {
            Active.RemoveAll(anchor => anchor == null || anchor == this);
            Active.Add(this);
        }

        void OnDisable() => Active.Remove(this);
    }
}
