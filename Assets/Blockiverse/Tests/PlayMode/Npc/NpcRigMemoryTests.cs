#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class NpcRigMemoryTests
    {
        // Exercise the player's upload path on copies. Other editor checks and
        // the character authoring tools still need the imported vertex arrays.
        [UnityTest]
        public IEnumerator ReleasingCpuCopyPreservesEveryPosedVertexAndJoint()
        {
            var root = new GameObject("Field mesh upload check");
            var rig = new NpcRig(root.transform);
            var baked = new Mesh();
            var before = new List<Vector3>();
            var after = new List<Vector3>();
            long readable = 0, uploaded = 0;
            int samples = 0;
            try
            {
                foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
                {
                    for (int look = 0; look < kind.AppearanceCount(); look++)
                    for (int level = 0; level < 3; level++)
                    {
                        var art = new NpcRigArt(kind, look, level);
                        var copy = Object.Instantiate(art.Mesh);
                        try
                        {
                            rig.SetModel(art);
                            rig.Skin.sharedMesh = copy;
                            if (kind.Named())
                                rig.Converse(kind, new Vector3(.6f, 1.6f, 2), 1.6f, .2f,
                                    NpcMood.Delighted, "smile", .78f, .05f);
                            else
                                rig.Pose(kind, NpcAction.Walk, 1.6f, .2f, true);
                            rig.Skin.BakeMesh(baked);
                            baked.GetVertices(before);
                            Assert.That(before.Count, Is.EqualTo(copy.vertexCount));
                            readable += Profiler.GetRuntimeMemorySizeLong(copy);
                            copy.UploadMeshData(true);
                            Assert.That(copy.isReadable, Is.False);
                            uploaded += Profiler.GetRuntimeMemorySizeLong(copy);

                            // A pooled presenter can ask for the same skeleton after
                            // returning to the world. This access must remain valid.
                            var bind = copy.bindposes;
                            Assert.That(bind.Length, Is.EqualTo(art.Pivots.Length));
                            for (int i = 0; i < bind.Length; i++)
                                Assert.That(-(Vector3)bind[i].GetColumn(3), Is.EqualTo(art.Pivots[i]));
                            baked.Clear();
                            rig.Skin.BakeMesh(baked);
                            baked.GetVertices(after);
                            Assert.That(after.Count, Is.EqualTo(before.Count));
                            float maxError = 0;
                            for (int i = 0; i < before.Count; i++)
                                maxError = Mathf.Max(maxError, (before[i] - after[i]).sqrMagnitude);
                            Assert.That(maxError, Is.LessThan(1e-10f), copy.name);
                            samples++;
                        }
                        finally
                        {
                            rig.Skin.sharedMesh = null;
                            Object.Destroy(copy);
                        }
                    }
                    yield return null;
                }
                Debug.Log($"[Living World] {samples} posed meshes. Editor memory before upload {readable} bytes, " +
                    $"after upload {uploaded} bytes.");
            }
            finally
            {
                Object.Destroy(baked);
                Object.Destroy(root);
            }
        }
    }
}
#endif
