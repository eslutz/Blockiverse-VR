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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Meta.HandReadinessTool.Editor.UI;

namespace Meta.HandReadinessTool.Editor
{
    /// <summary>
    /// Prepares the Device Readiness skill for AI analysis and builds the prompt that points to it.
    /// </summary>
    internal static class KnowledgeLoader
    {
        private const string KnowledgeFolderName = "Knowledge";
        internal const string SkillFileName = "SKILL.md";

        // Inside the project so an agent launched from the project root reads the skill without
        // leaving its workspace. Unity doesn't import Library/ and version control ignores it.
        internal const string SkillFolderRelativePath = "Library/MetaXR/DeviceReadiness";
        private const string ContentHashFileName = ".content-hash";

        internal const int MaxFileCount = 64;
        internal const int MaxFileChars = 256 * 1024;

        // Relative `.md` paths with forward slashes. Segments can't start with `.`, which rules
        // out `..`, hidden files, and paths that escape the skill folder.
        private static readonly Regex SkillPathPattern =
            new Regex(@"^([A-Za-z0-9_-][A-Za-z0-9._-]*/)*[A-Za-z0-9_-][A-Za-z0-9._-]*\.md\z");

        private static string _knowledgeFolderPath;

        /// <summary>
        /// Gets the path to the bundled Knowledge folder.
        /// </summary>
        public static string KnowledgeFolderPath
        {
            get
            {
                if (string.IsNullOrEmpty(_knowledgeFolderPath))
                {
                    _knowledgeFolderPath = FindKnowledgeFolder();
                }
                return _knowledgeFolderPath;
            }
        }

        /// <summary>
        /// Writes the current skill into the project's Library folder and returns its absolute path.
        /// </summary>
        /// <remarks>
        /// Uses the remote manifest from <see cref="HandReadinessPromptProvider"/> when one has
        /// loaded, otherwise every markdown file in the bundled Knowledge folder. Returns null when
        /// neither has a SKILL.md, or when the folder can't be written and no earlier copy exists.
        /// </remarks>
        public static string PrepareSkillFolder()
        {
            var files = HandReadinessPromptProvider.GetFiles() ?? LoadBundledFiles(KnowledgeFolderPath);
            if (files == null || !files.ContainsKey(SkillFileName))
            {
                Debug.LogError("[HRT] Could not find the Device Readiness skill. AI analysis may not work correctly.");
                return null;
            }

            var target = Path.Combine(Path.GetDirectoryName(Application.dataPath), SkillFolderRelativePath);
            try
            {
                WriteSkillFolder(target, files);
            }
            catch (Exception ex)
            {
                // On Windows an agent from an earlier scan can still hold a skill file open.
                if (!File.Exists(Path.Combine(target, SkillFileName)))
                {
                    Debug.LogError($"[HRT] Could not write the Device Readiness skill to {target}: {ex.Message}");
                    return null;
                }
                Debug.LogWarning($"[HRT] Could not update the Device Readiness skill; using the existing copy. ({ex.Message})");
            }
            return target;
        }

        /// <summary>
        /// Reads every markdown file under <paramref name="folder"/>, keyed by relative path.
        /// </summary>
        internal static Dictionary<string, string> LoadBundledFiles(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;

            var files = new Dictionary<string, string>();
            foreach (var path in Directory.GetFiles(folder, "*.md", SearchOption.AllDirectories))
            {
                var relativePath = path.Substring(folder.Length).TrimStart('/', '\\').Replace('\\', '/');
                if (!IsValidSkillPath(relativePath))
                {
                    Debug.LogWarning($"[HRT] Skipping skill file with an unsupported path: {relativePath}");
                    continue;
                }
                files[relativePath] = File.ReadAllText(path);
            }
            return files;
        }

        /// <summary>
        /// Returns whether <paramref name="path"/> is a relative skill file path that stays inside the skill folder.
        /// </summary>
        internal static bool IsValidSkillPath(string path) => path != null && SkillPathPattern.IsMatch(path);

        /// <summary>
        /// Replaces <paramref name="target"/> with <paramref name="files"/> as read-only files.
        /// </summary>
        /// <remarks>
        /// Skips the write when the folder already holds the same content. Files are written to a
        /// sibling staging folder first, and the previous copy is moved aside rather than deleted
        /// until the new one is in place, so a failed write leaves the previous copy in place.
        /// </remarks>
        internal static void WriteSkillFolder(string target, IReadOnlyDictionary<string, string> files)
        {
            var hash = ComputeContentHash(files);
            var hashPath = Path.Combine(target, ContentHashFileName);
            if (File.Exists(hashPath) && File.ReadAllText(hashPath) == hash
                && files.Keys.All(path => File.Exists(Path.Combine(target, path))))
            {
                return;
            }

            var staging = target + ".staging";
            DeleteFolder(staging);
            foreach (var file in files)
            {
                if (!IsValidSkillPath(file.Key))
                {
                    throw new ArgumentException($"Invalid skill file path '{file.Key}'.", nameof(files));
                }
                var path = Path.Combine(staging, file.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, file.Value);
                File.SetAttributes(path, FileAttributes.ReadOnly);
            }
            File.WriteAllText(Path.Combine(staging, ContentHashFileName), hash);

            var previous = target + ".previous";
            DeleteFolder(previous);
            if (Directory.Exists(target))
            {
                Directory.Move(target, previous);
            }
            try
            {
                Directory.Move(staging, target);
            }
            catch
            {
                RestorePreviousCopy(previous, target);
                throw;
            }

            try
            {
                DeleteFolder(previous);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The new copy is in place; the next write retries the cleanup.
            }
        }

        /// <summary>
        /// Puts the moved-aside copy back after a failed swap, replacing anything the failed move
        /// left at <paramref name="target"/>.
        /// </summary>
        private static void RestorePreviousCopy(string previous, string target)
        {
            if (!Directory.Exists(previous)) return;
            try
            {
                DeleteFolder(target);
                Directory.Move(previous, target);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // The caller rethrows the original failure.
            }
        }

        internal static void DeleteFolder(string folder)
        {
            if (!Directory.Exists(folder)) return;

            // Directory.Delete fails on read-only files on Windows.
            foreach (var file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
            Directory.Delete(folder, true);
        }

        private static string ComputeContentHash(IReadOnlyDictionary<string, string> files)
        {
            var builder = new StringBuilder();
            foreach (var file in files.OrderBy(f => f.Key, StringComparer.Ordinal))
            {
                builder.Append(file.Key).Append('\0').Append(file.Value).Append('\0');
            }
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(builder.ToString())))
                .Replace("-", string.Empty);
        }

        /// <summary>
        /// Builds the AI prompt: a pointer to the prepared skill folder plus the scan-specific context.
        /// </summary>
        /// <param name="projectDescription">Optional user-provided project description.</param>
        /// <param name="priorAiSuggestions">
        /// AI suggestions from a previous scan, if this is a re-scan. When non-empty, the prompt
        /// asks the AI to map fresh recommendations back to prior IDs and to flag prior items it
        /// believes are now resolved by the current code state.
        /// </param>
        /// <returns>The complete prompt to send to the AI, or null when the skill isn't available.</returns>
        public static string BuildCompletePrompt(
            string projectDescription = null,
            List<IssueData> priorAiSuggestions = null)
        {
            var skillFolder = PrepareSkillFolder();
            if (skillFolder == null)
            {
                return null;
            }

            var promptBuilder = new System.Text.StringBuilder();
            bool isRescan = priorAiSuggestions != null && priorAiSuggestions.Count > 0;

            promptBuilder.AppendLine("# Device Readiness Check");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine($"Use the device-readiness skill in `{SkillFolderRelativePath}/` under the project root (`{skillFolder.Replace('\\', '/')}`).");
            promptBuilder.AppendLine($"Read `{SkillFileName}` first, and open the other files in that folder only when it points you to them. The skill files are read-only; don't modify them.");
            promptBuilder.AppendLine();

            // Add project description if provided
            if (!string.IsNullOrEmpty(projectDescription))
            {
                promptBuilder.AppendLine("---");
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("# Developer's Project Description");
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("The developer has provided the following description of their project:");
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("```");
                promptBuilder.AppendLine(projectDescription);
                promptBuilder.AppendLine("```");
                promptBuilder.AppendLine();
            }

            if (isRescan)
            {
                promptBuilder.AppendLine("---");
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("# Previous Recommendations (this is a re-scan)");
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("The user already ran this analysis once and saw the recommendations below. Some they marked complete via the UI; others remain pending. Use these IDs in `previousId` and `resolvedFromPrior` fields when you compose the new response.");
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("| ID | User-marked status | Title | Description |");
                promptBuilder.AppendLine("|----|--------------------|-------|-------------|");
                foreach (var prior in priorAiSuggestions)
                {
                    var id = prior.TaskUid ?? "(missing)";
                    var status = prior.IsFixed ? "RESOLVED (user)" : "PENDING";
                    var title = (prior.Title ?? "").Replace("|", "\\|");
                    var desc = (prior.Description ?? "").Replace("|", "\\|").Replace("\n", " ");
                    if (desc.Length > 200) desc = desc.Substring(0, 197) + "...";
                    promptBuilder.AppendLine($"| {id} | {status} | {title} | {desc} |");
                }
                promptBuilder.AppendLine();
                promptBuilder.AppendLine("Rules for re-scan output:");
                promptBuilder.AppendLine("- For each recommendation in your new `suggestions` list that maps to one above, set `previousId` to that prior ID. Otherwise omit `previousId` (it is a new finding).");
                promptBuilder.AppendLine("- Reuse the same `taskUid` value across re-scans for the same recommendation when possible. New recommendations should have fresh `taskUid` slugs of the form `hrt-ai:short-slug`.");
                promptBuilder.AppendLine("- For each prior recommendation you believe is now resolved by the current code (regardless of whether the user marked it), include its ID in the `resolvedFromPrior` array.");
                promptBuilder.AppendLine("- Check every item the user marked as `RESOLVED (user)` against the current code. If the issue is still present, include it again with the same `previousId`; the UI then shows it as pending again. If the code now resolves it, list its ID in `resolvedFromPrior` and leave it out of `suggestions`.");
                promptBuilder.AppendLine();
            }

            // Add Unity-specific JSON response format requirement
            // (This is NOT in SKILL.md because Claude Code users get conversational output)
            promptBuilder.AppendLine("---");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("# Response Format (Unity Tool)");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("You are being called from a Unity Editor tool. Your response MUST end with a JSON block wrapped in ```json and ``` markers.");
            promptBuilder.AppendLine("You may include natural language analysis BEFORE the JSON block.");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("```json");
            promptBuilder.AppendLine("{");
            promptBuilder.AppendLine("  \"analysisComplete\": true,");
            promptBuilder.AppendLine("  \"projectType\": \"string describing the type of game/experience\",");
            promptBuilder.AppendLine("  \"suggestions\": [");
            promptBuilder.AppendLine("    {");
            promptBuilder.AppendLine("      \"taskUid\": \"hrt-ai:short-stable-slug\",");
            promptBuilder.AppendLine("      \"previousId\": \"hrt-ai:matching-prior-id-or-omit\",");
            promptBuilder.AppendLine("      \"title\": \"Short title (max 60 chars)\",");
            promptBuilder.AppendLine("      \"description\": \"What was found and what should change\",");
            promptBuilder.AppendLine("      \"currentImplementation\": \"What you found in their code\",");
            promptBuilder.AppendLine("      \"handTrackingAdaptation\": \"The recommended change\",");
            promptBuilder.AppendLine("      \"implementationSteps\": [\"Step 1\", \"Step 2\"],");
            promptBuilder.AppendLine("      \"complexity\": \"Low|Medium|High\",");
            promptBuilder.AppendLine("      \"priority\": \"High|Medium|Low\"");
            promptBuilder.AppendLine("    }");
            promptBuilder.AppendLine("  ],");
            promptBuilder.AppendLine("  \"resolvedFromPrior\": [\"hrt-ai:prior-id-1\", \"hrt-ai:prior-id-2\"],");
            promptBuilder.AppendLine("  \"noSuggestionsReason\": \"Why no changes are needed (only when suggestions is empty)\"");
            promptBuilder.AppendLine("}");
            promptBuilder.AppendLine("```");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Notes on the new fields:");
            promptBuilder.AppendLine("- `taskUid` should be a stable slug for cross-scan identity. Use the form `hrt-ai:short-slug`.");
            promptBuilder.AppendLine("- `previousId` is only meaningful on a re-scan and should be omitted on the first scan or when the recommendation is genuinely new.");
            promptBuilder.AppendLine("- `resolvedFromPrior` is only meaningful on a re-scan. Empty array on the first scan.");
            promptBuilder.AppendLine("- `noSuggestionsReason` is required when `suggestions` is empty; briefly say why no changes are needed. Omit it when there are suggestions.");
            promptBuilder.AppendLine();
            promptBuilder.AppendLine("Please analyze the user's Unity project for device readiness and provide recommendations.");
            promptBuilder.AppendLine("Search through the project's scripts to understand the codebase, then provide your suggestions in the JSON format above.");

            return promptBuilder.ToString();
        }

        private static string FindKnowledgeFolder()
        {
            // Try to find the Knowledge folder relative to this script
            var guids = AssetDatabase.FindAssets("t:Script AIResponseParser");
            foreach (var guid in guids)
            {
                var scriptPath = AssetDatabase.GUIDToAssetPath(guid);
                if (scriptPath.Contains("HandReadinessTool"))
                {
                    var toolFolder = Path.GetDirectoryName(scriptPath);
                    var knowledgePath = Path.Combine(toolFolder, KnowledgeFolderName);

                    // Convert to absolute path
                    var projectPath = Path.GetDirectoryName(Application.dataPath);
                    var absolutePath = Path.Combine(projectPath, knowledgePath);

                    if (Directory.Exists(absolutePath))
                    {
                        return absolutePath;
                    }
                }
            }

            // Fallback: try known paths
            var fallbackPaths = new[]
            {
                "Assets/Oculus/VR/Editor/HandReadinessTool/Knowledge",
                "Packages/com.meta.xr.sdk.core/Editor/HandReadinessTool/Knowledge"
            };

            foreach (var relativePath in fallbackPaths)
            {
                var projectPath = Path.GetDirectoryName(Application.dataPath);
                var absolutePath = Path.Combine(projectPath, relativePath);
                if (Directory.Exists(absolutePath))
                {
                    return absolutePath;
                }
            }

            Debug.LogError("[HRT] Could not find Knowledge folder. AI features may not work correctly.");
            return null;
        }
    }
}
