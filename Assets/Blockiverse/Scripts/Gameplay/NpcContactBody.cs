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
            float height = NpcCatalog.Get(next.Kind).Height;
            if (next.Action == NpcAction.Sit) height -= .35f;
            bool human = next.Kind.Named() || next.Kind.Worker();
            bool longBody = !human && next.Kind.Motion() == NpcMotion.Walk && height >= .68f;
            shape.direction = longBody ? 2 : 1;
            shape.center = Vector3.up * (height * (longBody ? .52f : .5f));
            shape.radius = human ? .276f : Mathf.Clamp(height * (longBody ? .36f : .44f), .105f, .43f);
            shape.height = longBody ? Mathf.Clamp(height * 1.04f, .72f, 1.47f) : height;
        }
    }
}
