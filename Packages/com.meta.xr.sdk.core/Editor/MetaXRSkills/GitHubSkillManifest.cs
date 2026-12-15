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
using System.Text;

namespace Meta.XR.Editor
{
    /// <summary>
    /// Reads the YAML front matter of a SKILL.md manifest.
    /// </summary>
    internal static class GitHubSkillManifest
    {
        public const string FileName = "SKILL.md";

        // Descriptions are written as agent trigger prompts and routinely wrap over a dozen
        // lines, so the budget has to cover a front matter block that is mostly one value.
        private const int MaxFrontMatterLines = 100;

        /// <summary>
        /// Reads the <c>name</c> and <c>description</c> fields from a SKILL.md front matter block.
        /// Skills in the source repository wrap their metadata in a leading block that may contain
        /// one or more "---" delimiter lines (e.g. "---\n---\nname: ...\n---"), so rather than
        /// assume an exact delimiter layout this collects "key: value" pairs from the top of the
        /// file until the document body begins (the first heading). Missing fields come back null.
        /// </summary>
        /// <remarks>
        /// A value may run past its own line, either as a block scalar ("description: >-" followed
        /// by the text) or as a plain wrapped scalar; those continuation lines are folded into a
        /// single space-separated string, which is all the panel needs to show a summary.
        /// </remarks>
        public static void Read(string manifest, out string name, out string description)
        {
            name = null;
            description = null;

            if (string.IsNullOrEmpty(manifest))
                return;

            var lines = manifest.Replace("\r\n", "\n").Split('\n');
            var limit = Math.Min(lines.Length, MaxFrontMatterLines);

            string key = null;
            var value = new StringBuilder();

            for (var i = 0; i < limit; i++)
            {
                var line = lines[i];
                var trimmed = line.Trim();

                if (key != null)
                {
                    // A blank line is a paragraph break inside a block scalar, so it cannot end
                    // the value on its own; only a line back at the key's indentation does.
                    if (trimmed.Length == 0)
                        continue;

                    if (char.IsWhiteSpace(line[0]))
                    {
                        if (value.Length > 0)
                            value.Append(' ');
                        value.Append(trimmed);
                        continue;
                    }

                    Assign(key, value, ref name, ref description);
                    key = null;
                }

                if (trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    // Reached the markdown body.
                    break;
                }

                if (trimmed.Length == 0 || trimmed == "---")
                    continue;

                var colon = trimmed.IndexOf(':');
                if (colon <= 0)
                    continue;

                // Every key is tracked, not just the two that are kept, so that the continuation
                // lines of an unwanted value are consumed instead of read as keys of their own.
                key = trimmed.Substring(0, colon).Trim();
                value.Length = 0;

                var inline = trimmed.Substring(colon + 1).Trim();
                if (!IsBlockScalarHeader(inline))
                    value.Append(inline);
            }

            if (key != null)
                Assign(key, value, ref name, ref description);
        }

        private static void Assign(
            string key, StringBuilder value, ref string name, ref string description)
        {
            var text = value.ToString().Trim().Trim('"', '\'');
            if (text.Length == 0)
                return;

            if (string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                name = text;
            else if (string.Equals(key, "description", StringComparison.OrdinalIgnoreCase))
                description = text;
        }

        /// <summary>
        /// True for a block scalar header such as "|", "&gt;", "&gt;-" or "|2+", whose value lives
        /// on the following lines rather than on the key's own line.
        /// </summary>
        private static bool IsBlockScalarHeader(string value)
        {
            if (value.Length == 0 || (value[0] != '|' && value[0] != '>'))
                return false;

            for (var i = 1; i < value.Length; i++)
            {
                var c = value[i];
                if (c != '+' && c != '-' && !char.IsDigit(c))
                    return false;
            }

            return true;
        }
    }
}
