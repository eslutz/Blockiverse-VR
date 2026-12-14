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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Meta.XR.Json;

namespace Meta.XR.AI.AgentBridge.Acp
{
    /// <summary>
    /// Bidirectional JSON-RPC 2.0 client over stdio of a child process.
    /// Handles request/response correlation, streaming notifications, and agent-initiated requests.
    /// </summary>
    internal class AcpClient : IDisposable
    {
        private Process? _process;
        private readonly object _processLock = new();
        private readonly string _executablePath;
        private readonly string? _environmentPath;
        private readonly string _acpFlag;
        private readonly IReadOnlyList<string> _additionalArguments;

        // Request correlation
        private int _nextRequestId;
        private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonNode?>> _pendingRequests = new();

        // Agent request handling
        private readonly AcpRequestHandler _requestHandler = new();

        // Receive loop
        private Thread? _receiveThread;
        private Thread? _stderrThread;
        private volatile bool _stopping;
        private int _disposed;

        // Stderr capture for error diagnostics
        private readonly StringBuilder _stderrBuffer = new();
        private readonly object _stderrLock = new();

        // Serialization settings
        private static readonly McpJsonSettings SerializerSettings = new()
        {
            NullHandling = McpJsonNullHandling.Ignore
        };

        /// <summary>
        /// Thread-safe Log.Info that dispatches to the main thread.
        /// Log.Info accesses EditorPrefs which is main-thread-only in Unity.
        /// </summary>
        private static void LogInfo(string message)
        {
            MainThreadDispatcher.ExecuteOnMainThread(() => Log.Info(message));
        }

        /// <summary>
        /// Thread-safe Log.Warning that dispatches to the main thread.
        /// Log.Warning accesses EditorPrefs which is main-thread-only in Unity.
        /// </summary>
        private static void LogWarning(string message)
        {
            MainThreadDispatcher.ExecuteOnMainThread(() => Log.Warning(message));
        }

        /// <summary>
        /// Fired when a session/update notification is received from the agent.
        /// </summary>
        public event Action<SessionUpdateParams>? OnSessionUpdate;

        private volatile AgentActivityMonitor? _activity;

        /// <summary>Records every line the agent writes, so a stall watchdog sees activity off the main thread.</summary>
        internal AgentActivityMonitor? Activity
        {
            get => _activity;
            set => _activity = value;
        }

        /// <summary>
        /// Whether the underlying process is running.
        /// </summary>
        public bool IsRunning
        {
            get
            {
                lock (_processLock)
                {
                    return _process != null && !_process.HasExited;
                }
            }
        }

        public AcpClient(
            string executablePath,
            string? environmentPath = null,
            string acpFlag = "--acp",
            IReadOnlyList<string>? additionalArguments = null)
        {
            _executablePath = executablePath;
            _environmentPath = environmentPath;
            _acpFlag = acpFlag;
            _additionalArguments = additionalArguments == null
                ? Array.Empty<string>()
                : new List<string>(additionalArguments);
        }

        /// <summary>
        /// Start the ACP subprocess and perform the initialize handshake.
        /// </summary>
        public async Task<InitializeResult> InitializeAsync(
            string clientName,
            string clientVersion,
            CancellationToken cancellationToken = default)
        {
            StartProcess();

            var initParams = new InitializeParams
            {
                ProtocolVersion = 1,
                ClientCapabilities = new ClientCapabilities { Streaming = true },
                ClientInfo = new ClientInfo { Name = clientName, Version = clientVersion }
            };

            var resultToken = await SendRequestAsync("initialize", initParams, cancellationToken);
            return resultToken?.ToObject<InitializeResult>() ?? new InitializeResult();
        }

        /// <summary>
        /// Create a new session.
        /// </summary>
        public async Task<NewSessionResult> NewSessionAsync(
            string cwd,
            CancellationToken cancellationToken = default)
        {
            var resultToken = await SendRequestAsync(
                "session/new",
                new NewSessionParams { Cwd = cwd },
                cancellationToken);
            return resultToken?.ToObject<NewSessionResult>() ?? new NewSessionResult();
        }

        /// <summary>
        /// Send a prompt to the agent. Returns when the agent finishes processing.
        /// Streaming updates arrive via OnSessionUpdate during execution.
        /// </summary>
        public async Task<PromptResult> PromptAsync(
            string sessionId,
            List<ContentBlock> prompt,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var cancellationRegistration = cancellationToken.Register(() =>
            {
                _ = Task.Run(() => TryCancel(sessionId));
            });
            var resultToken = await SendRequestAsync("session/prompt",
                new PromptParams { SessionId = sessionId, Prompt = prompt },
                cancellationToken);
            return resultToken?.ToObject<PromptResult>() ?? new PromptResult();
        }

        /// <summary>
        /// Send a cancel notification to the agent.
        /// </summary>
        public void Cancel(string sessionId)
        {
            SendNotification("session/cancel", new CancelNotificationParams { SessionId = sessionId });
        }

        /// <summary>
        /// Send a JSON-RPC request and wait for the correlated response.
        /// </summary>
        private async Task<JsonNode?> SendRequestAsync(
            string method,
            object? @params,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = Interlocked.Increment(ref _nextRequestId);
            var tcs = new TaskCompletionSource<JsonNode?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingRequests[id] = tcs;

            var request = new JsonRpcRequest
            {
                Id = id,
                Method = method,
                Params = @params
            };

            var json = McpJsonConvert.Serialize(request, SerializerSettings);
            using var cancellationRegistration = cancellationToken.Register(() =>
            {
                if (_pendingRequests.TryRemove(id, out var pendingRequest))
                {
                    pendingRequest.TrySetCanceled();
                }
            });
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                SendLine(json);
            }
            catch
            {
                _pendingRequests.TryRemove(id, out _);
                throw;
            }

            return await tcs.Task;
        }

        private void TryCancel(string sessionId)
        {
            try
            {
                Cancel(sessionId);
            }
            catch (Exception ex)
            {
                if (!_stopping && IsRunning)
                {
                    LogWarning($"ACP: Error cancelling session '{sessionId}': {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Send a JSON-RPC notification (no response expected).
        /// </summary>
        private void SendNotification(string method, object? @params)
        {
            var notification = new { jsonrpc = "2.0", method, @params };
            var json = McpJsonConvert.Serialize(notification, SerializerSettings);
            SendLine(json);
        }

        /// <summary>
        /// Thread-safe write of a single line to the process stdin.
        /// </summary>
        private void SendLine(string json)
        {
            lock (_processLock)
            {
                if (_process == null || _process.HasExited)
                {
                    throw new InvalidOperationException("ACP process is not running");
                }

                _process.StandardInput.WriteLine(json);
                _process.StandardInput.Flush();
            }
        }

        private void StartProcess()
        {
            lock (_processLock)
            {
                if (_process != null)
                {
                    throw new InvalidOperationException("ACP process already started");
                }

                _process = new Process { StartInfo = CreateProcessStartInfo() };
                _stopping = false;

                _process.Start();

                // Start background receive loop
                _receiveThread = new Thread(ReceiveLoop)
                {
                    IsBackground = true,
                    Name = "AcpClient-ReceiveLoop"
                };
                _receiveThread.Start();

                // Start stderr reader for logging
                _stderrThread = new Thread(StderrLoop)
                {
                    IsBackground = true,
                    Name = "AcpClient-StderrLoop"
                };
                _stderrThread.Start();
            }
        }

        internal ProcessStartInfo CreateProcessStartInfo()
        {
            var processStartInfo = new ProcessStartInfo
            {
                FileName = _executablePath,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            processStartInfo.ArgumentList.Add(_acpFlag);
            foreach (var argument in _additionalArguments)
            {
                processStartInfo.ArgumentList.Add(argument);
            }

            if (!string.IsNullOrEmpty(_environmentPath))
            {
                processStartInfo.Environment["PATH"] = _environmentPath;
            }

            return processStartInfo;
        }

        /// <summary>
        /// Background loop that reads stdout lines and dispatches them.
        /// </summary>
        private void ReceiveLoop()
        {
            try
            {
                StreamReader? reader;
                lock (_processLock)
                {
                    reader = _process?.StandardOutput;
                }

                if (reader == null) return;

                while (!_stopping)
                {
                    string? line;
                    try
                    {
                        line = reader.ReadLine();
                    }
                    catch (Exception ex)
                    {
                        if (!_stopping)
                        {
                            LogWarning($"ACP: ReadLine error in receive loop: {ex.Message}");
                        }
                        break;
                    }

                    if (_stopping || Volatile.Read(ref _disposed) != 0)
                    {
                        break;
                    }

                    if (line == null)
                    {
                        // EOF — process exited
                        break;
                    }

                    _activity?.RecordActivity();

                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    try
                    {
                        DispatchMessage(line);
                    }
                    catch (Exception ex)
                    {
                        LogWarning($"ACP: Error dispatching message: {ex.Message}");
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_stopping)
                {
                    LogWarning($"ACP: Receive loop error: {ex.Message}");
                }
            }
            finally
            {
                // On disconnect, fail all pending requests
                FailAllPendingRequests("ACP process disconnected");
            }
        }

        /// <summary>
        /// Background loop that reads stderr for logging.
        /// </summary>
        private void StderrLoop()
        {
            try
            {
                StreamReader? reader;
                lock (_processLock)
                {
                    reader = _process?.StandardError;
                }

                if (reader == null) return;

                while (!_stopping)
                {
                    string? line;
                    try
                    {
                        line = reader.ReadLine();
                    }
                    catch (Exception ex)
                    {
                        if (!_stopping)
                        {
                            LogWarning($"ACP: ReadLine error in stderr loop: {ex.Message}");
                        }
                        break;
                    }

                    if (_stopping || Volatile.Read(ref _disposed) != 0)
                    {
                        break;
                    }

                    if (line == null) break;
                    _activity?.RecordActivity();
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        lock (_stderrLock)
                        {
                            _stderrBuffer.AppendLine(line);
                        }
                        LogWarning($"Gemini CLI stderr: {line}");
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_stopping)
                {
                    LogWarning($"ACP: Stderr loop error: {ex.Message}");
                }
            }
        }

        /// <summary>
        /// Parse a JSON line and dispatch it as response, notification, or agent request.
        /// </summary>
        private void DispatchMessage(string line)
        {
            var jo = JsonObject.Parse(line);

            // Is this a response? (has "id" and either "result" or "error")
            if (jo["id"] != null && (jo["result"] != null || jo["error"] != null))
            {
                HandleResponse(jo);
                return;
            }

            // Is this a request from the agent? (has "id" and "method")
            if (jo["id"] != null && jo["method"] != null)
            {
                HandleAgentRequest(jo);
                return;
            }

            // Is this a notification? (has "method" but no "id")
            if (jo["method"] != null && jo["id"] == null)
            {
                HandleNotification(jo);
                return;
            }

            LogWarning($"ACP: Unknown message format: {line}");
        }

        private void HandleResponse(JsonObject jo)
        {
            var id = jo["id"]?.Value<int>() ?? -1;
            if (!_pendingRequests.TryRemove(id, out var tcs))
            {
                LogWarning($"ACP: Received response for unknown request ID: {id}");
                return;
            }

            var error = jo["error"];
            if (error != null)
            {
                var errorObj = error.ToObject<JsonRpcError>();
                tcs.SetException(new AcpException(
                    errorObj?.Code ?? -1,
                    errorObj?.Message ?? "Unknown ACP error"));
            }
            else
            {
                tcs.SetResult(jo["result"]);
            }
        }

        private void HandleAgentRequest(JsonObject jo)
        {
            var id = jo["id"]?.Value<int>() ?? -1;
            var method = jo["method"]?.ToString() ?? "";
            var @params = jo["params"];

            // Handle asynchronously to avoid blocking the receive loop
            _ = Task.Run(async () =>
            {
                try
                {
                    var result = await _requestHandler.HandleRequestAsync(method, @params);
                    SendResponseSuccess(id, result);
                }
                catch (Exception ex)
                {
                    LogWarning($"ACP: Error handling agent request '{method}': {ex.Message}");
                    SendResponseError(id, -32603, ex.Message);
                }
            });
        }

        private void HandleNotification(JsonObject jo)
        {
            var method = jo["method"]?.ToString() ?? "";
            var @params = jo["params"];

            if (method == "session/update")
            {
                var updateParams = @params?.ToObject<SessionUpdateParams>();
                if (updateParams != null)
                {
                    OnSessionUpdate?.Invoke(updateParams);
                }
            }
            else
            {
                LogInfo($"ACP: Received notification: {method}");
            }
        }

        private void SendResponseSuccess(int id, object result)
        {
            var response = new { jsonrpc = "2.0", id, result };
            var json = McpJsonConvert.Serialize(response, SerializerSettings);

            try
            {
                SendLine(json);
            }
            catch (Exception ex)
            {
                LogWarning($"ACP: Error sending response for request {id}: {ex.Message}");
            }
        }

        private void SendResponseError(int id, int code, string message)
        {
            var response = new
            {
                jsonrpc = "2.0",
                id,
                error = new { code, message }
            };
            var json = McpJsonConvert.Serialize(response, SerializerSettings);

            try
            {
                SendLine(json);
            }
            catch (Exception ex)
            {
                LogWarning($"ACP: Error sending error response for request {id}: {ex.Message}");
            }
        }

        private void FailAllPendingRequests(string reason)
        {
            // Include stderr output and exit code for better diagnostics
            var diagnosticInfo = reason;
            lock (_processLock)
            {
                if (_process != null)
                {
                    try
                    {
                        if (_process.HasExited)
                        {
                            diagnosticInfo += $" (exit code: {_process.ExitCode})";
                        }
                    }
                    catch { }
                }
            }

            string stderr;
            lock (_stderrLock)
            {
                stderr = _stderrBuffer.ToString().Trim();
            }
            if (!string.IsNullOrEmpty(stderr))
            {
                diagnosticInfo += $"\nStderr: {stderr}";
            }

            FailPendingRequests(diagnosticInfo);
        }

        private void FailPendingRequests(string diagnosticInfo)
        {
            foreach (var id in _pendingRequests.Keys)
            {
                if (_pendingRequests.TryRemove(id, out var tcs))
                {
                    tcs.TrySetException(new AcpException(-1, diagnosticInfo));
                }
            }
        }

        internal void Abort()
        {
            _stopping = true;

            // Do not take _processLock, or bail out once disposal has started: abort must unblock a writer
            // that is stuck while holding the lock, and Dispose may be waiting for it too.
            try
            {
                var process = Volatile.Read(ref _process);
                if (process != null && !process.HasExited)
                {
                    CommandLineArguments.KillProcessTree(process);
                }
            }
            catch (Exception ex)
            {
                if (Volatile.Read(ref _disposed) == 0)
                {
                    LogWarning($"ACP: Error aborting process: {ex.Message}");
                }
            }
            finally
            {
                // The receive loop only sees EOF once every copy of the agent's stdout is closed, and a
                // process outside the killed tree can still hold one.
                FailPendingRequests("ACP process aborted");
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _stopping = true;

            lock (_processLock)
            {
                if (_process != null)
                {
                    try
                    {
                        if (!_process.HasExited)
                        {
                            // Try graceful stdin close first
                            try
                            {
                                _process.StandardInput.Close();
                            }
                            catch { }

                            // Give a brief moment to exit
                            if (!_process.WaitForExit(2000))
                            {
                                CommandLineArguments.KillProcessTree(_process);

                                // Kill returns before the OS reaps the process; wait so its
                                // exclusive resources (config locks, stdio pipes) are freed
                                // before a replacement client spawns.
                                _process.WaitForExit(2000);
                            }
                        }

                        _process.Dispose();
                    }
                    catch (Exception ex)
                    {
                        LogWarning($"ACP: Error disposing process: {ex.Message}");
                    }

                    _process = null;
                }
            }

            JoinReaderThread(_receiveThread);
            JoinReaderThread(_stderrThread);
            _receiveThread = null;
            _stderrThread = null;

            FailAllPendingRequests("ACP client disposed");
            _requestHandler.Dispose();
        }

        private static void JoinReaderThread(Thread? thread)
        {
            if (thread != null && thread != Thread.CurrentThread)
            {
                try
                {
                    if (!thread.Join(2000))
                    {
                        LogWarning($"ACP: Reader thread '{thread.Name ?? thread.ManagedThreadId.ToString()}' did not stop within the disposal timeout");
                    }
                }
                catch (ThreadStateException) { }
            }
        }
    }

    /// <summary>
    /// Exception representing an ACP protocol error.
    /// </summary>
    internal class AcpException : Exception
    {
        public int Code { get; }

        public AcpException(int code, string message) : base(message)
        {
            Code = code;
        }
    }
}
