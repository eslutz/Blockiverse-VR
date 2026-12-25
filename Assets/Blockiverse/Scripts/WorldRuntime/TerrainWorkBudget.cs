using System;
using System.Diagnostics;

namespace Blockiverse.Gameplay
{
    /// <summary>
    /// Shared by one world's main-thread column, mesh and collision pumps. Charge actual
    /// work, excluding time spent elsewhere between pumps. A unit already in progress
    /// finishes atomically. After an overrun the next deferred lane gets first use of
    /// the next frame, independently of MonoBehaviour update order.
    /// </summary>
    public sealed class TerrainWorkBudget
    {
        public enum Work { Mesh, Collider, Column }
        const int WorkCount = 3;
        public const double DefaultMilliseconds = 3.0;
        readonly Func<long> timestamp;
        readonly long limit;
        long spent;
        int frame = -1, waiting, reserved = -1, lastReserved;

        public TerrainWorkBudget(double milliseconds = DefaultMilliseconds, Func<long> timestamp = null)
        {
            if (!(milliseconds > 0) || !double.IsFinite(milliseconds))
                throw new ArgumentOutOfRangeException(nameof(milliseconds));
            limit = Math.Max(1L, (long)(milliseconds * Stopwatch.Frequency / 1000));
            this.timestamp = timestamp ?? Stopwatch.GetTimestamp;
        }

        // Running totals, for measuring.
        readonly long[] totals = new long[WorkCount];
        public double TotalMilliseconds(Work work) => totals[(int)work] * 1000d / Stopwatch.Frequency;

        public double SpentMilliseconds => spent * 1000d / Stopwatch.Frequency;

        public void BeginFrame(int current)
        {
            if (frame == current) return;
            reserved = -1;
            if (current == frame + 1 && waiting != 0)
            {
                for (int i = 1; i <= WorkCount; i++)
                {
                    int lane = (lastReserved + i) % WorkCount;
                    if ((waiting & (1 << lane)) == 0) continue;
                    reserved = lastReserved = lane;
                    break;
                }
            }
            frame = current;
            waiting = 0;
            spent = 0;
        }

        // The owner retired its last request, e.g. a change of focus removed a
        // column or its queued cooks. Do not lose a frame to an empty queue.
        public void Withdraw(Work work)
        {
            int lane = (int)work;
            waiting &= ~(1 << lane);
            if (reserved == lane) reserved = -1;
        }

        public bool TryBegin(Work work, out Charge charge)
        {
            int lane = (int)work;
            if (spent >= limit || reserved >= 0 && reserved != lane)
            {
                waiting |= 1 << lane;
                charge = default;
                return false;
            }
            reserved = -1;
            waiting &= ~(1 << lane);
            charge = new Charge(this, lane, timestamp());
            return true;
        }

        public readonly struct Charge : IDisposable
        {
            readonly TerrainWorkBudget budget;
            readonly int lane;
            readonly long started;
            internal Charge(TerrainWorkBudget budget, int lane, long started)
            {
                this.budget = budget;
                this.lane = lane;
                this.started = started;
            }

            public void Dispose()
            {
                if (budget == null) return;
                long took = budget.timestamp() - started;
                budget.spent += took;
                budget.totals[lane] += took;
            }
        }
    }
}
