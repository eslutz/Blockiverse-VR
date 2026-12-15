using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class MiningSwingEditModeTests
    {
        [TestCase(false, 1)]
        [TestCase(true, 0)]
        public void ContactCountsOnceAndRigMotionCannotMine(bool moveRig, int expected)
        {
            var rig = new GameObject("Tracking space");
            var grip = new GameObject("Grip").transform;
            grip.SetParent(rig.transform, false);
            var target = new GameObject("Voxel") { layer = BlockiverseProject.InteractionLayerIndex };
            try
            {
                target.transform.position = new Vector3(9.5f, 9.5f, 9.5f);
                target.AddComponent<BoxCollider>();
                target.AddComponent<VoxelChunkTarget>().Configure(new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1));
                Physics.SyncTransforms();
                var swing = new MiningSwing();
                int hits = 0;
                for (int i = 0; i < 45; i++)
                {
                    float distance = Mathf.Min(i, 18) * .015f;
                    rig.transform.position = Vector3.forward * (moveRig ? distance : 0);
                    grip.localPosition = new Vector3(9.5f, 9.5f, 8.7f + (moveRig ? 0 : distance));
                    if (!swing.Sample(grip, null, i * .01, out var hit)) continue;
                    Assert.That(hit.Cell, Is.EqualTo(new BlockPosition(9, 9, 9)));
                    Assert.That(hit.Work, Is.EqualTo(32));
                    hits++;
                }
                Assert.That(hits, Is.EqualTo(expected));
            }
            finally
            {
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(rig);
            }
        }

        [Test]
        public void GlancingContactOnlyCountsInwardTravel()
        {
            var hit = new MiningSwing.Hit(default, Vector3.zero, new Vector3(.12f, 0, .01f), Vector3.back);
            Assert.That(hit.Work, Is.Zero);
        }
    }
}
