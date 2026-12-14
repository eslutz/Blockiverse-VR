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
using Meta.XR.Telemetry;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Simulator.Editor
{
    /// <summary>
    /// Blocks Play mode when Meta XR Simulator changed on disk after this Editor session loaded its runtime.
    /// </summary>
    /// <remarks>
    /// The OpenXR loader loads the Simulator runtime library into the Editor process, and macOS does not
    /// unload libraries that contain Objective-C code. After the Simulator updates itself, the next Play mode
    /// can run the old runtime against the new installation. Restarting the Editor loads the new runtime.
    /// </remarks>
    internal static class XRSimUpdateGuard
    {
        internal const string LoadedRuntimeKey = "Meta.XR.Simulator.LoadedRuntimeFingerprint";
        internal const string SnapshotKey = "Meta.XR.Simulator.RuntimeFingerprintBeforePlay";
        internal const string UnknownRuntime = "unknown";
        private const string NoFingerprint = "none";
        internal const string IssueCode = "xr-simulator-updated-during-editor-session";

        internal const string DialogTitle = "Restart Unity to use the updated Meta XR Simulator";

        internal const string DialogBody =
            "Meta XR Simulator was updated after this Unity Editor session loaded it. " +
            "Entering Play mode now can crash the Editor. Save your work, restart the Unity Editor, and try again.";

        [Serializable]
        private class RuntimeManifest
        {
            public RuntimeEntry runtime;
        }

        [Serializable]
        private class RuntimeEntry
        {
            public string library_path;
        }

        /// <summary>
        /// Identifies the installed runtime library by path, size and modification time.
        /// </summary>
        /// <remarks>
        /// Falls back to the manifest file when it names no library. Returns null when the manifest cannot be
        /// read or names a library that does not exist.
        /// </remarks>
        internal static string ComputeFingerprint(string runtimeJsonPath)
        {
            if (string.IsNullOrEmpty(runtimeJsonPath))
            {
                return null;
            }

            try
            {
                var target = new FileInfo(runtimeJsonPath);
                if (!target.Exists)
                {
                    return null;
                }

                var libraryPath = ReadLibraryPath(target.FullName);
                if (!string.IsNullOrEmpty(libraryPath))
                {
                    // Manifests written on Windows use backslash separators.
                    var library = new FileInfo(Path.Combine(target.DirectoryName ?? string.Empty,
                        libraryPath.Replace('\\', '/')));
                    if (!library.Exists)
                    {
                        return null;
                    }

                    target = library;
                }

                return $"{target.FullName}|{target.Length}|{target.LastWriteTimeUtc.Ticks}";
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                                      e is ArgumentException || e is NotSupportedException)
            {
                return null;
            }
        }

        private static string ReadLibraryPath(string runtimeJsonPath)
        {
            try
            {
                return JsonUtility.FromJson<RuntimeManifest>(File.ReadAllText(runtimeJsonPath))?.runtime?.library_path;
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>
        /// Returns true when a runtime was loaded this session and the installed one is not known to match it.
        /// </summary>
        /// <remarks>
        /// Once a runtime is loaded, an installation that cannot be identified (for example while an update is
        /// moving files) blocks too: only the case where nothing was loaded this session lets Play mode through.
        /// </remarks>
        internal static bool ShouldBlockPlayMode(string loadedFingerprint, string installedFingerprint) =>
            !string.IsNullOrEmpty(loadedFingerprint) &&
            loadedFingerprint != installedFingerprint;

        /// <summary>
        /// Snapshots the installed runtime before Play mode loads it, unless a loaded runtime is already recorded.
        /// </summary>
        internal static void SnapshotBeforeEnteringPlayMode(string runtimeJsonPath)
        {
            if (!string.IsNullOrEmpty(SessionState.GetString(LoadedRuntimeKey, null)))
            {
                return;
            }

            SessionState.SetString(SnapshotKey, ComputeFingerprint(runtimeJsonPath) ?? NoFingerprint);
        }

        internal static void DiscardSnapshot() => SessionState.EraseString(SnapshotKey);

        /// <summary>
        /// Records the runtime loaded in this Editor session, unless one is already recorded.
        /// </summary>
        /// <remarks>
        /// Runs after the OpenXR loader loaded the runtime. If the installation changed since the snapshot taken
        /// before Play mode, the loaded runtime cannot be identified, so it is recorded as unknown and every later
        /// Play mode in this session is blocked.
        /// </remarks>
        internal static void RecordLoadedRuntime(string runtimeJsonPath)
        {
            var snapshot = SessionState.GetString(SnapshotKey, null);
            SessionState.EraseString(SnapshotKey);

            if (!string.IsNullOrEmpty(SessionState.GetString(LoadedRuntimeKey, null)))
            {
                return;
            }

            var installed = ComputeFingerprint(runtimeJsonPath);
            var loaded = installed;
            // SessionState returns an empty string, not the null default, for a key that was never set.
            if (!string.IsNullOrEmpty(snapshot) && (snapshot == NoFingerprint ? null : snapshot) != installed)
            {
                loaded = UnknownRuntime;
            }

            if (loaded != null)
            {
                SessionState.SetString(LoadedRuntimeKey, loaded);
            }
        }

        /// <summary>
        /// Returns true, after telling the user to restart the Editor, when the installed runtime is not the
        /// one this Editor session loaded.
        /// </summary>
        internal static bool CheckBeforeEnteringPlayMode(string runtimeJsonPath)
        {
            var loaded = SessionState.GetString(LoadedRuntimeKey, null);
            if (!ShouldBlockPlayMode(loaded, ComputeFingerprint(runtimeJsonPath)))
            {
                return false;
            }

            // The block decision is already made above; reporting it must never prevent returning true,
            // or a reporting failure (e.g. telemetry/network error) would let Play mode proceed with the
            // stale runtime -- the exact crash this guard exists to prevent. The dialog goes first and
            // separately, so a telemetry failure cannot hide it.
            try
            {
                Utils.LogUtils.DisplayDialogOrError(DialogTitle, DialogBody);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            try
            {
                IssueTracker.TrackWarning(IssueTracker.SDK.XRSim, IssueCode, DialogBody, enableDebugLog: false);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }

            return true;
        }
    }
}
