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
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.AI.AgentBridge
{
    /// <summary>
    /// Everything needed to find a running CLI again after a domain reload.
    /// </summary>
    [Serializable]
    internal sealed class DetachedRunRecord
    {
        public string RunId = string.Empty;
        public string ServiceId = string.Empty;
        public string CallerId = string.Empty;
        public string RunDirectory = string.Empty;
        public int ProcessId;
        public long ProcessHandle;
        public long JobHandle;
        public long StdoutOffset;
        public long StderrOffset;
        public bool CancelRequested;
        public string ProviderState = string.Empty;
        public string[] OpenToolIds = Array.Empty<string>();
        public bool TurnEnded;

        internal CallerIdentity? Caller => string.IsNullOrEmpty(CallerId) ? null : new CallerIdentity(CallerId);
    }

    /// <summary>Implemented by services whose CLI runs can outlive a domain reload.</summary>
    internal interface IDetachedRunService
    {
        /// <summary>Stop following the active run without stopping its process; returns its record, or null when idle.</summary>
        DetachedRunRecord? DetachForReload();

        /// <summary>Follow a run started before the reload to the end, recording the outcome like the original request.</summary>
        Task ResumeAsync(DetachedRunRecord record);
    }

    /// <summary>
    /// Holds a service's active <see cref="DetachedCliRun"/>, follows it under an
    /// <see cref="AgentActivityMonitor"/>, and handles cancellation, disposal and the reload hand-off.
    /// </summary>
    internal sealed class DetachedRunSlot
    {
        /// <summary>How long to wait for a run to end after it was stopped.</summary>
        private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(10);

        private readonly object _lock = new();
        private DetachedCliRun? _run;
        private TaskCompletionSource<bool>? _stopped;
        private AgentActivityMonitor? _monitor;
        private DetachedRunRecord? _resuming;

        /// <summary>
        /// Take charge of a run about to be resumed, so a cancel or a reload that comes before
        /// <see cref="FollowAsync"/> picks it up still reaches it.
        /// </summary>
        internal void BeginResume(DetachedRunRecord record)
        {
            lock (_lock)
            {
                _resuming = record;
            }
        }

        /// <summary>Stop a run passed to <see cref="BeginResume"/> that <see cref="FollowAsync"/> never picked up.</summary>
        internal void EndResume(DetachedRunRecord record)
        {
            lock (_lock)
            {
                if (_resuming != record) return;
                _resuming = null;
            }
            using var orphan = DetachedCliRun.Reattach(record);
            orphan.KillTree();
        }

        /// <summary>
        /// Tail <paramref name="run"/> until it exits and return its exit code, or null when a run that was stopped
        /// doesn't end within <see cref="StopLimit"/>. Throws a <see cref="TimeoutException"/> when the monitor
        /// stopped a stalled run that wasn't cancelled. A run the monitor stopped after the end of its turn counts
        /// as a clean exit.
        /// </summary>
        /// <param name="callerId">The caller the run answers, for <see cref="AgentActivityMonitor.GetSilence(string, out bool)"/>.</param>
        /// <param name="onStdoutLine">Receives each stdout line and the run's monitor, on a background thread.</param>
        internal async Task<int?> FollowAsync(
            DetachedCliRun run,
            string serviceName,
            string? callerId,
            Action<string, AgentActivityMonitor> onStdoutLine,
            Action<string>? onStderrLine)
        {
            // Completes when the monitor or a cancel stops the run.
            var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var monitor = new AgentActivityMonitor(
                () =>
                {
                    Log.Warning($"{serviceName} stalled; stopping it");
                    run.KillTree();
                    stopped.TrySetResult(true);
                },
                onRunningAfterTurn: () =>
                {
                    Log.Warning($"{serviceName} kept running after it finished; stopping it");
                    run.KillTree();
                    stopped.TrySetResult(true);
                },
                callerId: callerId);
            // Events read before a script reload (tool calls that started, the end of the turn) aren't delivered again.
            foreach (var toolCallId in run.Record.OpenToolIds)
            {
                monitor.ToolStarted(toolCallId);
            }
            if (run.Record.TurnEnded)
            {
                monitor.TurnEnded();
            }
            lock (_lock)
            {
                _run = run;
                _monitor = monitor;
                _stopped = stopped;
                if (_resuming == run.Record)
                {
                    _resuming = null;
                }
            }
            // A resumed run can be cancelled before it gets here.
            if (run.Record.CancelRequested)
            {
                run.KillTree();
                stopped.TrySetResult(true);
            }

            try
            {
                run.BeginTailing(line => onStdoutLine(line, monitor), onStderrLine, monitor);
                var exitCode = await WaitForExitAsync(run, stopped.Task, serviceName);
                if (monitor.HasStalled && !run.Record.CancelRequested)
                {
                    throw new TimeoutException(AgentActivityMonitor.StallMessage(serviceName));
                }
                return monitor.StoppedAfterTurn ? 0 : exitCode;
            }
            finally
            {
                monitor.Dispose();
                lock (_lock)
                {
                    if (_run == run)
                    {
                        _run = null;
                        _monitor = null;
                        _stopped = null;
                    }
                }
            }
        }

        // A stopped run normally ends within seconds; don't hang on one the kill didn't end.
        private static async Task<int?> WaitForExitAsync(DetachedCliRun run, Task stopped, string serviceName)
        {
            if (await Task.WhenAny(run.Completion, stopped) == stopped
                && await Task.WhenAny(run.Completion, Task.Delay(StopLimit)) != run.Completion)
            {
                Log.Warning($"{serviceName} didn't exit after it was stopped; no longer waiting for it");
                return null;
            }
            return await run.Completion;
        }

        /// <summary>
        /// Stop the active run's process tree and wait briefly for its output to drain; false when idle or when
        /// the run already completed.
        /// </summary>
        internal async Task<bool> CancelAsync()
        {
            DetachedCliRun? run;
            TaskCompletionSource<bool>? stopped;
            lock (_lock)
            {
                run = _run;
                stopped = _stopped;
                if (run == null)
                {
                    // FollowAsync stops a resumed run that isn't followed yet.
                    if (_resuming == null) return false;
                    _resuming.CancelRequested = true;
                    return true;
                }
                // A completed run keeps its result, even before FollowAsync has cleared the slot.
                if (run.Completion.IsCompleted) return false;
                run.Record.CancelRequested = true;
            }
            run.KillTree();
            stopped?.TrySetResult(true);
            await Task.WhenAny(run.Completion, Task.Delay(5000));
            return true;
        }

        /// <summary>Stop the active run's process tree without waiting, e.g. when the service is disposed.</summary>
        internal void Kill()
        {
            DetachedCliRun? run;
            TaskCompletionSource<bool>? stopped;
            lock (_lock)
            {
                run = _run;
                stopped = _stopped;
                if (run == null && _resuming != null)
                {
                    _resuming.CancelRequested = true;
                }
                if (run == null || run.Completion.IsCompleted) return;
                run.Record.CancelRequested = true;
            }
            run.KillTree();
            stopped?.TrySetResult(true);
        }

        /// <summary>
        /// Stop following the active run and leave its process running; returns its record, or null when idle or
        /// when the run had to be stopped instead.
        /// </summary>
        internal DetachedRunRecord? Detach()
        {
            lock (_lock)
            {
                var run = _run;
                if (run == null)
                {
                    // A resumed run that isn't followed yet goes to the next domain as it came.
                    var resuming = _resuming;
                    _resuming = null;
                    return resuming;
                }
                var monitor = _monitor;
                _run = null;
                _monitor = null;
                _stopped = null;
                monitor?.Dispose();
                var record = run.Detach();
                if (record == null) return null;
                record.OpenToolIds = monitor?.OpenToolIds ?? Array.Empty<string>();
                record.TurnEnded = monitor?.HasTurnEnded ?? false;
                return record;
            }
        }
    }

    /// <summary>
    /// Runs a CLI with stdin, stdout and stderr redirected to files in a per-run folder under
    /// <c>Library/AgentBridge/Runs</c>, and tails the output files on a background thread.
    /// </summary>
    /// <remarks>
    /// Pipes owned by the editor close when scripts reload, which kills the CLI on its next write.
    /// Files keep the CLI independent of the editor's managed state, so a run survives a domain reload
    /// and the new domain resumes reading from the persisted offsets (<see cref="Reattach"/>). Reading
    /// a file also avoids waiting for pipe EOF, which a grandchild that inherited stdout can hold open
    /// long after the CLI itself exited.
    /// </remarks>
    internal sealed class DetachedCliRun : IDisposable
    {
        internal const string StdinFileName = "stdin.txt";
        internal const string StdoutFileName = "stdout.log";
        internal const string StderrFileName = "stderr.log";
        internal const string ExitCodeFileName = "exitcode";
        internal const string ProcessGroupFileName = "pgid";

        private static readonly TimeSpan IdlePollInterval = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan LivenessPollInterval = TimeSpan.FromSeconds(1);
        private static readonly TimeSpan ExitDrainQuietPeriod = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan ExitDrainLimit = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan StaleRunAge = TimeSpan.FromHours(1);

        private readonly DetachedRunRecord _record;
        private readonly TaskCompletionSource<int?> _completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Process? _process;
        private readonly object _handleLock = new();
        private readonly Stopwatch _sinceLivenessCheck = new();
        private IntPtr _processHandle;
        private IntPtr _jobHandle;
        private Action<string>? _onStdoutLine;
        private Action<string>? _onStderrLine;
        private AgentActivityMonitor? _activity;
        private Thread? _thread;
        private volatile bool _stop;
        private volatile bool _detached;
        private volatile bool _killed;
        private bool _disposed;

        private DetachedCliRun(DetachedRunRecord record, Process? process)
        {
            _record = record;
            _process = process;
            _processHandle = new IntPtr(record.ProcessHandle);
            _jobHandle = new IntPtr(record.JobHandle);
        }

        public DetachedRunRecord Record => _record;

        /// <summary>Completes with the exit code (null when it can't be read) once all output is consumed.</summary>
        public Task<int?> Completion => _completion.Task;

        public string RunDirectory => _record.RunDirectory;

        internal static string RunsRoot => Path.Combine(AgentBridgePaths.ProjectRoot, "Library", "AgentBridge", "Runs");

        /// <summary>Create an empty folder for a new run. Providers may put extra files (images, answers) in it.</summary>
        internal static string CreateRunDirectory()
        {
            var directory = Path.Combine(RunsRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        /// <summary>
        /// Start <paramref name="startInfo"/>'s executable with its argument list, environment and working
        /// directory, then call <see cref="BeginTailing"/>. Redirect and window settings are ignored.
        /// </summary>
        /// <remarks>Deletes <paramref name="runDirectory"/> if the process can't start.</remarks>
        internal static DetachedCliRun Start(
            ProcessStartInfo startInfo,
            string runDirectory,
            string? stdin,
            string serviceId,
            string? callerId)
        {
            try
            {
                return StartProcess(startInfo, runDirectory, stdin, serviceId, callerId);
            }
            catch
            {
                DeleteRunDirectory(runDirectory);
                throw;
            }
        }

        private static DetachedCliRun StartProcess(
            ProcessStartInfo startInfo,
            string runDirectory,
            string? stdin,
            string serviceId,
            string? callerId)
        {
            var stdinPath = Path.Combine(runDirectory, StdinFileName);
            var stdoutPath = Path.Combine(runDirectory, StdoutFileName);
            var stderrPath = Path.Combine(runDirectory, StderrFileName);
            File.WriteAllText(stdinPath, stdin ?? string.Empty, new UTF8Encoding(false));
            File.WriteAllBytes(stdoutPath, Array.Empty<byte>());
            File.WriteAllBytes(stderrPath, Array.Empty<byte>());

            var workingDirectory = string.IsNullOrEmpty(startInfo.WorkingDirectory)
                ? AgentBridgePaths.ProjectRoot
                : startInfo.WorkingDirectory;

            var record = new DetachedRunRecord
            {
                RunId = Path.GetFileName(runDirectory),
                ServiceId = serviceId,
                CallerId = callerId ?? string.Empty,
                RunDirectory = runDirectory,
            };

            Process? process = null;
            if (IsWindows)
            {
                var handle = WindowsLauncher.Start(
                    startInfo, workingDirectory, stdinPath, stdoutPath, stderrPath, out var processId, out var job);
                record.ProcessId = processId;
                record.ProcessHandle = handle.ToInt64();
                record.JobHandle = job.ToInt64();
            }
            else
            {
                process = StartUnix(startInfo, workingDirectory, runDirectory);
                record.ProcessId = process.Id;
            }

            return new DetachedCliRun(record, process);
        }

        /// <summary>Pick up a run that was started before the last domain reload; then call <see cref="BeginTailing"/>.</summary>
        internal static DetachedCliRun Reattach(DetachedRunRecord record) => new(record, null);

        /// <summary>
        /// Deliver output lines from the persisted offsets on a background thread until the process exits,
        /// recording output as activity on <paramref name="activity"/>.
        /// </summary>
        internal void BeginTailing(Action<string> onStdoutLine, Action<string>? onStderrLine, AgentActivityMonitor? activity)
        {
            if (_thread != null) throw new InvalidOperationException("The run is already being tailed.");
            _onStdoutLine = onStdoutLine;
            _onStderrLine = onStderrLine;
            _activity = activity;
            _thread = new Thread(TailLoop) { IsBackground = true, Name = "AgentBridge CLI output" };
            _thread.Start();
        }

        /// <summary>Read the whole stdout file.</summary>
        internal string ReadAllStdout() => ReadShared(Path.Combine(_record.RunDirectory, StdoutFileName), long.MaxValue);

        /// <summary>The last <paramref name="maxChars"/> characters of stderr, for error messages.</summary>
        internal string ReadStderrTail(int maxChars = 2000)
        {
            var text = ReadShared(Path.Combine(_record.RunDirectory, StderrFileName), maxChars * 4L).Trim();
            return text.Length <= maxChars ? text : text.Substring(text.Length - maxChars);
        }

        /// <summary>Append the most relevant stderr line, if any, to a failure message.</summary>
        internal string WithStderrDetail(string message)
        {
            var lines = ReadStderrTail().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return message;
            var detail = lines.FirstOrDefault(l => l.TrimStart().StartsWith("error", StringComparison.OrdinalIgnoreCase))
                         ?? lines[lines.Length - 1];
            return $"{message}: {detail.Trim()}";
        }

        /// <summary>Kill the CLI and every process it started, including ones that outlived it.</summary>
        internal void KillTree()
        {
            _killed = true;
            var processId = _record.ProcessId;
            if (processId > 0 && IsAlive())
            {
                CommandLineArguments.KillProcessTree(processId);
                if (IsWindows)
                {
                    lock (_handleLock)
                    {
                        if (_processHandle != IntPtr.Zero)
                        {
                            WindowsLauncher.Terminate(_processHandle);
                        }
                    }
                }
            }
            KillProcessGroup();
        }

        /// <summary>Kill what is left in the run's job (Windows) or the CLI's process group (Unix).</summary>
        private void KillProcessGroup()
        {
            if (IsWindows)
            {
                lock (_handleLock)
                {
                    if (_jobHandle != IntPtr.Zero)
                    {
                        WindowsLauncher.TerminateJob(_jobHandle);
                    }
                }
                return;
            }

            // Written only when the wrapper shell could start the CLI as the leader of a new group.
            var processGroupId = ReadNumberFile(ProcessGroupFileName);
            if (processGroupId > 1)
            {
                CommandLineArguments.KillProcessGroup(processGroupId.Value);
            }
        }

        /// <summary>
        /// Stop tailing without touching the process and return the record to persist. Call on the main
        /// thread before a domain reload, after which <see cref="Reattach"/> picks the run up again.
        /// Returns null, and stops the run, when the tail thread doesn't stop in time.
        /// </summary>
        internal DetachedRunRecord? Detach()
        {
            _detached = true;
            if (StopTailing()) return _record;

            // The tail thread could still deliver lines and move the offsets after the record is saved.
            Log.Warning("Stopping an AI request whose output was still being read when scripts reloaded");
            KillTree();
            return null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopTailing();
            if (_detached) return;
            _completion.TrySetCanceled();

            lock (_handleLock)
            {
                if (_processHandle != IntPtr.Zero)
                {
                    WindowsLauncher.CloseHandle(_processHandle);
                    _processHandle = IntPtr.Zero;
                }
                if (_jobHandle != IntPtr.Zero)
                {
                    WindowsLauncher.CloseHandle(_jobHandle);
                    _jobHandle = IntPtr.Zero;
                }
            }
            _process?.Dispose();
            DeleteRunDirectory(_record.RunDirectory);
        }

        /// <summary>Delete old run folders no live record refers to, such as leftovers from a crash.</summary>
        internal static void DeleteStaleRunDirectories(IEnumerable<string> keepRunDirectories)
        {
            try
            {
                if (!Directory.Exists(RunsRoot)) return;
                var keep = new HashSet<string>(keepRunDirectories.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
                foreach (var directory in Directory.GetDirectories(RunsRoot))
                {
                    if (keep.Contains(Path.GetFullPath(directory))) continue;
                    try
                    {
                        if (DateTime.UtcNow - LastWriteTimeUtc(directory) < StaleRunAge) continue;
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        // The folder was deleted meanwhile, or can't be read; the next sweep looks again.
                        continue;
                    }
                    DeleteRunDirectory(directory);
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"Failed to clean up old AI runs: {ex.Message}");
            }
        }

        // A folder's own time doesn't change while the CLI appends to its output files.
        private static DateTime LastWriteTimeUtc(string directory)
        {
            var lastWrite = Directory.GetLastWriteTimeUtc(directory);
            foreach (var file in Directory.GetFiles(directory))
            {
                var fileWrite = File.GetLastWriteTimeUtc(file);
                if (fileWrite > lastWrite) lastWrite = fileWrite;
            }
            return lastWrite;
        }

        /// <returns>False when the tail thread is still running.</returns>
        private bool StopTailing()
        {
            _stop = true;
            var thread = _thread;
            if (thread == null || !thread.IsAlive || thread == Thread.CurrentThread) return true;
            return thread.Join(2000);
        }

        private void TailLoop()
        {
            var stdout = new LineTail(Path.Combine(_record.RunDirectory, StdoutFileName), _record.StdoutOffset);
            var stderr = new LineTail(Path.Combine(_record.RunDirectory, StderrFileName), _record.StderrOffset);
            try
            {
                int? exitCode = null;
                var exited = false;
                var sinceExit = new Stopwatch();
                var sinceOutput = new Stopwatch();

                while (!_stop)
                {
                    var lines = stdout.ReadLines();
                    var errorLines = stderr.ReadLines();
                    var progressed = stdout.LastReadBytes > 0 || stderr.LastReadBytes > 0;
                    Deliver(lines, _onStdoutLine);
                    Deliver(errorLines, _onStderrLine);
                    SaveOffsets(stdout, stderr);

                    if (progressed)
                    {
                        _activity?.RecordActivity();
                        sinceOutput.Restart();
                    }

                    if (!exited && HasExited(out exitCode))
                    {
                        exited = true;
                        sinceExit.Start();
                        sinceOutput.Restart();
                    }

                    // A grandchild can keep writing briefly after the CLI exits; wait for the files to go quiet.
                    if (exited && (sinceOutput.Elapsed >= ExitDrainQuietPeriod || sinceExit.Elapsed >= ExitDrainLimit))
                    {
                        Deliver(stdout.Flush(), _onStdoutLine);
                        Deliver(stderr.Flush(), _onStderrLine);
                        SaveOffsets(stdout, stderr);
                        // Nothing reads the output of processes that outlived the CLI from here on.
                        KillProcessGroup();
                        _completion.TrySetResult(exitCode ?? ReadNumberFile(ExitCodeFileName));
                        return;
                    }

                    if (!progressed)
                    {
                        Thread.Sleep(IdlePollInterval);
                    }
                }
            }
            catch (Exception ex)
            {
                _completion.TrySetException(ex);
            }
            finally
            {
                SaveOffsets(stdout, stderr);
                stdout.Dispose();
                stderr.Dispose();
            }
        }

        private void SaveOffsets(LineTail stdout, LineTail stderr)
        {
            _record.StdoutOffset = stdout.Offset;
            _record.StderrOffset = stderr.Offset;
        }

        private static void Deliver(List<string> lines, Action<string>? callback)
        {
            if (callback == null) return;
            foreach (var line in lines)
            {
                try
                {
                    callback(line);
                }
                catch (Exception ex)
                {
                    Log.Warning($"Error handling CLI output: {ex.Message}");
                }
            }
        }

        private bool HasExited(out int? exitCode)
        {
            exitCode = null;
            if (IsWindows)
            {
                lock (_handleLock)
                {
                    return _processHandle == IntPtr.Zero || WindowsLauncher.HasExited(_processHandle, out exitCode);
                }
            }

            // The wrapper shell writes the CLI's exit status once it returns.
            exitCode = ReadNumberFile(ExitCodeFileName);
            if (exitCode != null) return true;

            if (_process != null)
            {
                try
                {
                    return _process.HasExited;
                }
                catch (InvalidOperationException)
                {
                    return true;
                }
            }

            if (_sinceLivenessCheck.IsRunning && _sinceLivenessCheck.Elapsed < LivenessPollInterval) return false;
            _sinceLivenessCheck.Restart();
            return _killed || !IsAlive();
        }

        private bool IsAlive()
        {
            if (IsWindows)
            {
                lock (_handleLock)
                {
                    return _processHandle != IntPtr.Zero && !WindowsLauncher.HasExited(_processHandle, out _);
                }
            }

            if (_process != null)
            {
                try { return !_process.HasExited; }
                catch (InvalidOperationException) { return false; }
            }

            if (File.Exists(Path.Combine(_record.RunDirectory, ExitCodeFileName))) return false;
            return IsUnixProcessAlive(_record.ProcessId);
        }

        private static bool IsUnixProcessAlive(int processId)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                try
                {
                    // An exited child the editor has not reaped is a zombie ('Z') but still has a pid.
                    var stat = File.ReadAllText($"/proc/{processId}/stat");
                    var stateIndex = stat.LastIndexOf(')') + 2;
                    // A layout this doesn't know says nothing about the process; the pid exists.
                    if (stateIndex < 2 || stateIndex >= stat.Length) return true;
                    var state = stat[stateIndex];
                    return state != 'Z' && state != 'X';
                }
                catch (Exception)
                {
                    return false;
                }
            }

            try
            {
                using var process = Process.GetProcessById(processId);
                return !process.HasExited;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private int? ReadNumberFile(string fileName)
        {
            try
            {
                var path = Path.Combine(_record.RunDirectory, fileName);
                if (!File.Exists(path)) return null;
                return int.TryParse(File.ReadAllText(path).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var code)
                    ? code
                    : null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        private static Process StartUnix(ProcessStartInfo source, string workingDirectory, string runDirectory)
        {
            // dash, the /bin/sh of some distributions, turns job control off without a terminal; --posix
            // keeps bash from reading startup files.
            var useBash = File.Exists("/bin/bash");
            var startInfo = new ProcessStartInfo
            {
                FileName = useBash ? "/bin/bash" : "/bin/sh",
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory,
            };
            if (useBash)
            {
                startInfo.ArgumentList.Add("--posix");
            }
            // The shell stays as the CLI's parent so it can record the exit status in a file, which the
            // editor can still read after a domain reload has dropped its Process object. With job control
            // on, the CLI starts as the leader of a new process group that the processes it starts join,
            // so the group can be killed after the CLI itself has exited.
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(
                "d=$1; shift; set -m 2>/dev/null; " +
                "\"$@\" <\"$d/" + StdinFileName + "\" >\"$d/" + StdoutFileName + "\" 2>\"$d/" + StderrFileName + "\" & p=$!; " +
                "case $- in *m*) echo $p >\"$d/" + ProcessGroupFileName + "\";; esac; " +
                "wait $p; s=$?; echo $s >\"$d/" + ExitCodeFileName + ".tmp\" && mv \"$d/" + ExitCodeFileName + ".tmp\" \"$d/" + ExitCodeFileName + "\"; exit $s");
            startInfo.ArgumentList.Add("sh");
            startInfo.ArgumentList.Add(runDirectory);
            startInfo.ArgumentList.Add(source.FileName);
            foreach (var argument in source.ArgumentList)
            {
                startInfo.ArgumentList.Add(argument);
            }

            startInfo.Environment.Clear();
            foreach (var entry in source.Environment)
            {
                startInfo.Environment[entry.Key] = entry.Value;
            }

            return Process.Start(startInfo) ?? throw new InvalidOperationException($"Failed to start {source.FileName}");
        }

        private static string ReadShared(string path, long maxBytes)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                if (stream.Length > maxBytes)
                {
                    stream.Seek(-maxBytes, SeekOrigin.End);
                }
                using var reader = new StreamReader(stream, Encoding.UTF8);
                return reader.ReadToEnd();
            }
            catch (IOException)
            {
                return string.Empty;
            }
        }

        /// <summary>Delete a run folder, best effort.</summary>
        internal static void DeleteRunDirectory(string directory)
        {
            try
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
            catch (Exception ex)
            {
                // A grandchild can still hold an output file open on Windows; the stale-run sweep retries.
                Log.Info($"Could not delete AI run folder {directory}: {ex.Message}");
            }
        }

        private static bool IsWindows => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

        /// <summary>
        /// Reads complete UTF-8 lines appended to a file, starting at a byte offset. The offset only
        /// advances past delivered lines, so a partially written line is re-read once it completes.
        /// </summary>
        internal sealed class LineTail : IDisposable
        {
            private readonly string _path;
            private readonly List<byte> _pending = new();
            private readonly byte[] _buffer = new byte[64 * 1024];
            private FileStream? _stream;
            private long _readPosition;

            internal LineTail(string path, long offset)
            {
                _path = path;
                Offset = offset;
                _readPosition = offset;
            }

            /// <summary>Byte offset just past the last delivered line.</summary>
            internal long Offset { get; private set; }

            /// <summary>Bytes read by the last <see cref="ReadLines"/> call, including a partial line.</summary>
            internal int LastReadBytes { get; private set; }

            internal List<string> ReadLines()
            {
                var lines = new List<string>();
                LastReadBytes = 0;
                if (!EnsureOpen()) return lines;

                int read;
                while ((read = _stream!.Read(_buffer, 0, _buffer.Length)) > 0)
                {
                    LastReadBytes += read;
                    _readPosition += read;
                    for (var i = 0; i < read; i++)
                    {
                        if (_buffer[i] == (byte)'\n')
                        {
                            Offset += _pending.Count + 1;
                            lines.Add(Decode(_pending));
                            _pending.Clear();
                        }
                        else
                        {
                            _pending.Add(_buffer[i]);
                        }
                    }
                }
                return lines;
            }

            /// <summary>Also return a trailing line that has no newline, for when the writer has exited.</summary>
            internal List<string> Flush()
            {
                var lines = ReadLines();
                if (_pending.Count > 0)
                {
                    Offset += _pending.Count;
                    lines.Add(Decode(_pending));
                    _pending.Clear();
                }
                return lines;
            }

            private bool EnsureOpen()
            {
                if (_stream != null) return true;
                if (!File.Exists(_path)) return false;
                // bufferSize 1 disables FileStream's buffer so each read sees bytes appended since the last one.
                _stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
                _stream.Seek(_readPosition, SeekOrigin.Begin);
                return true;
            }

            private static string Decode(List<byte> bytes)
            {
                var count = bytes.Count;
                if (count > 0 && bytes[count - 1] == (byte)'\r') count--;
                return Encoding.UTF8.GetString(bytes.ToArray(), 0, count);
            }

            public void Dispose()
            {
                _stream?.Dispose();
                _stream = null;
            }
        }

        /// <summary>
        /// Starts a process with file handles as its standard streams, in a job that owns everything it
        /// starts. .NET can only redirect to pipes, so this calls CreateProcessW directly.
        /// </summary>
        internal static class WindowsLauncher
        {
            private const uint GenericRead = 0x80000000;
            private const uint GenericWrite = 0x40000000;
            private const uint ShareAll = 0x7;
            private const uint CreateAlways = 2;
            private const uint OpenExisting = 3;
            private const uint FileAttributeNormal = 0x80;
            private const int StartfUseShowWindow = 0x1;
            private const int StartfUseStdHandles = 0x100;
            private const int CreateSuspended = 0x4;
            private const int CreateNewConsole = 0x10;
            private const int CreateUnicodeEnvironment = 0x400;
            private const int ExtendedStartupInfoPresent = 0x80000;
            private const int JobObjectExtendedLimitInformationClass = 9;
            private const uint JobObjectLimitBreakawayOk = 0x800;
            private const uint JobObjectLimitKillOnJobClose = 0x2000;
            private const uint WaitObject0 = 0;
            private static readonly IntPtr InvalidHandle = new(-1);
            private static readonly IntPtr ProcThreadAttributeHandleList = new(0x20002);

            // Characters cmd.exe treats specially, as escaped by the cross-spawn npm package.
            private static readonly Regex CmdMetaCharacters = new(@"([()\][%!^""`<>&|;, *?])");
            private static readonly Regex NpmBinShim = new(@"node_modules[\\/]\.bin[\\/][^\\/]+\.cmd$", RegexOptions.IgnoreCase);

            /// <param name="job">The job the process runs in, or zero when it couldn't be assigned one.</param>
            internal static IntPtr Start(
                ProcessStartInfo startInfo,
                string workingDirectory,
                string stdinPath,
                string stdoutPath,
                string stderrPath,
                out int processId,
                out IntPtr job)
            {
                var handles = new List<IntPtr>();
                var environment = IntPtr.Zero;
                var inheritedHandles = IntPtr.Zero;
                var attributeList = IntPtr.Zero;
                try
                {
                    var stdin = OpenInheritable(stdinPath, GenericRead, OpenExisting);
                    handles.Add(stdin);
                    var stdout = OpenInheritable(stdoutPath, GenericWrite, CreateAlways);
                    handles.Add(stdout);
                    var stderr = OpenInheritable(stderrPath, GenericWrite, CreateAlways);
                    handles.Add(stderr);

                    // Other threads of the editor may have inheritable handles open (pipes of processes they
                    // are starting), so the CLI inherits only its standard streams. Otherwise it would hold
                    // those pipes open for as long as it runs.
                    inheritedHandles = Marshal.AllocHGlobal(IntPtr.Size * handles.Count);
                    for (var i = 0; i < handles.Count; i++)
                    {
                        Marshal.WriteIntPtr(inheritedHandles, i * IntPtr.Size, handles[i]);
                    }
                    var attributeListSize = IntPtr.Zero;
                    InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref attributeListSize);
                    attributeList = Marshal.AllocHGlobal(attributeListSize);
                    if (!InitializeProcThreadAttributeList(attributeList, 1, 0, ref attributeListSize))
                    {
                        Marshal.FreeHGlobal(attributeList);
                        attributeList = IntPtr.Zero;
                        throw new Win32Exception(Marshal.GetLastWin32Error(), $"Failed to start {startInfo.FileName}");
                    }
                    if (!UpdateProcThreadAttribute(
                            attributeList, 0, ProcThreadAttributeHandleList, inheritedHandles,
                            new IntPtr(IntPtr.Size * handles.Count), IntPtr.Zero, IntPtr.Zero))
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error(), $"Failed to start {startInfo.FileName}");
                    }

                    // A hidden console of its own lets console grandchildren (shell commands the agent
                    // runs) share it instead of each opening a visible window over the editor.
                    var startup = new StartupInfoEx
                    {
                        StartupInfo = new StartupInfo
                        {
                            cb = Marshal.SizeOf<StartupInfoEx>(),
                            dwFlags = StartfUseStdHandles | StartfUseShowWindow,
                            wShowWindow = 0,
                            hStdInput = stdin,
                            hStdOutput = stdout,
                            hStdError = stderr,
                        },
                        lpAttributeList = attributeList,
                    };

                    environment = Marshal.StringToHGlobalUni(BuildEnvironmentBlock(startInfo));
                    var (fileName, arguments) = AIServiceBase.UnwrapExecutable(startInfo);
                    var commandLine = new StringBuilder(ResolveCommandLine(fileName, arguments, startInfo.Environment));
                    // Suspended until it is in the job, so nothing it starts can escape the job.
                    if (!CreateProcessW(
                            null, commandLine, IntPtr.Zero, IntPtr.Zero, true,
                            CreateSuspended | CreateNewConsole | CreateUnicodeEnvironment | ExtendedStartupInfoPresent,
                            environment, workingDirectory, ref startup, out var info))
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error(), $"Failed to start {startInfo.FileName}");
                    }

                    try
                    {
                        job = CreateJob();
                        if (job != IntPtr.Zero && !AssignProcessToJobObject(job, info.hProcess))
                        {
                            Log.Warning($"Could not track the processes {startInfo.FileName} starts: error {Marshal.GetLastWin32Error()}");
                            NativeCloseHandle(job);
                            job = IntPtr.Zero;
                        }
                    }
                    finally
                    {
                        ResumeThread(info.hThread);
                        NativeCloseHandle(info.hThread);
                    }
                    processId = info.dwProcessId;
                    return info.hProcess;
                }
                finally
                {
                    foreach (var handle in handles)
                    {
                        NativeCloseHandle(handle);
                    }
                    if (environment != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(environment);
                    }
                    if (attributeList != IntPtr.Zero)
                    {
                        DeleteProcThreadAttributeList(attributeList);
                        Marshal.FreeHGlobal(attributeList);
                    }
                    if (inheritedHandles != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(inheritedHandles);
                    }
                }
            }

            internal static bool HasExited(IntPtr process, out int? exitCode)
            {
                exitCode = null;
                if (WaitForSingleObject(process, 0) != WaitObject0) return false;
                if (GetExitCodeProcess(process, out var code))
                {
                    exitCode = unchecked((int)code);
                }
                return true;
            }

            internal static void Terminate(IntPtr process)
            {
                if (!HasExited(process, out _))
                {
                    TerminateProcess(process, 1);
                }
            }

            /// <summary>Kill every process in a job created by <see cref="Start"/>.</summary>
            internal static void TerminateJob(IntPtr job) => TerminateJobObject(job, 1);

            internal static void CloseHandle(IntPtr handle) => NativeCloseHandle(handle);

            /// <summary>
            /// The CreateProcess command line for a CLI. CreateProcess only finds .exe files, so anything
            /// else (npm's .cmd shims, or a name PATH can't resolve) runs through cmd.exe, escaped so that
            /// cmd hands every argument to the CLI unchanged.
            /// </summary>
            internal static string ResolveCommandLine(
                string fileName, IReadOnlyList<string> arguments, IDictionary<string, string?> environment)
            {
                var resolved = FindOnPath(fileName, environment);
                var extension = Path.GetExtension(resolved ?? string.Empty);
                if (resolved != null && (extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                                         || extension.Equals(".com", StringComparison.OrdinalIgnoreCase)))
                {
                    var command = new List<string> { resolved };
                    command.AddRange(arguments);
                    return BuildCommandLine(command);
                }

                // /s makes cmd strip only the outer quotes; a caret makes it pass the next character through.
                // npm's node_modules\.bin shims parse their arguments a second time, so they need two carets.
                var script = resolved ?? fileName;
                var escapes = NpmBinShim.IsMatch(script) ? 2 : 1;
                var inner = new StringBuilder(EscapeForCmd(script, 1));
                foreach (var argument in arguments)
                {
                    inner.Append(' ').Append(EscapeForCmd(Quote(argument, always: true), escapes));
                }
                return $"\"{Path.Combine(Environment.SystemDirectory, "cmd.exe")}\" /d /s /c \"{inner}\"";
            }

            private static string EscapeForCmd(string text, int times)
            {
                for (var i = 0; i < times; i++)
                {
                    text = CmdMetaCharacters.Replace(text, "^$1");
                }
                return text;
            }

            private static string? FindOnPath(string fileName, IDictionary<string, string?> environment)
            {
                var hasDirectory = fileName.IndexOfAny(new[] { '\\', '/', ':' }) >= 0;
                var extensions = Path.HasExtension(fileName)
                    ? new[] { string.Empty }
                    : (Lookup(environment, "PATHEXT") ?? ".COM;.EXE;.BAT;.CMD")
                        .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                var directories = hasDirectory
                    ? new[] { string.Empty }
                    : (Lookup(environment, "PATH") ?? string.Empty)
                        .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(d => d.Trim('"'));

                foreach (var directory in directories)
                {
                    foreach (var extension in extensions)
                    {
                        try
                        {
                            var candidate = Path.Combine(directory, fileName + extension);
                            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                        }
                        catch (ArgumentException)
                        {
                            // An invalid PATH entry.
                        }
                    }
                }
                return null;
            }

            private static string? Lookup(IDictionary<string, string?> environment, string name)
            {
                foreach (var entry in environment)
                {
                    if (string.Equals(entry.Key, name, StringComparison.OrdinalIgnoreCase)) return entry.Value;
                }
                return null;
            }

            /// <summary>Join a command so the MSVC runtime parses back the same argument list.</summary>
            internal static string BuildCommandLine(IReadOnlyList<string> command)
            {
                var builder = new StringBuilder();
                var fileName = command[0].Trim();
                builder.Append(fileName.StartsWith("\"", StringComparison.Ordinal) ? fileName : $"\"{fileName}\"");
                for (var i = 1; i < command.Count; i++)
                {
                    builder.Append(' ').Append(Quote(command[i], always: false));
                }
                return builder.ToString();
            }

            private static string Quote(string argument, bool always)
            {
                if (!always && argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
                {
                    return argument;
                }

                var builder = new StringBuilder();
                builder.Append('"');
                var backslashes = 0;
                foreach (var c in argument)
                {
                    if (c == '\\')
                    {
                        backslashes++;
                        continue;
                    }
                    builder.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
                    backslashes = 0;
                    builder.Append(c);
                }
                builder.Append('\\', backslashes * 2);
                builder.Append('"');
                return builder.ToString();
            }

            /// <summary>
            /// A job whose processes die when it is terminated or its last handle closes, including when the
            /// editor exits. Processes that explicitly ask to break away from it, like daemons, may.
            /// </summary>
            private static IntPtr CreateJob()
            {
                var job = CreateJobObjectW(IntPtr.Zero, null);
                if (job == IntPtr.Zero) return IntPtr.Zero;

                var limits = new JobObjectExtendedLimitInformation();
                limits.BasicLimitInformation.LimitFlags = JobObjectLimitKillOnJobClose | JobObjectLimitBreakawayOk;
                if (!SetInformationJobObject(
                        job, JobObjectExtendedLimitInformationClass, ref limits, Marshal.SizeOf<JobObjectExtendedLimitInformation>()))
                {
                    NativeCloseHandle(job);
                    return IntPtr.Zero;
                }
                return job;
            }

            private static string BuildEnvironmentBlock(ProcessStartInfo startInfo)
            {
                var builder = new StringBuilder();
                foreach (var entry in startInfo.Environment.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase))
                {
                    builder.Append(entry.Key).Append('=').Append(entry.Value).Append('\0');
                }
                builder.Append('\0');
                return builder.ToString();
            }

            private static IntPtr OpenInheritable(string path, uint access, uint disposition)
            {
                var attributes = new SecurityAttributes
                {
                    nLength = Marshal.SizeOf<SecurityAttributes>(),
                    bInheritHandle = 1,
                };
                var handle = CreateFileW(path, access, ShareAll, ref attributes, disposition, FileAttributeNormal, IntPtr.Zero);
                if (handle == InvalidHandle)
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Failed to open {path}");
                }
                return handle;
            }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct StartupInfo
            {
                public int cb;
                public string? lpReserved;
                public string? lpDesktop;
                public string? lpTitle;
                public int dwX;
                public int dwY;
                public int dwXSize;
                public int dwYSize;
                public int dwXCountChars;
                public int dwYCountChars;
                public int dwFillAttribute;
                public int dwFlags;
                public short wShowWindow;
                public short cbReserved2;
                public IntPtr lpReserved2;
                public IntPtr hStdInput;
                public IntPtr hStdOutput;
                public IntPtr hStdError;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct StartupInfoEx
            {
                public StartupInfo StartupInfo;
                public IntPtr lpAttributeList;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct ProcessInformation
            {
                public IntPtr hProcess;
                public IntPtr hThread;
                public int dwProcessId;
                public int dwThreadId;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct SecurityAttributes
            {
                public int nLength;
                public IntPtr lpSecurityDescriptor;
                public int bInheritHandle;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct JobObjectBasicLimitInformation
            {
                public long PerProcessUserTimeLimit;
                public long PerJobUserTimeLimit;
                public uint LimitFlags;
                public UIntPtr MinimumWorkingSetSize;
                public UIntPtr MaximumWorkingSetSize;
                public uint ActiveProcessLimit;
                public UIntPtr Affinity;
                public uint PriorityClass;
                public uint SchedulingClass;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct IoCounters
            {
                public ulong ReadOperationCount;
                public ulong WriteOperationCount;
                public ulong OtherOperationCount;
                public ulong ReadTransferCount;
                public ulong WriteTransferCount;
                public ulong OtherTransferCount;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct JobObjectExtendedLimitInformation
            {
                public JobObjectBasicLimitInformation BasicLimitInformation;
                public IoCounters IoInfo;
                public UIntPtr ProcessMemoryLimit;
                public UIntPtr JobMemoryLimit;
                public UIntPtr PeakProcessMemoryUsed;
                public UIntPtr PeakJobMemoryUsed;
            }

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern bool CreateProcessW(
                string? lpApplicationName, StringBuilder lpCommandLine, IntPtr lpProcessAttributes,
                IntPtr lpThreadAttributes, bool bInheritHandles, int dwCreationFlags, IntPtr lpEnvironment,
                string lpCurrentDirectory, ref StartupInfoEx lpStartupInfo, out ProcessInformation lpProcessInformation);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool InitializeProcThreadAttributeList(
                IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool UpdateProcThreadAttribute(
                IntPtr lpAttributeList, uint dwFlags, IntPtr attribute, IntPtr lpValue, IntPtr cbSize,
                IntPtr lpPreviousValue, IntPtr lpReturnSize);

            [DllImport("kernel32.dll")]
            private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr CreateFileW(
                string lpFileName, uint dwDesiredAccess, uint dwShareMode, ref SecurityAttributes lpSecurityAttributes,
                uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

            [DllImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
            private static extern bool NativeCloseHandle(IntPtr hObject);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern uint ResumeThread(IntPtr hThread);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr CreateJobObjectW(IntPtr lpJobAttributes, string? lpName);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool SetInformationJobObject(
                IntPtr hJob, int jobObjectInfoClass, ref JobObjectExtendedLimitInformation lpJobObjectInfo,
                int cbJobObjectInfoLength);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

            [DllImport("kernel32.dll", SetLastError = true)]
            private static extern bool TerminateJobObject(IntPtr hJob, uint uExitCode);
        }
    }

    /// <summary>Project paths cached on the main thread so background threads can use them.</summary>
    [InitializeOnLoad]
    internal static class AgentBridgePaths
    {
        internal static readonly string ProjectRoot;

        static AgentBridgePaths()
        {
            ProjectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
        }
    }
}
