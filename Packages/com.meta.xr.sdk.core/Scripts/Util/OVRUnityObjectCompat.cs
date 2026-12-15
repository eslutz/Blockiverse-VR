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
using System.Reflection;
using UnityEngine;
#if UNITY_6000_4_OR_NEWER
using UnityEngine.Assemblies;
#endif
using Object = UnityEngine.Object;

// NOTE: Folder is Assets/Oculus/VR/Scripts/Util but namespace is Meta.XR.Compat,
// not following folder convention. We intentionally avoid `Meta.XR.Utils` or
// `Meta.XR.Utils.Compat` because any namespace `Meta.XR.Utils.*` creates the parent
// `Meta.XR.Utils`, and unqualified `Utils.X` inside `namespace Meta.XR.*` (e.g.
// Meta.XR.BuildingBlocks, Meta.XR.Simulator) binds to that namespace via parent-namespace
// lookup before using directives, causing CS0234 collisions (BlockPublicTag,
// XRSimUtils, GetBlockData, etc). Using Meta.XR.Compat avoids that and keeps bare
// `Utils` class references working without alias hacks.
namespace Meta.XR.Compat
{
    /// <summary>
    /// Compatibility wrappers for Unity Object find APIs deprecated in 6000.6
    /// and the Assemblies API introduced in 6000.4.
    /// Centralizes version branching so call sites don't need #pragma warnings.
    /// </summary>
    /// <remarks>
    /// Unity 6000+: FindObjectsByType SortMode overloads removed / marked obsolete.
    /// The SortMode-free FindObjectsByType overloads are available from 6000.3 and enforced as
    /// errors from 6000.4 (warnaserror). Use UNITY_6000_4_OR_NEWER for FindObjectsByType so
    /// the compat is clean across the full 6000.0-6000.6 test span.
    /// Minimum supported version is now Unity 6000, so FindFirstObjectByType compat is no longer
    /// needed - call sites use FindAnyObjectByType directly.
    /// https://docs.unity3d.com/6000.5/Documentation/ScriptReference/Assemblies.CurrentAssemblies.GetLoadedAssemblies.html
    /// </remarks>
    internal static class OVRUnityObjectCompat
    {
        public static T[] FindObjectsByType<T>() where T : Object
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindObjectsByType<T>();
#else
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#endif
        }

        public static T[] FindObjectsByType<T>(FindObjectsInactive inactive) where T : Object
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindObjectsByType<T>(inactive);
#else
            return Object.FindObjectsByType<T>(inactive, FindObjectsSortMode.None);
#endif
        }

        public static Object[] FindObjectsByType(Type type, FindObjectsInactive inactive)
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindObjectsByType(type, inactive);
#else
            return Object.FindObjectsByType(type, inactive, FindObjectsSortMode.None);
#endif
        }

        public static Object[] FindObjectsByType(Type type)
        {
#if UNITY_6000_4_OR_NEWER
            return Object.FindObjectsByType(type);
#else
            return Object.FindObjectsByType(type, FindObjectsSortMode.None);
#endif
        }

        /// <summary>
        /// Returns the set of currently loaded assemblies, switching to the
        /// Unity 6000.4+ API where available to avoid the UAC0005 analyzer warning
        /// on <c>AppDomain.CurrentDomain.GetAssemblies()</c>.
        /// </summary>
        public static System.Collections.Generic.IReadOnlyList<Assembly> GetLoadedAssemblies()
        {
#if UNITY_6000_4_OR_NEWER
            return UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            return AppDomain.CurrentDomain.GetAssemblies();
#endif
        }

        /// <summary>
        /// Loads an assembly by display name. Throws on failure to preserve
        /// <see cref="Assembly.Load(string)"/> throw-on-missing semantics.
        /// This is specifically for unloaded assemblies, and therefore should not be used at runtime.
        /// </summary>
        /// <remarks>
        /// Already-loaded assemblies are returned on every branch (including runtime 6000.5+).
        /// Callers catching only <see cref="System.IO.FileNotFoundException"/> will miss the
        /// <see cref="System.NotSupportedException"/> thrown for unloaded assemblies on
        /// runtime 6000.5+ builds — catch <see cref="System.Exception"/> if both must be handled.
        /// </remarks>
        /// <exception cref="System.ArgumentNullException">
        /// Thrown when <paramref name="assemblyName"/> is null.
        /// </exception>
        /// <exception cref="System.ArgumentException">
        /// Thrown when <paramref name="assemblyName"/> is empty or whitespace.
        /// </exception>
        /// <exception cref="System.IO.FileNotFoundException">
        /// Thrown on Unity 6000.5+ Editor when the assembly cannot be resolved.
        /// </exception>
        /// <exception cref="System.NotSupportedException">
        /// Thrown on Unity 6000.5+ non-editor builds when the assembly is not already loaded.
        /// </exception>
        public static Assembly Load(string assemblyName)
        {
            if (assemblyName == null)
                throw new System.ArgumentNullException(nameof(assemblyName));
            var shortName = assemblyName.Split(',')[0].Trim();
            if (string.IsNullOrEmpty(shortName))
                throw new System.ArgumentException("Assembly display name must not be empty.", nameof(assemblyName));
            // fast path: already loaded on every branch (covers Registry fallback without
            // disk I/O, and preserves Assembly.Load success for loaded assemblies at runtime)
            foreach (var a in GetLoadedAssemblies())
            {
                if (a.GetName().Name == shortName) return a;
            }
#if UNITY_EDITOR && UNITY_6000_5_OR_NEWER
            // editor path resolve — no UAC0020, uses CompilationPipeline
            foreach (var asm in UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Player))
            {
                if (asm.name == shortName && !string.IsNullOrEmpty(asm.outputPath))
                {
                    return UnityEngine.Assemblies.CurrentAssemblies.LoadFromPath(System.IO.Path.GetFullPath(asm.outputPath));
                }
            }
            foreach (var asm in UnityEditor.Compilation.CompilationPipeline.GetAssemblies(UnityEditor.Compilation.AssembliesType.Editor))
            {
                if (asm.name == shortName && !string.IsNullOrEmpty(asm.outputPath))
                {
                    return UnityEngine.Assemblies.CurrentAssemblies.LoadFromPath(System.IO.Path.GetFullPath(asm.outputPath));
                }
            }
            // precompiled / PackageCache fallback via GetPrecompiledAssemblyName etc. as needed
            throw new System.IO.FileNotFoundException($"Could not resolve assembly '{shortName}'.");
#elif !UNITY_6000_5_OR_NEWER
            return Assembly.Load(assemblyName); // fallback pre-6000.5
#else
            throw new System.NotSupportedException(
                $"OVRUnityObjectCompat.Load(string) cannot load unloaded assembly '{shortName}' at runtime: resolution requires the Editor CompilationPipeline. Only already-loaded assemblies (returned above) are supported on this branch.");
#endif
        }

        /// <summary>
        /// Loads an assembly from raw bytes. Uses Unity 6000.5+ API
        /// <c>CurrentAssemblies.LoadFromBytes</c> where available to avoid the
        /// UAC0020 analyzer, otherwise falls back to <c>Assembly.Load(byte[])</c>
        /// with suppression (required to avoid file-locking during Editor builds).
        /// </summary>
        /// <remarks>
        /// https://docs.unity3d.com/6000.5/Documentation/ScriptReference/Assemblies.CurrentAssemblies.LoadFromBytes.html
        /// </remarks>
        public static Assembly Load(byte[] rawAssembly)
        {
#if UNITY_6000_5_OR_NEWER
            return UnityEngine.Assemblies.CurrentAssemblies.LoadFromBytes(rawAssembly);
#else
            return Assembly.Load(rawAssembly);
#endif
        }

        /// <summary>
        /// Returns the file path of a loaded assembly, switching to Unity 6000.6+ API
        /// where Assembly.Location returns empty string (UAC0007). Centralizes
        /// version branching and analyzer suppression.
        /// Unity 6000.6+ provides `Assembly.GetLoadedAssemblyPath()` as an extension
        /// (UAC0007 analyzer). Pre-6000.6 falls back to `Location` with suppression.
        /// </summary>
        /// <remarks>
        /// https://docs.unity3d.com/6000.6/Documentation/ScriptReference/Assemblies.AssemblyExtensions.GetLoadedAssemblyPath.html
        /// </remarks>
        public static string GetLoadedAssemblyPath(Assembly assembly)
        {
#if UNITY_6000_6_OR_NEWER
            return assembly.GetLoadedAssemblyPath();
#else
            return assembly.Location;
#endif
        }
    }
}
