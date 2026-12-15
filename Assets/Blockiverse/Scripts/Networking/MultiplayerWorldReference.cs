using UnityEngine;

namespace Blockiverse.Networking
{
    // Interface references do not participate in Unity's destroyed-object check.
    // Use only the authored manager or an explicit runtime binding. The network
    // root can outlive its scene and must never adopt a neighboring world.
    internal struct MultiplayerWorldReference
    {
        IMultiplayerWorldContext current;

        public void Bind(ref MonoBehaviour serialized, IMultiplayerWorldContext manager)
        {
            current = manager;
            serialized = manager as MonoBehaviour;
        }

        public IMultiplayerWorldContext Resolve(MonoBehaviour serialized)
        {
            current ??= serialized as IMultiplayerWorldContext;
            return current is Object component && component == null ? null : current;
        }
    }
}
