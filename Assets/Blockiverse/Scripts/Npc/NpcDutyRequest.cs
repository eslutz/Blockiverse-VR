using System;
using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        public Func<DutyRequest, bool> ChooseDuty { get; set; }

        // A short-lived host capability. Actions have to pass the same real
        // station, stock, timing, reach and occupancy checks in either runner.
        public readonly struct DutyRequest
        {
            readonly NpcSimulation simulation;
            readonly NpcActor actor;
            readonly bool rest, evening;
            readonly BlockPosition destination;

            internal DutyRequest(NpcSimulation sim, NpcActor actor, bool rest, bool evening, BlockPosition destination)
            {
                simulation = sim;
                this.actor = actor;
                this.rest = rest;
                this.evening = evening;
                this.destination = destination;
            }

            public bool Rest() => simulation.TakeBreak(actor, rest, destination);
            public bool Work() => simulation.WorkshopShift(actor, rest, evening);
            public bool Resolve() => Rest() || Work();
        }
    }
}
