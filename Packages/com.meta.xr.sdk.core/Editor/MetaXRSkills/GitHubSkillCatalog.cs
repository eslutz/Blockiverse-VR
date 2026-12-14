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
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace Meta.XR.Editor
{
    /// <summary>
    /// Discovers and downloads skills from the public meta-quest/agentic-tools repository.
    ///
    /// The catalog is built from the repository's source archive (a single zip from
    /// codeload.github.com). That needs only one request, is not subject to the GitHub REST API
    /// rate limit, and does not depend on api.github.com (unreachable from some corporate
    /// networks). The archive carries every skill file, so installing later needs no network.
    /// </summary>
    internal static class GitHubSkillCatalog
    {
        private const string Owner = "meta-quest";
        private const string Repo = "agentic-tools";
        private const string Branch = "main";

        private const string SkillsFolder = "skills";

        private const string UserAgent = "Meta-XR-SDK-AIToolsSetup";

        private const int DownloadTimeoutSeconds = 30;

        internal const string ArchiveUrl =
            "https://codeload.github.com/" + Owner + "/" + Repo + "/zip/refs/heads/" + Branch;

        /// <summary>
        /// Downloads the repository archive and returns every skill it contains, with each
        /// skill's files and the name/description parsed from its SKILL.md front matter.
        /// </summary>
        public static async Task<List<GitHubSkillEntry>> FetchAsync()
        {
            var archive = await DownloadArchiveAsync();

            // DownloadArchiveAsync completes on the main thread, so without this the whole-repository
            // zip would be decompressed there and the spinner could not animate.
            return await Task.Run(() => ParseArchive(archive));
        }

        /// <summary>
        /// Whether a skill id read out of the archive is safe to use as a folder name. The id is as
        /// archive-derived as the file paths are, so a corrupt or malicious archive could otherwise
        /// escape the skills root through it before the per-file guard in
        /// <see cref="GitHubSkillInstaller"/> is ever evaluated.
        /// </summary>
        internal static bool IsSafeSkillId(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
                return false;

            if (skillId == "." || skillId == "..")
                return false;

            if (skillId.IndexOf('/') >= 0
                || skillId.IndexOf('\\') >= 0
                || skillId.IndexOf(Path.DirectorySeparatorChar) >= 0
                || skillId.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
                return false;

            // Catches Windows drive-relative forms such as "C:" that Path.Combine treats as rooted.
            return !Path.IsPathRooted(skillId)
                && skillId.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
        }

        /// <summary>
        /// Builds the catalog from a repository zip archive. Separated from the download so the
        /// parsing rules can be asserted against a synthetic archive.
        /// </summary>
        internal static List<GitHubSkillEntry> ParseArchive(byte[] archive)
        {
            var entries = new Dictionary<string, GitHubSkillEntry>(StringComparer.Ordinal);

            using (var stream = new MemoryStream(archive))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (var zipEntry in zip.Entries)
                {
                    // Directory entries have an empty Name.
                    if (string.IsNullOrEmpty(zipEntry.Name))
                        continue;

                    // Archive paths look like "<repo>-<branch>/skills/<skillId>/<relative...>".
                    var parts = zipEntry.FullName.Split('/');
                    if (parts.Length < 4
                        || !string.Equals(parts[1], SkillsFolder, StringComparison.Ordinal))
                        continue;

                    var skillId = parts[2];
                    if (!IsSafeSkillId(skillId))
                        continue;

                    var relativePath = string.Join("/", parts, 3, parts.Length - 3);
                    if (relativePath.Length == 0)
                        continue;

                    if (!entries.TryGetValue(skillId, out var entry))
                    {
                        entry = new GitHubSkillEntry(skillId);
                        entries[skillId] = entry;
                    }

                    entry.Files[relativePath] = ReadAllBytes(zipEntry);
                }
            }

            var result = new List<GitHubSkillEntry>(entries.Values);
            result.Sort((a, b) => string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase));

            foreach (var entry in result)
            {
                if (!entry.Files.TryGetValue(GitHubSkillManifest.FileName, out var manifestBytes))
                    continue;

                GitHubSkillManifest.Read(
                    Encoding.UTF8.GetString(manifestBytes), out var name, out var description);
                if (!string.IsNullOrEmpty(name))
                    entry.DisplayName = name;
                if (!string.IsNullOrEmpty(description))
                    entry.Description = description;
            }

            return result;
        }

        private static byte[] ReadAllBytes(ZipArchiveEntry zipEntry)
        {
            using var entryStream = zipEntry.Open();
            using var buffer = new MemoryStream();
            entryStream.CopyTo(buffer);
            return buffer.ToArray();
        }

        // UnityWebRequest must be driven from the main thread, so bridge its completion callback
        // (raised on the main thread) into a Task rather than awaiting the operation directly.
        private static Task<byte[]> DownloadArchiveAsync()
        {
            var request = new UnityWebRequest(ArchiveUrl, UnityWebRequest.kHttpVerbGET)
            {
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = DownloadTimeoutSeconds,
            };
            request.SetRequestHeader("User-Agent", UserAgent);

            var completion = new TaskCompletionSource<byte[]>();
            var operation = request.SendWebRequest();

            void Complete()
            {
                try
                {
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        completion.TrySetException(new Exception(
                            $"Failed to download skills archive from '{ArchiveUrl}' " +
                            $"({request.responseCode}): {request.error}"));
                        return;
                    }

                    completion.TrySetResult(request.downloadHandler.data);
                }
                catch (Exception e)
                {
                    completion.TrySetException(e);
                }
                finally
                {
                    request.Dispose();
                }
            }

            // A request can already be done by the time we subscribe; `completed` would never fire.
            if (operation.isDone)
                Complete();
            else
                operation.completed += _ => Complete();

            return completion.Task;
        }
    }
}
