using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Oculus.Avatar2;
using UnityEditor;
using UnityEditor.AssetImporters;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;
using UnityEngine;

namespace Blockiverse.Editor
{
    // URP 17.7 Lighting includes DistanceFog before VertexPositionInputs is defined.
    // Import a narrow adaptation of the pinned SDK without modifying PackageCache
    // or maintaining a second copy of Meta's shader, keywords or configuration.
    [ScriptedImporter(2, "bvavatar")]
    public sealed class BlockiverseAvatarShaderImporter : ScriptedImporter
    {
        const string Package = "Packages/com.meta.xr.sdk.avatars/";
        const string Shaders = "Scripts/Common/Shaders/";
        const string Recommended = Shaders + "Recommended/";
        const string Lighting = "#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl\"";
        const string Core = "#include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"";
        internal const string StylePath = "Assets/Blockiverse/Shaders/AvatarStyle2.bvavatar";
        internal const string OutlinePath = "Assets/Blockiverse/Shaders/AvatarOutline.bvavatar";
        internal const string StyleName = "Blockiverse/Avatar/Style2Meta";
        internal const string OutlineName = "Blockiverse/Avatar/Outline";

        public override void OnImportAsset(AssetImportContext context)
        {
            string variant = File.ReadAllText(context.assetPath).Trim();
            bool outline = variant == "Outline";
            if (!outline && variant != "Style2")
                throw new InvalidDataException($"Unexpected avatar shader variant in {context.assetPath}.");

            string sourcePath = Recommended + (outline ? "Cel-Avatar-Meta.shader" : "Style-2-Avatar-Meta.shader");
            context.DependsOnSourceAsset(Package + sourcePath);
            PackageInfo sdk = PackageInfo.FindForAssetPath(Package + sourcePath);
            if (sdk == null || sdk.version != "40.0.1")
                throw new InvalidOperationException("Review the avatar shader adaptation against the installed SDK.");

            string source = File.ReadAllText(Path.Combine(sdk.resolvedPath, sourcePath)).Replace("\r\n", "\n");
            string adapted = Adapt(source, outline);
            Shader shader = ShaderUtil.CreateShaderAsset(context, adapted, false);
            if (shader == null || shader.name != (outline ? OutlineName : StyleName))
                throw new InvalidDataException($"Could not import {sourcePath}.");
            context.AddObjectToAsset("shader", shader);
            context.SetMainObject(shader);

            if (outline)
                AddConfiguration(context, shader, "MetaShaderCelConfiguration");
            else
            {
                AddConfiguration(context, shader, "MetaStyle2ShaderConfiguration");
                AddConfiguration(context, shader, "MetaStyle2ShaderConfigurationVertex");
            }
        }

        static string Adapt(string source, bool outline)
        {
            string expected = outline
                ? "1536eb7a21305e37c00c1883c94fb6c4840ac382d81f4409f239709378e31630"
                : "f24b6f173b1964c2c5084086d8c87ed3221510b58c624d44d9472c64f6d38d9b";
            using var sha = SHA256.Create();
            string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(source))).Replace("-", "");
            if (!string.Equals(expected, hash, StringComparison.OrdinalIgnoreCase) ||
                source.Split(new[] { Lighting }, StringSplitOptions.None).Length - 1 != (outline ? 4 : 2))
                throw new InvalidDataException("Meta avatar shader changed. Review the source hash and URP passes.");

            // Voxel emitters are not Unity lights. Use the SDK's app lighting hook
            // to receive local diffuse light while retaining its skinning and passes.
            if (!outline)
            {
                const string callbacks = "#include \"app_specific/app_functions.hlsl\"";
                source = source.Replace("u_Exposure(\"Material Exposure\"",
                    "[HideInInspector] _BvGripRadiance(\"Local grip light\", Color) = (0,0,0,0)\n        u_Exposure(\"Material Exposure\"")
                    .Replace(callbacks,
                        "#define AppSpecificFragmentComponentManipulation OriginalAvatarLighting\n" +
                        callbacks + "\n#undef AppSpecificFragmentComponentManipulation\n" +
                        "uniform half4 _BvGripRadiance;\n" +
                        "void AppSpecificFragmentComponentManipulation(avatar_FragmentInput i, inout float3 ps, " +
                        "inout float3 pd, inout float3 a, inout float3 d) { " +
                        "OriginalAvatarLighting(i, ps, pd, a, d); d += _BvGripRadiance.rgb * i.material.base_color; }\n");
            }
            // Resolve includes relative to the source in the package, not this importer.
            source = source.Replace("Shader \"Avatar/", "Shader \"Blockiverse/Avatar/")
                .Replace(Lighting, Core + "\n" + Lighting);
            return Regex.Replace(source, @"(#include(?:_with_pragmas)?\s+"")(?!Packages/)([^""]+)""", match =>
            {
                string path = match.Groups[2].Value;
                string relative = path.StartsWith("../../../", StringComparison.Ordinal)
                    ? "Scripts/" + path.Substring(9)
                    : Recommended + path;
                return match.Groups[1].Value + Package + relative + "\"";
            });
        }

        static void AddConfiguration(AssetImportContext context, Shader shader, string name)
        {
            string path = Package + Shaders + "Configurations/Recommended/" + name + ".asset";
            context.DependsOnArtifact(path);
            var template = AssetDatabase.LoadAssetAtPath<OvrAvatarShaderConfiguration>(path);
            if (template == null || template.Material != null || template.Shader == null ||
                "Blockiverse/" + template.Shader.name != shader.name)
                throw new InvalidDataException($"Unexpected avatar shader configuration in {path}.");

            var configuration = Instantiate(template);
            configuration.name = name;
            configuration.Shader = shader;
            context.AddObjectToAsset(name, configuration);
        }

        internal static OvrAvatarShaderConfiguration Load(string path, string name)
        {
            var config = AssetDatabase.LoadAllAssetsAtPath(path).OfType<OvrAvatarShaderConfiguration>()
                .SingleOrDefault(candidate => candidate.name == name);
            if (config == null || config.Shader == null || AssetDatabase.GetAssetPath(config.Shader) != path)
                throw new InvalidDataException($"Missing {name} or its shader in {path}.");
            return config;
        }
    }
}
