using Blockiverse.Core;
using Blockiverse.Npc;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // A single solid proxy travels with the rendered rig on both host and
    // client. XRI raycasts and teleport landing checks use the same layer
    // as the character controller. There is no mineable chunk target here.
    [DisallowMultipleComponent]
    public sealed class NpcContactBody : MonoBehaviour
    {
        CapsuleCollider shape;
        public NpcView View { get; private set; }

        public static NpcContactBody Attach(Transform root)
        {
            var node = new GameObject("Actor contact");
            node.layer = BlockiverseProject.InteractionLayerIndex;
            node.transform.SetParent(root, false);
            var proxy = node.AddComponent<NpcContactBody>();
            proxy.shape = node.AddComponent<CapsuleCollider>();
            var body = node.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            return proxy;
        }

        public void Bind(NpcView next)
        {
            bool resize = View.Id == 0 || View.Kind != next.Kind || (View.Action == NpcAction.Sit) != (next.Action == NpcAction.Sit);
            View = next;
            if (!resize) return;
            // Parent scaling already accounts for juveniles. Exclude tails,
            // wing tips and held equipment from the solid volume.
            var body = new NpcFootprint(next.Kind, next.Action);
            shape.direction = body.Horizontal ? 2 : 1;
            shape.center = new Vector3(0, body.Height * (body.Horizontal ? .52f : .5f), body.Forward);
            shape.radius = body.Radius;
            shape.height = body.Horizontal ? body.Length : body.Height;
        }
    }
}
