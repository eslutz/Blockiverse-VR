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
using Meta.XR.Json;

namespace Meta.XR.AI.AgentBridge
{
    /// <summary>
    /// Shared types for parsing conversation content from AI service stream output.
    /// Service-specific parsing logic is co-located with each service:
    /// - ClaudeCodeService: GetConversationContent (for Claude Code CLI)
    /// - DevmateService: GetConversationContentFromJson (for Devmate Unity Bridge)
    /// - AcpParser: GetConversationContentFromAcp (for Gemini/ACP)
    /// </summary>
    public static class ConversationStreamParser
    {
        private const int MaxContextLength = 120;

        private static readonly HashSet<string> ShellNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "bash", "sh", "zsh", "pwsh", "powershell", "cmd" };

        private static readonly HashSet<string> ShellCommandFlags =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "-c", "-lc", "-Command", "/c" };

        /// <summary>
        /// Result of conversation content detection.
        /// Used by all AI services to represent parsed message content.
        /// </summary>
        public class ConversationInfo
        {
            /// <summary>Indicates whether the parsed result contains meaningful content.</summary>
            public bool HasContent { get; set; }
            /// <summary>The text content of the parsed message.</summary>
            public string Content { get; set; } = "";
            /// <summary>The type of message (e.g., "user", "assistant", "thinking", "tool_use", "tool_result").</summary>
            public string MessageType { get; set; } = "";
            /// <summary>The name of the tool being invoked, if applicable.</summary>
            public string? ToolName { get; set; }
            /// <summary>The method name for tool calls, if applicable.</summary>
            public string? Method { get; set; }
            /// <summary>The target of the tool call, if applicable.</summary>
            public string? Target { get; set; }
            /// <summary>The rationale or reasoning behind the message, if applicable.</summary>
            public string? Rationale { get; set; }
            /// <summary>Additional JSON data associated with the message.</summary>
            public JsonObject? AdditionalData { get; set; }
            /// <summary>The unique identifier for the message, used for streaming update correlation.</summary>
            public string? MessageId { get; set; }
            /// <summary>Indicates whether this message is still being streamed.</summary>
            public bool IsStreaming { get; set; }
            /// <summary>
            /// If true, Content is a delta (append to existing). If false, Content is the full text (replace).
            /// Claude Code CLI sends deltas, while Devmate Unity Bridge sends full accumulated text.
            /// </summary>
            public bool IsDelta { get; set; }
            /// <summary>
            /// Token usage reported by the provider (e.g. an ACP usage_update), or null
            /// for updates that carry no usage. Services accumulate this per caller.
            /// </summary>
            public UsageTotals? Usage { get; set; }
        }

        internal static string FormatToolContent(
            string? toolName,
            string? method,
            string? target,
            string? rationale,
            JsonObject? inputJson)
        {
            var toolDisplay = !string.IsNullOrEmpty(method)
                ? $"{toolName}/{method}"
                : toolName;

            var result = $"[{toolDisplay}]";

            if (!string.IsNullOrEmpty(target))
            {
                result += $" ({target})";
            }

            if (!string.IsNullOrEmpty(rationale))
            {
                result += $" {rationale}";
                return result;
            }

            if (inputJson == null)
                return result;

            var context = ExtractToolContext(toolName, inputJson);
            if (!string.IsNullOrEmpty(context))
            {
                result += $" {context}";
            }

            return result;
        }

        private static string? ExtractToolContext(string? toolName, JsonObject input)
        {
            if (string.IsNullOrEmpty(toolName))
                return null;

            string? context;
            switch (toolName)
            {
                case "Bash":
                    context = input["description"]?.ToString()
                              ?? input["command"]?.ToString();
                    break;
                case "Read":
                case "Write":
                case "Edit":
                    context = input["file_path"]?.ToString();
                    break;
                case "Grep":
                    var pattern = input["pattern"]?.ToString();
                    var grepPath = input["path"]?.ToString();
                    if (pattern == null) return null;
                    context = $"\"{pattern}\"";
                    if (grepPath != null)
                        context += $" in {grepPath}";
                    break;
                case "Glob":
                    context = input["pattern"]?.ToString();
                    break;
                case "Skill":
                    context = input["skill"]?.ToString();
                    break;
                case "ToolSearch":
                    context = input["query"]?.ToString();
                    break;
                case "Agent":
                    context = input["description"]?.ToString();
                    break;
                default:
                    context = input["description"]?.ToString()
                              ?? input["query"]?.ToString()
                              ?? input["file_path"]?.ToString()
                              ?? input["command"]?.ToString();
                    break;
            }

            return Truncate(context, MaxContextLength);
        }

        /// <summary>
        /// One-line status for a shell command an agent runs: strip the shell wrapper around it
        /// (`/bin/bash -lc '…'`, `pwsh.exe -NoProfile -Command '…'`, `cmd.exe /c …`) and truncate it like
        /// other tool lines. Multi-line scripts get a generic label, since a truncated first line of a
        /// script is still raw code. Returns null for an empty command.
        /// </summary>
        internal static string? FormatShellCommand(string? command)
        {
            var cmd = command?.Trim() ?? string.Empty;
            if (TryUnwrapShell(cmd, out var script)) cmd = script;
            if (cmd.Length == 0) return null;
            if (cmd.IndexOf('\n') >= 0) return "Running a script…";
            return Truncate(cmd, MaxContextLength);
        }

        /// <summary>
        /// Whether <paramref name="text"/> launches a shell with a command (`bash -c …`, `pwsh -Command …`,
        /// `cmd /c …`), for tool titles that may be a command without saying so.
        /// </summary>
        internal static bool IsShellInvocation(string? text) => TryUnwrapShell(text?.Trim() ?? string.Empty, out _);

        private static bool TryUnwrapShell(string command, out string script)
        {
            script = command;
            var pos = ReadToken(command, 0, out var executable);
            var name = executable.Substring(executable.LastIndexOfAny(new[] { '/', '\\' }) + 1);
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }
            if (!ShellNames.Contains(name)) return false;

            while (pos < command.Length)
            {
                pos = ReadToken(command, pos, out var token);
                if (!ShellCommandFlags.Contains(token)) continue;

                var rest = command.Substring(pos).Trim();
                if (rest.Length >= 2 && (rest[0] == '\'' || rest[0] == '"') && rest[rest.Length - 1] == rest[0])
                {
                    rest = rest.Substring(1, rest.Length - 2);
                }
                script = rest.Trim();
                return true;
            }
            return false;
        }

        /// <summary>
        /// Read the whitespace-separated, optionally quoted token at or after <paramref name="start"/>
        /// and return the index just past it.
        /// </summary>
        private static int ReadToken(string text, int start, out string token)
        {
            var pos = start;
            while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
            var begin = pos;
            if (pos < text.Length && (text[pos] == '"' || text[pos] == '\''))
            {
                var close = text.IndexOf(text[pos], pos + 1);
                if (close < 0)
                {
                    token = text.Substring(begin + 1);
                    return text.Length;
                }
                token = text.Substring(begin + 1, close - begin - 1);
                return close + 1;
            }
            while (pos < text.Length && !char.IsWhiteSpace(text[pos])) pos++;
            token = text.Substring(begin, pos - begin);
            return pos;
        }

        private static string? Truncate(string? text, int maxLength)
        {
            if (string.IsNullOrEmpty(text))
                return text;
            text = text!.Replace("\n", " ").Replace("\r", "");
            if (text.Length <= maxLength)
                return text;
            return text.Substring(0, maxLength - 3) + "...";
        }
    }
}
