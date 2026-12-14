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

namespace Meta.XR.Editor
{
    /// <summary>
    /// A single skill discovered in the public skills repository, including the files that were
    /// downloaded with it so installing needs no further network access.
    /// </summary>
    internal sealed class GitHubSkillEntry
    {
        /// <summary>The skill folder name in the repository (e.g. <c>hz-unity-fbx-import</c>).</summary>
        public string Id { get; }

        /// <summary>Name from the SKILL.md front matter, falling back to <see cref="Id"/>.</summary>
        public string DisplayName { get; set; }

        /// <summary>Description from the SKILL.md front matter (may be empty).</summary>
        public string Description { get; set; }

        /// <summary>The skill's files, keyed by skill-relative path (e.g. <c>SKILL.md</c>).</summary>
        public Dictionary<string, byte[]> Files { get; } =
            new Dictionary<string, byte[]>(StringComparer.Ordinal);

        public GitHubSkillEntry(string id)
        {
            Id = id;
            DisplayName = id;
            Description = string.Empty;
        }

        /// <summary>
        /// Whether this looks like a Unity skill, which is what the action row's Import and Update
        /// buttons are scoped to. A name heuristic over a repository we do not control: the skills
        /// carry no platform metadata, so an upstream rename that drops "unity" from both the folder
        /// name and the SKILL.md name would drop the skill out of the default list. It would still be
        /// installable from the "Show skills for all platforms" list.
        /// </summary>
        public bool IsUnitySkill =>
            Id.IndexOf("unity", StringComparison.OrdinalIgnoreCase) >= 0
            || (DisplayName != null
                && DisplayName.IndexOf("unity", StringComparison.OrdinalIgnoreCase) >= 0);
    }
}
