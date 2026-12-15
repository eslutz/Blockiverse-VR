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

// This enabler handles layer activation via environment variables.
// On OpenXR Plugin < 1.17.0, this is the only path (API Layers feature doesn't exist).
// On macOS with 1.17.0+, this is still required because Unity's API Layers system
// has no macOS platform support (Standalone hardcodes to WindowsPlatformSupport).
#if !UNITY_OPENXR_PLUGIN_1_17_0_OR_NEWER || UNITY_EDITOR_OSX

using UnityEditor;
using UnityEngine;
using System;
using System.Collections.Generic;
using System.IO;
#if UNITY_EDITOR_WIN
using Microsoft.Win32;
#endif

namespace Meta.XR.Editor
{
    /// <summary>
    /// Sets OpenXR environment variables to enable the MetaXROperator API layer
    /// when entering Play Mode, but only if MetaXROperator has been activated by the user.
    /// Layers the user already enabled stay enabled, and the previous values come back when Play Mode ends.
    /// Active on OpenXR Plugin versions before 1.17.0 (API Layers feature doesn't exist)
    /// and on macOS with any version (Unity's API Layers system has no macOS platform support).
    /// </summary>
    [InitializeOnLoad]
    internal static class MetaXROperatorEnabler
    {
        private const string ApiLayerPathVar = "XR_API_LAYER_PATH";
        private const string EnableApiLayersVar = "XR_ENABLE_API_LAYERS";

        // SessionState survives the domain reload that entering Play Mode can trigger.
        private const string EnabledForPlayModeKey = "Meta.XR.MetaXROperator.EnabledForPlayMode";
        private const string SavedApiLayerPathKey = "Meta.XR.MetaXROperator.SavedApiLayerPath";
        private const string SavedEnableApiLayersKey = "Meta.XR.MetaXROperator.SavedEnableApiLayers";

        static MetaXROperatorEnabler()
        {
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                if (!MetaXROperatorActivator.IsActivated)
                    return;

                var layerDir = GetPlatformLayerDir();
                if (string.IsNullOrEmpty(layerDir))
                {
                    Debug.LogWarning("[MetaXROperator] Unsupported editor platform for Meta XR Operator layer.");
                    return;
                }

                string absoluteApiLayerPath = Path.GetFullPath(layerDir);
                if (Directory.Exists(absoluteApiLayerPath))
                {
                    var apiLayerPath = Environment.GetEnvironmentVariable(ApiLayerPathVar) ?? "";
                    var enableApiLayers = Environment.GetEnvironmentVariable(EnableApiLayersVar) ?? "";
                    // Already set when an earlier Play session ended without EnteredEditMode: its saved values stay.
                    if (!SessionState.GetBool(EnabledForPlayModeKey, false))
                    {
                        SessionState.SetString(SavedApiLayerPathKey, apiLayerPath);
                        SessionState.SetString(SavedEnableApiLayersKey, enableApiLayers);
                        SessionState.SetBool(EnabledForPlayModeKey, true);
                    }

                    Environment.SetEnvironmentVariable(ApiLayerPathVar, string.IsNullOrEmpty(apiLayerPath)
                        ? WithLoaderLayerDirs(absoluteApiLayerPath)
                        : PrependDirectory(absoluteApiLayerPath, apiLayerPath));
                    Environment.SetEnvironmentVariable(EnableApiLayersVar,
                        PrependLayer("XR_APILAYER_METAX_operator", enableApiLayers));
                    Debug.Log("[MetaXROperator] XR_APILAYER_METAX_operator enabled for Play Mode.");

                    MetaXROperatorTelemetry.SendEvent(
                        MetaXROperatorTelemetryConstants.FalcoEventName.PlayModeEntered,
                        evt =>
                        {
                            evt.SetMetadata(MetaXROperatorTelemetryConstants.AnnotationType.LayerLoaded, true);
                        },
                        isEssential: true);
                }
                else
                {
                    Debug.LogWarning(
                        $"[MetaXROperator] API layer path does not exist: {absoluteApiLayerPath}\n" +
                        "Use the AI Tools setup (Meta > AI Tools) or the Project Setup Tool to install and configure Meta XR Operator.");

                    MetaXROperatorTelemetry.SendEvent(
                        MetaXROperatorTelemetryConstants.FalcoEventName.PlayModeEntered,
                        evt =>
                        {
                            evt.SetMetadata(MetaXROperatorTelemetryConstants.AnnotationType.LayerLoaded, false);
                            evt.SetMetadata(MetaXROperatorTelemetryConstants.AnnotationType.ErrorMessage,
                                "layer_path_missing");
                        },
                        isEssential: true);
                }
            }
            else if (state == PlayModeStateChange.EnteredEditMode && SessionState.GetBool(EnabledForPlayModeKey, false))
            {
                Restore(ApiLayerPathVar, SavedApiLayerPathKey);
                Restore(EnableApiLayersVar, SavedEnableApiLayersKey);
                SessionState.EraseBool(EnabledForPlayModeKey);
                Debug.Log("[MetaXROperator] XR_APILAYER_METAX_operator disabled after Play Mode.");
            }
        }

        // The loader reads both variables as lists separated by the platform's path separator. Layer names are
        // case-sensitive.
        private static string PrependLayer(string layer, string list)
        {
            if (string.IsNullOrEmpty(list))
                return layer;
            return Array.IndexOf(list.Split(Path.PathSeparator), layer) >= 0 ? list : layer + Path.PathSeparator + list;
        }

        private static string PrependDirectory(string dir, string list)
        {
            if (string.IsNullOrEmpty(list))
                return dir;
            foreach (var entry in list.Split(Path.PathSeparator))
            {
                if (IsSameDirectory(entry, dir))
                    return list;
            }

            return dir + Path.PathSeparator + list;
        }

        // The loader searches a directory once per listing, so a directory listed twice loads its layers twice.
        private static bool IsSameDirectory(string a, string b)
        {
            return string.Equals(NormalizeDirectory(a), NormalizeDirectory(b), DirectoryComparison);
        }

#if UNITY_EDITOR_WIN
        private const StringComparison DirectoryComparison = StringComparison.OrdinalIgnoreCase;
#else
        private const StringComparison DirectoryComparison = StringComparison.Ordinal;
#endif

        private static string NormalizeDirectory(string dir)
        {
            try
            {
                return Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (Exception)
            {
                return dir;
            }
        }

        // Once XR_API_LAYER_PATH is set, the loader looks for explicit layers only in the directories it lists,
        // so the loader's own locations follow the Operator's directory.
        private static string WithLoaderLayerDirs(string layerDir)
        {
            var dirs = new List<string> { layerDir };
            foreach (var dir in GetLoaderExplicitLayerDirs())
            {
                if (Directory.Exists(dir) && !dirs.Exists(listed => IsSameDirectory(listed, dir)))
                    dirs.Add(dir);
            }

            return string.Join(Path.PathSeparator.ToString(), dirs);
        }

#if UNITY_EDITOR_WIN
        // Without XR_API_LAYER_PATH, the loader reads the manifests named under this key in HKLM, then HKCU, whose
        // DWORD value is 0 (ReadLayerDataFilesInRegistry in the OpenXR loader's manifest_file.cpp).
        private const string ExplicitApiLayersKey = @"SOFTWARE\Khronos\OpenXR\1\ApiLayers\Explicit";

        private static List<string> GetLoaderExplicitLayerDirs()
        {
            var dirs = new List<string>();
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                try
                {
                    using (var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default))
                    using (var key = baseKey.OpenSubKey(ExplicitApiLayersKey))
                    {
                        if (key == null)
                            continue;

                        foreach (var name in key.GetValueNames())
                        {
                            // GetValue returns null for a value that is gone, and an int only for a DWORD.
                            if (!(key.GetValue(name) is int enabled) || enabled != 0)
                                continue;

                            foreach (var manifest in name.Split(Path.PathSeparator))
                            {
                                if (manifest.EndsWith(".json", StringComparison.Ordinal) && File.Exists(manifest))
                                    dirs.Add(Path.GetDirectoryName(Path.GetFullPath(manifest)));
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning(
                        $"[MetaXROperator] Could not read the OpenXR API layers registered in the {hive} registry hive: " +
                        $"{e.Message}\nLayers registered there are not found during this Play session.");
                }
            }

            return dirs;
        }
#else
        // Without XR_API_LAYER_PATH, the loader searches these directories in this order
        // (ReadDataFilesInSearchPaths in the OpenXR loader's manifest_file.cpp).
        private static List<string> GetLoaderExplicitLayerDirs()
        {
            var baseDirs = new List<string>();
            baseDirs.AddRange(GetSearchPath("XDG_CONFIG_DIRS", "/etc/xdg"));
#if UNITY_EDITOR_LINUX
            // SYSCONFDIR of a loader built with CMake's default install prefix, which then also searches /etc.
            baseDirs.Add("/usr/local/etc");
#endif
            baseDirs.Add("/etc");
            baseDirs.AddRange(GetSearchPath("XDG_DATA_DIRS", "/usr/local/share:/usr/share"));
            var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var home = Environment.GetEnvironmentVariable("HOME");
            if (!string.IsNullOrEmpty(dataHome))
                baseDirs.AddRange(dataHome.Split(Path.PathSeparator));
            else if (!string.IsNullOrEmpty(home))
                baseDirs.Add(Path.Combine(home, ".local/share"));

            var dirs = new List<string>();
            foreach (var baseDir in baseDirs)
            {
                if (!string.IsNullOrEmpty(baseDir))
                    dirs.Add(Path.Combine(baseDir, "openxr/1/api_layers/explicit.d"));
            }

            return dirs;
        }

        private static string[] GetSearchPath(string variable, string fallback)
        {
            var value = Environment.GetEnvironmentVariable(variable);
            return (string.IsNullOrEmpty(value) ? fallback : value).Split(Path.PathSeparator);
        }
#endif

        private static void Restore(string variable, string savedKey)
        {
            var saved = SessionState.GetString(savedKey, "");
            Environment.SetEnvironmentVariable(variable, string.IsNullOrEmpty(saved) ? null : saved);
            SessionState.EraseString(savedKey);
        }

        private static string GetPlatformLayerDir() => MetaXROperatorPaths.GetPlatformLayerDir();
    }
}

#endif // !UNITY_OPENXR_PLUGIN_1_17_0_OR_NEWER || UNITY_EDITOR_OSX
