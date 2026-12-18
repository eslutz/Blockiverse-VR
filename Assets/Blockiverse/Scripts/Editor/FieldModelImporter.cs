using System;
using System.IO;
using Blockiverse.Gameplay;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Blockiverse.Editor
{
    // Source layout and generator live in scripts/art/living/studio.py.
    [ScriptedImporter(10, "bvskin")]
    public sealed class FieldModelImporter : ScriptedImporter
    {
        const string Art = "Assets/Blockiverse/Art/Models/Field/";
        const string Index = "Assets/Blockiverse/Scripts/Editor/FieldGrips.json";
        [Serializable] sealed class Grips { public string id = ""; public int[] spans = null; }
        [Serializable] sealed class GripIndex { public Grips[] actors = null; }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string id = Path.GetFileNameWithoutExtension(ctx.assetPath);
            string kind = id.Substring(0, id.LastIndexOf('_'));
            var model = ScriptableObject.CreateInstance<FieldModel>();
            model.name = id;
            model.levels = new Mesh[3];
            ctx.DependsOnSourceAsset(Index);
            var grips = Array.Find(JsonUtility.FromJson<GripIndex>(File.ReadAllText(Index)).actors, entry => entry.id == id);
            if (grips != null) model.grips = new Mesh[6];
            ctx.AddObjectToAsset("actor", model);
            ctx.SetMainObject(model);
            using var reader = new BinaryReader(File.OpenRead(ctx.assetPath));
            for (int level = 0; level < model.levels.Length; level++)
            {
                Mesh mesh = ReadMesh(reader, id + "_lod" + level);
                if (grips != null) ExtractProps(ctx, model, mesh, grips.spans, level);
                if (level == 0) FieldExpressions.AddTo(mesh, kind);
                model.levels[level] = mesh;
                ctx.AddObjectToAsset("lod" + level, mesh);
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Extra sections after the last LOD.");
            model.surface = new Material(Dependency<Shader>(ctx, "FieldSurface.shader"))
            {
                name = kind + "_paint",
                mainTexture = Dependency<Texture2D>(ctx, kind + ".png")
            };
            ctx.AddObjectToAsset("paint", model.surface);
        }

        // The offline authoring pass records contiguous, independent wrist
        // parts. Keep the skin's vertex order intact for its facial blend shapes.
        static void ExtractProps(AssetImportContext ctx, FieldModel model, Mesh skin, int[] spans, int level)
        {
            int start = 5 * level;
            if (spans[start] != skin.vertexCount)
                throw new InvalidDataException($"Rebuild {skin.name} grip ranges with scripts/art/living/grips.py");
            var body = skin.triangles;
            for (int hand = 0; hand < 2; hand++)
            {
                int slot = level * 2 + hand;
                int from = spans[start + 1 + 2 * hand], to = spans[start + 2 + 2 * hand];
                if (from == to) continue;
                int left = 0;
                var prop = new System.Collections.Generic.List<int>();
                for (int i = 0; i < body.Length; i += 3)
                {
                    bool inside = body[i] >= from && body[i] < to;
                    for (int j = 0; j < 3; j++)
                    {
                        int vertex = body[i + j];
                        if ((vertex >= from && vertex < to) != inside) throw new InvalidDataException("Grip crosses a seam.");
                        if (inside) prop.Add(vertex - from);
                        else body[left++] = vertex;
                    }
                }
                Array.Resize(ref body, left);
                int wrist = (int)(hand == 0 ? NpcRigArt.Joint.LeftWrist : NpcRigArt.Joint.RightWrist);
                var vertices = skin.vertices[from..to];
                var transform = skin.bindposes[wrist];
                for (int i = 0; i < vertices.Length; i++) vertices[i] = transform.MultiplyPoint3x4(vertices[i]);
                var mesh = new Mesh
                {
                    name = skin.name + "_grip" + hand, vertices = vertices, normals = skin.normals[from..to],
                    uv = skin.uv[from..to], colors32 = skin.colors32[from..to], triangles = prop.ToArray()
                };
                mesh.RecalculateBounds();
                model.grips[slot] = mesh;
                ctx.AddObjectToAsset("grip" + slot, mesh);
            }
            skin.triangles = body;
        }

        static T Dependency<T>(AssetImportContext ctx, string file) where T : UnityEngine.Object
        {
            ctx.DependsOnArtifact(Art + file);
            T obj = AssetDatabase.LoadAssetAtPath<T>(Art + file);
            if (!obj) throw new InvalidDataException($"Missing {file} for {ctx.assetPath}");
            return obj;
        }

        static Vector3 Position(BinaryReader r)
        {
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (!(p.sqrMagnitude < 100f)) throw new InvalidDataException("Invalid actor coordinates.");
            return p;
        }

        static Mesh ReadMesh(BinaryReader r, string id)
        {
            if (r.ReadUInt32() != 0x31535642) throw new InvalidDataException("Expected BVS1 mesh.");
            int count = r.ReadInt32(), faces = r.ReadInt32(), joints = r.ReadInt32();
            if (count < 3 || count > 65535 || faces < 1 || faces > 131072 ||
                joints != (int)NpcRigArt.Joint.Count ||
                r.BaseStream.Length - r.BaseStream.Position < joints * 12 + count * 30 + faces * 6)
                throw new InvalidDataException("Invalid field model counts.");
            var bind = new Matrix4x4[joints];
            for (int i = 0; i < joints; i++)
                bind[i] = Matrix4x4.Translate(-Position(r));
            var p = new Vector3[count];
            var n = new Vector3[count];
            var uv = new Vector2[count];
            var tint = new Color32[count];
            var weights = new BoneWeight[count];
            for (int i = 0; i < count; i++)
            {
                p[i] = Position(r);
                n[i] = new Vector3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) / 32767f;
                uv[i] = new Vector2(r.ReadUInt16(), r.ReadUInt16()) / 65535f;
                tint[i] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                int a = r.ReadByte(), b = r.ReadByte();
                float t = r.ReadUInt16() / 65535f;
                if (a >= joints || b >= joints) throw new InvalidDataException("Invalid field model joint.");
                if (t > .5f)
                {
                    (a, b) = (b, a);
                    t = 1 - t;
                }
                weights[i] = new BoneWeight { boneIndex0 = a, weight0 = 1 - t, boneIndex1 = b, weight1 = t };
            }
            var indices = new int[faces * 3];
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = r.ReadUInt16();
                if (indices[i] >= count) throw new InvalidDataException("Invalid triangle.");
            }
            var mesh = new Mesh
            {
                name = id, vertices = p, normals = n, uv = uv, colors32 = tint,
                bindposes = bind, boneWeights = weights, triangles = indices
            };
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    sealed class FieldPaintImporter : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Blockiverse/Art/Models/Field/", StringComparison.Ordinal)) return;
            var texture = (TextureImporter)assetImporter;
            texture.textureType = TextureImporterType.Default;
            texture.npotScale = TextureImporterNPOTScale.None;
            texture.sRGBTexture = true;
            texture.alphaSource = TextureImporterAlphaSource.None;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Trilinear;
            texture.mipmapEnabled = true;
            // Preserve the winding ink at oblique angles without disabling
            // mipmaps or adding a second material for the hand.
            bool ink = assetPath.EndsWith("kate_rowan.png", StringComparison.Ordinal);
            if (ink) texture.anisoLevel = 4;
            texture.maxTextureSize = 2048;
            texture.isReadable = false;
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            var android = texture.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = 2048;
            android.format = ink || assetPath.EndsWith("clara_vale.png", StringComparison.Ordinal)
                ? TextureImporterFormat.ASTC_4x4 : TextureImporterFormat.ASTC_6x6;
            texture.SetPlatformTextureSettings(android);
        }
    }
}
