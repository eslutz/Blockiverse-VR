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
using System.Threading;
using System.Threading.Tasks;
using Meta.XR.AI.AgentBridge.Telemetry;
using Meta.XR.Editor.Id;
using UnityEngine;
using UnityEditor;

namespace Meta.XR.AI.AgentBridge
{
    /// <summary>
    /// Central manager for AI service access and lifecycle management.
    /// Provides a unified API for interacting with different AI services.
    /// Wires up delegates in AgentBridgeCoreService to bridge Runtime and Editor assemblies.
    /// Call it from the main thread: creating a service reads editor settings, and <see cref="SendPromptAsync"/>
    /// applies the updates services queue for the main thread.
    /// </summary>
    [InitializeOnLoad]
    public static class AgentBridgeManager
    {
        private static IAIService? _currentService;
        private static string? _currentServiceId;
        private static readonly object _serviceLock = new object();

        private const string DetachedRunSessionKey = "Meta.XR.AI.AgentBridge.DetachedRun";

        // One prompt runs at a time; tracking whose it is lets a caller cancel only its own request.
        private static readonly SemaphoreSlim _promptGate = new SemaphoreSlim(1, 1);
        private static readonly object _operationLock = new object();
        private static readonly List<KeyValuePair<string, CancellationTokenSource>> _queuedPrompts =
            new List<KeyValuePair<string, CancellationTokenSource>>();
        private static string? _activeCallerId;

        // Requests that were running when scripts reloaded and continue in this domain, by caller id.
        private static readonly Dictionary<string, Task<bool>> _resumedOperations = new Dictionary<string, Task<bool>>();
        private static bool _detachedRunChecked;
        // A resumed request waiting for its turn, until the service takes its run.
        private static DetachedRunRecord? _resumingRecord;
        private static readonly HashSet<string> _resumableCallerIds = new HashSet<string>();

        /// <summary>
        /// Static constructor called when Unity Editor loads.
        /// Wires up all delegates in AgentBridgeCoreService.
        /// </summary>
        static AgentBridgeManager()
        {
            // Wire up all delegates to bridge Runtime and Editor assemblies.
            // These are lightweight pointer assignments — safe to do immediately.
            AgentBridgeCoreService.SendPromptAsyncDelegate = SendPromptAsync;
            AgentBridgeCoreService.GetConversationHistoryDelegate = GetConversationHistory;
            AgentBridgeCoreService.GetConversationHistoryForCallerDelegate = GetConversationHistoryForCaller;
            AgentBridgeCoreService.ClearConversationDelegate = ClearConversation;
            AgentBridgeCoreService.CancelCurrentOperationAsyncDelegate = CancelCurrentOperationAsync;
            AgentBridgeCoreService.IsProcessingDelegate = IsProcessing;
            AgentBridgeCoreService.HasActiveSessionDelegate = HasActiveSession;
            AgentBridgeCoreService.GetLastErrorDelegate = GetLastError;
            AgentBridgeCoreService.GetCurrentServiceNameDelegate = GetCurrentServiceName;
            AgentBridgeCoreService.EnsureServiceInitializedDelegate = EnsureServiceInitialized;
            AgentBridgeCoreService.ClearErrorDelegate = ClearError;
            AgentBridgeCoreService.GetSessionIdDelegate = GetSessionId;
            AgentBridgeCoreService.GetSessionIdForCallerDelegate = GetSessionIdForCaller;
            AgentBridgeCoreService.GetUsageForCallerDelegate = GetUsageForCaller;
            AgentBridgeCoreService.GetResumeCommandForCallerDelegate = GetResumeCommandForCaller;
            AgentBridgeCoreService.OpenTerminalWithCommandDelegate = AIServiceBase.OpenTerminalWithCommand;

            // Automated builds, imports and tests must not inherit an interactive editor's remote agent.
            if (Application.isBatchMode || AssetDatabase.IsAssetImportWorkerProcess() ||
                !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("BLOCKIVERSE_ENVIRONMENT_REVIEW")))
                return;

            // Register cleanup handlers
            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.quitting += OnShutdown;
            EditorApplication.delayCall += EnsureDetachedRunResumed;

            // Defer heavier initialization (EditorPrefs access, server startup)
            // until after all assets are post-processed.
            // Only register if the master toggle is enabled; otherwise stays dormant.
            if (Settings.Enabled.Value)
            {
                Meta.XR.Editor.Callbacks.InitializeOnLoad.Register(InitializeDeferred);
            }
        }

        /// <summary>
        /// Initialize the manager if the master toggle is enabled.
        /// Called from Settings.InitializeAllServices() when the user enables AI packages.
        /// </summary>
        public static void InitializeIfEnabled()
        {
            if (Settings.Enabled.Value)
            {
                InitializeDeferred();
            }
        }

        private static void InitializeDeferred()
        {
            Log.VerboseLogging = Settings.VerboseLogging.Value;
            RemoteAgentServer.Initialize();
            Log.Info("Manager initialized and delegates wired up");
        }

        private static void OnBeforeAssemblyReload()
        {
            DetachRunForReload();
            OnShutdown();
        }

        private static void OnShutdown()
        {
            RemoteAgentServer.SaveRunningState();
            Cleanup();
            RemoteAgentServer.Stop();
        }

        /// <summary>
        /// Hand the running CLI request, if any, to the next domain instead of killing it with the service.
        /// </summary>
        private static void DetachRunForReload()
        {
            HandOffRunForReload(
                _currentService as IDetachedRunService,
                record => SessionState.SetString(DetachedRunSessionKey, JsonUtility.ToJson(record)));
        }

        /// <summary>
        /// Let <paramref name="caller"/>'s running request continue through script reloads. The caller claims it in
        /// the new domain with <see cref="GetResumedOperation"/>; a reload stops other callers' requests.
        /// </summary>
        internal static void AllowResumeAfterReload(CallerIdentity caller)
        {
            lock (_operationLock)
            {
                _resumableCallerIds.Add(caller.Id);
            }
        }

        /// <summary>Detach the service's running request, if any, and store its record for the next domain.</summary>
        /// <remarks>
        /// When the record can't be stored, or no caller would claim it in the next domain, the run is stopped:
        /// the next domain couldn't resume or stop it.
        /// </remarks>
        internal static void HandOffRunForReload(IDetachedRunService? service, Action<DetachedRunRecord> storeRecord)
        {
            DetachedRunRecord? record = null;
            try
            {
                // A resumed request still waiting for its turn hasn't reached the service.
                record = service?.DetachForReload() ?? TakeResumingRecord();

                // Land the output delivered so far in the persisted conversation before the domain goes away.
                FlushQueuedUpdates();

                // With no run here, keep any record a previous reload stored that this domain hasn't resumed yet.
                if (record == null)
                {
                    return;
                }

                bool resumable;
                lock (_operationLock)
                {
                    resumable = !record.CancelRequested && _resumableCallerIds.Contains(record.CallerId);
                }
                if (resumable)
                {
                    storeRecord(record);
                }
                else
                {
                    StopRun(record);
                }
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to keep the AI request running across the script reload: {ex.Message}");
                if (record != null)
                {
                    StopRun(record);
                }
            }
        }

        private static DetachedRunRecord? TakeResumingRecord()
        {
            lock (_operationLock)
            {
                var record = _resumingRecord;
                _resumingRecord = null;
                return record;
            }
        }

        private static void StopRun(DetachedRunRecord record)
        {
            using var orphan = DetachedCliRun.Reattach(record);
            orphan.KillTree();
        }

        /// <summary>
        /// Resume following a request that was running when scripts reloaded. Runs once per domain.
        /// </summary>
        private static void EnsureDetachedRunResumed()
        {
            // Session state is main-thread only; the delayCall registered at load runs this there.
            if (!MainThreadDispatcher.IsMainThread)
            {
                return;
            }
            lock (_operationLock)
            {
                if (_detachedRunChecked)
                {
                    return;
                }
                _detachedRunChecked = true;
            }

            DetachedRunRecord? record = null;
            try
            {
                var json = SessionState.GetString(DetachedRunSessionKey, string.Empty);
                SessionState.EraseString(DetachedRunSessionKey);
                if (!string.IsNullOrEmpty(json))
                {
                    record = JsonUtility.FromJson<DetachedRunRecord>(json);
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"Could not read the AI request kept across the script reload: {ex.Message}");
            }

            DetachedCliRun.DeleteStaleRunDirectories(
                record != null ? new[] { record.RunDirectory } : Array.Empty<string>());

            if (record == null)
            {
                // Any request marked active was interrupted by the reload and can't still be running.
                if (ConversationManager.IsActive)
                {
                    ConversationManager.IsActive = false;
                }
                return;
            }

            IDetachedRunService? service = null;
            try
            {
                service = GetOrCreateService() as IDetachedRunService;
            }
            catch (Exception ex)
            {
                Log.Warning($"No AI service to resume the request with: {ex.Message}");
            }

            if (service == null || _currentServiceId != record.ServiceId)
            {
                Log.Warning($"Stopping a {record.ServiceId} request that can't continue after the script reload");
                StopRun(record);
                ConversationManager.IsActive = false;
                return;
            }

            var operation = StartResume(service, record);
            lock (_operationLock)
            {
                _resumedOperations[record.CallerId] = operation;
            }
        }

        /// <summary>
        /// Follow a run started before the reload once no other request is running, queued like a prompt so its
        /// caller can cancel it; exposed for tests.
        /// </summary>
        internal static Task<bool> StartResume(IDetachedRunService service, DetachedRunRecord record)
        {
            var queued = new KeyValuePair<string, CancellationTokenSource>(record.CallerId, new CancellationTokenSource());
            lock (_operationLock)
            {
                _queuedPrompts.Add(queued);
                _resumingRecord = record;
            }
            return ResumeOperationAsync(service, record, queued);
        }

        private static async Task<bool> ResumeOperationAsync(
            IDetachedRunService service,
            DetachedRunRecord record,
            KeyValuePair<string, CancellationTokenSource> queued)
        {
            try
            {
                var acquired = false;
                try
                {
                    await _promptGate.WaitAsync(queued.Value.Token);
                    acquired = true;
                }
                catch (OperationCanceledException)
                {
                }

                // Leave the queue and become the active request in one step, as in SendPromptAsync.
                bool cancelled;
                lock (_operationLock)
                {
                    _queuedPrompts.Remove(queued);
                    cancelled = !acquired || queued.Value.IsCancellationRequested || record.CancelRequested;
                    if (!cancelled)
                    {
                        _activeCallerId = record.CallerId;
                    }
                    else if (_resumingRecord == record)
                    {
                        _resumingRecord = null;
                    }
                }
                if (cancelled)
                {
                    if (acquired)
                    {
                        _promptGate.Release();
                    }
                    StopRun(record);
                    ConversationManager.IsActive = false;
                    return false;
                }

                try
                {
                    ConversationManager.ClearError();
                    // The service takes the run before its first await; a cancel or a reload reaches it there.
                    var resume = service.ResumeAsync(record);
                    lock (_operationLock)
                    {
                        if (_resumingRecord == record)
                        {
                            _resumingRecord = null;
                        }
                    }
                    await resume;
                    FlushQueuedUpdates();
                    // The service treats a cancelled run as a clean end, but the caller didn't get its answer.
                    return !record.CancelRequested && string.IsNullOrEmpty(ConversationManager.GetLastError());
                }
                catch (Exception ex)
                {
                    UnityEngine.Debug.LogException(ex);
                    ConversationManager.SetError($"{ex.Message} ({ex.GetType().Name})");
                    return false;
                }
                finally
                {
                    SetActiveCaller(null);
                    _promptGate.Release();
                }
            }
            finally
            {
                queued.Value.Dispose();
            }
        }

        /// <summary>
        /// The request <paramref name="caller"/> had running when scripts last reloaded, if it is continuing in
        /// this domain. Completes with whether it succeeded, like <see cref="SendPromptAsync"/>. Returns null
        /// when there is none, or when it was already claimed.
        /// </summary>
        internal static Task<bool>? GetResumedOperation(CallerIdentity? caller)
        {
            EnsureDetachedRunResumed();
            var callerId = caller?.Id ?? string.Empty;
            lock (_operationLock)
            {
                if (!_resumedOperations.TryGetValue(callerId, out var operation))
                {
                    return null;
                }
                _resumedOperations.Remove(callerId);
                return operation;
            }
        }

        /// <summary>Lets one request run at a time; exposed for tests.</summary>
        internal static SemaphoreSlim PromptGate => _promptGate;

        private static void SetActiveCaller(string? callerId)
        {
            lock (_operationLock)
            {
                _activeCallerId = callerId;
            }
        }

        /// <summary>
        /// Get the current AI service, creating it if necessary based on settings.
        /// Uses AIServiceRegistry for service creation to support third-party services.
        /// Thread-safe: Uses lock to prevent race conditions during service switching.
        /// </summary>
        private static IAIService GetOrCreateService()
        {
            lock (_serviceLock)
            {
                // Read desired service ID from settings
                var desiredServiceId = Settings.SelectedServiceId.Value;

                // If service changed or doesn't exist, create new one
                if (_currentService == null || _currentServiceId != desiredServiceId)
                {
                    var isServiceSwitch = _currentServiceId != null && _currentServiceId != desiredServiceId;
                    Log.Info($"Switching to service: {desiredServiceId}");

                    // Dispose old service before creating new one
                    _currentService?.Dispose();
                    _currentService = null;
                    _currentServiceId = null;

                    // Clear all conversation states when switching services — session IDs are
                    // service-specific and cannot be reused across providers.
                    if (isServiceSwitch)
                    {
                        ConversationManager.ClearAll();
                    }

                    // Create new service via registry
                    if (AIServiceRegistry.IsServiceRegistered(desiredServiceId))
                    {
                        _currentService = AIServiceRegistry.CreateService(desiredServiceId);
                        _currentServiceId = desiredServiceId;
                    }
                    else
                    {
                        // Fall back to default service if requested one is not registered
                        var defaultServiceId = AIServiceRegistry.GetDefaultServiceId();
                        if (!string.IsNullOrEmpty(defaultServiceId))
                        {
                            Log.Warning($"Service '{desiredServiceId}' not available, falling back to '{defaultServiceId}'");
                            _currentService = AIServiceRegistry.CreateService(defaultServiceId!);
                            _currentServiceId = defaultServiceId;
                            Settings.SelectedServiceId.SetValue(defaultServiceId, Origins.Self, Utils.ToolDescriptor);
                        }
                        else
                        {
                            Log.Error("No AI services available");
                            throw new InvalidOperationException("No AI services available");
                        }
                    }
                }

                return _currentService!;
            }
        }

        /// <summary>
        /// Get the current AI service instance (for settings UI).
        /// </summary>
        internal static IAIService? GetCurrentService()
        {
            return _currentService;
        }

        /// <summary>
        /// Send a prompt to the currently configured AI service.
        /// </summary>
        /// <param name="prompt">The text prompt to send</param>
        /// <param name="caller">Caller identity for telemetry tracking</param>
        /// <param name="images">Optional list of image attachments</param>
        /// <param name="cancellationToken">Optional cancellation token for async operation</param>
        /// <param name="systemPrompt">Contextual information for AI</param>
        /// <returns>True if prompt was sent successfully, false otherwise</returns>
        /// <remarks>
        /// Call from the main thread. Before returning, this applies the conversation and error updates the
        /// service queued for the main thread, and those can only run there.
        /// </remarks>
        public static async Task<bool> SendPromptAsync(string prompt, CallerIdentity? caller, List<ImageAttachment>? images = null, CancellationToken cancellationToken = default, string? systemPrompt = null)
        {
            var startTime = DateTime.UtcNow;
            var success = false;
            var callerId = caller?.Id ?? string.Empty;
            var queued = new KeyValuePair<string, CancellationTokenSource>(
                callerId, CancellationTokenSource.CreateLinkedTokenSource(cancellationToken));

            try
            {
                // Send telemetry before processing
                SendPromptTelemetry(prompt, images, caller, isStart: true);

                var service = GetOrCreateService();
                EnsureDetachedRunResumed();

                lock (_operationLock)
                {
                    _queuedPrompts.Add(queued);
                }
                try
                {
                    await _promptGate.WaitAsync(queued.Value.Token);
                }
                catch
                {
                    lock (_operationLock)
                    {
                        _queuedPrompts.Remove(queued);
                    }
                    throw;
                }

                // Leave the queue and become the active request in one step, so a cancel always finds this prompt.
                // A cancel that reached it while queued, after the gate was already handed over, still applies.
                bool cancelledWhileQueued;
                lock (_operationLock)
                {
                    _queuedPrompts.Remove(queued);
                    cancelledWhileQueued = queued.Value.IsCancellationRequested;
                    if (!cancelledWhileQueued)
                    {
                        _activeCallerId = callerId;
                    }
                }
                if (cancelledWhileQueued)
                {
                    _promptGate.Release();
                    return false;
                }

                try
                {
                    // Clear any stale error before dispatch so the post-call check
                    // below reflects only this run, even if a service neglects to
                    // clear its own error on entry.
                    ConversationManager.ClearError();
                    await service.ProcessUserInputAsync(prompt, caller, images, cancellationToken, systemPrompt);

                    // Run the conversation and error updates the service queued for the main thread, which
                    // a minimized editor doesn't drain, before the caller reads them.
                    FlushQueuedUpdates();

                    // A service can fail (timeout, non-zero exit, handled exception) by
                    // recording an error instead of throwing. Treat a recorded error as a
                    // failed send so callers don't render partial output as success.
                    if (!string.IsNullOrEmpty(ConversationManager.GetLastError()))
                    {
                        return false;
                    }

                    success = true;
                    return true;
                }
                finally
                {
                    SetActiveCaller(null);
                    _promptGate.Release();
                }
            }
            catch (OperationCanceledException) when (queued.Value.IsCancellationRequested)
            {
                // Cancelled while waiting for another request to finish.
                return false;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogException(ex);
                MainThreadDispatcher.ExecuteOnMainThread(() =>
                {
                    ConversationManager.SetError($"{ex.Message} ({ex.GetType().Name})");
                });
                FlushQueuedUpdates();
                return false;
            }
            finally
            {
                queued.Value.Dispose();
                // Send completion telemetry with duration
                var duration = (DateTime.UtcNow - startTime).TotalMilliseconds;
                SendPromptTelemetry(prompt, images, caller, isStart: false, duration, success);
            }
        }

        private static void FlushQueuedUpdates()
        {
            if (!MainThreadDispatcher.Flush())
            {
                Log.Error("Called off the main thread, so the conversation and error updates the AI service " +
                    "queued were not applied before reading the result. Call SendPromptAsync from the main thread.");
            }
        }

        /// <summary>
        /// Send prompt telemetry event to track usage metrics.
        /// </summary>
        private static void SendPromptTelemetry(string prompt, List<ImageAttachment>? images,
            CallerIdentity? caller, bool isStart, double duration = 0, bool success = false,
            int? inputTokens = null, int? outputTokens = null)
        {
            try
            {
                var sessionId = ConversationManager.GetSessionId();
                var serviceName = _currentService?.ServiceName ?? "None";
                var eventName = isStart
                    ? AgentBridgeTelemetryConstants.FalcoEventName.PromptSent
                    : AgentBridgeTelemetryConstants.FalcoEventName.PromptCompleted;
                // Send prompt sent event (when we send)
                AgentBridgeTelemetry.SendEvent(eventName,
                    eventData =>
                    {
                        eventData.SetMetadata(AgentBridgeTelemetryConstants.AnnotationType.SessionId, sessionId);
                        eventData.SetMetadata(AgentBridgeTelemetryConstants.AnnotationType.ServiceType, serviceName);
                        eventData.SetMetadata(AgentBridgeTelemetryConstants.AnnotationType.ImageCount,
                            images?.Count ?? 0);
                        eventData.SetMetadata(AgentBridgeTelemetryConstants.AnnotationType.Duration, duration);
                        eventData.SetMetadata(AgentBridgeTelemetryConstants.AnnotationType.Success, success);
                        eventData.SetMetadata(AgentBridgeTelemetryConstants.AnnotationType.CallerId,
                            caller?.Id);
                    });
            }
            catch (Exception)
            {
                // ignored
            }
        }

        /// <summary>
        /// Clear the conversation for the specified caller.
        /// </summary>
        public static void ClearConversation(CallerIdentity caller)
        {
            Log.Info($"Clearing conversation for caller: {caller.Id}");
            _currentService?.ClearSession();
            ConversationManager.ClearForCaller(caller);
        }

        /// <summary>
        /// Cancel the current AI operation if one is in progress.
        /// </summary>
        public static async Task CancelCurrentOperationAsync(CallerIdentity caller)
        {
            var callerId = caller?.Id ?? string.Empty;
            string? activeCallerId;
            lock (_operationLock)
            {
                foreach (var queued in _queuedPrompts)
                {
                    if (queued.Key == callerId)
                    {
                        queued.Value.Cancel();
                    }
                }
                // A resumed request the service hasn't taken yet is stopped once it gets there.
                if (_resumingRecord != null && _resumingRecord.CallerId == callerId)
                {
                    _resumingRecord.CancelRequested = true;
                }
                activeCallerId = _activeCallerId;
            }

            // Leave another caller's request running. With no tracked request, the service may still be busy
            // with one started outside this manager, so cancel that.
            if (_currentService != null && (activeCallerId == null || activeCallerId == callerId))
            {
                Log.Info("Cancelling current operation");
                await _currentService.CancelCurrentOperationAsync();
            }
        }

        /// <summary>
        /// Get all messages in the current conversation.
        /// </summary>
        public static List<ConversationMessage> GetConversationHistory()
        {
            return ConversationManager.GetMessages();
        }

        /// <summary>
        /// Get messages for a specific caller.
        /// </summary>
        public static List<ConversationMessage> GetConversationHistoryForCaller(CallerIdentity? caller)
        {
            return ConversationManager.GetMessagesForCaller(caller);
        }

        /// <summary>
        /// Check if an AI operation is currently in progress.
        /// </summary>
        public static bool IsProcessing()
        {
            return ConversationManager.IsActive;
        }

        /// <summary>
        /// Get the last error message if any occurred.
        /// </summary>
        public static string? GetLastError()
        {
            var error = ConversationManager.GetLastError();
            return string.IsNullOrEmpty(error) ? null : error;
        }

        /// <summary>
        /// Clear the last error message.
        /// </summary>
        public static void ClearError(CallerIdentity caller)
        {
            ConversationManager.ClearError();
        }

        /// <summary>
        /// Check if there is an active conversation session.
        /// </summary>
        public static bool HasActiveSession()
        {
            return _currentService?.HasActiveSession ?? false;
        }

        /// <summary>
        /// Get the current session ID for the default conversation.
        /// </summary>
        public static string GetSessionId()
        {
            return ConversationManager.GetSessionId();
        }

        /// <summary>
        /// Get the session ID for a specific caller's conversation.
        /// </summary>
        public static string GetSessionIdForCaller(CallerIdentity? caller)
        {
            return ConversationManager.GetSessionIdForCaller(caller);
        }

        /// <summary>
        /// Get the cumulative token/cost usage for a specific caller's conversation.
        /// </summary>
        public static UsageTotals GetUsageForCaller(CallerIdentity? caller)
        {
            return ConversationManager.GetUsageForCaller(caller);
        }

        /// <summary>
        /// Get the shell command to resume the session for a specific caller in a terminal.
        /// Returns null if the service does not support terminal resume or no session is active.
        /// </summary>
        public static string? GetResumeCommandForCaller(CallerIdentity? caller)
        {
            var sessionId = ConversationManager.GetSessionIdForCaller(caller);
            if (string.IsNullOrEmpty(sessionId))
            {
                return null;
            }

            var service = _currentService as AIServiceBase;
            return service?.GetResumeCommand(sessionId);
        }

        /// <summary>
        /// Get the name of the currently active AI service.
        /// </summary>
        public static string GetCurrentServiceName()
        {
            return _currentService?.ServiceName ?? "None";
        }

        /// <summary>
        /// Switch to a different AI service by ID.
        /// This will dispose the current service and create a new one.
        /// </summary>
        /// <param name="serviceId">The service ID to switch to</param>
        public static void SwitchService(string serviceId)
        {
            // Check if we're already using the requested service ID (early exit optimization)
            if (_currentServiceId == serviceId)
            {
                return;
            }

            if (!AIServiceRegistry.IsServiceRegistered(serviceId))
            {
                UnityEngine.Debug.LogWarning($"[AgentBridge] Service '{serviceId}' is not registered");
                return;
            }

            Log.Info($"Switching to service: {serviceId}");

            // Update settings
            Settings.SelectedServiceId.SetValue(serviceId, Origins.Self, Utils.ToolDescriptor);

            // Dispose old service before creating new one
            _currentService?.Dispose();
            _currentService = null;
            _currentServiceId = null;

            // Clear all conversation states — session IDs are service-specific
            // and cannot be reused across providers.
            ConversationManager.ClearAll();

            // This will create the new service on next use
            GetOrCreateService();
        }

        /// <summary>
        /// Ensure the service is initialized based on current settings.
        /// This can be called to explicitly initialize the service without sending a prompt.
        /// </summary>
        public static void EnsureServiceInitialized()
        {
            Log.Info("Explicitly initializing service...");
            GetOrCreateService();
        }

        /// <summary>
        /// Internal cleanup method for disposing services.
        /// Called during domain reload and app shutdown.
        /// </summary>
        internal static void Cleanup()
        {
            _currentService?.Dispose();
            _currentService = null;
            _currentServiceId = null;
        }
    }
}
