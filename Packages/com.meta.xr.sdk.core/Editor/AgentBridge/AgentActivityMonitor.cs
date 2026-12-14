/*
 * Copyright (c) Meta Platforms, Inc. and affiliates.
 * All rights reserved.
 *
 * Licensed under the Oculus SDK License Agreement (the "License");
 * you may not use the Oculus SDK except in compliance with the License,
 * which is provided at the time of installation or download, or which
 * otherwise accompanies this software in either electronic or hard copy form.
 *
 * You may obtain a copy of the License at
 *
 * https://developer.oculus.com/licenses/oculussdk/
 *
 * Unless required by applicable law or agreed to in writing, the Oculus SDK
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditorInternal;

namespace Meta.XR.AI.AgentBridge
{
    /// <summary>
    /// Detects a stalled provider for one AI operation. Providers report activity from the threads
    /// that receive their output, and the check runs on a thread-pool timer, so a minimized or busy
    /// editor neither delays the check nor makes a working provider look silent.
    /// </summary>
    /// <remarks>
    /// The operation stalls after <see cref="SilenceTimeout"/> without output while no tool call is
    /// open. A tool call (a shell command, a file search) can legitimately run silently for longer, so
    /// open tool calls hold the clock. When the editor is in the background at the moment of a stall,
    /// the monitor grants one more full window before giving up. Once the provider reports the end of
    /// its turn, a CLI still running <see cref="TurnEndGrace"/> later is stopped as finished rather
    /// than stalled, so its answer is kept. After a failed turn it is stopped at once.
    /// </remarks>
    internal sealed class AgentActivityMonitor : IDisposable
    {
        internal static readonly TimeSpan SilenceTimeout = TimeSpan.FromMinutes(3);
        internal static readonly TimeSpan TurnEndGrace = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);
        private static readonly Dictionary<string, AgentActivityMonitor> ActiveByCaller = new();

        private readonly object _lock = new();
        private readonly HashSet<string> _openTools = new();
        private readonly Func<long> _now;
        private readonly Func<bool> _isEditorBackgrounded;
        private readonly long _timeoutTicks;
        private readonly TimeSpan _turnEndGrace;
        private readonly long _turnEndGraceTicks;
        private readonly Action _onStall;
        private readonly Action _onRunningAfterTurn;
        private readonly string? _callerId;
        private readonly Timer? _timer;
        private Timer? _turnEndTimer;
        private long _lastActivity;
        private long? _turnEndedAt;
        private bool _turnFailed;
        private bool _backgroundGraceUsed;
        private bool _stalled;
        private bool _stoppedAfterTurn;
        private bool _disposed;
        private Thread? _stopHandlerThread;

        /// <param name="onStall">Invoked once, on a thread-pool thread, when the operation stalls.</param>
        /// <param name="timeout">Overrides <see cref="SilenceTimeout"/> (tests).</param>
        /// <param name="now">Monotonic clock in <see cref="Stopwatch"/> ticks (tests).</param>
        /// <param name="isEditorBackgrounded">Background probe (tests).</param>
        /// <param name="startTimer">False to drive <see cref="Check"/> manually (tests).</param>
        /// <param name="onRunningAfterTurn">
        /// Invoked instead of <paramref name="onStall"/> when the CLI is still running <see cref="TurnEndGrace"/>
        /// after the end of its turn, or at once after a failed turn; defaults to <paramref name="onStall"/>.
        /// </param>
        /// <param name="callerId">Lets <see cref="GetSilence(string, out bool)"/> find this operation.</param>
        /// <param name="turnEndGrace">Overrides <see cref="TurnEndGrace"/> (tests).</param>
        internal AgentActivityMonitor(
            Action onStall,
            TimeSpan? timeout = null,
            Func<long>? now = null,
            Func<bool>? isEditorBackgrounded = null,
            bool startTimer = true,
            Action? onRunningAfterTurn = null,
            string? callerId = null,
            TimeSpan? turnEndGrace = null)
        {
            _onStall = onStall;
            _onRunningAfterTurn = onRunningAfterTurn ?? onStall;
            _now = now ?? Stopwatch.GetTimestamp;
            _isEditorBackgrounded = isEditorBackgrounded ?? (() => EditorActivityTracker.IsBackgrounded);
            _timeoutTicks = (long)((timeout ?? SilenceTimeout).TotalSeconds * Stopwatch.Frequency);
            _turnEndGrace = turnEndGrace ?? TurnEndGrace;
            _turnEndGraceTicks = (long)(_turnEndGrace.TotalSeconds * Stopwatch.Frequency);
            _lastActivity = _now();
            if (!string.IsNullOrEmpty(callerId))
            {
                _callerId = callerId;
                lock (ActiveByCaller)
                {
                    ActiveByCaller[callerId!] = this;
                }
            }
            if (startTimer)
            {
                _timer = new Timer(_ => Check(), null, CheckInterval, CheckInterval);
            }
        }

        /// <summary>True once the monitor has reported a stall.</summary>
        public bool HasStalled
        {
            get { lock (_lock) { return _stalled; } }
        }

        /// <summary>True once the monitor has stopped a CLI that kept running after the end of its turn.</summary>
        public bool StoppedAfterTurn
        {
            get { lock (_lock) { return _stoppedAfterTurn; } }
        }

        /// <summary>True once the provider has reported the end of its turn.</summary>
        public bool HasTurnEnded
        {
            get { lock (_lock) { return _turnEndedAt != null; } }
        }

        /// <summary>Ids of the tool calls that have started and not finished.</summary>
        public string[] OpenToolIds
        {
            get { lock (_lock) { return _openTools.ToArray(); } }
        }

        /// <summary>Record provider output. Safe to call from any thread.</summary>
        public void RecordActivity()
        {
            lock (_lock)
            {
                _lastActivity = _now();
                _backgroundGraceUsed = false;
            }
        }

        /// <summary>Record that a tool call started; the silence clock holds until it finishes.</summary>
        public void ToolStarted(string toolCallId)
        {
            if (string.IsNullOrEmpty(toolCallId)) return;
            lock (_lock)
            {
                _openTools.Add(toolCallId);
                _lastActivity = _now();
                _backgroundGraceUsed = false;
            }
        }

        /// <summary>Record that a tool call finished.</summary>
        public void ToolFinished(string toolCallId)
        {
            if (string.IsNullOrEmpty(toolCallId)) return;
            lock (_lock)
            {
                _openTools.Remove(toolCallId);
                _lastActivity = _now();
                _backgroundGraceUsed = false;
            }
        }

        /// <summary>
        /// Record that the provider reported the end of its turn. Open tool calls are forgotten, and the CLI gets
        /// <see cref="TurnEndGrace"/> to exit before it is stopped, or none when the turn failed.
        /// </summary>
        public void TurnEnded(bool failed = false)
        {
            lock (_lock)
            {
                _openTools.Clear();
                _lastActivity = _now();
                if (_turnEndedAt != null) return;
                // Recorded even after disposal, which can precede the last delivered line in a reload hand-off.
                _turnEndedAt = _lastActivity;
                _turnFailed = failed;
                if (_timer != null && !_disposed)
                {
                    _turnEndTimer = new Timer(
                        _ => Check(), null, failed ? TimeSpan.Zero : _turnEndGrace, Timeout.InfiniteTimeSpan);
                }
            }
        }

        /// <summary>
        /// How long the operation running for <paramref name="callerId"/> has gone without output, or null when
        /// none is running or its turn has ended.
        /// </summary>
        /// <remarks>
        /// Counted from the later of the last output and the last time the editor resumed after its update loop
        /// stopped (sleep, minimize); <paramref name="sinceEditorResumed"/> is true in the second case.
        /// </remarks>
        internal static TimeSpan? GetSilence(string callerId, out bool sinceEditorResumed)
        {
            AgentActivityMonitor? monitor;
            lock (ActiveByCaller)
            {
                ActiveByCaller.TryGetValue(callerId, out monitor);
            }
            sinceEditorResumed = false;
            return monitor?.GetSilence(EditorActivityTracker.LastResumeTimestamp, out sinceEditorResumed);
        }

        /// <summary>Time without output, counted from <paramref name="resumedAt"/> when that is later.</summary>
        internal TimeSpan? GetSilence(long resumedAt, out bool sinceEditorResumed)
        {
            lock (_lock)
            {
                sinceEditorResumed = false;
                if (_disposed || _stalled || _turnEndedAt != null) return null;
                var from = _lastActivity;
                if (resumedAt > from)
                {
                    from = resumedAt;
                    sinceEditorResumed = true;
                }
                return TimeSpan.FromSeconds((double)Math.Max(0, _now() - from) / Stopwatch.Frequency);
            }
        }

        /// <summary>Evaluate the stop conditions; returns true when this call stopped the operation.</summary>
        internal bool Check()
        {
            Action handler;
            lock (_lock)
            {
                if (_stalled || _stoppedAfterTurn || _disposed) return false;
                var now = _now();
                if (_turnEndedAt is long turnEndedAt)
                {
                    if (!_turnFailed && now - turnEndedAt < _turnEndGraceTicks) return false;
                    _stoppedAfterTurn = true;
                    handler = _onRunningAfterTurn;
                }
                else
                {
                    if (_openTools.Count > 0 || now - _lastActivity < _timeoutTicks) return false;
                    if (!_backgroundGraceUsed && _isEditorBackgrounded())
                    {
                        _backgroundGraceUsed = true;
                        _lastActivity = now;
                        return false;
                    }
                    _stalled = true;
                    handler = _onStall;
                }
                _stopHandlerThread = Thread.CurrentThread;
            }

            try
            {
                handler();
            }
            catch (Exception ex)
            {
                Log.Error($"Stop handler failed: {ex.Message}");
            }
            finally
            {
                lock (_lock)
                {
                    _stopHandlerThread = null;
                    Monitor.PulseAll(_lock);
                }
            }
            return true;
        }

        /// <summary>User-facing explanation for a stall, phrased for the given provider.</summary>
        internal static string StallMessage(string serviceName) =>
            $"{serviceName} produced no output for {SilenceTimeout.TotalMinutes:g} minutes, so the request was stopped. " +
            "Check that it is signed in and can reach the network, then try again.";

        /// <summary>Stop checking, after waiting for a stop handler that is already running.</summary>
        /// <remarks>
        /// Waiting keeps a late handler from acting on whatever the owner does next. A handler that disposes the
        /// monitor itself doesn't wait for itself.
        /// </remarks>
        public void Dispose()
        {
            Timer? turnEndTimer;
            lock (_lock)
            {
                _disposed = true;
                while (_stopHandlerThread != null && _stopHandlerThread != Thread.CurrentThread)
                {
                    Monitor.Wait(_lock);
                }
                turnEndTimer = _turnEndTimer;
            }
            _timer?.Dispose();
            turnEndTimer?.Dispose();
            if (_callerId != null)
            {
                lock (ActiveByCaller)
                {
                    if (ActiveByCaller.TryGetValue(_callerId, out var registered) && registered == this)
                    {
                        ActiveByCaller.Remove(_callerId);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Tracks whether the editor is in the background, readable from any thread. The editor counts as
    /// backgrounded when it has lost focus or its update loop has stopped ticking (minimized).
    /// </summary>
    [InitializeOnLoad]
    internal static class EditorActivityTracker
    {
        private static readonly long StalledUpdateTicks = 5 * Stopwatch.Frequency;
        private static readonly long ResumeGapTicks = 10 * Stopwatch.Frequency;
        private static long _lastUpdate = Stopwatch.GetTimestamp();
        private static long _lastResume;
        private static volatile bool _focused = true;

        static EditorActivityTracker()
        {
            _focused = InternalEditorUtility.isApplicationActive;
            EditorApplication.update += OnUpdate;
            EditorApplication.focusChanged += focused => _focused = focused;
        }

        internal static bool IsBackgrounded =>
            !_focused || Stopwatch.GetTimestamp() - Interlocked.Read(ref _lastUpdate) > StalledUpdateTicks;

        /// <summary>
        /// <see cref="Stopwatch"/> timestamp of the first update after the update loop stopped for 10 seconds or
        /// more, as it does during sleep or while minimized; 0 when that hasn't happened.
        /// </summary>
        internal static long LastResumeTimestamp => Interlocked.Read(ref _lastResume);

        private static void OnUpdate()
        {
            var now = Stopwatch.GetTimestamp();
            if (now - Interlocked.Exchange(ref _lastUpdate, now) >= ResumeGapTicks)
            {
                Interlocked.Exchange(ref _lastResume, now);
            }
        }
    }
}
