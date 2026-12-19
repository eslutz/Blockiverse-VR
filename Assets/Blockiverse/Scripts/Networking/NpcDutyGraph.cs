using System;
using Blockiverse.Npc;
using Unity.Behavior;
using UnityEngine;
using UnityEngine.Scripting;

namespace Blockiverse.Networking
{
    // One graph per host. It has no Update component, scene lookup, or per-frame
    // agent. The simulation only asks on a resident decision tick, after visits,
    // self-preservation, conversation and escort duties have taken precedence.
    public sealed class NpcDutyGraph : BehaviorGraph
    {
        [SerializeReference] public DutySelector selector;

        public static NpcDutyGraph CreateForHost()
        {
            var asset = Resources.Load<NpcDutyGraph>("ResidentDuties");
            if (!asset || asset.selector == null) return null;
            var instance = Instantiate(asset);
            instance.Start();
            return instance;
        }

        public bool Evaluate(NpcSimulation.DutyRequest request)
        {
            if (!IsRunning) return request.Resolve();
            selector.request = request;
            try
            {
                Tick();
                return selector.handled;
            }
            finally { selector.request = default; }
        }
    }

    [Serializable, Preserve]
    [NodeDescription(name: "Choose resident duty", category: "Blockiverse", id: "295e5776267a4358bbd2ae36a46fa880")]
    public partial class DutySelector : Composite
    {
        [NonSerialized] public NpcSimulation.DutyRequest request;
        [NonSerialized] public bool handled;
        protected override Status OnStart() => Status.Running;

        protected override Status OnUpdate()
        {
            handled = false;
            foreach (var child in Children)
            {
                if (child is not ResidentDuty task) continue;
                task.request = request;
                try { handled = StartNode(task) == Status.Success; }
                finally { task.request = default; }
                if (handled) break;
            }
            return Status.Running;
        }
    }

    [Serializable, Preserve]
    [NodeDescription(name: "Perform resident duty", category: "Blockiverse", id: "9c25343a27a846a88b58e7a104d720ad")]
    public partial class ResidentDuty : Unity.Behavior.Action
    {
        public bool useFurniture;
        [NonSerialized] public NpcSimulation.DutyRequest request;
        protected override Status OnStart() =>
            (useFurniture ? request.Rest() : request.Work()) ? Status.Success : Status.Failure;
    }
}
