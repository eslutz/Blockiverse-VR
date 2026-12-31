using System;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using static Blockiverse.Npc.NpcNavigation;

namespace Blockiverse.Npc
{
    public sealed partial class NpcSimulation
    {
        const int LampStallTicks = 1800;

        bool NeedsOil(BlockPosition p)
        {
            if (!world.Contains(p) || world.GetBlock(p) != BlockRegistry.Lantern) return false;
            int fuel = world.GetBlockState(p);
            if (LanternFuel.IsLow(fuel)) return true;
            // Before the evening rounds end, cover the interval to the next
            // dawn. Count actual burn ticks including the difficulty setting.
            return phase >= .45f && LanternFuel.RemainingTicks(fuel, world.Difficulty, world.DayTicks)
                <= (phase < SimulationTime.Dusk ? SimulationTime.NightTicks :
                        (1.05f - phase) * 2 * SimulationTime.NightTicks);
        }

        // Ownership is a deterministic partition of the town squares and their
        // approach roads. Only one resident may reserve a given district's lamps.
        bool SelectLamp(NpcActor actor)
        {
            var job = actor.workbench;
            if (job.District.Id == null || now < job.NextInspection) return false;
            job.NextInspection = now + 120;
            if (job.Stock.CountOf(ItemId.LanternOil) < 1) return false;
            var scan = world.Lanterns();
            int best = int.MaxValue;
            while (scan.MoveNext())
            {
                var p = scan.Current;
                if (!NeedsOil(p) || (p == job.FailedLamp && now < job.SkipUntil) ||
                    sites.ServiceTown(p) != job.District.Id) continue;
                // Empty first. Then cover the town before its outskirts, taking
                // the shortest remaining trip. Stable ties survive save/replay.
                int score = Math.Min(9999, Distance2(actor.Feet, p));
                if (!job.District.Contains(p.X, p.Z, 1)) score += 10000;
                if (!LanternFuel.IsEmpty(world.GetBlockState(p))) score += 20000;
                if (score > best) continue;
                if (score == best && job.Lamp is BlockPosition prev &&
                    (p.X > prev.X || p.X == prev.X && (p.Z > prev.Z || p.Z == prev.Z && p.Y >= prev.Y)))
                    continue;
                if (!ServiceStand(actor, p, out var stand)) continue;
                best = score;
                job.Lamp = p;
                job.ServiceStand = stand;
            }
            job.WalkUntil = now + LampStallTicks;
            return job.Lamp.HasValue;
        }

        bool ServiceStand(NpcActor actor, BlockPosition lamp, out BlockPosition stand)
        {
            int best = int.MaxValue;
            stand = default;
            for (int side = 1; side <= 4; side++)
            for (int height = 0; height <= 2; height++)
            {
                var p = RestPlace.At(Offset(lamp, 0, -height, 0), side);
                if (!nav.Walkable(p) || p != actor.Feet && occupied.Contains(p) ||
                    reservations.TryGetValue(p, out int keeper) && keeper != actor.id ||
                    !nav.Clear(Offset(p, 0, 1, 0), lamp)) continue;
                int distance = Distance2(actor.Feet, p);
                if (distance >= best) continue;
                stand = p;
                best = distance;
            }
            return best != int.MaxValue;
        }

        static void StopRefueling(NpcActor actor)
        {
            actor.workVisual = 0;
            var job = actor.workbench;
            job.Lamp = null;
            job.FinishRefill = 0;
            job.RefuelElapsed = 0;
        }

        bool ServiceLantern(NpcActor actor)
        {
            var job = actor.workbench;
            if (!job.Lamp.HasValue && !SelectLamp(actor)) return false;
            var lamp = job.Lamp.Value;
            // After the authoritative pour the lamp is full, but the worker
            // still has to return the oil vessel to their side.
            bool poured = job.RefuelElapsed >= NpcView.PourTick;
            if (poured ? !world.Contains(lamp) || world.GetBlock(lamp) != BlockRegistry.Lantern :
                !NeedsOil(lamp) || job.Stock.CountOf(ItemId.LanternOil) == 0)
            {
                StopRefueling(actor);
                return false;
            }

            var stand = job.ServiceStand;
            if (!nav.Walkable(stand) || !nav.Clear(Offset(stand, 0, 1, 0), lamp))
                return Defer();
            if (actor.Feet != stand)
            {
                // Unseen workers take fewer steps per minute. Time out a stall,
                // not a long walk. Queuing or waiting never renews this deadline.
                if (job.FinishRefill != 0) return Defer();
                var before = actor.Feet;
                if (now > job.WalkUntil || !Commute(actor, stand)) return Defer();
                if (actor.Feet != before)
                {
                    job.WalkUntil = now + LampStallTicks;
                    RecordDuty(actor, DutyReason.ToStation, stand);
                }
                return true;
            }

            if (job.FinishRefill == 0) job.FinishRefill = now + NpcView.RefuelTicks;
            int elapsed = NpcView.RefuelTicks - (int)Math.Max(0L, job.FinishRefill - now);
            if (!poured && elapsed >= NpcView.PourTick)
            {
                if (!LanternFuel.TopOff(world, lamp)) return Defer();
                job.Stock.Remove(ItemId.LanternOil, 1);
                lightCache.Clear();
            }
            // Publish the final pose once for visible workers. Far workers can
            // cross both the pour and completion in a single coarse decision.
            if (elapsed == NpcView.RefuelTicks && (job.RefuelElapsed == elapsed ||
                !NearAny(stand, NpcCatalog.UnseenRadius)))
            {
                StopRefueling(actor);
                job.NextInspection = now + 20;
                job.LastWork = -1;
                actor.action = NpcAction.Idle;
                return true;
            }
            job.RefuelElapsed = (byte)elapsed;
            actor.workVisual = 64;
            actor.action = NpcAction.Work;
            actor.facing = (byte)Facing(stand, lamp);
            actor.nextMove = now + Period;
            RecordDuty(actor, DutyReason.Refuel, lamp);
            return true;

            bool Defer()
            {
                job.FailedLamp = lamp;
                job.SkipUntil = now + 1200;
                StopRefueling(actor);
                job.NextInspection = now + 40;
                return false;
            }
        }
    }
}
