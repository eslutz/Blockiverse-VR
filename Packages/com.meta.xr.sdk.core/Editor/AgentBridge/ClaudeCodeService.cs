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
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Meta.XR.Editor.Id;
using Meta.XR.Editor.Settings;
using Meta.XR.Json;
using UnityEngine;

namespace Meta.XR.AI.AgentBridge
{
    /// <summary>
    /// Service for handling Claude Code CLI integration in Unity Editor.
    /// Ported from MCPProxy to Unity.
    /// </summary>
    [RegisterAIService(ServiceId, "Claude Code", Priority = 0, ExecutableName = "claude", SkillsSubPath = ".claude/skills")]
    public class ClaudeCodeService : AIServiceBase, IServiceSettingsUI, IServiceValidation, IServiceCommandLineArguments, IServiceCommandLineArgumentsValidation, IDetachedRunService
    {
        /// <summary>
        /// The unique service identifier for Claude Code.
        /// </summary>
        public const string ServiceId = "claudecode";

        private const int ValidationTimeoutSeconds = 10;
        private const string ResultReceivedState = "result";

        // Claude Code options by the values they take, from `claude --help` (2.1), used when the help can't be
        // read. Options not listed here are assumed to take an optional value.
        private static readonly string[] FallbackNoValueOptions =
        {
            "-c", "--continue", "-h", "--help", "-p", "--print", "-v", "--version",
            "--allow-dangerously-skip-permissions", "--ax-screen-reader", "--bare", "--bg", "--background",
            "--brief", "--chrome", "--dangerously-skip-permissions", "--desktop", "--disable-slash-commands",
            "--exclude-dynamic-system-prompt-sections", "--fork-session", "--forward-subagent-text", "--ide",
            "--include-hook-events", "--include-partial-messages", "--no-chrome", "--no-session-persistence",
            "--replay-user-messages", "--restricted", "--safe-mode", "--strict-mcp-config", "--tmux", "--verbose",
        };

        private static readonly string[] FallbackRepeatableOptions =
        {
            "--add-dir", "--allowedTools", "--allowed-tools", "--betas", "--disallowedTools", "--disallowed-tools",
            "--file", "--mcp-config", "--tools",
        };

        private static readonly string[] FallbackRequiredValueOptions =
        {
            "--agent", "--agents", "--append-system-prompt", "--autocompact", "--debug-file", "--effort",
            "--environment", "--fallback-model", "--input-format", "--json-schema", "--max-budget-usd", "--model",
            "-n", "--name", "--output-format", "--permission-mode", "--permission-prompts", "--plugin-dir",
            "--plugin-url", "--remote-control-session-name-prefix", "--session-id", "--setting-sources",
            "--settings", "--system-prompt", "--system-prompt-snapshot",
        };

        /// <summary>
        /// Settings specific to Claude Code service.
        /// Co-located with service implementation for better maintainability.
        /// </summary>
        public static class ClaudeCodeSettings
        {
            private static readonly IIdentified Owner = new ClaudeCodeDescriptor();

            internal static readonly UserString ExecutablePath = new UserString
            {
                Uid = nameof(ExecutablePath),
                Owner = Owner,
                Default = "",
                Label = "Executable Path",
                Tooltip = "Optional path to Claude Code executable. Leave empty to use PATH environment variable.",
                SendTelemetry = false
            };

            internal static readonly UserString AdditionalArguments = new UserString
            {
                Uid = nameof(AdditionalArguments),
                Owner = Owner,
                Default = "",
                Label = "Additional Arguments",
                Tooltip = "Arguments appended to the Claude Code CLI command.",
                SendTelemetry = false
            };

            private class ClaudeCodeDescriptor : IIdentified
            {
                public string Id => "AgentBridge.ClaudeCode";
            }
        }

        private readonly SemaphoreSlim _executionSemaphore = new(1, 1); // Only allow one execution at a time
        private readonly DetachedRunSlot _runs = new();
        private bool _disposed = false;
        private ValidationResult _currentValidationResult = ValidationResult.Unknown();
        private readonly SemaphoreSlim _validationSemaphore = new(1, 1);

        /// <inheritdoc/>
        public override string ServiceName => "Claude Code";

        /// <inheritdoc/>
        public override bool HasActiveSession => !string.IsNullOrEmpty(ConversationManager.GetSessionId());

        /// <inheritdoc />
        public ValidationResult CurrentValidationResult => CommandLineArguments.ResolveValidationResult(
            ServiceId,
            ClaudeCodeSettings.ExecutablePath.Value,
            AdditionalCommandLineArguments,
            _currentValidationResult);

        /// <inheritdoc />
        public string AdditionalCommandLineArguments
        {
            get => ClaudeCodeSettings.AdditionalArguments.Value;
            set
            {
                if (value == ClaudeCodeSettings.AdditionalArguments.Value)
                {
                    return;
                }

                ClaudeCodeSettings.AdditionalArguments.SetValue(value);
                _currentValidationResult = ValidationResult.Unknown();
            }
        }

        /// <summary>
        /// Constructor - performs startup cleanup of old temp files.
        /// </summary>
        public ClaudeCodeService()
        {
            CleanupOldTempFiles();
        }

        /// <summary>
        /// Clean up old temporary image files from previous sessions.
        /// This prevents temp file accumulation after crashes or abnormal termination.
        /// </summary>
        private void CleanupOldTempFiles()
        {
            try
            {
                var tempDir = Application.temporaryCachePath;
                if (!Directory.Exists(tempDir))
                {
                    return;
                }

                // Find all temp files matching our pattern: claude_image_*.{png,jpg,gif,webp}
                var patterns = new[] { "claude_image_*.png", "claude_image_*.jpg", "claude_image_*.gif", "claude_image_*.webp" };
                var oldFiles = new List<string>();

                foreach (var pattern in patterns)
                {
                    var files = Directory.GetFiles(tempDir, pattern);
                    oldFiles.AddRange(files);
                }

                if (oldFiles.Count > 0)
                {
                    Log.Info($"Cleaning up {oldFiles.Count} old temp image file(s)");

                    foreach (var file in oldFiles)
                    {
                        try
                        {
                            File.Delete(file);
                        }
                        catch (Exception ex)
                        {
                            Log.Warning($"Failed to delete old temp file {file}: {ex.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"Error during temp file cleanup: {ex.Message}");
            }
        }

        /// <summary>
        /// Process user input through Claude Code CLI.
        /// </summary>
        public override async Task ProcessUserInputAsync(string userInput, CallerIdentity? caller, List<ImageAttachment>? images = null, CancellationToken cancellationToken = default, string? systemPrompt = null)
        {
            // Wait for any previous execution to complete
            await _executionSemaphore.WaitAsync(cancellationToken);
            try
            {
                Log.Info($"Processing user input through Claude Code: {userInput}");
                if (images != null && images.Count > 0)
                {
                    Log.Info($"Processing with {images.Count} image(s)");
                }

                ConversationManager.IsActive = true;
                ConversationManager.ClearError();

                // Add the user's input to the conversation history
                ConversationManager.AddMessage("user", userInput, caller: caller);

                await ExecuteClaudeCodeAsync(userInput, images, systemPrompt, caller);

                // Clear error on success
                ConversationManager.ClearError();
            }
            catch (Exception ex)
            {
                RecordFailure(ex);
            }
            finally
            {
                ConversationManager.IsActive = false;
                _executionSemaphore.Release();
            }
        }

        private static void RecordFailure(Exception ex)
        {
            UnityEngine.Debug.LogException(ex);
            // A plain Exception already carries its detail in the message
            // (e.g. "Claude Code exited with code N"); only annotate with the
            // type when it adds information, such as TimeoutException.
            ConversationManager.SetError(ex.GetType() == typeof(Exception)
                ? ex.Message
                : $"{ex.Message} ({ex.GetType().Name})");
        }

        /// <inheritdoc />
        DetachedRunRecord? IDetachedRunService.DetachForReload() => _runs.Detach();

        /// <inheritdoc />
        async Task IDetachedRunService.ResumeAsync(DetachedRunRecord record)
        {
            _runs.BeginResume(record);
            await _executionSemaphore.WaitAsync();
            try
            {
                Log.Info($"Resuming Claude Code output after a script reload (caller: {record.CallerId})");
                ConversationManager.IsActive = true;
                ConversationManager.ClearError();
                await FollowRunAsync(DetachedCliRun.Reattach(record), record.Caller);
                ConversationManager.ClearError();
            }
            catch (Exception ex)
            {
                RecordFailure(ex);
            }
            finally
            {
                _runs.EndResume(record);
                ConversationManager.IsActive = false;
                _executionSemaphore.Release();
            }
        }

        /// <summary>
        /// Clear the current session to start fresh.
        /// </summary>
        public override void ClearSession()
        {
            Log.Info("Clearing Claude Code session");
            ConversationManager.Clear();
        }

        /// <summary>
        /// Cancel the current operation if one is in progress.
        /// </summary>
        public override async Task CancelCurrentOperationAsync()
        {
            if (await _runs.CancelAsync())
            {
                Log.Info("Cancelled Claude Code operation");
            }
        }

        /// <summary>
        /// Execute Claude Code CLI with the given user input and optional images.
        /// </summary>
        private async Task ExecuteClaudeCodeAsync(string userInput, List<ImageAttachment>? images, string? systemPrompt, CallerIdentity? caller)
        {
            var currentSessionId = ConversationManager.GetSessionIdForCaller(caller);
            Log.Info($"Executing Claude Code (session: {currentSessionId ?? "new"}, caller: {caller?.Id ?? "default"})");

            // Create process start info with ArgumentList (safe from injection)
            // The user prompt goes in through stdin, avoiding CLI argument parsing issues
            var processStartInfo = new ProcessStartInfo
            {
                FileName = "claude",
                UseShellExecute = false
            };

            // On macOS, Unity launched from Finder doesn't inherit the user's shell PATH.
            // Resolve the login shell PATH so auth helpers (apiKeyHelper, claude-meta) are found.
            // See D97832865 for the canonical fix in AIServiceBase.
            ApplyLoginShellPathToProcess(processStartInfo);

            // Add arguments individually (no escaping needed!)
            processStartInfo.ArgumentList.Add("-p"); // non-interactive mode
            processStartInfo.ArgumentList.Add("--output-format");
            processStartInfo.ArgumentList.Add("stream-json");
            processStartInfo.ArgumentList.Add("--include-partial-messages");
            processStartInfo.ArgumentList.Add("--verbose");
            processStartInfo.ArgumentList.Add("--dangerously-skip-permissions");

            CommandLineArguments.AppendTo(processStartInfo, AdditionalCommandLineArguments);

            var newSession = string.IsNullOrEmpty(currentSessionId);

            // Include system prompt only when starting a new session
            if (newSession && systemPrompt is not null)
            {
                processStartInfo.ArgumentList.Add("--system-prompt");
                processStartInfo.ArgumentList.Add(systemPrompt);
            }

            // If we have an existing session, resume it
            if (!newSession)
            {
                processStartInfo.ArgumentList.Add("--resume");
                processStartInfo.ArgumentList.Add(currentSessionId);
            }

            // Handle images if provided - save them in the run folder, which is deleted with the run
            var runDirectory = DetachedCliRun.CreateRunDirectory();
            var tempImageFiles = new List<string>();
            if (images != null && images.Count > 0)
            {
                try
                {
                    for (int i = 0; i < images.Count; i++)
                    {
                        var image = images[i];
                        if (string.IsNullOrEmpty(image.Data))
                        {
                            Log.Warning($"Image {i} has no data, skipping");
                            continue;
                        }

                        // Determine file extension from media type
                        var extension = ".png"; // default
                        if (!string.IsNullOrEmpty(image.MediaType))
                        {
                            if (image.MediaType.Contains("jpeg") || image.MediaType.Contains("jpg"))
                                extension = ".jpg";
                            else if (image.MediaType.Contains("png"))
                                extension = ".png";
                            else if (image.MediaType.Contains("gif"))
                                extension = ".gif";
                            else if (image.MediaType.Contains("webp"))
                                extension = ".webp";
                        }

                        // Create temp file
                        var tempFileName = $"claude_image_{Guid.NewGuid()}{extension}";
                        var tempFilePath = Path.Combine(runDirectory, tempFileName);

                        // Decode base64 and write to file
                        var imageBytes = Convert.FromBase64String(image.Data);
                        File.WriteAllBytes(tempFilePath, imageBytes);
                        tempImageFiles.Add(tempFilePath);

                        Log.Info($"Saved image {i} to: {tempFilePath} ({imageBytes.Length} bytes)");
                    }

                    // Add image arguments
                    foreach (var imagePath in tempImageFiles)
                    {
                        processStartInfo.ArgumentList.Add("--image");
                        processStartInfo.ArgumentList.Add(imagePath);
                    }

                    Log.Info($"Added {tempImageFiles.Count} image(s) to command");
                }
                catch (Exception imgEx)
                {
                    Log.Error($"Failed to process images: {imgEx.Message}");
                    // Clean up temp files
                    foreach (var tempFile in tempImageFiles)
                    {
                        try { File.Delete(tempFile); } catch { }
                    }
                    tempImageFiles.Clear();
                }
            }

            // User input will be passed via stdin (not as an argument)
            // This avoids CLI argument parsing issues with special characters

            Log.Info($"Executing: claude with {processStartInfo.ArgumentList.Count} arguments");

            try
            {
                // Resolve executable via login shell if needed (Unity on macOS doesn't inherit shell PATH)
                processStartInfo.FileName = ResolveExecutable(ClaudeCodeSettings.ExecutablePath.Value, "claude");

                // Set login shell PATH so auth helpers (e.g. apiKeyHelper) and dependencies are found
                ApplyLoginShellPath(processStartInfo);
            }
            catch
            {
                DetachedCliRun.DeleteRunDirectory(runDirectory);
                throw;
            }

            var run = DetachedCliRun.Start(processStartInfo, runDirectory, userInput, ServiceId, caller?.Id);
            await FollowRunAsync(run, caller);
        }

        /// <summary>
        /// Follow a Claude Code run to the end, streaming its output into the conversation.
        /// </summary>
        private async Task FollowRunAsync(DetachedCliRun run, CallerIdentity? caller)
        {
            var record = run.Record;
            string? resultError = null;
            // Output read before a script reload isn't delivered again.
            if (record.StdoutOffset > 0)
            {
                foreach (var line in run.ReadAllStdout().Split('\n'))
                {
                    if (TryReadResult(line, out var error))
                    {
                        resultError = error;
                        record.ProviderState = ResultReceivedState;
                    }
                }
            }
            try
            {
                var exitCode = await _runs.FollowAsync(
                    run,
                    ServiceName,
                    caller?.Id,
                    (line, monitor) =>
                    {
                        // Before the monitor can stop the run on a failed result.
                        if (TryReadResult(line, out var error))
                        {
                            resultError = error;
                            record.ProviderState = ResultReceivedState;
                        }
                        TrackToolCalls(line, monitor);
                        ProcessOutputLine(line, caller);
                    },
                    line => Log.Warning($"Claude Code stderr: {line}"));
                Log.Info($"Claude Code exited with code: {exitCode?.ToString() ?? "unknown"}");

                // A user cancellation is not a failure.
                if (record.CancelRequested)
                {
                    return;
                }

                if (resultError != null)
                {
                    throw new Exception($"Claude Code reported an error: {resultError}");
                }

                if (exitCode is int code && code != 0)
                {
                    throw new Exception(run.WithStderrDetail($"Claude Code exited with code {code}"));
                }

                // The exit code can be unknown for a run picked up after a script reload.
                if (exitCode == null && record.ProviderState != ResultReceivedState)
                {
                    throw new Exception(run.WithStderrDetail("Claude Code stopped before it finished responding"));
                }
            }
            catch (Exception ex) when (record.CancelRequested)
            {
                // A user cancellation is not a failure, even if the run threw while it was being stopped.
                Log.Info($"Claude Code run cancelled: {ex.Message}");
            }
            finally
            {
                run.Dispose();
            }
        }

        /// <summary>
        /// Report open tool calls and the end of the turn from Claude Code stream-json to the activity monitor.
        /// </summary>
        internal static void TrackToolCalls(string line, AgentActivityMonitor monitor)
        {
            if (!line.Contains("\"tool_use\"") && !line.Contains("\"tool_result\"") && !line.Contains("\"result\""))
            {
                return;
            }

            try
            {
                var json = JsonObject.Parse(line);
                var type = json["type"]?.ToString();
                if (type == "result")
                {
                    monitor.TurnEnded(failed: ReadResultError(json) != null);
                    return;
                }

                if ((type != "assistant" && type != "user") || !(json["message"]?["content"] is JsonArray content))
                {
                    return;
                }

                foreach (var block in content)
                {
                    switch (block?["type"]?.ToString())
                    {
                        case "tool_use":
                            monitor.ToolStarted(block["id"]?.ToString() ?? string.Empty);
                            break;
                        case "tool_result":
                            monitor.ToolFinished(block["tool_use_id"]?.ToString() ?? string.Empty);
                            break;
                    }
                }
            }
            catch (Exception)
            {
                // Not a JSON event line.
            }
        }

        /// <summary>
        /// Read a stream-json `result` event, which ends the turn. <paramref name="error"/> is what the event
        /// reports with `is_error`, or null for a turn that succeeded.
        /// </summary>
        /// <returns>False for any other line.</returns>
        internal static bool TryReadResult(string line, out string? error)
        {
            error = null;
            if (!line.Contains("\"result\""))
            {
                return false;
            }

            try
            {
                var json = JsonObject.Parse(line);
                if (json["type"]?.ToString() != "result")
                {
                    return false;
                }
                error = ReadResultError(json);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string? ReadResultError(JsonObject json)
        {
            if (!string.Equals(json["is_error"]?.ToString(), "true", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            var text = json["result"]?.ToString();
            if (string.IsNullOrWhiteSpace(text))
            {
                text = json["subtype"]?.ToString();
            }
            return string.IsNullOrWhiteSpace(text) ? "the request failed without an error message" : text!.Trim();
        }

        /// <summary>
        /// Resolve the user's login shell PATH and apply it to a ProcessStartInfo.
        /// On macOS, Unity launched from Finder/Spotlight doesn't inherit the shell PATH,
        /// so CLI tools and auth helpers (apiKeyHelper, claude-meta) aren't found.
        /// Temporary inline fix until D97832865 lands in AIServiceBase.
        /// </summary>
        private static string? _cachedLoginShellPath;

        private static void ApplyLoginShellPathToProcess(ProcessStartInfo psi)
        {
#if UNITY_EDITOR_OSX
            if (_cachedLoginShellPath == null)
            {
                try
                {
                    var shell = Environment.GetEnvironmentVariable("SHELL") ?? "/bin/bash";
                    var shellPsi = new ProcessStartInfo
                    {
                        FileName = shell,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    shellPsi.ArgumentList.Add("-l");
                    shellPsi.ArgumentList.Add("-c");
                    shellPsi.ArgumentList.Add("echo $PATH");

                    using var process = new Process { StartInfo = shellPsi };
                    process.Start();
                    var output = process.StandardOutput.ReadToEnd().Trim();
                    if (process.WaitForExit(5000) && process.ExitCode == 0 && !string.IsNullOrEmpty(output))
                    {
                        _cachedLoginShellPath = output;
                        Log.Info($"Resolved login shell PATH ({output.Split(':').Length} entries)");
                    }
                    else
                    {
                        _cachedLoginShellPath = ""; // empty = don't retry
                    }
                }
                catch (Exception ex)
                {
                    Log.Warning($"Failed to resolve login shell PATH: {ex.Message}");
                    _cachedLoginShellPath = "";
                }
            }

            if (!string.IsNullOrEmpty(_cachedLoginShellPath))
            {
                psi.Environment["PATH"] = _cachedLoginShellPath;
            }
#endif
        }

        /// <summary>
        /// Process a single line of output from Claude Code.
        /// </summary>
        private void ProcessOutputLine(string line, CallerIdentity? caller)
        {
            try
            {
                // Extract session ID from output
                if (line.Contains("\"session_id\":"))
                {
                    ExtractAndStoreSessionId(line, caller);
                }

                // The terminal stream-json "result" event carries cumulative token
                // usage and cost for the run; capture it for the caller.
                if (line.Contains("\"type\":\"result\""))
                {
                    ExtractAndStoreUsage(line, caller);
                }

                // Parse conversation content
                var conversationInfo = GetConversationContent(line);
                if (conversationInfo.HasContent)
                {
                    // Update conversation on main thread
                    MainThreadDispatcher.ExecuteOnMainThread(() =>
                    {
                        var message = new ConversationMessage
                        {
                            MessageId = conversationInfo.MessageId ?? Guid.NewGuid().ToString(),
                            MessageType = conversationInfo.MessageType,
                            Content = conversationInfo.Content,
                            ToolName = conversationInfo.ToolName ?? string.Empty,
                            Method = conversationInfo.Method ?? string.Empty,
                            Target = conversationInfo.Target ?? string.Empty,
                            Rationale = conversationInfo.Rationale ?? string.Empty,
                            CallerId = caller?.Id ?? string.Empty,
                            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                            IsStreaming = conversationInfo.IsStreaming,
                            IsDelta = conversationInfo.IsDelta
                        };

                        ConversationManager.AddMessage(message);
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Warning($"Error processing output line: {ex.Message}");
            }
        }

        /// <summary>
        /// Extract and store session ID from Claude Code output for the given caller.
        /// </summary>
        private void ExtractAndStoreSessionId(string line, CallerIdentity? caller)
        {
            try
            {
                var json = JsonObject.Parse(line);
                var sessionId = json["session_id"]?.ToString();

                if (!string.IsNullOrEmpty(sessionId))
                {
                    MainThreadDispatcher.ExecuteOnMainThread(() =>
                    {
                        ConversationManager.SetSessionIdForCaller(caller, sessionId!);
                        Log.Info($"Session ID for caller '{caller?.Id ?? "default"}': {sessionId}");
                    });
                }
            }
            catch
            {
                // Ignore parsing errors for session ID extraction
            }
        }

        /// <summary>
        /// Extract cumulative token/cost usage from the Claude Code stream-json "result"
        /// event and accumulate it for the given caller. Non-result lines are ignored.
        /// </summary>
        private void ExtractAndStoreUsage(string line, CallerIdentity? caller)
        {
            try
            {
                var json = JsonObject.Parse(line);
                if (json["type"]?.ToString() != "result")
                {
                    return;
                }

                var usage = json["usage"] as JsonObject;
                long input = usage?["input_tokens"]?.ToObject<long?>() ?? 0;
                long output = usage?["output_tokens"]?.ToObject<long?>() ?? 0;
                long cacheRead = usage?["cache_read_input_tokens"]?.ToObject<long?>() ?? 0;
                long cacheCreation = usage?["cache_creation_input_tokens"]?.ToObject<long?>() ?? 0;
                double cost = json["total_cost_usd"]?.ToObject<double?>() ?? 0;

                if (input == 0 && output == 0 && cacheRead == 0 && cacheCreation == 0 && cost == 0)
                {
                    return;
                }

                MainThreadDispatcher.ExecuteOnMainThread(() =>
                {
                    ConversationManager.AddUsageForCaller(
                        caller, input, output, cacheRead, cacheCreation, cost);
                });
            }
            catch
            {
                // Ignore parsing errors for usage extraction
            }
        }

        /// <inheritdoc />
        public override string? GetResumeCommand(string sessionId)
        {
            var executable = ResolveExecutable(ClaudeCodeSettings.ExecutablePath.Value, "claude");
            return $"{executable} --resume {sessionId}";
        }

        /// <summary>
        /// Dispose of resources used by the service.
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (_disposed) return;

            if (disposing)
            {
                _runs.Kill();
                _executionSemaphore?.Dispose();
                _validationSemaphore.Dispose();
            }

            _disposed = true;
            base.Dispose(disposing);
        }

        #region IServiceSettingsUI Implementation

        /// <summary>
        /// Render Claude Code-specific settings UI (simple version for 3P compatibility).
        /// </summary>
        public void DrawSettingsUI()
        {
            UnityEditor.EditorGUILayout.LabelField("Claude Code Settings", UnityEditor.EditorStyles.boldLabel);
            UnityEditor.EditorGUILayout.LabelField("Executable Path", ClaudeCodeSettings.ExecutablePath.Value);
        }

        /// <summary>
        /// Render Claude Code-specific settings UI (full version with Meta settings infrastructure).
        /// </summary>
        public void DrawSettingsUI(Origins origins, IIdentified originData)
        {
            UnityEditor.EditorGUILayout.LabelField("Claude Code Settings", UnityEditor.EditorStyles.boldLabel);
            ClaudeCodeSettings.ExecutablePath.DrawForGUI(origins, originData, OnExecutablePathChanged);
        }

        /// <summary>
        /// Reset Claude Code settings to defaults.
        /// </summary>
        public void ResetSettingsToDefaults()
        {
            ClaudeCodeSettings.ExecutablePath.Reset();
            ClaudeCodeSettings.AdditionalArguments.Reset();
            OnExecutablePathChanged();
        }

        private void OnExecutablePathChanged()
        {
            ClearResolvedExecutablePath();
            _currentValidationResult = ValidationResult.Unknown();
            CommandLineArguments.InvalidateValidationResult(ServiceId);
        }

        #endregion

        #region IServiceValidation Implementation

        /// <inheritdoc />
        public Task<ValidationResult> ValidateConfigurationAsync()
        {
            return ValidateConfigurationAsync(false);
        }

        /// <inheritdoc />
        public async Task<ValidationResult> ValidateCommandLineArgumentsAsync()
        {
            var result = await ValidateConfigurationAsync(true);
            return CommandLineArguments.RecordValidationResult(
                ServiceId,
                ClaudeCodeSettings.ExecutablePath.Value,
                AdditionalCommandLineArguments,
                result);
        }

        // The smoke test can't catch a stray word: Claude Code merges it with the prompt and still exits 0.
        internal async Task<string?> FindStrayPositionalArgumentAsync(
            string configuredPath,
            IReadOnlyList<string> additionalArguments)
        {
            var help = new ProcessStartInfo { FileName = ResolveExecutable(configuredPath, "claude") };
            help.ArgumentList.Add("--help");
            ApplyLoginShellPath(help);
            var helpText = await CommandLineArguments.ReadOutputAsync(
                help, CommandLineArguments.HelpTimeoutSeconds * 1000);
            var options = helpText == null
                ? new Dictionary<string, CommandLineArguments.OptionArity>()
                : CommandLineArguments.ParseHelpOptions(helpText);
            // Too few parsed options means the help couldn't be read or has an unexpected format.
            if (options.Count < 10)
            {
                Log.Warning(
                    $"Could not read Claude Code options from --help ({helpText?.Length ?? 0} characters, " +
                    $"{options.Count} options); checking against the common Claude Code options instead.");
                options = GetFallbackOptions();
            }

            return CommandLineArguments.FindStrayPositionalArgument(additionalArguments, options);
        }

        private static Dictionary<string, CommandLineArguments.OptionArity> GetFallbackOptions()
        {
            var options = new Dictionary<string, CommandLineArguments.OptionArity>(StringComparer.Ordinal);
            foreach (var option in FallbackNoValueOptions)
            {
                options[option] = CommandLineArguments.OptionArity.None;
            }
            foreach (var option in FallbackRepeatableOptions)
            {
                options[option] = CommandLineArguments.OptionArity.Repeatable;
            }
            foreach (var option in FallbackRequiredValueOptions)
            {
                options[option] = CommandLineArguments.OptionArity.Required;
            }
            return options;
        }

        private async Task<ValidationResult> ValidateConfigurationAsync(bool validateCommandLineArguments)
        {
            if (!await _validationSemaphore.WaitAsync(CommandLineArguments.ValidationQueueTimeoutMilliseconds))
            {
                return CommandLineArguments.ValidationAlreadyInProgress();
            }
            try
            {
                _currentValidationResult = ValidationResult.Validating();
                var configuredPath = ClaudeCodeSettings.ExecutablePath.Value;

                if (!CommandLineArguments.TryParse(
                        AdditionalCommandLineArguments,
                        out var additionalArguments,
                        out var argumentError))
                {
                    _currentValidationResult = ValidationResult.Invalid(argumentError);
                    return _currentValidationResult;
                }

                // Check if the executable exists (if a specific path is provided)
                if (!string.IsNullOrEmpty(configuredPath) && !File.Exists(configuredPath))
                {
                    _currentValidationResult = ValidationResult.Invalid($"Executable not found: {configuredPath}");
                    return _currentValidationResult;
                }

                if (validateCommandLineArguments && additionalArguments.Count > 0)
                {
                    var stray = await FindStrayPositionalArgumentAsync(configuredPath, additionalArguments);
                    if (stray != null)
                    {
                        _currentValidationResult = ValidationResult.Invalid(
                            $"'{stray}' is not a Claude Code option. Claude Code sends extra words as the prompt, " +
                            "so additional arguments must be options such as --model sonnet.");
                        return _currentValidationResult;
                    }

                    var smokeTest = new ProcessStartInfo
                    {
                        FileName = ResolveExecutable(configuredPath, "claude"),
                        UseShellExecute = false,
                        RedirectStandardInput = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true
                    };
                    smokeTest.ArgumentList.Add("-p");
                    smokeTest.ArgumentList.Add("--output-format");
                    smokeTest.ArgumentList.Add("stream-json");
                    smokeTest.ArgumentList.Add("--include-partial-messages");
                    smokeTest.ArgumentList.Add("--verbose");
                    smokeTest.ArgumentList.Add("--dangerously-skip-permissions");
                    foreach (var argument in additionalArguments)
                    {
                        smokeTest.ArgumentList.Add(argument);
                    }
                    ApplyLoginShellPath(smokeTest);

                    _currentValidationResult = await CommandLineArguments.RunSmokeTestAsync(
                        smokeTest,
                        "Claude Code",
                        CommandLineArguments.ValidationPrompt);
                    return _currentValidationResult;
                }

                // Try to run "claude --version" to verify the CLI is available
                var processStartInfo = new ProcessStartInfo
                {
                    FileName = ResolveExecutable(configuredPath, "claude"),
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                processStartInfo.ArgumentList.Add("--version");

                // Set login shell PATH so the executable and its dependencies are found
                ApplyLoginShellPath(processStartInfo);

                using var process = new Process { StartInfo = processStartInfo };
                var outputBuilder = new StringBuilder();
                var errorBuilder = new StringBuilder();

                process.Start();

                // Use synchronous reading with timeout to avoid async output handler hanging issues.
                // The BeginOutputReadLine() + WaitForExit(timeout) pattern can hang indefinitely
                // because async handlers may still be waiting after the timed wait returns.
                var readTask = Task.Run(() =>
                {
                    try
                    {
                        var output = process.StandardOutput.ReadToEnd();
                        if (!string.IsNullOrEmpty(output))
                        {
                            outputBuilder.Append(output);
                        }
                    }
                    catch
                    {
                        // Ignore read errors
                    }
                });
                var errorTask = Task.Run(() =>
                {
                    try
                    {
                        errorBuilder.Append(process.StandardError.ReadToEnd());
                    }
                    catch { }
                });

                var waitTask = Task.Run(() =>
                {
                    try
                    {
                        return process.WaitForExit(ValidationTimeoutSeconds * 1000);
                    }
                    catch
                    {
                        return false;
                    }
                });

                var completed = await waitTask;

                if (!completed)
                {
                    CommandLineArguments.KillProcessTree(process);
                    _currentValidationResult = ValidationResult.Error("Claude CLI timed out");
                    return _currentValidationResult;
                }

                // Wait a short time for read task to complete after process exits
                await Task.WhenAny(Task.WhenAll(readTask, errorTask), Task.Delay(500));

                if (process.ExitCode == 0)
                {
                    var version = outputBuilder.ToString().Trim();
                    if (string.IsNullOrEmpty(version))
                    {
                        version = "unknown version";
                    }
                    _currentValidationResult = ValidationResult.Valid($"Claude CLI available ({version})");
                }
                else
                {
                    _currentValidationResult = ValidationResult.Invalid(CommandLineArguments.GetValidationError(
                        errorBuilder.ToString(),
                        "Claude CLI not found or not configured"));
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                _currentValidationResult = ValidationResult.Invalid("Claude CLI not found. Install Claude Code or set the executable path.");
            }
            catch (Exception ex)
            {
                _currentValidationResult = ValidationResult.Error($"Validation error: {ex.Message}");
            }
            finally
            {
                _validationSemaphore.Release();
            }

            return _currentValidationResult;
        }

        #endregion

        #region Claude Code CLI Parser

        /// <summary>
        /// Detects and extracts conversation content from stream output.
        /// </summary>
        /// <param name="line">The output line to check</param>
        /// <param name="logger">Optional logger for debug messages</param>
        /// <returns>Conversation info with content and message type</returns>
        internal static ConversationStreamParser.ConversationInfo GetConversationContent(string line, Action<string>? logger = null)
        {
            var result = new ConversationStreamParser.ConversationInfo();

            try
            {
                // Check if this is a JSON line that could contain conversational content
                if (!line.Trim().StartsWith("{"))
                    return result;

                var json = JsonObject.Parse(line);

                // Method 1: Look for assistant messages with tool_use
                if (json["type"]?.ToString() == "assistant")
                {
                    var messageId = json["message"]?["id"]?.ToString();
                    var messageContent = json["message"]?["content"];
                    if (messageContent is JsonArray contentArray && contentArray.Count > 0)
                    {
                        var firstContent = contentArray[0];

                        // Check for tool_use
                        if (firstContent?["type"]?.ToString() == "tool_use")
                        {
                            var fullToolName = firstContent["name"]?.ToString();

                            // Extract the actual tool name from MCP format (mcp__server-name__ToolName)
                            var toolName = fullToolName;
                            if (!string.IsNullOrEmpty(fullToolName) && fullToolName != null && fullToolName.Contains("__"))
                            {
                                // Get everything after the last "__"
                                var parts = fullToolName.Split(new[] { "__" }, StringSplitOptions.None);
                                if (parts.Length > 0)
                                {
                                    toolName = parts[parts.Length - 1]; // Get the last part
                                }
                            }

                            var toolInputStr = firstContent["input"]?.ToString();

                            // Try to parse the input as JSON to extract rationale, method, target, and other fields
                            string? rationale = null;
                            string? method = null;
                            string? target = null;
                            JsonObject? inputJson = null;
                            try
                            {
                                if (!string.IsNullOrEmpty(toolInputStr) && toolInputStr != null)
                                {
                                    inputJson = JsonObject.Parse(toolInputStr);
                                    rationale = inputJson["rationale"]?.ToString();
                                    method = inputJson["method"]?.ToString();
                                    target = inputJson["target"]?.ToString();
                                }
                            }
                            catch (Exception ex)
                            {
                                logger?.Invoke($"Could not parse tool input as JSON: {ex.Message}");
                            }

                            result.HasContent = true;
                            result.MessageType = "tool_use";
                            result.ToolName = toolName;
                            result.Method = method;
                            result.Target = target;
                            result.Rationale = rationale;
                            result.AdditionalData = inputJson;

                            result.Content = ConversationStreamParser.FormatToolContent(
                                toolName, method, target, rationale, inputJson);
                            return result;
                        }

                        // Check for regular text (thinking)
                        if (firstContent?["type"]?.ToString() == "text")
                        {
                            var textContent = firstContent["text"]?.ToString();
                            if (!string.IsNullOrWhiteSpace(textContent))
                            {
                                result.HasContent = true;
                                result.MessageType = "assistant";
                                result.Content = textContent ?? string.Empty;
                                result.MessageId = messageId;
                                result.IsStreaming = false;
                                return result;
                            }
                        }
                    }
                }

                // Method 2: Look for user messages (including tool_result)
                if (json["type"]?.ToString() == "user")
                {
                    var messageContent = json["message"]?["content"];
                    if (messageContent is JsonArray contentArray && contentArray.Count > 0)
                    {
                        var firstContent = contentArray[0];

                        // Check for tool_result
                        if (firstContent?["type"]?.ToString() == "tool_result")
                        {
                            var toolUseId = firstContent["tool_use_id"]?.ToString();
                            var content = firstContent["content"]?.ToString();

                            logger?.Invoke($"TOOL_RESULT detected - ID: {toolUseId}, Content: {content}");

                            result.HasContent = true;
                            result.MessageType = "tool_result";
                            // Pass the actual content so ConversationManager can check for errors
                            result.Content = !string.IsNullOrEmpty(content) ? content! : "Tool completed";
                            return result;
                        }

                        // Check for plain text user message (server echo)
                        // ConversationManager will deduplicate if already added locally
                        if (firstContent?["type"]?.ToString() == "text")
                        {
                            var textContent = firstContent["text"]?.ToString();
                            if (!string.IsNullOrWhiteSpace(textContent))
                            {
                                var messageId = json["message"]?["id"]?.ToString();

                                result.HasContent = true;
                                result.MessageType = "user";
                                result.Content = textContent ?? string.Empty;
                                result.MessageId = messageId;
                                result.IsStreaming = false;
                                return result;
                            }
                        }
                    }
                }

                // Method 3: Look for stream events with text content (stream-json format)
                if (json["type"]?.ToString() == "stream_event")
                {
                    var sessionId = json["session_id"]?.ToString();
                    var eventData = json["event"];
                    var eventType = eventData?["type"]?.ToString();

                    // Handle content_block_delta - streaming text (Claude Code sends DELTA text)
                    if (eventType == "content_block_delta")
                    {
                        var delta = eventData?["delta"];
                        if (delta?["type"]?.ToString() == "text_delta")
                        {
                            var text = delta["text"]?.ToString();
                            if (!string.IsNullOrWhiteSpace(text))
                            {
                                // Use session_id + index as message ID for streaming
                                var index = eventData?["index"]?.ToString() ?? "0";
                                var messageId = $"stream_{sessionId}_{index}";

                                result.HasContent = true;
                                result.MessageType = "thinking";
                                result.Content = text ?? string.Empty;
                                result.MessageId = messageId;
                                result.IsStreaming = true;
                                result.IsDelta = true; // Claude Code sends delta text, needs appending
                                return result;
                            }
                        }
                    }

                    // Handle message_stop - marks end of streaming, convert streaming message to final
                    if (eventType == "message_stop")
                    {
                        // Signal that streaming is complete (no content to add)
                        result.HasContent = false;
                        return result;
                    }
                }

                // Method 4: Look for partial messages (--include-partial-messages format)
                // These contain the full accumulated text (not deltas). Use a stable MessageId
                // matching the stream so they merge with the existing streaming entry instead
                // of creating duplicates.
                if (json["type"]?.ToString() == "partial_message")
                {
                    var content = json["content"];
                    if (content is JsonArray contentArray && contentArray.Count > 0)
                    {
                        var firstContent = contentArray[0];
                        if (firstContent?["type"]?.ToString() == "text")
                        {
                            var textContent = firstContent["text"]?.ToString();
                            if (!string.IsNullOrWhiteSpace(textContent))
                            {
                                var sessionId = json["session_id"]?.ToString() ?? "partial";

                                result.HasContent = true;
                                result.MessageType = "thinking";
                                result.Content = textContent ?? string.Empty;
                                result.MessageId = $"stream_{sessionId}_0";
                                result.IsStreaming = true;
                                result.IsDelta = false; // Full text, not delta
                                return result;
                            }
                        }
                    }
                }

                // Method 5: API request retries, which otherwise leave the run looking idle while it waits.
                if (json["type"]?.ToString() == "system" && json["subtype"]?.ToString() == "api_retry")
                {
                    var status = json["error_status"]?.ToString();
                    var attempt = json["attempt"]?.ToString();
                    var maxRetries = json["max_retries"]?.ToString();
                    var text = string.IsNullOrWhiteSpace(status) ? "API request failed" : $"API request failed ({status})";
                    if (!string.IsNullOrWhiteSpace(attempt))
                    {
                        text += string.IsNullOrWhiteSpace(maxRetries)
                            ? $"; retry {attempt}"
                            : $"; retry {attempt} of {maxRetries}";
                    }

                    result.HasContent = true;
                    result.MessageType = "tool_use";
                    result.ToolName = "Retrying";
                    result.Content = $"[Retrying] ({text})";
                    return result;
                }

                return result;
            }
            catch (Exception ex)
            {
                logger?.Invoke($"Error parsing potential conversational content: {ex.Message}");
                return result;
            }
        }

        #endregion
    }
}
