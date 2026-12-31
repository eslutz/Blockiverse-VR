using System;
using System.IO;
using System.Collections.Generic;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;
using Blockiverse.Gameplay;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Blockiverse.Editor
{
    // Source layout and generator live in scripts/art/living/studio.py.
    [ScriptedImporter(12, "bvskin")]
    public sealed class FieldModelImporter : ScriptedImporter
    {
        const string Art = "Assets/Blockiverse/Art/Models/Field/";
        const string Index = "Assets/Blockiverse/Scripts/Editor/FieldGrips.json";
        [Serializable] sealed class Grips { public string id = ""; public int[] spans = null; public int[] night = null; }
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
            if (grips != null)
            {
                model.grips = new Mesh[6];
                model.sleeping = new Mesh[3];
            }
            ctx.AddObjectToAsset("actor", model);
            ctx.SetMainObject(model);
            using var reader = new BinaryReader(File.OpenRead(ctx.assetPath));
            for (int level = 0; level < model.levels.Length; level++)
            {
                Mesh mesh = ReadMesh(reader, id + "_lod" + level);
                if (grips != null)
                {
                    if (kind == "nell_alder") CloseChin(mesh);
                    ExtractProps(ctx, model, mesh, grips.spans, level);
                    var night = SleepingMesh(mesh, grips.night, level);
                    model.sleeping[level] = night;
                    ctx.AddObjectToAsset("sleeping" + level, night);
                }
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

        // Nell's first face ring is closed around the seam but open underneath.
        // Looking up from the foot of the bed exposed the neck through that hole.
        // The duplicate UV seam vertex completes the ring. Reuse the perimeter
        // so grip spans, portrait controls and all skin weights remain stable.
        static void CloseChin(Mesh mesh)
        {
            var triangles = mesh.triangles;
            int count = triangles[0];
            var points = mesh.vertices;
            if (count < 4 || count > 64 || triangles[1] != 1 || triangles[2] != 0 ||
                (points[0] - points[count - 1]).sqrMagnitude > 1e-10f)
                throw new InvalidDataException("Unexpected chin topology in " + mesh.name);
            int index = triangles.Length;
            Array.Resize(ref triangles, index + (count - 3) * 3);
            for (int i = 1; i < count - 2; i++)
            {
                triangles[index++] = 0;
                triangles[index++] = i;
                triangles[index++] = i + 1;
            }
            mesh.triangles = triangles;
        }

        // Build the smaller sleeping variant once per style and LOD. There
        // is no material change, per-frame mesh editing or second renderer.
        static Mesh SleepingMesh(Mesh source, int[] runs, int level)
        {
            int index = 0;
            for (int i = 0; i < level; ++i) index += 1 + runs[index];
            int end = index + 1 + runs[index];
            var tags = new byte[source.vertexCount];
            for (index++; index < end; index += 3)
                Array.Fill(tags, (byte)runs[index + 2], runs[index], runs[index + 1] - runs[index]);

            var pos = source.vertices;
            var normals = source.normals;
            var uv = source.uv;
            var colors = source.colors32;
            var weights = source.boneWeights;
            var bind = source.bindposes;
            float head = -bind[(int)Joint.Head].m13;
            var vertices = new List<Vector3>();
            var paint = new List<Color32>();
            var coords = new List<Vector2>();
            var skin = new List<BoneWeight>();
            var normal = new List<Vector3>();
            var faces = new List<int>();
            var map = new int[pos.Length];
            Array.Fill(map, -1);
            for (int i = 0; i < pos.Length; ++i)
            {
                Vector3 v = pos[i];
                if (tags[i] == 0 || tags[i] == 3 && v.y < head - .26f) continue;
                // Lay longer locks against the pillow, spreading the tips
                // outward. Keep a shared contact plane for all hairstyles.
                if (tags[i] == 2)
                {
                    float loose = Mathf.InverseLerp(head + .025f, head - .14f, v.y);
                    v.x *= 1 + .44f * loose + Mathf.Max(0, -.078f - v.z);
                    v.z = Mathf.Lerp(v.z, -.078f, loose);
                }
                if (tags[i] != 3) v.z = Mathf.Max(v.z, -NpcRigArt.HeadSupport);
                map[i] = vertices.Count;
                vertices.Add(v);
                normal.Add(normals[i]);
                paint.Add(colors[i]);
                coords.Add(uv[i]);
                skin.Add(weights[i]);
            }
            var triangles = source.triangles;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = map[triangles[i]], b = map[triangles[i + 1]], c = map[triangles[i + 2]];
                if (a < 0 || b < 0 || c < 0) continue;
                faces.Add(a); faces.Add(b); faces.Add(c);
            }

            // Contoured quilt with dropped sides, stitched bands and a
            // folded upper hem. The top half follows the breathing torso.
            int start = vertices.Count;
            const int rows = 16, columns = 13;
            for (int row = 0; row <= rows; ++row)
            for (int col = 0; col < columns; ++col)
            {
                float u = col / (columns - 1f) * 2 - 1;
                float v = row / (float)rows;
                float y = Mathf.Lerp(-.055f, head - .112f, v);
                float height = .189f + .026f * Mathf.Sin(v * Mathf.PI) + .012f * Mathf.Cos(v * 27);
                float side = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.62f, 1, Mathf.Abs(u)));
                float drape = Mathf.Lerp(height - .038f * u * u + (row == rows - 1 ? .024f : 0), -.113f, side);
                vertices.Add(new Vector3(.407f * u, y, drape));
                normal.Add(new Vector3(u * side, 0, 1 - side).normalized);
                coords.Add(new Vector2(.828f, .977f));
                paint.Add(row >= rows - 1 ? new Color32(230, 208, 168, 0) :
                    row is 2 or 13 || col is 1 or 11 ? new Color32(120, 175, 158, 0) : new Color32(60, 111, 112, 0));
                float chest = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.58f, 1, v)) * (1 - side);
                skin.Add(new BoneWeight
                {
                    boneIndex0 = (int)(chest > .5f ? Joint.Back : Joint.Root),
                    boneIndex1 = (int)(chest > .5f ? Joint.Root : Joint.Back),
                    weight0 = Mathf.Max(chest, 1 - chest), weight1 = Mathf.Min(chest, 1 - chest)
                });
                if (row == 0 || col == 0) continue;
                int p = start + row * columns + col;
                faces.Add(p - columns - 1); faces.Add(p - columns); faces.Add(p);
                faces.Add(p - columns - 1); faces.Add(p); faces.Add(p - 1);
            }
            var mesh = new Mesh { name = source.name + "_sleep", vertices = vertices.ToArray(),
                normals = normal.ToArray(), uv = coords.ToArray(), colors32 = paint.ToArray(),
                bindposes = bind, boneWeights = skin.ToArray(), triangles = faces.ToArray() };
            mesh.RecalculateBounds();
            return mesh;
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
                // The Lamptender hook is carried in the left hand. The old
                // shaft centre ran through the curled fingertips at z=28 cm
                // in art space. Bring it inside the grip, behind the knuckles.
                if (hand == 0 && skin.name.StartsWith("lamptender_", StringComparison.Ordinal))
                    for (int i = 0; i < vertices.Length; i++) vertices[i].z -= .016f;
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
