using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.Rendering;
using Joint = Blockiverse.Gameplay.NpcRigArt.Joint;

namespace Blockiverse.Gameplay
{
    public sealed partial class NpcRig
    {
        public readonly Transform Root;
        public readonly SkinnedMeshRenderer Skin;
        readonly Transform[] joints = new Transform[(int)Joint.Count];
        readonly MaterialPropertyBlock properties = new();
        static readonly int Exposure = Shader.PropertyToID("_Exposure");
        Vector3 from, to;
        Quaternion look;
        float movedAt, moveTime, actedAt;
        bool initialized;
        NpcView view;
        NpcRigArt rig;

        public NpcRig(Transform parent)
        {
            var obj = new GameObject("Field actor");
            Root = obj.transform;
            Root.SetParent(parent, false);
            Skin = obj.AddComponent<SkinnedMeshRenderer>();
            Skin.shadowCastingMode = ShadowCastingMode.Off;
            Skin.receiveShadows = false;
            Skin.lightProbeUsage = LightProbeUsage.Off;
            Skin.reflectionProbeUsage = ReflectionProbeUsage.Off;
            Skin.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            Skin.quality = SkinQuality.Bone2;
            CreateJoints();
            Skin.bones = joints;
            Skin.rootBone = joints[0];
        }

        void CreateJoints()
        {
            for (int i = 0; i < joints.Length; i++)
            {
                var t = new GameObject(((Joint)i).ToString()).transform;
                t.SetParent(i == 0 ? Root : joints[(int)NpcRigArt.Parent[i]], false);
                joints[i] = t;
            }
        }

        public void ReturnToPool()
        {
            initialized = false;
            Skin.sharedMesh = null;
            Skin.sharedMaterial = null;
            rig = null;
            Root.gameObject.SetActive(false);
        }

        public void SetModel(NpcRigArt next)
        {
            if (rig == next) return;
            rig = next;
            Skin.sharedMesh = null;
            Skin.sharedMaterial = rig.Surface;
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i].localRotation = Quaternion.identity;
                joints[i].localScale = Vector3.one;
                joints[i].localPosition = rig.Pivots[i] - rig.Pivots[(int)NpcRigArt.Parent[i]];
            }
            Skin.sharedMesh = rig.Mesh;
            Skin.localBounds = new Bounds(Vector3.up * .93f, new Vector3(3.2f, 2.6f, 3.4f));
        }

        public void SetLight(float level)
        {
            properties.SetFloat(Exposure, Mathf.Clamp01(level));
            Skin.SetPropertyBlock(properties);
        }

        public void UpdateView(NpcView next, float time)
        {
            bool first = !initialized || view.Id != next.Id;
            if (first || next.Action != view.Action) actedAt = time;
            if (first || view.Feet != next.Feet)
            {
                from = Root.position;
                to = new Vector3(next.Feet.X + .5f, next.Feet.Y, next.Feet.Z + .5f);
                movedAt = time;
                moveTime = next.Action switch
                {
                    NpcAction.Retreat or NpcAction.Strike => .19f,
                    NpcAction.Guide or NpcAction.Stalk or NpcAction.Follow => .32f,
                    _ => .49f
                };
                if (first || (to - from).sqrMagnitude > 36) Root.position = from = to;
            }
            look = Quaternion.Euler(0, next.Facing * 45, 0);
            if (first)
            {
                Root.rotation = look;
                Root.name = NpcCatalog.Get(next.Kind).Name;
            }
            Root.localScale = Vector3.one * (next.Young ? .62f : 1);
            initialized = true;
            view = next;
        }

        public void Animate(float time, float delta)
        {
            float t = Mathf.Clamp01((time - movedAt) / moveTime);
            float lift = from == to ? 0 : Mathf.Sin(t * Mathf.PI);
            Vector3 point = Vector3.Lerp(from, to, t);
            // Step up before the foot reaches the riser, step down after clearing it.
            if (from.y != to.y)
                point.y = Mathf.Lerp(from.y, to.y, to.y > from.y ? Mathf.Min(t * 2.3f, 1) : Mathf.Max(t * 2 - 1, 0));
            point.y += lift * (view.Kind == NpcKind.Siftfoot ? .16f : .035f);
            Root.SetPositionAndRotation(point, Quaternion.RotateTowards(Root.rotation, look, delta * 540));
            Pose(view.Kind, view.Action, time + view.Id * 1.73f, time - actedAt, t < 1 && from != to);
        }

        void Rotate(Joint j, float x = 0, float y = 0, float z = 0) =>
            joints[(int)j].localRotation = Quaternion.Euler(x, y, z);

        // Joint motion stays local to the skeleton. Combat telegraphs and reactions
        // use the server phase, independent of the walk cycle and render frame rate.
        public void Pose(NpcKind kind, NpcAction action, float time, float age, bool walking) =>
            PoseFieldModel(kind, action, time, age, walking);
    }
}
