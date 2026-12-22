using Blockiverse.Voxel;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        // A committed duty takes over on the next decision, even if a Talk panel
        // is still sending attention or the old duty reserved a chair or bench.
        void ChangeDuty(NpcActor actor, string reason, BlockPosition goal)
        {
            StopListening(actor.id);
            actor.talkingTo = null;
            actor.talkStarted = actor.talkUntil = 0;
            if (reservations.TryGetValue(actor.intent, out int holder) && holder == actor.id)
                reservations.Remove(actor.intent);
            actor.furniture = 0;
            actor.nextDecision = actor.nextMove = now;
            actor.action = NpcAction.Idle;
            RecordDuty(actor, reason, goal);
        }

        void EndEscort(NpcActor actor, string reason, bool recover)
        {
            actor.owner = null;
            actor.following = false;
            actor.endTrip = 0;
            ChangeDuty(actor, reason, actor.Home);
            if (!recover) return;
            actor.restUntil = now + 400;
            actor.action = NpcAction.Rest;
        }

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
