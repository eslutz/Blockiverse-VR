using System;
using System.IO;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Editor
{
    // Build sparse close-range facial controls at import. No per-frame vertex
    // work, duplicated renderers, or changes to the artist's neutral pose.
    static class FieldExpressions
    {
        static float Smooth(float a, float b, float t) =>
            Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));

        public static void AddTo(Mesh mesh, string species)
        {
            foreach (var resident in NpcCatalog.Residents)
            {
                if (NpcCatalog.Get(resident).Id != species) continue;
                Sculpt(mesh, resident);
                return;
            }
        }

        static void Sculpt(Mesh mesh, NpcKind kind)
        {
            var bind = mesh.bindposes;
            var eye = -(Vector3)bind[(int)Joint.Eyes].GetColumn(3);
            var jaw = -(Vector3)bind[(int)Joint.Jaw].GetColumn(3);
            // Original authoring space in centimetres. Individual hairstyles
            // change the normalization factor, even on the same head.
            bool clara = kind == NpcKind.Clara;
            float unit = (eye.y - jaw.y) / (clara ? 4.43f : 6.25f);
            if (unit < .006f || unit > .014f) throw new InvalidDataException("Invalid portrait scale.");
            var p = mesh.vertices;
            var tint = mesh.colors32;
            var uv = mesh.uv;
            var weights = mesh.boneWeights;
            int total = p.Length + Columns * Rows;
            var quiet = new Vector3[total];
            var worry = new Vector3[total];
            var stern = new Vector3[total];
            var bright = new Vector3[total];
            var speak = new Vector3[total];
            var round = new Vector3[total];
            var wide = new Vector3[total];
            var close = new Vector3[total];
            var speaking = new Vector3[total];
            bool Mouth(int i) => weights[i].boneIndex0 == (int)Joint.Jaw && weights[i].boneIndex1 == (int)Joint.Head ||
                weights[i].boneIndex1 == (int)Joint.Jaw && weights[i].boneIndex0 == (int)Joint.Head;

            // The complexion patch spans the same stations on every portrait.
            // Use its pre-sculpt vertical coordinates so a long chin, smirk or
            // strong jaw doesn't shift the controls away from the painted lips.
            int face = -1;
            Vector2 plain = default;
            float bottom = 1, top = 0;
            for (int i = 0; i < p.Length; i++)
            {
                if (!Mouth(i) || tint[i].a != 42) continue;
                if (face < 0) face = i;
                bottom = Mathf.Min(bottom, uv[i].y);
                top = Mathf.Max(top, uv[i].y);
            }
            if (top <= bottom) throw new InvalidDataException("Missing face island for " + kind);
            float halfWidth = kind switch
            {
                NpcKind.Kate => 2.82f,
                // Follow the shorter rest arcs in portrait.py when rounding
                // vowels. Leave the enamel anchored to the new smile grid.
                NpcKind.Nell => 3.35f,
                NpcKind.Iri => 3.51f,
                NpcKind.Ben => 3.70f,
                NpcKind.Bram or NpcKind.Owen => 4.11f,
                NpcKind.Clara => 3.48f,
                NpcKind.Mara or NpcKind.Della or NpcKind.Tess => 3.69f,
                _ => 3.9f
            };
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 local = (p[i] - jaw) / unit;
                float x = local.x;
                float q = Mathf.Abs(x);
                float y = local.y + (clara ? 151 : 149.25f);
                if (q > 7.6f || p[i].z < unit * 4) continue;
                if (Mouth(i))
                {
                    if (tint[i].a == 0)
                    {
                        // Retract the enamel strip when closing the smile.
                        quiet[i] = Vector3.back * (.58f * unit);
                        // Stow the entire smiling insert throughout a line.
                        // Scaling its retreat by volume made the enamel flash
                        // between syllables and poke through rounded corners.
                        speaking[i] = Vector3.back * (1.54f * unit);
                        continue;
                    }
                    if (tint[i].a != 42) continue;
                    float artistY = Mathf.Lerp(143, 167.1f, Mathf.InverseLerp(bottom, top, uv[i].y));
                    float u = q / halfWidth;
                    float axis = Mathf.Min(1, u);
                    float lip = artistY - (147.98f + .76f * axis * axis);
                    float influence = Smooth(2.65f, .56f, Mathf.Abs(lip)) * Smooth(1.82f, 1, u);
                    if (influence == 0) continue;
                    float corners = axis * axis;
                    float lower = kind == NpcKind.Kate ? .67f : 1.05f;
                    quiet[i] = new Vector3(-x * .025f, .035f - lower * corners, -.057f * corners) * (unit * influence);
                    float smile = (.105f + (x < 0 ? .12f : 0)) * corners;
                    bright[i] = new Vector3(0, smile, .035f * corners) * (unit * influence);
                    // Open along the curved lip line. Leave the outer corners
                    // anchored while the jaw hinge carries the lower face.
                    float open = Smooth(-.17f, .17f, lip) - .64f;
                    speak[i] = new Vector3(-x * .036f, open * .54f, .07f * Mathf.Abs(open)) *
                        (unit * influence * (1 - axis * axis));
                    // Slide along the painted lip arc. Taper into the cheeks
                    // instead of scaling the jaw, nose or the whole portrait.
                    float rim = Smooth(2.14f, .69f, Mathf.Abs(lip)) * Smooth(1.62f, .86f, u);
                    float center = 1 - axis * axis;
                    speaking[i] = Vector3.down * (.15f * corners * influence * unit);
                    // Round the aperture at its centre. Lower the corners
                    // of the painted smile as the lips purse and move forward.
                    float arc = kind == NpcKind.Kate ? .35f : .66f;
                    round[i] = new Vector3(-.39f * x,
                        .35f * open * center - arc * corners, .11f + .32f * center) * (rim * unit);
                    wide[i] = new Vector3(.063f * x, .065f * corners,
                        -.028f * corners) * (rim * unit);
                    close[i] = new Vector3(-.016f * x, -.108f * Mathf.Clamp(lip * 1.9f, -1, 1) * center,
                        .086f * center) * (rim * unit);
                }
                else if (weights[i].boneIndex0 == (int)Joint.Head && weights[i].boneIndex1 == (int)Joint.Head &&
                    tint[i].a == 0 && y > 156.4f && y < 160.55f)
                {
                    // Sculpt the brow ribbons alone, leaving spectacle rims
                    // and hair clips on the head where they belong.
                    plain = uv[i];
                    float inner = Smooth(6.64f, 1.5f, q);
                    worry[i] = new Vector3(-.085f * Mathf.Sign(x), .66f * inner - .15f, .055f * inner) * unit;
                    stern[i] = new Vector3(-.09f * Mathf.Sign(x), .15f - .57f * inner, .045f) * unit;
                    bright[i] = Vector3.up * ((x < 0 ? .31f : .118f) * (.67f + .33f * inner) * unit);
                }
            }
            MouthInterior(mesh, face, plain, unit, quiet, bright, speak, round, wide, close, speaking);
            mesh.AddBlendShapeFrame("Relax smile", 100, quiet, null, null);
            mesh.AddBlendShapeFrame("Concern", 100, worry, null, null);
            mesh.AddBlendShapeFrame("Resolve", 100, stern, null, null);
            mesh.AddBlendShapeFrame("Brighten", 100, bright, null, null);
            mesh.AddBlendShapeFrame("Articulate", 100, speak, null, null);
            mesh.AddBlendShapeFrame("Round lips", 100, round, null, null);
            mesh.AddBlendShapeFrame("Spread lips", 100, wide, null, null);
            mesh.AddBlendShapeFrame("Press lips", 100, close, null, null);
            mesh.AddBlendShapeFrame("Speech rest", 100, speaking, null, null);
        }

        // A small curved inset is hidden behind the face until the lips part.
        // It uses the existing atlas and weights. Nothing changes the silhouette
        // or draw count. Landmark rows match visage.head's close-up face grid.
        const int Columns = 23, Rows = 8, Stride = 63;
        static readonly float[] Height = { -.69f, -.58f, -.47f, -.285f, -.112f, -.092f, .167f, .215f };
        static readonly Color32[] Enamel =
        {
            new(78, 30, 31, 0), new(124, 51, 53, 0), new(89, 31, 39, 0), new(51, 19, 28, 0),
            new(62, 23, 29, 0), new(213, 174, 138, 0), new(238, 211, 176, 0), new(114, 48, 39, 0)
        };

        static void MouthInterior(Mesh mesh, int face, Vector2 plain, float unit, Vector3[] quiet,
            Vector3[] bright, Vector3[] speak, Vector3[] round, Vector3[] wide, Vector3[] close, Vector3[] speaking)
        {
            Vector3[] points = mesh.vertices, normals = mesh.normals;
            var uv = mesh.uv;
            var tint = mesh.colors32;
            var bones = mesh.boneWeights;
            var indices = mesh.triangles;
            int start = points.Length, next = indices.Length;
            int total = start + Columns * Rows;
            Array.Resize(ref points, total);
            Array.Resize(ref normals, total);
            Array.Resize(ref uv, total);
            Array.Resize(ref tint, total);
            Array.Resize(ref bones, total);
            Array.Resize(ref indices, next + 6 * (Columns - 1) * (Rows - 1));
            if (face < 0 || face + 46 * Stride > start || plain == Vector2.zero ||
                uv[face].y != uv[face + Stride - 1].y || uv[face + Stride].y <= uv[face].y)
                throw new InvalidDataException("Unexpected portrait topology in " + mesh.name);

            for (int col = 0; col < Columns; col++)
            {
                float u = (col - 11) / 11f;
                float depth = 1 - u * u;
                float width = .035f + .965f * depth;
                int a = face + 20 + col + 11 * Stride;
                float y = Mathf.Lerp(uv[face].y, uv[face + 45 * Stride].y, (4.97f + .735f * u * u) / 24.1f);
                while (uv[a + Stride].y < y) a += Stride;
                int b = a + Stride;
                float t = Mathf.InverseLerp(uv[a].y, uv[b].y, y);
                Vector3 center = Vector3.Lerp(points[a], points[b], t);
                for (int row = 0; row < Rows; row++)
                {
                    int i = start + row * Columns + col;
                    float height = Height[row] * width;
                    // Stow the resting inset just behind the mouth. As the jaw
                    // descends, carry the lower edge with it and keep the upper
                    // teeth anchored to the face.
                    points[i] = center + unit * new Vector3(0, height * .035f, -.095f);
                    normals[i] = Vector3.Lerp(normals[a], normals[b], t).normalized;
                    uv[i] = plain;
                    tint[i] = Color32.Lerp(new Color32(72, 22, 26, 0), Enamel[row], Smooth(.99f, .57f, Mathf.Abs(u)));
                    float jawWeight = Mathf.Lerp(.41f, Mathf.InverseLerp(.147f, -.61f, height), depth);
                    bones[i] = new BoneWeight
                    {
                        boneIndex0 = (int)(jawWeight > .5f ? Joint.Jaw : Joint.Head),
                        weight0 = Mathf.Max(jawWeight, 1 - jawWeight),
                        boneIndex1 = (int)(jawWeight > .5f ? Joint.Head : Joint.Jaw),
                        weight1 = Mathf.Min(jawWeight, 1 - jawWeight)
                    };
                    bright[i] = Vector3.Lerp(bright[a], bright[b], t);
                    quiet[i] = Vector3.Lerp(quiet[a], quiet[b], t);
                    speaking[i] = Vector3.Lerp(speaking[a], speaking[b], t);
                    // Arch the opening and tuck the upper teeth and outer
                    // corners back as the lips close around a rounded vowel.
                    float purse = Smooth(.84f, .19f, Mathf.Abs(u));
                    float edge = Smooth(.4f, .85f, Mathf.Abs(u));
                    float retreat = edge * .46f + (row >= 5 ? .38f : 0);
                    round[i] = Vector3.Lerp(round[a], round[b], t) + unit *
                        new Vector3(0, height * (.50f * purse - .35f * edge) + .125f * purse,
                            .078f * purse - retreat);
                    wide[i] = Vector3.Lerp(wide[a], wide[b], t);
                    close[i] = Vector3.Lerp(close[a], close[b], t) + Vector3.back * (.12f * unit);
                    speak[i] = new Vector3(-center.x * .035f * depth, height * unit,
                        (.276f + .033f * depth) * unit);
                    if (row == 0 || col == 0) continue;
                    indices[next++] = i - 1;
                    indices[next++] = i - Columns;
                    indices[next++] = i - Columns - 1;
                    indices[next++] = i - 1;
                    indices[next++] = i;
                    indices[next++] = i - Columns;
                }
            }
            mesh.vertices = points;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.colors32 = tint;
            mesh.boneWeights = bones;
            mesh.triangles = indices;
        }
    }
}
