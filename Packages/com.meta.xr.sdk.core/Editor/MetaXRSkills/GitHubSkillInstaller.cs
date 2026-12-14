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
using System.IO;

namespace Meta.XR.Editor
{
    /// <summary>
    /// Writes downloaded repository skills into the selected AI assistant's project skills folder —
    /// the same destination the SDK-bundled XR Operator skills use — and reports whether a skill is
    /// already present and up to date there.
    /// </summary>
    internal static class GitHubSkillInstaller
    {
        internal enum SkillState
        {
            NotInstalled,
            UpToDate,
            UpdateAvailable,
        }

        public static string GetSkillFolder(GitHubSkillEntry entry, string destinationRoot)
        {
            return string.IsNullOrEmpty(destinationRoot)
                ? null
                : Path.Combine(destinationRoot, entry.Id);
        }

        /// <summary>
        /// Resolves whether the skill is missing, current, or stale in
        /// <paramref name="destinationRoot"/>. A skill counts as stale when any downloaded file is
        /// missing or differs on disk; files the developer added themselves are not stale.
        /// </summary>
        public static SkillState GetState(GitHubSkillEntry entry, string destinationRoot)
        {
            var folder = GetSkillFolder(entry, destinationRoot);
            if (folder == null || !IsPresent(entry, folder))
                return SkillState.NotInstalled;

            foreach (var pair in entry.Files)
            {
                var path = Path.Combine(folder, pair.Key.Replace('/', Path.DirectorySeparatorChar));
                if (!FileMatches(path, pair.Value))
                    return SkillState.UpdateAvailable;
            }

            return SkillState.UpToDate;
        }

        // SKILL.md on disk is the presence marker, since the developer is free to add files of their
        // own. A catalog entry that ships no SKILL.md would otherwise be reported NotInstalled
        // forever, so those fall back to the folder existing.
        private static bool IsPresent(GitHubSkillEntry entry, string folder)
        {
            return entry.Files.ContainsKey(GitHubSkillManifest.FileName)
                ? File.Exists(Path.Combine(folder, GitHubSkillManifest.FileName))
                : Directory.Exists(folder);
        }

        // An unreadable file counts as a mismatch, so the Update action stays available rather
        // than the skill being silently reported as current.
        private static bool FileMatches(string path, byte[] expected)
        {
            try
            {
                if (!File.Exists(path))
                    return false;

                var installed = File.ReadAllBytes(path);
                if (installed.Length != expected.Length)
                    return false;

                for (var i = 0; i < installed.Length; i++)
                {
                    if (installed[i] != expected[i])
                        return false;
                }

                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Writes the skill's downloaded files into <paramref name="destinationRoot"/>, overlaying
        /// any existing copy so files the developer added are left in place (matching how the
        /// bundled XR Operator skills install).
        /// </summary>
        public static void Install(GitHubSkillEntry entry, string destinationRoot)
        {
            var folder = GetSkillFolder(entry, destinationRoot);
            if (folder == null)
                throw new InvalidOperationException(
                    $"Cannot install skill '{entry.Id}': no skills destination for this assistant.");

            // The id is as archive-derived as the file paths are, so it gets the same treatment. Left
            // unchecked, an id of ".." would move the skill folder above the skills root and the
            // per-file check below would then pass relative to that already-escaped folder.
            if (!GitHubSkillCatalog.IsSafeSkillId(entry.Id))
                throw new InvalidOperationException(
                    $"Refusing to install skill '{entry.Id}': the id is not a valid folder name.");

            var folderFull = Path.GetFullPath(folder);
            if (!IsStrictlyInside(destinationRoot, folderFull))
                throw new InvalidOperationException(
                    $"Refusing to install skill '{entry.Id}': it resolves outside " +
                    $"'{destinationRoot}'.");

            Directory.CreateDirectory(folder);

            foreach (var pair in entry.Files)
            {
                var targetFull = Path.GetFullPath(Path.Combine(
                    folder, pair.Key.Replace('/', Path.DirectorySeparatorChar)));

                // Guard against Zip Slip: a corrupt or malicious archive entry whose relative path
                // contains ".." segments would otherwise resolve outside the skill folder.
                if (!IsStrictlyInside(folderFull, targetFull))
                    throw new InvalidOperationException(
                        $"Refusing to write skill file '{pair.Key}': it resolves outside " +
                        $"'{folder}'.");

                var targetDir = Path.GetDirectoryName(targetFull);
                if (!string.IsNullOrEmpty(targetDir))
                    Directory.CreateDirectory(targetDir);

                File.WriteAllBytes(targetFull, pair.Value);
            }
        }

        // True when candidate is a strict subpath of root, i.e. not root itself.
        internal static bool IsStrictlyInside(string root, string candidate)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(candidate))
                return false;

            var rootFull = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var candidateFull = Path.GetFullPath(candidate)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            return candidateFull.Length > rootFull.Length
                && candidateFull.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase);
        }
    }
}
