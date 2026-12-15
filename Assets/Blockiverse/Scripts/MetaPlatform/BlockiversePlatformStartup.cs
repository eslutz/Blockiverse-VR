using System;

namespace Blockiverse.MetaPlatform
{
    /// <summary>One main-thread startup per app session. SDK callbacks only
    /// affect the instance that issued them. Local gameplay never waits.</summary>
    public sealed class BlockiversePlatformStartup
    {
        const int MaximumAttempts = 3;
        const double RetrySeconds = 15;
        readonly Func<bool> coreReady;
        readonly Action<Action<bool>> beginCore;
        readonly Action<Action<bool>> checkEntitlement;
        readonly Action<string> warn;
        bool pending;
        double nextAttempt;
        int attempts;
        int generation;

        public bool IsReady { get; private set; }
        public bool IsEntitled { get; private set; }
        public bool HasAccessError { get; private set; }

        public BlockiversePlatformStartup(Func<bool> coreReady, Action<Action<bool>> beginCore,
            Action<Action<bool>> checkEntitlement, Action<string> warn)
        {
            this.coreReady = coreReady ?? throw new ArgumentNullException(nameof(coreReady));
            this.beginCore = beginCore ?? throw new ArgumentNullException(nameof(beginCore));
            this.checkEntitlement = checkEntitlement ?? throw new ArgumentNullException(nameof(checkEntitlement));
            this.warn = warn ?? throw new ArgumentNullException(nameof(warn));
        }

        void ReportFailure(string message)
        {
            // Keep the notice across retries. A late response from a superseded
            // request must never clear it or grant access.
            HasAccessError = true;
            warn(message);
        }

        public void Tick(double now)
        {
            if (IsEntitled)
                return;

            // SDK 210 creates a persistent CallbackRunner for each successful
            // initialization. Poll for readiness even if its completion is late,
            // but never start a second initialization over an outstanding one.
            if (!IsReady && coreReady())
            {
                IsReady = true;
                pending = false;
                generation++;
                attempts = 0;
                nextAttempt = 0;
            }

            if (now < nextAttempt)
                return;
            if (pending && !IsReady)
            {
                nextAttempt = double.PositiveInfinity;
                ReportFailure("Platform initialization has not completed. Profile services remain disabled.");
                return;
            }
            if (pending)
            {
                generation++;
                pending = false;
                ReportFailure("Application entitlement request timed out.");
            }
            if (attempts < MaximumAttempts)
                IssueRequest(now);
        }

        void IssueRequest(double now)
        {
            attempts++;
            nextAttempt = now + RetrySeconds;
            int request = ++generation;
            bool startCore = !IsReady;
            pending = true;

            void Complete(bool success)
            {
                if (request != generation)
                    return;
                generation++;
                pending = false;
                if (startCore && double.IsInfinity(nextAttempt))
                    nextAttempt = 0;
                if (!startCore)
                {
                    IsEntitled = success;
                    HasAccessError = !success;
                }
                if (!success)
                    ReportFailure(startCore ? "Platform initialization failed." :
                        "Application entitlement unavailable. Profile services disabled.");
            }

            try
            {
                if (startCore)
                    beginCore(Complete);
                else
                    checkEntitlement(Complete);
            }
            catch (Exception error)
            {
                if (generation != request)
                    return;
                generation++;
                pending = false;
                ReportFailure($"Could not start {(startCore ? "platform initialization" : "entitlement check")} ({error.GetType().Name}).");
            }
        }
    }
}
