using Oculus.Avatar2;
using UnityEngine;
using Bone = OvrAvatarHandJointType.HandJointType;

namespace Blockiverse.MetaAvatars
{
    // Static SDK pose. Only the local avatar owns these joints. Never rotate the SDK's
    // monitored skeleton, the input device or the shared object to fake finger contact.
    public struct BlockGrasp
    {
        bool prepared;
        bool applied;
        OvrAvatarEntity.AvatarState model;

        public void Set(OvrAvatarCustomHandPose pose, bool left, bool hold, OvrAvatarEntity.AvatarState state)
        {
            if (!hold)
            {
                if (applied) pose.ClearHandPose();
                applied = false;
                return;
            }
            if (applied && state == model) return;

            // The SDK reads skeleton forward in world space, but expects local bone
            // transforms. Isolate from rig yaw and scale for the synchronous upload.
            Transform wrist = pose._handPose.transform;
            var owner = wrist.parent;
            wrist.SetParent(null, false);
            try
            {
                if (!prepared)
                {
                    Prepare(pose, left);
                    prepared = true;
                }
                pose.UpdateHandPose();
                applied = true;
                model = state;
            }
            finally
            {
                wrist.SetParent(owner, false);
            }
        }

        // Use Meta's wrist-rooted hand convention: right fingers along +X, thumb
        // towards +Z, curl towards -Y. The left hand inverts all three rest axes.
        // Initialize saves the open bind pose before we close around the held cube.
        public static void Prepare(OvrAvatarCustomHandPose pose, bool left)
        {
            var root = pose._handPose.transform;
            float mirror = left ? -1f : 1f;
            var joints = new Transform[(int)Bone.Count];
            joints[(int)Bone.Wrist] = root;

            Transform Joint(Transform parent, Bone bone, Vector3 mm, Quaternion rest)
            {
                var joint = new GameObject(bone.ToString()).transform;
                joint.SetParent(parent, false);
                joint.SetLocalPositionAndRotation(mm * (.001f * mirror), rest);
                joint.gameObject.AddComponent<OvrAvatarHandJointType>().jointType = bone;
                joints[(int)bone] = joint;
                return joint;
            }

            void Finger(Bone start, Vector3 baseMm, Quaternion spread, float palm, float lower, float middle)
            {
                var meta = Joint(root, start, baseMm, spread);
                var proximal = Joint(meta, start + 1, Vector3.right * palm, Quaternion.identity);
                var intermediate = Joint(proximal, start + 2, Vector3.right * lower, Quaternion.identity);
                Joint(intermediate, start + 3, Vector3.right * middle, Quaternion.identity);
            }

            Finger(Bone.ThumbTrapezium, new Vector3(20, -12, 11), Quaternion.Euler(46, -50, -36), 25, 33, 27);
            Finger(Bone.IndexMeta, new Vector3(35, -2, 15), Quaternion.Euler(0, -7, 0), 61, 38, 24);
            Finger(Bone.MiddleMeta, new Vector3(35, 0, 3), Quaternion.identity, 60, 43, 28);
            Finger(Bone.RingMeta, new Vector3(35, -2, -11), Quaternion.Euler(0, 6, 0), 55, 39, 26);
            Finger(Bone.PinkyMeta, new Vector3(34, -9, -23), Quaternion.Euler(0, 11, 0), 49, 31, 20);
            pose.Initialize();

            void Curl(Bone first, float lower, float middle, float tip)
            {
                joints[(int)first].localRotation = Quaternion.AngleAxis(-lower, Vector3.forward);
                joints[(int)first + 1].localRotation = Quaternion.AngleAxis(-middle, Vector3.forward);
                joints[(int)first + 2].localRotation = Quaternion.AngleAxis(-tip, Vector3.forward);
            }

            // Transport the thumb's bind frame around the near corner. Swing
            // the longitudinal axis in wrist space without adding axial roll.
            // Positions and rays mirror together, including the left thumb.
            void Oppose(Bone bone, Vector3 direction)
            {
                Transform joint = joints[(int)bone];
                var axis = joint.right * mirror;
                var target = root.TransformDirection(direction * mirror);
                joint.rotation = Quaternion.FromToRotation(axis, target) * joint.rotation;
            }
            Oppose(Bone.ThumbMeta, new Vector3(.60f, -.72f, .35f));
            Oppose(Bone.ThumbProximal, new Vector3(.77f, -.60f, -.22f));
            Oppose(Bone.ThumbDistal, new Vector3(.60f, -.30f, -.74f));
            Curl(Bone.IndexProximal, 39, 51, 37);
            Curl(Bone.MiddleProximal, 38, 54, 44);
            Curl(Bone.RingProximal, 43, 54, 40);
            Curl(Bone.PinkyProximal, 49, 50, 36);
        }
    }
}
