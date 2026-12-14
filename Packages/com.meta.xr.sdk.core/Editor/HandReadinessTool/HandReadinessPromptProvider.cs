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
using System.Threading.Tasks;
using Meta.XR.Editor.Callbacks;
using Meta.XR.Editor.UserInterface;
using UnityEditor;
using UnityEngine;
using TelemetryConstants = Meta.HandReadinessTool.Editor.HandReadinessTelemetryConstants;

namespace Meta.HandReadinessTool.Editor
{
    /// <summary>
    /// Source of the remote Device Readiness skill consumed by
    /// <see cref="KnowledgeLoader.PrepareSkillFolder"/>. Fetches a manifest at editor
    /// startup that lists the skill's files by relative path; each file carries its
    /// content inline or points to another remote asset. When the fetch fails or any
    /// file is invalid the provider returns null and the loader falls back to the
    /// bundled Knowledge folder.
    /// </summary>
    [InitializeOnLoad]
    internal static class HandReadinessPromptProvider
    {
        // bb_content id of the remote skill manifest; 0 uses the bundled Knowledge folder.
        // Bump when uploading a new manifest version.
        // MUST stay static readonly (not const) so the `== 0UL` guard below isn't
        // constant-folded into unreachable FetchAndSwap() under warnings-as-errors.
        private static readonly ulong ManifestContentId = 39966242406307586UL;
        private const string CacheFileName = "hrt_skill_manifest.json";
        private const int SupportedSchemaVersion = 2;

        private static Dictionary<string, string> _files;

        static HandReadinessPromptProvider()
        {
            InitializeOnLoad.Register(Initialize);
        }

        /// <summary>
        /// Remote skill files keyed by relative path (always including `SKILL.md`), or
        /// null when no remote manifest has loaded.
        /// </summary>
        public static IReadOnlyDictionary<string, string> GetFiles() => _files;

        private static void Initialize()
        {
            if (ManifestContentId == 0UL)
            {
                return;
            }
#pragma warning disable CS4014
            FetchAndSwap();
#pragma warning restore CS4014
        }

        private static async Task FetchAndSwap(bool clearCache = false)
        {
            try
            {
                var result = await RemoteJsonContent<SkillManifest>.Create(
                    CacheFileName, ManifestContentId, clearCache: clearCache);
                if (!result.IsSuccess)
                {
                    EmitFailure(TelemetryConstants.ErrorKind.PromptFetchFailed, result.ErrorMessage);
                    return;
                }

                var manifest = result.Content;
                if (!TryValidateManifest(manifest, out var error))
                {
                    EmitFailure(TelemetryConstants.ErrorKind.PromptSchemaMismatch, error, manifest.version);
                    return;
                }

                var files = new Dictionary<string, string>();
                foreach (var file in manifest.files)
                {
                    var content = file.content;
                    if (string.IsNullOrEmpty(content))
                    {
                        var fetched = await RemoteJsonContent<SkillFileContent>.Create(
                            $"hrt_skill_{file.contentId}.json", ulong.Parse(file.contentId),
                            clearCache: clearCache);
                        if (!fetched.IsSuccess || string.IsNullOrEmpty(fetched.Content.content))
                        {
                            EmitFailure(
                                TelemetryConstants.ErrorKind.PromptFetchFailed,
                                $"{file.path}: {fetched.ErrorMessage ?? "empty content"}",
                                manifest.version);
                            return;
                        }
                        content = fetched.Content.content;
                    }
                    if (content.Length > KnowledgeLoader.MaxFileChars)
                    {
                        EmitFailure(
                            TelemetryConstants.ErrorKind.PromptSchemaMismatch,
                            $"{file.path}: {content.Length} chars exceeds {KnowledgeLoader.MaxFileChars}",
                            manifest.version);
                        return;
                    }
                    files[file.path] = content;
                }

                _files = files;
                EmitSuccess(files[KnowledgeLoader.SkillFileName].Length, files.Count - 1, manifest.version);
            }
            catch (Exception ex)
            {
                EmitFailure(TelemetryConstants.ErrorKind.Unknown, ex.Message);
            }
        }

        /// <summary>
        /// Checks the manifest shape before anything is fetched or written.
        /// </summary>
        /// <remarks>
        /// Requires the supported version, a bounded file count, unique safe relative
        /// paths, a root `SKILL.md`, and inline content or a numeric content id for
        /// every file.
        /// </remarks>
        internal static bool TryValidateManifest(SkillManifest manifest, out string error)
        {
            if (manifest.version != SupportedSchemaVersion)
            {
                error = $"version={manifest.version}, expected={SupportedSchemaVersion}";
                return false;
            }
            if (manifest.files == null || manifest.files.Length == 0
                || manifest.files.Length > KnowledgeLoader.MaxFileCount)
            {
                error = $"file count must be 1-{KnowledgeLoader.MaxFileCount}";
                return false;
            }

            var paths = new HashSet<string>();
            foreach (var file in manifest.files)
            {
                if (!KnowledgeLoader.IsValidSkillPath(file.path))
                {
                    error = $"invalid path '{file.path}'";
                    return false;
                }
                if (!paths.Add(file.path))
                {
                    error = $"duplicate path '{file.path}'";
                    return false;
                }
                if (string.IsNullOrEmpty(file.content) && !ulong.TryParse(file.contentId, out _))
                {
                    error = $"{file.path}: needs content or a numeric contentId";
                    return false;
                }
            }

            if (!paths.Contains(KnowledgeLoader.SkillFileName))
            {
                error = $"missing {KnowledgeLoader.SkillFileName}";
                return false;
            }

            error = null;
            return true;
        }

        private static void EmitSuccess(int systemPromptChars, int referenceCount, int schemaVersion)
        {
            HandReadinessTelemetry.SendEvent(
                TelemetryConstants.FalcoEventName.PromptFetched,
                evt =>
                {
                    evt.SetMetadata(TelemetryConstants.AnnotationType.Success, true);
                    evt.SetMetadata(
                        TelemetryConstants.AnnotationType.PromptSource,
                        TelemetryConstants.PromptSourceValue.Remote);
                    evt.SetMetadata(
                        TelemetryConstants.AnnotationType.SystemPromptChars, systemPromptChars);
                    evt.SetMetadata(
                        TelemetryConstants.AnnotationType.ReferenceCount, referenceCount);
                    evt.SetMetadata(
                        TelemetryConstants.AnnotationType.SchemaVersion, schemaVersion);
                });
        }

        private static void EmitFailure(string errorKind, string errorMessage, int? schemaVersion = null)
        {
            HandReadinessTelemetry.SendEvent(
                TelemetryConstants.FalcoEventName.PromptFetched,
                evt =>
                {
                    evt.SetMetadata(TelemetryConstants.AnnotationType.Success, false);
                    evt.SetMetadata(
                        TelemetryConstants.AnnotationType.PromptSource,
                        TelemetryConstants.PromptSourceValue.Local);
                    evt.SetMetadata(TelemetryConstants.AnnotationType.ErrorKind, errorKind);
                    if (!string.IsNullOrEmpty(errorMessage))
                    {
                        evt.SetMetadata(TelemetryConstants.AnnotationType.ErrorMessage, errorMessage);
                    }
                    if (schemaVersion.HasValue)
                    {
                        evt.SetMetadata(
                            TelemetryConstants.AnnotationType.SchemaVersion, schemaVersion.Value);
                    }
                });
        }

        [Serializable]
        internal struct SkillManifest
        {
            public int version;
            public SkillFile[] files;
        }

        [Serializable]
        internal struct SkillFile
        {
            // Relative to the skill root with forward slashes, e.g. `references/gaze.md`.
            public string path;
            public string content;
            // bb_content id of a `{ "content": "..." }` asset, read when `content` is empty.
            // A string so 64-bit ids survive JSON tooling that parses numbers as doubles.
            public string contentId;
        }

        [Serializable]
        internal struct SkillFileContent
        {
            public string content;
        }

    }
}
