using System.Collections.Generic;
using Blockiverse.Npc;
using UnityEngine;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        public static bool HasProp(NpcAction action) =>
            action is NpcAction.Eat or NpcAction.Carry or NpcAction.Sweep or NpcAction.Fish or NpcAction.Play or NpcAction.Read;

        // Day-plan actions overlay the arms and head after the character's own pose,
        // so each person keeps their stance and only the activity reads on top.
        void PoseActivity(NpcAction action, float time, float age, bool walking)
        {
            if (action < NpcAction.Eat) return;
            float ease = Mathf.SmoothStep(0, 1, age * 3.6f);
            float stride = walking ? Mathf.Sin(posingTravel ? stridePhase : time * 9.6f) : 0;
            switch (action)
            {
                case NpcAction.Eat:
                {
                    // Bowl in the left hand, the right hand lifts to the mouth every few seconds.
                    float bite = Mathf.Pow(Mathf.Max(0, Mathf.Sin(time * 1.7f)), 4);
                    Rotate(Joint.LeftArm, -22 * ease, 6, -8);
                    Rotate(Joint.LeftHand, -62 * ease, -18);
                    Rotate(Joint.LeftWrist, 18, 0, 0);
                    Rotate(Joint.RightArm, (-18 - 34 * bite) * ease, -10 * bite, 8);
                    Rotate(Joint.RightHand, (-40 - 70 * bite) * ease, 12 * bite);
                    Rotate(Joint.Head, 8 - 6 * bite, 0, 0);
                    break;
                }
                case NpcAction.Carry:
                    // A crate held level in both arms, the body leaning back slightly.
                    Rotate(Joint.LeftArm, -34 * ease + 4 * stride, 4, -10);
                    Rotate(Joint.RightArm, -34 * ease - 4 * stride, -4, 10);
                    Rotate(Joint.LeftHand, -52 * ease, 22);
                    Rotate(Joint.RightHand, -52 * ease, -22);
                    Rotate(Joint.Back, -3 * ease, 2 * stride, 0);
                    break;
                case NpcAction.Wave:
                {
                    float swing = Mathf.Sin(time * 9);
                    Rotate(Joint.RightArm, -20 * ease, 0, 128 * ease);
                    Rotate(Joint.RightHand, -18 * ease, 0, 22 * swing * ease);
                    Rotate(Joint.RightWrist, 0, 0, 14 * swing * ease);
                    Rotate(Joint.Head, -4, 0, 4 * ease);
                    break;
                }
                case NpcAction.Sweep:
                {
                    float push = Mathf.Sin(time * 3.2f);
                    Rotate(Joint.Back, 14 * ease, 9 * push, 0);
                    Rotate(Joint.LeftArm, -28 * ease, 12 * push, -6);
                    Rotate(Joint.RightArm, -10 * ease, 12 * push, 6);
                    Rotate(Joint.LeftHand, -30 * ease, 0);
                    Rotate(Joint.RightHand, -14 * ease, 0);
                    Rotate(Joint.Head, 18 * ease, -6 * push, 0);
                    break;
                }
                case NpcAction.Fish:
                {
                    // Rod held out over the water, with a small twitch now and then.
                    float twitch = Mathf.Pow(Mathf.Max(0, Mathf.Sin(time * .9f)), 12);
                    Rotate(Joint.RightArm, (-46 - 8 * twitch) * ease, -6, 6);
                    Rotate(Joint.LeftArm, -40 * ease, 10, -6);
                    Rotate(Joint.RightHand, -24 * ease, 0);
                    Rotate(Joint.LeftHand, -30 * ease, 0);
                    Rotate(Joint.Head, 12 * ease, 0, 0);
                    break;
                }
                case NpcAction.Play:
                {
                    // A short flute: both hands up at the mouth, fingers rocking.
                    float beat = Mathf.Sin(time * 6.1f);
                    Rotate(Joint.LeftArm, -40 * ease, 18, -16);
                    Rotate(Joint.RightArm, -44 * ease, -18, 16);
                    Rotate(Joint.LeftHand, (-96 + 4 * beat) * ease, 24);
                    Rotate(Joint.RightHand, (-92 - 4 * beat) * ease, -24);
                    Rotate(Joint.Head, -4 + 3 * beat, 2 * beat, 4 * Mathf.Sin(time * 1.3f));
                    break;
                }
                case NpcAction.Point:
                    Rotate(Joint.RightArm, -82 * ease, 0, 8);
                    Rotate(Joint.RightHand, -4 * ease, 0);
                    Rotate(Joint.RightWrist);
                    Rotate(Joint.Head, -2, 4 * ease, 0);
                    break;
                case NpcAction.Read:
                {
                    float page = Mathf.Pow(Mathf.Max(0, Mathf.Sin(time * .45f)), 16);
                    Rotate(Joint.LeftArm, -30 * ease, 14, -10);
                    Rotate(Joint.RightArm, -30 * ease, -14, 10);
                    Rotate(Joint.LeftHand, -68 * ease, 26);
                    Rotate(Joint.RightHand, (-68 + 20 * page) * ease, -26 + 30 * page);
                    Rotate(Joint.Head, 22 * ease, 0, 0);
                    break;
                }
            }
        }

        static Vector3 PropOffset(NpcAction action) => action switch
        {
            NpcAction.Eat => new Vector3(-.02f, -.07f, .03f),
            NpcAction.Carry => new Vector3(.12f, -.09f, .12f),
            NpcAction.Sweep => new Vector3(0, -.06f, .02f),
            NpcAction.Fish => new Vector3(.01f, -.07f, .03f),
            NpcAction.Play => new Vector3(-.06f, -.06f, .05f),
            _ => new Vector3(-.03f, -.08f, .06f)
        };

        static bool PropInLeftHand(NpcAction action) => action is NpcAction.Eat or NpcAction.Read;

        // Original props built from bars in the character palette.
        static Mesh PropMesh(NpcAction action)
        {
            var vertices = new List<Vector3>(256);
            var colors = new List<Color32>(256);
            var triangles = new List<int>(384);
            Color32 wood = new(150, 98, 54, 255), dark = new(84, 58, 38, 255), straw = new(214, 182, 96, 255);
            Color32 paper = new(236, 226, 196, 255), cover = new(94, 70, 128, 255), clay = new(178, 104, 70, 255);
            Color32 line = new(222, 222, 210, 255), bread = new(204, 150, 82, 255);
            var z = Vector3.forward;
            var up = Vector3.up;
            switch (action)
            {
                case NpcAction.Eat:
                    Bar(-.03f * up, .02f * up, .07f, clay);
                    Bar(.02f * up, .035f * up, .05f, bread);
                    break;
                case NpcAction.Carry:
                    Bar(-.11f * z, .11f * z, .13f, wood, .1f);
                    Bar(-.115f * z, -.1f * z, .135f, dark, .105f);
                    Bar(.1f * z, .115f * z, .135f, dark, .105f);
                    Bar(.06f * up - .05f * z, .1f * up - .05f * z, .04f, bread);
                    break;
                case NpcAction.Sweep:
                    Bar(-.25f * z + .4f * up, -.25f * z - .7f * up, .013f, wood);
                    Bar(-.25f * z - .7f * up, -.25f * z - .86f * up, .07f, straw, .025f);
                    break;
                case NpcAction.Fish:
                    Bar(-.08f * z, 1.1f * z + .35f * up, .012f, wood);
                    Bar(1.1f * z + .35f * up, 1.12f * z - .25f * up, .002f, line);
                    Bar(-.02f * z, .03f * z, .02f, dark);
                    break;
                case NpcAction.Play:
                    Bar(-.13f * z, .16f * z, .012f, wood);
                    Bar(.12f * z, .16f * z, .016f, dark);
                    break;
                default:
                    Bar(-.01f * up, .01f * up, .09f, cover, .012f);
                    Bar(.011f * up, .016f * up, .085f, paper, .008f);
                    break;
            }
            var mesh = new Mesh { name = "Activity prop " + action, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;

            void Bar(Vector3 a, Vector3 b, float width, Color32 pigment, float thickness = 0)
            {
                var axis = (b - a).normalized;
                var x = Vector3.Cross(Mathf.Abs(axis.y) > .9f ? Vector3.forward : Vector3.up, axis).normalized;
                var y = Vector3.Cross(axis, x);
                x *= width;
                y *= thickness == 0 ? width : thickness;
                Vector3 Rim(int i)
                {
                    float angle = (i + .5f) * Mathf.PI / 4;
                    return x * Mathf.Cos(angle) + y * Mathf.Sin(angle);
                }
                void Triangle(Vector3 p, Vector3 q, Vector3 r)
                {
                    int start = vertices.Count;
                    vertices.Add(p); vertices.Add(q); vertices.Add(r);
                    for (int j = 0; j < 3; j++) { triangles.Add(start + j); colors.Add(pigment); }
                }
                for (int i = 0; i < 8; i++)
                {
                    var p = Rim(i);
                    var q = Rim(i + 1);
                    Triangle(a + p, a + q, b + p);
                    Triangle(b + p, a + q, b + q);
                    Triangle(a, a + q, a + p);
                    Triangle(b, b + p, b + q);
                }
            }
        }
    }
}
