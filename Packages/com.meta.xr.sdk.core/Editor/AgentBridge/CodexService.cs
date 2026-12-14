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
    /// Service for OpenAI Codex CLI integration in Unity Editor.
    /// Uses a one-shot process-per-prompt model with streaming JSON output.
    /// </summary>
    [RegisterAIService(ServiceId, "OpenAI Codex", Priority = 30, ExecutableName = "codex", SkillsSubPath = ".codex/skills")]
    public class CodexService : AIServiceBase, IServiceSettingsUI, IServiceValidation, IAIServiceSessionResume, IServiceCommandLineArguments, IServiceCommandLineArgumentsValidation, IDetachedRunService
    {
        public const string ServiceId = "codex";

        private const int ValidationTimeoutSeconds = 10;
        private const string LastMessageFileName = "last-message.txt";

        public static class CodexSettings
        {
            private static readonly IIdentified Owner = new CodexDescriptor();

            internal static readonly UserString ExecutablePath = new UserString
            {
                Uid = nameof(ExecutablePath),
                Owner = Owner,
                Default = "",
                Label = "Executable Path",
                Tooltip = "Optional path to Codex CLI executable. Leave empty to use PATH environment variable.",
                SendTelemetry = false
            };

            internal static readonly UserString AdditionalArguments = new UserString
            {
                Uid = nameof(AdditionalArguments),
                Owner = Owner,
                Default = "",
                Label = "Additional Arguments",
                Tooltip = "Arguments appended to the Codex CLI command.",
                SendTelemetry = false
            };

            private class CodexDescriptor : IIdentified
            {
                public string Id => "AgentBridge.Codex";
            }
        }

        private readonly SemaphoreSlim _executionSemaphore = new(1, 1);
        private readonly DetachedRunSlot _runs = new();
        private bool _disposed;
        private ValidationResult _currentValidationResult = ValidationResult.Unknown();
        private readonly SemaphoreSlim _validationSemaphore = new(1, 1);

        public override string ServiceName => "OpenAI Codex";
        public override bool HasActiveSession => !string.IsNullOrEmpty(ConversationManager.GetSessionId());
        public ValidationResult CurrentValidationResult => CommandLineArguments.ResolveValidationResult(
            ServiceId,
            CodexSettings.ExecutablePath.Value,
            AdditionalCommandLineArguments,
            _currentValidationResult);
        public string AdditionalCommandLineArguments
        {
            get => CodexSettings.AdditionalArguments.Value;
            set
            {
                if (value == CodexSettings.AdditionalArguments.Value)
                {
                    return;
                }

                CodexSettings.AdditionalArguments.SetValue(value);
                _currentValidationResult = ValidationResult.Unknown();
            }
        }

        /// <inheritdoc />
        public bool CanResumeSession => !string.IsNullOrEmpty(ConversationManager.GetSessionId());

        public override async Task ProcessUserInputAsync(
            string userInput,
            CallerIdentity? caller,
            List<ImageAttachment>? images = null,
            CancellationToken cancellationToken = default,
            string? systemPrompt = null)
        {
            await _executionSemaphore.WaitAsync(cancellationToken);
            try
            {
                Log.Info($"Processing user input through Codex: {userInput}");

                ConversationManager.IsActive = true;
                ConversationManager.ClearError();
                ConversationManager.AddMessage("user", userInput, caller: caller);

                await ExecuteCodexAsync(userInput, systemPrompt, caller);

                ConversationManager.ClearError();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogException(ex);
                ConversationManager.SetError($"{ex.Message} ({ex.GetType().Name})");
            }
            finally
            {
                ConversationManager.IsActive = false;
                _executionSemaphore.Release();
            }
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
                Log.Info($"Resuming Codex output after a script reload (caller: {record.CallerId})");
                ConversationManager.IsActive = true;
                ConversationManager.ClearError();
                await FollowRunAsync(DetachedCliRun.Reattach(record), record.Caller);
                ConversationManager.ClearError();
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogException(ex);
                ConversationManager.SetError($"{ex.Message} ({ex.GetType().Name})");
            }
            finally
            {
                _runs.EndResume(record);
                ConversationManager.IsActive = false;
                _executionSemaphore.Release();
            }
        }

        private async Task ExecuteCodexAsync(string userInput, string? systemPrompt, CallerIdentity? caller)
        {
            var executable = ResolveExecutable(CodexSettings.ExecutablePath.Value, "codex");
            Log.Info($"Executing Codex (caller: {caller?.Id ?? "default"})");

            // Codex has no dedicated system-prompt flag, so prepend it to the prompt when present.
            var prompt = string.IsNullOrEmpty(systemPrompt) ? userInput : $"{systemPrompt}\n\n{userInput}";

            // `codex exec` writes only the final assistant message to this file, which avoids parsing the
            // human-oriented transcript on stdout. It lives in the run folder, which is deleted with the run.
            var runDirectory = DetachedCliRun.CreateRunDirectory();
            ProcessStartInfo processStartInfo;
            try
            {
                processStartInfo = CreateExecProcessStartInfo(
                    executable,
                    Path.Combine(runDirectory, LastMessageFileName),
                    AdditionalCommandLineArguments);
            }
            catch
            {
                DetachedCliRun.DeleteRunDirectory(runDirectory);
                throw;
            }

            var run = DetachedCliRun.Start(processStartInfo, runDirectory, prompt, ServiceId, caller?.Id);
            await FollowRunAsync(run, caller);
        }

        /// <summary>
        /// Follow a Codex run to the end, then add its final answer to the conversation.
        /// </summary>
        private async Task FollowRunAsync(DetachedCliRun run, CallerIdentity? caller)
        {
            // The last error Codex reported explains a failed or silent run better than a generic message.
            string? lastError = null;
            var turnFailed = false;
            void TrackError(string line)
            {
                var error = ReadCodexError(line, out var failed);
                if (error != null)
                {
                    lastError = error;
                    turnFailed |= failed;
                }
                // Codex went on after an error it recovered from, such as a reconnect.
                else if (!turnFailed && !string.IsNullOrWhiteSpace(line))
                {
                    lastError = null;
                }
            }
            // Output read before a script reload isn't delivered again.
            if (run.Record.StdoutOffset > 0)
            {
                foreach (var line in run.ReadAllStdout().Split('\n')) TrackError(line);
            }

            try
            {
                var exitCode = await _runs.FollowAsync(
                    run,
                    ServiceName,
                    caller?.Id,
                    (line, monitor) =>
                    {
                        // Before the monitor can stop the run on a failed turn.
                        TrackError(line);
                        TrackToolCalls(line, monitor);
                        ExtractCodexUsage(line, caller);
                        EmitCodexProgress(line, caller);
                    },
                    null);
                Log.Info($"Codex exited with code: {exitCode?.ToString() ?? "unknown"}");

                if (run.Record.CancelRequested) return;

                // A failed turn can leave an earlier progress message in the final-message file.
                if (turnFailed)
                {
                    throw new Exception(CodexErrorMessage(lastError!));
                }

                // Prefer the clean final-message file; fall back to the JSONL transcript.
                var answer = "";
                var lastMessagePath = Path.Combine(run.RunDirectory, LastMessageFileName);
                try { if (File.Exists(lastMessagePath)) answer = File.ReadAllText(lastMessagePath).Trim(); } catch { }
                if (string.IsNullOrEmpty(answer)) answer = ExtractCodexAnswerFromJson(run.ReadAllStdout());

                if (!string.IsNullOrEmpty(answer))
                {
                    await AddAssistantMessageOnMainThreadAsync(answer, caller);
                }
                else if (lastError != null)
                {
                    throw new Exception(CodexErrorMessage(lastError));
                }
                else if (exitCode == null)
                {
                    throw new Exception(run.WithStderrDetail("Codex stopped before it finished responding"));
                }
                else if (exitCode != 0)
                {
                    throw new Exception($"Codex exited with code {exitCode}: {run.ReadStderrTail()}");
                }
                else
                {
                    Log.Warning($"Codex produced no output (exit 0). stderr: {run.ReadStderrTail()}");
                    await AddAssistantMessageOnMainThreadAsync("(Codex returned no output.)", caller);
                }
            }
            catch (Exception ex) when (run.Record.CancelRequested)
            {
                Log.Info($"Codex run cancelled: {ex.Message}");
            }
            catch (TimeoutException ex) when (lastError != null)
            {
                throw new TimeoutException(CodexErrorMessage(lastError), ex);
            }
            finally
            {
                run.Dispose();
            }
        }

        /// <summary>
        /// Report open tool calls and the end of the turn from `codex exec --json` events to the activity monitor.
        /// </summary>
        internal static void TrackToolCalls(string line, AgentActivityMonitor monitor)
        {
            if (line.IndexOf("\"item.", StringComparison.Ordinal) < 0 && line.IndexOf("\"turn.", StringComparison.Ordinal) < 0)
            {
                return;
            }

            try
            {
                var json = JsonObject.Parse(line);
                var type = json["type"]?.ToString();
                if (type == "turn.completed" || type == "turn.failed")
                {
                    monitor.TurnEnded(failed: type == "turn.failed");
                    return;
                }

                if (type != "item.started" && type != "item.completed")
                {
                    return;
                }

                var item = json["item"] as JsonObject;
                var itemType = item?["type"]?.ToString();
                // Items that do work outside the model; reasoning and messages stream their own events.
                if (itemType != "command_execution" && itemType != "mcp_tool_call" && itemType != "web_search")
                {
                    return;
                }

                var id = item?["id"]?.ToString() ?? string.Empty;
                if (type == "item.started")
                {
                    monitor.ToolStarted(id);
                }
                else
                {
                    monitor.ToolFinished(id);
                }
            }
            catch (Exception)
            {
                // Not a JSON event line.
            }
        }

        /// <summary>
        /// The message of a `codex exec --json` `error` or `turn.failed` event, or null for any other line.
        /// </summary>
        /// <remarks>Codex also reports reconnect attempts as `error` events, so one doesn't end the run.</remarks>
        internal static string? ReadCodexError(string line, out bool turnFailed)
        {
            turnFailed = false;
            if (line.IndexOf("\"error\"", StringComparison.Ordinal) < 0 && line.IndexOf("\"turn.failed\"", StringComparison.Ordinal) < 0)
            {
                return null;
            }

            try
            {
                var json = JsonObject.Parse(line);
                var type = json["type"]?.ToString();
                if (type != "error" && type != "turn.failed")
                {
                    return null;
                }
                turnFailed = type == "turn.failed";
                return ReadCodexErrorMessage(json);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string ReadCodexErrorMessage(JsonObject json)
        {
            string? message = null;
            var error = json["error"];
            if (error is JsonObject errorObject)
            {
                message = errorObject["message"]?.ToString();
            }
            else if (error is JsonValue errorValue && errorValue.Type == JsonNodeType.String)
            {
                message = errorValue.ToString();
            }
            if (string.IsNullOrWhiteSpace(message))
            {
                message = json["message"]?.ToString();
            }
            return string.IsNullOrWhiteSpace(message) ? "the request failed without an error message" : message!.Trim();
        }

        private static string CodexErrorMessage(string error) => $"Codex reported an error: {error}";

        internal ProcessStartInfo CreateExecProcessStartInfo(
            string executable,
            string lastMessagePath,
            string additionalArguments)
        {
            var processStartInfo = new ProcessStartInfo
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            ConfigureExecutable(processStartInfo, executable);
            ApplyLoginShellPath(processStartInfo);
            AddExecArguments(processStartInfo, lastMessagePath);
            CommandLineArguments.AppendTo(processStartInfo, additionalArguments);
            AddStdinPromptArgument(processStartInfo);
            return processStartInfo;
        }

        private static void AddStdinPromptArgument(ProcessStartInfo processStartInfo)
        {
            // `-` tells `codex exec` to read the prompt from stdin. Keeping the prompt out
            // of argv avoids cmd.exe's 8,191-character command-line limit on Windows.
            processStartInfo.ArgumentList.Add("--");
            processStartInfo.ArgumentList.Add("-");
        }

        private static void AddExecArguments(ProcessStartInfo processStartInfo, string lastMessagePath)
        {
            // `exec` is the non-interactive runner; a bare `codex <prompt>` forwards to the interactive TUI.
            processStartInfo.ArgumentList.Add("exec");
            processStartInfo.ArgumentList.Add("--skip-git-repo-check");
            processStartInfo.ArgumentList.Add("--sandbox");
            processStartInfo.ArgumentList.Add("read-only");
            processStartInfo.ArgumentList.Add("--color");
            processStartInfo.ArgumentList.Add("never");
            // Stream JSONL events to stdout so we can read the terminal `turn.completed`
            // token usage; the clean answer still comes from --output-last-message.
            processStartInfo.ArgumentList.Add("--json");
            processStartInfo.ArgumentList.Add("--output-last-message");
            processStartInfo.ArgumentList.Add(lastMessagePath);
        }

        /// <summary>
        /// Add the assistant message on the main thread and await its commit. Codex is a one-shot
        /// runner that produces its whole answer at the very end, so — unlike streaming providers
        /// whose earlier dispatches the editor update loop has already drained — there is a single
        /// trailing dispatch here. If we merely queued it and returned, the caller could read the
        /// conversation history before the queued add ran, surfacing a spurious "AI response was
        /// empty". Awaiting a TaskCompletionSource yields (rather than blocking like
        /// ExecuteOnMainThreadSync), so it cannot deadlock the main thread.
        /// </summary>
        private static Task AddAssistantMessageOnMainThreadAsync(string content, CallerIdentity? caller)
        {
            // On the main thread, queue it behind the progress messages already queued and run the queue now:
            // the update loop that drains it stops while the editor is minimized.
            if (MainThreadDispatcher.IsMainThread)
            {
                MainThreadDispatcher.ExecuteOnMainThread(() => ConversationManager.AddMessage("assistant", content, caller: caller));
                MainThreadDispatcher.Flush();
                return Task.CompletedTask;
            }

            var tcs = new TaskCompletionSource<bool>();
            MainThreadDispatcher.ExecuteOnMainThread(() =>
            {
                try { ConversationManager.AddMessage("assistant", content, caller: caller); }
                finally { tcs.TrySetResult(true); }
            });
            return tcs.Task;
        }

        /// <summary>
        /// Turn codex's intermediate `--json` events (turn start, command executions,
        /// reasoning) into `tool_use` conversation messages so the caller's live status
        /// line reflects progress instead of sitting at "Starting…" for the whole
        /// single-turn run. Mirrors the streaming updates ClaudeCodeService emits.
        /// </summary>
        private void EmitCodexProgress(string line, CallerIdentity? caller)
        {
            try
            {
                if (string.IsNullOrEmpty(line)) return;

                var json = JsonObject.Parse(line);
                var type = json["type"]?.ToString();

                // Capture the codex session/thread id so the results screen can offer a
                // "codex resume <id>" command (parity with Claude/Gemini).
                if (type == "thread.started")
                {
                    var threadId = json["thread_id"]?.ToString();
                    if (!string.IsNullOrEmpty(threadId))
                    {
                        MainThreadDispatcher.ExecuteOnMainThread(() =>
                        {
                            ConversationManager.SetSessionId(threadId!);
                            ConversationManager.SetSessionIdForCaller(caller, threadId!);
                        });
                    }
                    return;
                }

                if (!TryGetCodexProgress(json, out var tName, out var tStatus)) return;

                MainThreadDispatcher.ExecuteOnMainThread(() =>
                {
                    ConversationManager.AddMessage(new ConversationMessage
                    {
                        MessageId = Guid.NewGuid().ToString(),
                        MessageType = "tool_use",
                        ToolName = tName,
                        Content = $"[{tName}] ({tStatus})",
                        CallerId = caller?.Id ?? string.Empty,
                        Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                        // Discrete one-shot progress events, not an updating stream — so consumers
                        // that consolidate streaming stubs treat each as its own line.
                        IsStreaming = false,
                        IsDelta = false
                    });
                });
            }
            catch
            {
                // Progress is best-effort; ignore parse errors.
            }
        }

        /// <summary>
        /// The tool name and status line a codex `--json` event shows as progress, or false for
        /// events that show none.
        /// </summary>
        internal static bool TryGetCodexProgress(JsonObject json, out string toolName, out string status)
        {
            string? name = null;
            string? text = null;

            var type = json["type"]?.ToString();
            if (type == "turn.started")
            {
                name = "Analyzing";
                text = "Analyzing your project…";
            }
            else if (type == "item.started")
            {
                // Emit progress only on item.started, not item.completed: codex sends both
                // for every item, so acting on both would produce a duplicate progress line.
                var item = json["item"] as JsonObject;
                switch (item?["type"]?.ToString())
                {
                    case "command_execution":
                        name = "Bash";
                        text = CleanCodexCommand(item?["command"]?.ToString());
                        break;
                    case "reasoning":
                        name = "Analyzing";
                        text = "Reasoning about your project…";
                        break;
                }
            }
            else if (type == "error" || type == "turn.failed")
            {
                name = "Error";
                text = ReadCodexErrorMessage(json);
            }

            toolName = name ?? string.Empty;
            status = text ?? string.Empty;
            return name != null && !string.IsNullOrEmpty(text);
        }

        /// <summary>
        /// Status line for a codex shell command (see <see cref="ConversationStreamParser.FormatShellCommand"/>).
        /// Falls back to a generic label.
        /// </summary>
        internal static string CleanCodexCommand(string? command) =>
            ConversationStreamParser.FormatShellCommand(command) ?? "Running analysis command…";

        /// <summary>
        /// Parse a `codex exec --json` line for the terminal `turn.completed` usage event
        /// and accumulate token usage for the caller. Non-usage lines are ignored.
        /// </summary>
        private void ExtractCodexUsage(string line, CallerIdentity? caller)
        {
            try
            {
                if (string.IsNullOrEmpty(line)
                    || line.IndexOf("turn.completed", StringComparison.Ordinal) < 0)
                {
                    return;
                }

                var json = JsonObject.Parse(line);
                if (json["type"]?.ToString() != "turn.completed")
                {
                    return;
                }

                var usage = json["usage"] as JsonObject;
                if (usage == null)
                {
                    return;
                }

                long inputTotal = usage["input_tokens"]?.ToObject<long?>() ?? 0;
                long output = usage["output_tokens"]?.ToObject<long?>() ?? 0;
                long cacheRead = usage["cached_input_tokens"]?.ToObject<long?>() ?? 0;
                // codex's `input_tokens` INCLUDES the cached (reused-context) tokens, so a large
                // agentic run that re-sends the growing context each step reports a huge input.
                // Store only the fresh (non-cached) input so the total reflects tokens actually
                // consumed — matching Claude's convention (its `input_tokens` already excludes cache
                // reads, which it tracks separately) and codex's own headline usage report.
                long input = System.Math.Max(0, inputTotal - cacheRead);
                if (input == 0 && output == 0 && cacheRead == 0)
                {
                    return;
                }

                MainThreadDispatcher.ExecuteOnMainThread(() =>
                {
                    ConversationManager.AddUsageForCaller(caller, input, output, cacheRead, 0, 0);
                });
            }
            catch
            {
                // Ignore parsing errors for usage extraction
            }
        }

        /// <summary>
        /// Fallback answer extraction from `codex exec --json` JSONL: the last
        /// agent-message text, used only when the --output-last-message file is empty.
        /// </summary>
        private static string ExtractCodexAnswerFromJson(string stdout)
        {
            var answer = "";
            if (string.IsNullOrEmpty(stdout))
            {
                return answer;
            }

            foreach (var raw in stdout.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line[0] != '{')
                {
                    continue;
                }

                try
                {
                    var json = JsonObject.Parse(line);
                    var type = json["type"]?.ToString();
                    if (type == "item.completed")
                    {
                        var item = json["item"] as JsonObject;
                        if (item != null && item["type"]?.ToString() == "agent_message")
                        {
                            var text = item["text"]?.ToString();
                            if (!string.IsNullOrEmpty(text)) answer = text!;
                        }
                    }
                    else if (type == "agent_message")
                    {
                        var text = json["text"]?.ToString();
                        if (!string.IsNullOrEmpty(text)) answer = text!;
                    }
                }
                catch
                {
                    // Skip malformed lines
                }
            }

            return answer.Trim();
        }

        public override void ClearSession()
        {
            Log.Info("Clearing Codex session");
            ConversationManager.Clear();
        }

        /// <inheritdoc />
        public override string? GetResumeCommand(string sessionId)
        {
            var executable = ResolveExecutable(CodexSettings.ExecutablePath.Value, "codex");
            return $"{executable} resume \"{sessionId}\"";
        }

        public override async Task CancelCurrentOperationAsync()
        {
            if (await _runs.CancelAsync())
            {
                Log.Info("Cancelled Codex operation");
            }
        }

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

        public void DrawSettingsUI()
        {
            UnityEditor.EditorGUILayout.LabelField("Codex Settings", UnityEditor.EditorStyles.boldLabel);
            UnityEditor.EditorGUILayout.LabelField("Executable Path", CodexSettings.ExecutablePath.Value);
        }

        public void DrawSettingsUI(Origins origins, IIdentified originData)
        {
            UnityEditor.EditorGUILayout.LabelField("Codex Settings", UnityEditor.EditorStyles.boldLabel);
            CodexSettings.ExecutablePath.DrawForGUI(origins, originData, OnExecutablePathChanged);
        }

        public void ResetSettingsToDefaults()
        {
            CodexSettings.ExecutablePath.Reset();
            CodexSettings.AdditionalArguments.Reset();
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

        public Task<ValidationResult> ValidateConfigurationAsync()
        {
            return ValidateConfigurationAsync(false);
        }

        public async Task<ValidationResult> ValidateCommandLineArgumentsAsync()
        {
            var result = await ValidateConfigurationAsync(true);
            return CommandLineArguments.RecordValidationResult(
                ServiceId,
                CodexSettings.ExecutablePath.Value,
                AdditionalCommandLineArguments,
                result);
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
                var configuredPath = CodexSettings.ExecutablePath.Value;

                if (!CommandLineArguments.TryParse(
                        AdditionalCommandLineArguments,
                        out var additionalArguments,
                        out var argumentError))
                {
                    _currentValidationResult = ValidationResult.Invalid(argumentError);
                    return _currentValidationResult;
                }

                if (!string.IsNullOrEmpty(configuredPath) && !File.Exists(configuredPath))
                {
                    _currentValidationResult = ValidationResult.Invalid($"Executable not found: {configuredPath}");
                    return _currentValidationResult;
                }

                if (validateCommandLineArguments && additionalArguments.Count > 0)
                {
                    string? smokeLastMessagePath = null;
                    try
                    {
                        smokeLastMessagePath = Path.GetTempFileName();
                        var smokeTest = CreateExecProcessStartInfo(
                            ResolveExecutable(configuredPath, "codex"),
                            smokeLastMessagePath,
                            AdditionalCommandLineArguments);

                        _currentValidationResult = await CommandLineArguments.RunSmokeTestAsync(
                            smokeTest,
                            "Codex",
                            CommandLineArguments.ValidationPrompt);
                        return _currentValidationResult;
                    }
                    finally
                    {
                        try
                        {
                            if (smokeLastMessagePath != null && File.Exists(smokeLastMessagePath))
                            {
                                File.Delete(smokeLastMessagePath);
                            }
                        }
                        catch { }
                    }
                }

                var processStartInfo = new ProcessStartInfo
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };

                ConfigureExecutable(processStartInfo, ResolveExecutable(configuredPath, "codex"));
                processStartInfo.ArgumentList.Add("--version");

                ApplyLoginShellPath(processStartInfo);

                using var process = new Process { StartInfo = processStartInfo };
                var outputBuilder = new StringBuilder();
                var errorBuilder = new StringBuilder();

                process.Start();

                var readTask = Task.Run(() =>
                {
                    try
                    {
                        var output = process.StandardOutput.ReadToEnd();
                        if (!string.IsNullOrEmpty(output))
                            outputBuilder.Append(output);
                    }
                    catch { }
                });
                var errorTask = Task.Run(() =>
                {
                    try { errorBuilder.Append(process.StandardError.ReadToEnd()); }
                    catch { }
                });

                var waitTask = Task.Run(() =>
                {
                    try { return process.WaitForExit(ValidationTimeoutSeconds * 1000); }
                    catch { return false; }
                });

                var completed = await waitTask;

                if (!completed)
                {
                    CommandLineArguments.KillProcessTree(process);
                    _currentValidationResult = ValidationResult.Error("Codex CLI timed out");
                    return _currentValidationResult;
                }

                await Task.WhenAny(Task.WhenAll(readTask, errorTask), Task.Delay(500));

                if (process.ExitCode != 0)
                {
                    _currentValidationResult = ValidationResult.Invalid(CommandLineArguments.GetValidationError(
                        errorBuilder.ToString(),
                        "Codex CLI not found or not configured"));
                    return _currentValidationResult;
                }

                var version = outputBuilder.ToString().Trim();
                if (string.IsNullOrEmpty(version)) version = "unknown version";
                _currentValidationResult = ValidationResult.Valid($"Codex CLI available ({version})");
            }
            catch (System.ComponentModel.Win32Exception)
            {
                _currentValidationResult = ValidationResult.Invalid("Codex CLI not found. Install OpenAI Codex or set the executable path.");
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
    }
}
