using System.Collections.Generic;
using Blockiverse.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Object = UnityEngine.Object;

namespace Blockiverse.VR
{
    // A single passive mark in the same final pass as the pointer guide. The hit
    // supplies a world point only. There is no dependency on the target's type,
    // sorting order, collider dimensions, UI toolkit, or screen lifecycle.
    internal sealed class PointerReticle
    {
        const float AngularSize = .012f;
        Transform root;
        Mesh mesh;
        Material material;
        readonly List<Vector3> positions = new(20);
        readonly List<Vector3> uv = new(20);
        readonly List<int> triangles = new(30);
        Vital showing;
#if UNITY_EDITOR || DEBUG
        internal Vector3? Endpoint => root != null && root.gameObject.activeInHierarchy ? root.position : null;
#endif

        public void Draw(XRRayInteractor ray, BlockiverseControllerRole hand, Transform eye,
            Vector3 point, Vital low, bool actionable)
        {
            Vector3 toHit = point - eye.position;
            if (toHit.sqrMagnitude < .0001f || Vector3.Dot(toHit, eye.forward) <= 0f)
            {
                Hide();
                return;
            }
            if (root == null) Create(ray, hand);
            if (showing != low) Rebuild(low);

            // A constant visual angle, with the centre exactly at the resolved hit.
            // A light centre and a dark keyline work against both paper and stone.
            root.SetPositionAndRotation(point, Quaternion.LookRotation(toHit, eye.up));
            float size = AngularSize * (actionable ? 1.25f : 1f);
            root.localScale = Vector3.one * Mathf.Clamp(toHit.magnitude * size, .004f, .045f);
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            if (root != null) Object.Destroy(root.gameObject);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
            root = null;
            mesh = null;
            material = null;
        }

        void Create(XRRayInteractor ray, BlockiverseControllerRole hand)
        {
            var node = new GameObject(hand + " pointer hit") { layer = BlockiverseProject.InteractionLayerIndex };
            SceneManager.MoveGameObjectToScene(node, ray.gameObject.scene);
            root = node.transform;
            mesh = new Mesh { name = "Pointer and vital marks" };
            material = new Material(Resources.Load<Shader>("PointerReticle"));
            var surface = node.AddComponent<MeshRenderer>();
            surface.sharedMaterial = material;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            surface.lightProbeUsage = LightProbeUsage.Off;
            surface.reflectionProbeUsage = ReflectionProbeUsage.Off;
            surface.sortingOrder = 32760;
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            Rebuild(Vital.None);
        }

        void Rebuild(Vital low)
        {
            showing = low;
            positions.Clear();
            uv.Clear();
            triangles.Clear();
            AddMark(0, 0, .5f);
            float x = 1.65f;
            for (int bit = 0; bit < 4; ++bit)
            {
                if (((int)low & (1 << bit)) == 0) continue;
                AddMark(bit + 1, x, .96f);
                x += 1.94f;
            }
            mesh.Clear();
            mesh.SetVertices(positions);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
        }

        void AddMark(int kind, float x, float radius)
        {
            int start = positions.Count;
            Corner(-1, -1);
            Corner(-1, 1);
            Corner(1, 1);
            Corner(1, -1);
            triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
            triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);

            void Corner(int u, int v)
            {
                positions.Add(new Vector3(x + u * radius, v * radius));
                uv.Add(new Vector3(u, v, kind));
            }
        }
    }
}
