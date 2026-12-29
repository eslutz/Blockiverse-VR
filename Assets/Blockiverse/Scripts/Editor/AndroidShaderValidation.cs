using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;

namespace Blockiverse.Editor
{
    /// <summary>
    /// The editor can return Succeeded for a player with a failed Vulkan variant.
    /// All three Quest entry points, including CI and Alpha, use the same checks.
    /// </summary>
    public static class AndroidShaderValidation
    {
        public static bool IsShaderError(string message) =>
            message != null &&
            (message.IndexOf("Shader error in ", StringComparison.OrdinalIgnoreCase) >= 0 ||
             message.IndexOf("Compute shader error in ", StringComparison.OrdinalIgnoreCase) >= 0 ||
             message.IndexOf("Shader compilation failed", StringComparison.OrdinalIgnoreCase) >= 0);

        // These keywords must coexist on a single variant. Checking their union would
        // also pass if only the non-stereo or CPU-skinned version survived stripping.
        public static bool IsQuestAvatarVariant(ISet<string> keywords, string materialMode) =>
            keywords.Contains("STYLE_2_LIGHT") &&
            keywords.Contains("EXTERNAL_BUFFERS_ENABLED") &&
            keywords.Contains("STEREO_MULTIVIEW_ON") &&
            keywords.Contains(materialMode) &&
            !keywords.Contains("DEBUG_MODE_ON");

        internal static BuildReport BuildPlayer(BuildPlayerOptions options)
        {
            int errors = 0;
            void Record(string message, string stack, LogType type)
            {
                if (IsShaderError(message))
                    Interlocked.Increment(ref errors);
            }

            options.options |= BuildOptions.StrictMode;
            Application.logMessageReceivedThreaded += Record;
            BuildReport report;
            try
            {
                report = BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                Application.logMessageReceivedThreaded -= Record;
            }

            if (report.summary.result != BuildResult.Succeeded)
                return report;
            if (errors != 0 || report.steps.Any(step => step.messages.Any(m => IsShaderError(m.content))))
                throw new BuildFailedException("Quest shader compilation failed. Inspect the first shader error in the Unity log.");

            var packed = new HashSet<string>(report.packedAssets.SelectMany(p => p.contents)
                .Where(entry => entry.type == typeof(Shader) && entry.packedSize > 0)
                .Select(entry => entry.sourceAssetPath), StringComparer.Ordinal);
            VerifyAvatarShader(packed, BlockiverseAvatarShaderImporter.StylePath, BlockiverseAvatarShaderImporter.StyleName);
            VerifyAvatarShader(packed, BlockiverseAvatarShaderImporter.OutlinePath, BlockiverseAvatarShaderImporter.OutlineName);
            VerifyAvatarShader(packed, "Assets/Blockiverse/Art/Resources/TrackedLit.shader", "Blockiverse/Tracked Lit");
            return report;
        }

        static void VerifyAvatarShader(HashSet<string> packed, string path, string name)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null || shader.name != name || !packed.Contains(path))
                throw new BuildFailedException($"Quest build did not pack {name} from {path}.");
            foreach (var message in ShaderUtil.GetShaderMessages(shader, ShaderCompilerPlatform.Vulkan))
                if (message.severity == ShaderCompilerMessageSeverity.Error)
                    throw new BuildFailedException($"{name} Vulkan shader error in {message.file} at line {message.line}.");
            Debug.Log($"Verified packed avatar shader {name} from {path}.");
        }
    }

    // Inspect the actual variants that survive URP stripping, without changing the list.
    internal sealed class AvatarShaderVariants : IPreprocessShaders
    {
        public int callbackOrder => int.MaxValue;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> variants)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                return;
            if (shader.name == "Blockiverse/Tracked Lit" && snippet.passName == "ForwardLit" &&
                snippet.shaderType == ShaderType.Vertex)
            {
                // Vulkan combines stages. The fallback hand enables emission at
                // runtime, so packing the shader alone doesn't prove the palm
                // and non-emissive body can both receive local shadows in XR.
                bool palm = false, body = false;
                foreach (var variant in variants)
                {
                    if (variant.shaderCompilerPlatform != ShaderCompilerPlatform.Vulkan)
                        continue;
                    bool stereo = false, emission = false, shadows = false;
                    foreach (var keyword in variant.shaderKeywordSet.GetShaderKeywords())
                    {
                        stereo |= keyword.name == "STEREO_MULTIVIEW_ON";
                        emission |= keyword.name == "_EMISSION";
                        shadows |= keyword.name == "_ADDITIONAL_LIGHT_SHADOWS";
                    }
                    if (!stereo || !shadows) continue;
                    if (emission) palm = true;
                    else body = true;
                }
                if (!palm || !body)
                    throw new BuildFailedException($"Missing tracked Lit Vulkan multiview shadow variants (palm={palm}, body={body}).");
                Debug.Log("Verified tracked Lit Vulkan multiview shadow variants with and without palm emission.");
                return;
            }
            if (variants.Count == 0)
                return;
            if (shader.name == "Avatar/Style2Meta" || shader.name == "Avatar/Outline")
                throw new BuildFailedException($"Unexpected unadapted Meta shader {shader.name}. Check the avatar manager.");
            if ((shader.name != BlockiverseAvatarShaderImporter.StyleName &&
                 shader.name != BlockiverseAvatarShaderImporter.OutlineName) || snippet.passName == "MotionVectors")
                return;

            int vulkan = 0;
            bool texture = false, vertex = false;
            var keywords = new SortedSet<string>(StringComparer.Ordinal);
            var active = new HashSet<string>(StringComparer.Ordinal);
            foreach (var variant in variants)
            {
                if (variant.shaderCompilerPlatform != ShaderCompilerPlatform.Vulkan)
                    continue;
                vulkan++;
                active.Clear();
                foreach (var keyword in variant.shaderKeywordSet.GetShaderKeywords())
                    active.Add(keyword.name);
                keywords.UnionWith(active);
                texture |= AndroidShaderValidation.IsQuestAvatarVariant(active, "MATERIAL_MODE_TEXTURE");
                vertex |= AndroidShaderValidation.IsQuestAvatarVariant(active, "MATERIAL_MODE_VERTEX");
            }

            // Outline's mask and XR motion passes have no lighting keywords.
            if (vulkan == 0 || snippet.shaderType != ShaderType.Vertex ||
                snippet.passName == "XRMotionVectors" ||
                (shader.name == BlockiverseAvatarShaderImporter.OutlineName &&
                 !keywords.Any(name => name.StartsWith("STYLE_", StringComparison.Ordinal))))
                return;
            if (!texture || !vertex)
                throw new BuildFailedException($"Missing stereo GPU-skinned Style 2 Light variants for {shader.name} " +
                    $"(texture={texture}, vertex={vertex}, Vulkan={vulkan}).");
            Debug.Log($"Quest shader {shader.name} validated {vulkan} Vulkan variants including both stereo GPU material modes.");
        }
    }
}
