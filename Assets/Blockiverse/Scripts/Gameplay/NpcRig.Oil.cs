using System.Collections.Generic;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        // Local origin is the center of the rear grip. Pitching the wrist
        // forward turns the brass mouth down toward the filling port.
        static readonly Vector3 OilSpout = new(0f, .074f, .18f);

        Mesh OilFlask()
        {
            if (tools.oilFlask != null) return tools.oilFlask;
            var vertices = new List<Vector3>(1152);
            var paint = new List<Color32>(1152);
            var indices = new List<int>(1728);
            Color32 deep = new(31, 61, 67, 255), glass = new(71, 144, 148, 255);
            Color32 glint = new(167, 229, 215, 255), brass = new(225, 166, 77, 255);
            Color32 leather = new(104, 55, 25, 255), honey = new(235, 132, 47, 255);

            // The teal rim, honey belly, ivory medallion and stopper repeat
            // the shapes and color breaks of the Lantern Oil inventory art.
            Vector3 Neck(float y) => new(0, y, .105f);
            void Band(float y0, float r0, float y1, float r1, Color32 tint) =>
                Shell(Neck(y0), Neck(y1), r0, r1, tint, 12);
            Band(-.102f, 0, -.1f, .032f, deep);
            Band(-.1f, .032f, -.089f, .048f, deep);
            Band(-.089f, .048f, -.077f, .059f, glass);
            Band(-.077f, .059f, -.056f, .067f, new Color32(169, 79, 27, 255));
            Band(-.056f, .067f, -.005f, .067f, honey);
            Band(-.005f, .067f, .008f, .062f, new Color32(252, 175, 56, 255));
            Band(.008f, .062f, .015f, .058f, glass);
            Band(.015f, .058f, .035f, .029f, deep);
            Band(.035f, .029f, .06f, .029f, glass);
            Band(.06f, .029f, .061f, .037f, deep);
            Band(.061f, .037f, .070f, .037f, glint);
            Band(.070f, .037f, .071f, .025f, deep);
            Band(.071f, .025f, .087f, .026f, leather);
            Band(.087f, .026f, .095f, .027f, honey);
            Band(.095f, .027f, .096f, 0, brass);

            // A round label and a dark drop on both broad sides of the flask.
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var face = Vector3.right * sign;
                var center = Neck(-.034f) + face * .066f;
                Shell(center - .008f * face, center + .001f * face, .036f, .034f, brass, 12);
                Shell(center + .001f * face, center + .002f * face, .034f, 0,
                    new Color32(255, 233, 165, 255), 12);
                var drop = center + .003f * face;
                Shell(drop - .021f * Vector3.up, drop - .008f * Vector3.up, .003f, .016f, leather, 8);
                Shell(drop - .008f * Vector3.up, drop + .023f * Vector3.up, .016f, 0, leather, 8);
                Shell(drop - .009f * Vector3.up + face * .014f, drop + face * .014f, .005f, .001f, honey, 6);
            }

            var lower = Vector3.down * .042f;
            var upper = Vector3.up * .042f;
            Shell(Neck(-.072f), lower, .012f, .011f, deep);
            Shell(lower, upper, .012f, .012f, leather);
            Shell(upper, Neck(.049f), .011f, .011f, deep);
            Shell(lower, lower + Vector3.up * .009f, .014f, .014f, brass);
            Shell(upper - Vector3.up * .009f, upper, .014f, .014f, brass);
            var elbow = new Vector3(0, .074f, .152f);
            Shell(Neck(.044f), elbow, .014f, .009f, brass);
            Shell(elbow, OilSpout, .009f, .008f, brass);
            Shell(OilSpout - .008f * Vector3.forward, OilSpout, .011f, .011f, leather);
            Shell(OilSpout, OilSpout + .0004f * Vector3.forward, .011f, .006f, brass);

            var mesh = new Mesh { name = "Lantern Oil flask", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetColors(paint);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return tools.oilFlask = mesh;

            void Shell(Vector3 a, Vector3 b, float r0, float r1, Color32 tint, int sides = 8)
            {
                var axis = (b - a).normalized;
                var u = Mathf.Abs(axis.y) > .99f ? Vector3.right : Vector3.Cross(Vector3.up, axis).normalized;
                var v = Vector3.Cross(axis, u);
                Vector3 Rim(int i)
                {
                    float angle = (i + .5f) * (2f * Mathf.PI / sides);
                    return u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                }
                for (int i = 0; i < sides; i++)
                {
                    var p = Rim(i);
                    var q = Rim((i + 1) % sides);
                    int n = vertices.Count;
                    vertices.Add(a + p * r0);
                    vertices.Add(a + q * r0);
                    vertices.Add(b + p * r1);
                    vertices.Add(b + q * r1);
                    for (int j = 0; j < 4; j++) paint.Add(tint);
                    if (r0 > 0) { indices.Add(n); indices.Add(n + 1); indices.Add(n + 2); }
                    if (r1 > 0) { indices.Add(n + 1); indices.Add(n + 3); indices.Add(n + 2); }
                }
            }
        }

        void OilPour(Vector3 start, Vector3 end, float strength)
        {
            if (tools == null) return;
            if (strength <= 0f || (end - start).sqrMagnitude < .00001f)
            {
                tools.pour?.Hide();
                return;
            }
            const int spans = 6;
            var tube = tools.pour ??= new NpcWorkshopAssets.Tube(Root, "Lamp oil stream", spans + 1);
            Vector3 from = Root.InverseTransformPoint(start);
            Vector3 travel = Root.InverseTransformPoint(end) - from;
            var lateral = Vector3.Cross(Vector3.up, travel).normalized;
            if (lateral == Vector3.zero) lateral = Vector3.right;
            // Downward acceleration narrows the stream toward the lamp.
            Vector3 bend = Vector3.up * (.65f * Mathf.Max(0, -travel.y));
            float width = .0048f * Mathf.Sqrt(Mathf.Clamp01(strength));
            for (int i = 0; i <= spans; i++)
            {
                float t = (float)i / spans;
                Vector3 point = from + travel * t + bend * (t * (1 - t));
                Vector3 axis = (travel + bend * (1 - 2 * t)).normalized;
                tube.Ring(point, axis, lateral, width / (1f + .6f * t),
                    new Color32(249, (byte)(177 - i * 4), 50, 232));
            }
            tube.Show(tools.palette, properties);
        }

        void OilNozzle(Vector3 start, Vector3 end, float strength)
        {
            if (tools == null) return;
            if (strength <= 0f || (end - start).sqrMagnitude < .00001f)
            {
                tools.nozzle?.Hide();
                return;
            }
            const int bends = 6;
            var tube = tools.nozzle ??= new NpcWorkshopAssets.Tube(Root, "Lamptender brass pump", 15 + bends);
            float amount = Mathf.Clamp01(strength);
            Vector3 from = Root.InverseTransformPoint(start);
            var outlet = from;
            var goal = Root.InverseTransformPoint(end);
            if (raisedPost)
                from.y = Mathf.Lerp(from.y, goal.y - .16f, amount);
            float reach = raisedPost ? Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.46f, 1, amount)) : amount;
            Vector3 tip = Vector3.Lerp(from, goal, reach);
            if (raisedPost) tip.y += .06f * amount * (1 - reach);
            Vector3 forward = Vector3.ProjectOnPlane(goal - from, Vector3.up).normalized;
            if (forward == Vector3.zero) forward = Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            float radius = (hanging ? .018f : .034f) * amount;
            var center = tip - forward * radius;
            // Tangent from the pump to a round swan neck. Even when the hand
            // is directly below the lamp the return tube clears the shaft.
            float rise = center.y - from.y;
            float run = Vector3.Dot(center - from, forward);
            float angle = Mathf.Atan2(rise, run) +
                Mathf.Asin(Mathf.Clamp01(radius / Mathf.Max(radius, (center - from).magnitude)));
            var direction = Mathf.Cos(angle) * forward + Mathf.Sin(angle) * Vector3.up;
            Vector3 shoulder = center + radius * (Mathf.Cos(angle) * Vector3.up - Mathf.Sin(angle) * forward);
            Color32 brass = new(203, 135, 54, 255), glint = new(251, 199, 110, 255);
            Color32 ferrule = new(106, 62, 33, 255);
            float length = Vector3.Distance(from, shoulder);
            float collar = Mathf.Min(.019f, .1f * length);
            var axis = raisedPost ? Vector3.up : direction;
            tube.Ring(outlet, axis, side, .011f, ferrule);
            tube.Ring(raisedPost ? from : from + direction * collar, (axis + direction).normalized, side, .011f, glint);
            tube.Ring(from + direction * collar, direction, side, .008f, brass);
            var middle = Vector3.Lerp(from, shoulder, .5f);
            tube.Ring(middle, direction, side, .008f, brass);
            tube.Ring(middle, direction, side, .010f, ferrule);
            tube.Ring(middle + direction * collar, direction, side, .010f, glint);
            tube.Ring(middle + direction * collar, direction, side, .006f, brass);
            tube.Ring(shoulder - direction * collar, direction, side, .006f, brass);
            tube.Ring(shoulder - direction * collar, direction, side, .008f, ferrule);
            tube.Ring(shoulder, direction, side, .008f, glint);
            for (int i = 1; i <= bends; i++)
            {
                float theta = Mathf.Lerp(angle, -.5f * Mathf.PI, (float)i / bends);
                float cos = Mathf.Cos(theta), sin = Mathf.Sin(theta);
                Vector3 point = center + radius * (cos * Vector3.up - sin * forward);
                tube.Ring(point, cos * forward + sin * Vector3.up, side, .008f, brass);
            }
            Vector3 mouth = tip + Vector3.down * (SpoutDrop * amount);
            Vector3 lip = mouth + Vector3.up * (.013f * amount);
            tube.Ring(lip, Vector3.down, side, .008f, brass);
            tube.Ring(lip, Vector3.down, side, .011f, ferrule);
            tube.Ring(mouth, Vector3.down, side, .011f, glint);
            tube.Ring(mouth, Vector3.down, side, .006f, brass);
            tube.Ring(mouth + Vector3.up * .001f, Vector3.down, side, 0, ferrule);
            tube.Show(tools.palette, properties);
        }
    }
}
