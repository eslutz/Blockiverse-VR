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
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Meta.XR.Editor.ToolingSupport
{
    /// <summary>Install state of the metavr CLI relative to a required minimum version.</summary>
    internal enum MetaVrCliState
    {
        NotInstalled,
        Outdated, // installed, but below the required minimum version
        Ready,    // installed and at/above the minimum (or no minimum required)
    }

    // MetaVR CLI detection shared by every editor tool that points developers at the CLI: whether the
    // `metavr` binary is installed and meets a minimum version, resolved without relying on the shell
    // PATH (the Unity editor GUI on macOS does not inherit it).
    internal static class MetaVrCli
    {
        private const string StateOverrideKey = "MetaXR.MetaVrCli.StateOverride"; // -1 unset, else MetaVrCliState value

        /// <summary>
        /// null = use real detection; else every caller sees this forced state (internal debug menus).
        /// </summary>
        internal static MetaVrCliState? StateOverride
        {
            get
            {
                var v = SessionState.GetInt(StateOverrideKey, -1);
                return v < 0 ? (MetaVrCliState?)null : (MetaVrCliState)v;
            }
            set
            {
                SessionState.SetInt(StateOverrideKey, value.HasValue ? (int)value.Value : -1);
                ResetVersionProbe();
            }
        }

        /// <summary>
        /// The metavr CLI's install state relative to <paramref name="minVersion"/> (blank/unparseable =
        /// any install counts as Ready). The CLI installs under <c>&lt;home&gt;/.metavr</c> (home = $HOME /
        /// %USERPROFILE%, overridable by METAVR_HOME/HZDB_HOME); we detect the <c>metavr</c> binary there
        /// rather than scanning PATH, because the Unity editor (a GUI app on macOS) does not inherit the
        /// shell PATH the CLI's bin sits on. Blocks on a <c>metavr --version</c> probe (up to ~4s) the
        /// first time a minimum is checked; UI that renders before the probe is cached should use
        /// <see cref="GetStateAsync"/>.
        /// </summary>
        internal static MetaVrCliState GetState(string minVersion)
        {
            if (StateOverride.HasValue)
            {
                return StateOverride.Value;
            }

            var binary = FindBinary();
            if (binary == null)
            {
                return MetaVrCliState.NotInstalled;
            }

            var min = ParseVersion(minVersion);
            return min == null ? MetaVrCliState.Ready : StateFor(InstalledVersion(binary), min);
        }

        /// <summary>
        /// <see cref="GetState"/> without blocking the caller on the version probe: the binary lookup runs
        /// on the calling (main) thread and the probe on a background thread. Completes synchronously when
        /// no probe is needed (override, not installed, no minimum, or an already-probed version).
        /// </summary>
        internal static async Task<MetaVrCliState> GetStateAsync(string minVersion)
        {
            if (StateOverride.HasValue)
            {
                return StateOverride.Value;
            }

            var binary = FindBinary();
            if (binary == null)
            {
                return MetaVrCliState.NotInstalled;
            }

            var min = ParseVersion(minVersion);
            if (min == null)
            {
                return MetaVrCliState.Ready;
            }

            var installed = TryGetProbedVersion(out var probed)
                ? probed
                : await Task.Run(() => InstalledVersion(binary));
            return StateFor(installed, min);
        }

        // Only flag "outdated" when the installed version is known; an unknown version (e.g. `--version`
        // unavailable) counts as Ready so a probe failure never nags the user to upgrade.
        private static MetaVrCliState StateFor(Version installed, Version min) =>
            installed != null && installed < min ? MetaVrCliState.Outdated : MetaVrCliState.Ready;

        // Resolves the MetaVR CLI install root (<home>/.metavr), mirroring the CLI's own resolution:
        // METAVR_HOME / HZDB_HOME env, else the user home. Robust to Unity's Mono occasionally returning
        // an empty SpecialFolder.UserProfile by also trying the HOME / USERPROFILE env vars.
        internal static string HomeDirectory()
        {
            // An env var SET to empty ("") comes back as "" (not null), so ?? wouldn't fall through;
            // treat blank the same as unset at each step so an empty METAVR_HOME still tries HZDB_HOME,
            // etc. Order: METAVR_HOME -> HZDB_HOME -> user profile -> HOME -> USERPROFILE.
            var home = Environment.GetEnvironmentVariable("METAVR_HOME");
            if (string.IsNullOrWhiteSpace(home))
            {
                home = Environment.GetEnvironmentVariable("HZDB_HOME");
            }
            if (string.IsNullOrWhiteSpace(home))
            {
                home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            if (string.IsNullOrWhiteSpace(home))
            {
                home = Environment.GetEnvironmentVariable("HOME");
            }
            if (string.IsNullOrWhiteSpace(home))
            {
                home = Environment.GetEnvironmentVariable("USERPROFILE");
            }
            return string.IsNullOrWhiteSpace(home) ? null : Path.Combine(home, ".metavr");
        }

        // Fixed install locations checked directly, because the Unity editor GUI on macOS does not
        // inherit the shell PATH; these cover Homebrew (Apple Silicon / Intel) and manual installs.
        private static readonly string[] KnownUnixBinDirs =
        {
            "/opt/homebrew/bin",   // Homebrew (Apple Silicon)
            "/usr/local/bin",      // Homebrew (Intel) / manual
        };

        // Returns the metavr binary path if found, else null. Checks, in order: the .metavr install root
        // (curl bin/ + npm cache), the known fixed bin dirs, then PATH.
        internal static string FindBinary()
        {
            try
            {
                var exe = Application.platform == RuntimePlatform.WindowsEditor ? "metavr.exe" : "metavr";

                var metavrDir = HomeDirectory();
                if (metavrDir != null && Directory.Exists(metavrDir))
                {
                    var binPath = Path.Combine(metavrDir, "bin", exe);
                    if (File.Exists(binPath))
                    {
                        return binPath;
                    }

                    var npmBinaries = Path.Combine(metavrDir, "npm", "binaries");
                    if (Directory.Exists(npmBinaries))
                    {
                        var hit = Directory.EnumerateFiles(npmBinaries, exe, SearchOption.AllDirectories).FirstOrDefault();
                        if (hit != null)
                        {
                            return hit;
                        }
                    }
                }

                if (Application.platform != RuntimePlatform.WindowsEditor)
                {
                    foreach (var dir in KnownUnixBinDirs)
                    {
                        var candidate = Path.Combine(dir, exe);
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                }

                var pathVar = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(pathVar))
                {
                    foreach (var dir in pathVar.Split(Path.PathSeparator))
                    {
                        if (string.IsNullOrEmpty(dir))
                        {
                            continue;
                        }

                        var candidate = Path.Combine(dir, exe);
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                }

                return null;
            }
            catch
            {
                // Any probe failure (an unreadable dir during npm-cache enumeration, an invalid PATH
                // entry, etc.) degrades to "not found" rather than aborting detection.
                return null;
            }
        }

        // Guards the probe fields so concurrent callers can't double-probe (spawning duplicate
        // `metavr --version` processes) or read a half-updated value.
        private static readonly object _cliProbeLock = new();
        private static bool _cliVersionProbed;
        private static Version _cliVersion;
        // Bumped by every reset; a probe that started before a reset captures the epoch and refuses to
        // publish its now-stale result, so a reset landing mid-probe isn't overwritten by the pre-reset value.
        private static int _cliProbeEpoch;

        // Cached for the session — a re-probe would re-exec the CLI. Reset when the debug override
        // changes, an install finishes, or a caller force-refreshes (see ResetVersionProbe).
        private static Version InstalledVersion(string binaryPath)
        {
            // Fast path: return the cached probe result. The check stays inside the lock so we never
            // read a torn (half-published) value.
            int epoch;
            lock (_cliProbeLock)
            {
                if (_cliVersionProbed)
                {
                    return _cliVersion;
                }

                epoch = _cliProbeEpoch;
            }

            // Probe OUTSIDE the lock so the up-to-~4s DetectVersion never stalls a concurrent caller
            // (e.g. ResetVersionProbe from the debug menu). Tradeoff: two racing first-callers could
            // each probe once — a rare, harmless extra `metavr --version` in editor-only code — but the
            // lock is no longer held for the probe's duration.
            var version = DetectVersion(binaryPath);

            // Publish, but honor another thread's result if it won the race and published first, and
            // discard ours if a reset bumped the epoch mid-probe (so the reset isn't silently overwritten
            // — the next caller re-probes for the post-reset state instead).
            lock (_cliProbeLock)
            {
                if (!_cliVersionProbed && epoch == _cliProbeEpoch)
                {
                    _cliVersion = version;
                    _cliVersionProbed = true;
                }
                return _cliVersion;
            }
        }

        private static bool TryGetProbedVersion(out Version version)
        {
            lock (_cliProbeLock)
            {
                version = _cliVersion;
                return _cliVersionProbed;
            }
        }

        internal static void ResetVersionProbe()
        {
            lock (_cliProbeLock)
            {
                _cliVersionProbed = false;
                _cliVersion = null;
                _cliProbeEpoch++;
            }
        }

        // Runs `{binary} --version` and parses the reported version. Returns null on any failure, so the
        // caller treats the CLI as an unknown-but-present version (i.e. not "outdated").
        private static Version DetectVersion(string binaryPath)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(binaryPath, "--version")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using var proc = System.Diagnostics.Process.Start(psi);
                if (proc == null)
                {
                    return null;
                }

                // Drain the pipes asynchronously so a large/slow writer can't deadlock us (a synchronous
                // ReadToEnd would block before WaitForExit could time out), and kill the process if it
                // overruns the 3s budget so we never leave an orphan.
                var stdout = proc.StandardOutput.ReadToEndAsync();
                var stderr = proc.StandardError.ReadToEndAsync();
                if (!proc.WaitForExit(3000))
                {
                    try { proc.Kill(); proc.WaitForExit(1000); } catch { /* best-effort cleanup */ }
                    // Observe (without blocking) the still-pending reads: killing the process closes the
                    // pipes, which can fault these tasks; left unobserved they'd surface later as a
                    // TaskScheduler.UnobservedTaskException. Don't Wait/Result them — that would block.
                    stdout.ContinueWith(t => { _ = t.Exception; }, System.Threading.Tasks.TaskScheduler.Default);
                    stderr.ContinueWith(t => { _ = t.Exception; }, System.Threading.Tasks.TaskScheduler.Default);
                    return null;
                }

                // GetAwaiter().GetResult() unwraps a faulted read (rather than wrapping it in an
                // AggregateException as .Result would); either way the outer catch degrades to null.
                return ParseVersion($"{stdout.GetAwaiter().GetResult()}\n{stderr.GetAwaiter().GetResult()}");
            }
            catch
            {
                return null;
            }
        }

        // Extracts the first "major.minor[.patch]" from arbitrary text (e.g. "metavr 1.5.0", "v1.5").
        internal static Version ParseVersion(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            var match = System.Text.RegularExpressions.Regex.Match(text, @"(\d+)\.(\d+)(?:\.(\d+))?");
            if (!match.Success)
            {
                return null;
            }

            // TryParse (not Parse) so an out-of-Int32-range component fails closed to null like other
            // unparseable input, rather than throwing out of GetState.
            if (!int.TryParse(match.Groups[1].Value, out var major)
                || !int.TryParse(match.Groups[2].Value, out var minor))
            {
                return null;
            }

            var patch = match.Groups[3].Success && int.TryParse(match.Groups[3].Value, out var p) ? p : 0;
            return new Version(major, minor, patch);
        }
    }
}
