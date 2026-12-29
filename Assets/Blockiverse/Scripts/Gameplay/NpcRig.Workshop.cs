using System.Collections.Generic;
using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.Rendering;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        // One draw per active craftsperson. These short, wrist-sized tools
        // use the character palette without loading player XR addressables.
        MeshRenderer workshopRenderer;
        MeshFilter workshopFilter;
        NpcWorkshopAssets tools;

        void UpdateImplements(NpcView state)
        {
            bool workshop = state.Action == NpcAction.Work && state.AtWorkshop &&
                state.Kind is NpcKind.Bram or NpcKind.Clara;
            bool prop = !workshop && (state.Kind.Named() || state.Kind.Worker()) && HasProp(state.Action);
            if (!workshop && !prop && !state.Refueling)
            {
                if (workshopRenderer != null) workshopRenderer.enabled = false;
                return;
            }
            if (workshopRenderer == null)
            {
                var go = new GameObject("Workshop tool");
                tools = go.AddComponent<NpcWorkshopAssets>();
                workshopFilter = go.AddComponent<MeshFilter>();
                workshopRenderer = go.AddComponent<MeshRenderer>();
                workshopRenderer.shadowCastingMode = ShadowCastingMode.Off;
                workshopRenderer.receiveShadows = false;
                workshopRenderer.lightProbeUsage = LightProbeUsage.Off;
            }
            if (tools.palette == null)
                tools.palette = new Material(Resources.Load<Shader>("LivingPalette")) { hideFlags = HideFlags.DontSave };
            workshopRenderer.sharedMaterial = tools.palette;
            workshopRenderer.SetPropertyBlock(properties);
            workshopRenderer.enabled = true;
            if (state.Refueling)
            {
                var hand = joints[(int)Joint.RightWrist];
                var flask = workshopFilter.transform;
                if (flask.parent != hand) flask.SetParent(hand, false);
                flask.localPosition = OilHandle;
                workshopFilter.sharedMesh = OilFlask();
                return;
            }
            if (!workshop)
            {
                var holder = joints[(int)(PropInLeftHand(state.Action) ? Joint.LeftWrist : Joint.RightWrist)];
                var item = workshopFilter.transform;
                if (item.parent != holder) item.SetParent(holder, false);
                item.localPosition = PropOffset(state.Action);
                item.localRotation = Quaternion.identity;
                workshopFilter.sharedMesh = tools.Prop(state.Action, PropMesh);
                return;
            }
            bool glass = state.Kind == NpcKind.Clara;
            var wrist = joints[(int)(glass ? Joint.LeftWrist : Joint.RightWrist)];
            var tool = workshopFilter.transform;
            if (tool.parent != wrist) tool.SetParent(wrist, false);
            tool.localPosition = glass ? new Vector3(-.023f, -.074f, .016f) : new Vector3(.021f, -.071f, .038f);
            tool.localRotation = Quaternion.identity;
            if (!glass) workshopFilter.sharedMesh = tools.mallet ??= WorkshopMesh(false, false);
            else if (state.FinishedBatch) workshopFilter.sharedMesh = tools.pane ??= WorkshopMesh(true, true);
            else workshopFilter.sharedMesh = tools.tongs ??= WorkshopMesh(true, false);
        }

        void AnimateImplements(float age)
        {
            if (workshopRenderer == null || !workshopRenderer.enabled || view.Action != NpcAction.Work) return;
            if (view.Refueling)
            {
                PourLanternOil();
                return;
            }
            // The glass sample occupies Clara's right hand. Extend her free
            // arm, draw the hot pane back, then lift it for inspection.
            bool glass = view.Kind == NpcKind.Clara;
            float approach = Mathf.SmoothStep(0, 1, age * 3.2f);
            float lift = glass ? .5f + .5f * Mathf.Sin(age * 2.8f) :
                Mathf.Pow(.5f + .5f * Mathf.Sin(age * 7.4f), 2);
            float shoulder = glass ? -29 - 6 * lift : -17 - 7 * lift;
            float elbow = glass ? -36 - 6 * lift : -16 - 12 * lift;
            void Blend(Joint joint, float pitch, float turn)
            {
                var bone = joints[(int)joint];
                bone.localRotation = Quaternion.Slerp(bone.localRotation, Quaternion.Euler(pitch, turn, 0), approach);
            }
            Blend(glass ? Joint.LeftArm : Joint.RightArm, shoulder, glass ? -8 : 9);
            Blend(glass ? Joint.LeftHand : Joint.RightHand, elbow, glass ? -11 : 9);
            // Counter-rotate at the wrist to control the angle of the tool
            // face independently of the hand's curved path.
            var hand = joints[(int)(glass ? Joint.LeftWrist : Joint.RightWrist)];
            var aim = Root.rotation * Quaternion.Euler(glass ? -6 - lift * 8 : 5 - 28 * lift, glass ? -9 : 8, 0);
            hand.rotation = Quaternion.Slerp(hand.rotation, aim, approach);
        }

        // Pool return only detaches the tool. The palette and meshes are owned
        // by this rig's NpcWorkshopAssets and are reused by the rig's next
        // occupant; they are destroyed with the rig (NpcWorkshopAssets.OnDestroy),
        // not on every recycle, so a pooled rig does not rebuild them each time.
        void ReleaseImplements()
        {
            if (workshopRenderer == null) return;
            workshopRenderer.enabled = false;
            workshopRenderer.sharedMaterial = null;
            workshopFilter.sharedMesh = null;
        }

        static Mesh WorkshopMesh(bool glass, bool finished)
        {
            var vertices = new List<Vector3>(512);
            var colors = new List<Color32>(512);
            var triangles = new List<int>(768);
            Color32 charcoal = new(66, 76, 86, 255), steel = new(151, 170, 177, 255);
            Color32 brass = new(222, 161, 78, 255), wrap = new(105, 51, 30, 255);
            var z = Vector3.forward;
            if (glass)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    var grip = new Vector3(.017f * side, .005f * side, -.1f);
                    var pivot = new Vector3(0, grip.y, .16f);
                    var jaw = new Vector3(-.069f * side, grip.y, .34f);
                    Bar(grip, pivot, .012f, charcoal);
                    Bar(grip, Vector3.Lerp(grip, pivot, .6f), .017f, wrap);
                    Bar(pivot, jaw, .012f, steel);
                    Bar(jaw, jaw + z * .1f, .013f, charcoal);
                    Bar(jaw + z * .088f, jaw + z * .104f, .015f, brass);
                }
                Bar(.16f * z - .024f * Vector3.up, .16f * z + .024f * Vector3.up, .018f, brass);
                if (finished)
                {
                    // Only the host's finished pane gets a cyan rim and glints.
                    Bar(.31f * z, .48f * z, .058f, new Color32(98, 202, 205, 184), .009f);
                    Bar(.474f * z, .484f * z, .059f, new Color32(205, 253, 241, 210), .01f);
                }
            }
            else
            {
                // Match the flint mallet's chamfered ends, leather handle
                // and copper binding at a short bench scale.
                Bar(-.108f * z, .37f * z, .022f, new Color32(161, 90, 46, 255));
                Bar(-.09f * z, .079f * z, .025f, wrap);
                Bar(.24f * z, .27f * z, .03f, brass);
                var hub = .324f * z;
                Bar(hub - .088f * Vector3.up, hub + .088f * Vector3.up, .057f, charcoal);
                foreach (int side in new[] { -1, 1 })
                {
                    var up = Vector3.up * side;
                    Bar(hub + .078f * up, hub + .099f * up, .055f, steel);
                    Bar(hub + .05f * up, hub + .06f * up, .059f, brass);
                }
            }
            var mesh = new Mesh
            {
                name = glass ? finished ? "Glass tongs with Clearpane" : "Glass tongs" : "Flint mallet",
                hideFlags = HideFlags.DontSave
            };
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
