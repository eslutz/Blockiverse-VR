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
using Meta.XR.Simulator.Editor;
using UnityEngine;

namespace Meta.XR.Guides.Editor.Welcome
{
    internal static class ExternalToolDetection
    {
        // macOS installers name the .app after the product's display name, so a rebrand silently
        // moves the bundle. Each tool lists every name it has shipped under, current name first.
        internal static readonly string[] RenderDocMacBundles =
        {
            "RenderDoc Meta Fork.app",
            "RenderDoc.app",
        };

        internal static readonly string[] HapticsStudioMacBundles =
        {
            "Haptics Studio.app",
            "Meta Haptics Studio.app",
        };

        internal static readonly string[] OdhMacBundles =
        {
            "Meta Quest Developer Hub.app",
        };

        public static bool IsXRSimInstalled()
        {
            return XRSimInstallationDetector.IsXRSim2Installed();
        }

        public static bool IsODHInstalled()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                if (Directory.Exists(Path.Combine(programFiles, "Meta Quest Developer Hub")))
                    return true;
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (Directory.Exists(Path.Combine(localAppData, "Programs", "oculus-developer-hub")))
                    return true;
                return false;
            }
            if (Application.platform == RuntimePlatform.OSXEditor)
            {
                return ResolveOdhMacApp() != null;
            }
            return false;
        }

        public static bool IsOculusLinkInstalled()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                return Directory.Exists(Path.Combine(programFiles, "Oculus"));
            }
            return false;
        }

        public static bool IsRenderDocInstalled()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                return ResolveRenderDocWindowsExe() != null;
            }
            if (Application.platform == RuntimePlatform.OSXEditor)
            {
                return ResolveRenderDocMacApp() != null;
            }
            return false;
        }

        public static bool IsHapticsStudioInstalled()
        {
            if (Application.platform == RuntimePlatform.WindowsEditor)
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (Directory.Exists(Path.Combine(localAppData, "Programs", "meta-haptics-studio")))
                    return true;
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                if (Directory.Exists(Path.Combine(appData, "odh", "packages", "tools", "meta-haptics-studio-win")))
                    return true;
                return false;
            }
            if (Application.platform == RuntimePlatform.OSXEditor)
            {
                return ResolveHapticsStudioMacApp() != null;
            }
            return false;
        }

        public static string ResolveOdhMacApp() => FindMacAppBundle(OdhMacBundles);

        public static string ResolveRenderDocMacApp() => FindMacAppBundle(RenderDocMacBundles);

        // Checks the exe rather than the install folder: uninstalling RenderDoc can leave the folder behind.
        public static string ResolveRenderDocWindowsExe()
        {
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var metaForkExe = Path.Combine(programFiles, "RenderDocForMetaQuest", "qrenderdoc.exe");
            if (File.Exists(metaForkExe))
            {
                return metaForkExe;
            }
            var standardExe = Path.Combine(programFiles, "RenderDoc", "qrenderdoc.exe");
            return File.Exists(standardExe) ? standardExe : null;
        }

        public static string ResolveHapticsStudioMacApp() =>
            FindMacAppBundle(HapticsStudioMacBundles, MacOdhToolDirectory("meta-haptics-studio-macos"));

        // Callers pass the path from the matching Resolve* call rather than a literal name, so the
        // launch and the "Installed" badge can never disagree about which bundle a tool lives in.
        public static void TryOpenApp(string windowsExePath, string macAppPath, string fallbackUrl)
        {
            if (Application.platform == RuntimePlatform.WindowsEditor && File.Exists(windowsExePath))
            {
                System.Diagnostics.Process.Start(windowsExePath);
                return;
            }
            if (Application.platform == RuntimePlatform.OSXEditor && !string.IsNullOrEmpty(macAppPath))
            {
                System.Diagnostics.Process.Start("open", $"-a \"{macAppPath}\"");
                return;
            }
            Application.OpenURL(fallbackUrl);
        }

        // Mirrors the %AppData%\odh\packages\tools\... probes on Windows: tools installed through
        // Meta Quest Developer Hub land under its user-data directory, not in /Applications.
        private static string MacOdhToolDirectory(string packageName) =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                "Library", "Application Support", "odh", "packages", "tools", packageName);

        private static string FindMacAppBundle(string[] bundleNames, params string[] extraRoots)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var roots = new List<string> { "/Applications", Path.Combine(home, "Applications") };
            roots.AddRange(extraRoots);
            return FindAppBundle(roots, bundleNames);
        }

        // Split out from FindMacAppBundle so tests can search a temporary directory instead of the
        // machine's real /Applications. Ordered by name so the current product name wins over a
        // leftover bundle installed under an older name.
        internal static string FindAppBundle(IEnumerable<string> searchRoots, IReadOnlyList<string> bundleNames)
        {
            var roots = new List<string>(searchRoots);
            foreach (var bundleName in bundleNames)
            {
                foreach (var root in roots)
                {
                    if (string.IsNullOrEmpty(root))
                    {
                        continue;
                    }
                    var candidate = Path.Combine(root, bundleName);
                    if (Directory.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
            return null;
        }

        public static string PlatformDownloadUrl(string macUrl, string windowsUrl)
        {
            return SystemInfo.operatingSystemFamily == OperatingSystemFamily.MacOSX
                ? macUrl
                : windowsUrl;
        }
    }
}
