using System.Collections;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class NpcWorkshopRigTests
    {
        [TestCase(NpcKind.Bram, NpcRigArt.Joint.RightWrist, "Flint mallet")]
        [TestCase(NpcKind.Clara, NpcRigArt.Joint.LeftWrist, "Glass tongs")]
        public void PhysicalToolsFollowTheFreeWristAndRecycle(NpcKind kind, NpcRigArt.Joint hand, string name)
        {
            var actor = new NpcRig(null);
            try
            {
                actor.SetModel(new NpcRigArt(kind, 0, 0));
                NpcView Work(byte flags) => new(1, kind, default, NpcAction.Work, 0, 0, 0, flags);
                var wrist = actor.Skin.bones[(int)hand];
                actor.UpdateView(Work(0), 0);
                Assert.That(wrist.Find("Workshop tool"), Is.Null, "A social gesture must leave the tool rack alone.");
                actor.UpdateView(Work(64), 1);
                actor.Animate(1.55f, .02f);
                var tool = wrist.Find("Workshop tool");
                var mesh = tool.GetComponent<MeshFilter>();
                var renderer = tool.GetComponent<MeshRenderer>();
                Assert.That(renderer.enabled, Is.True);
                Assert.That(mesh.sharedMesh.name, Is.EqualTo(name));
                Assert.That(mesh.sharedMesh.vertexCount, Is.Positive);
                Assert.That(Vector3.Distance(tool.position, wrist.position), Is.LessThan(.12f));
                var stroke = tool.rotation;
                actor.Animate(1.96f, .02f);
                Assert.That(Quaternion.Angle(stroke, tool.rotation), Is.GreaterThan(.2f));
                actor.UpdateView(Work(192), 2);
                if (kind == NpcKind.Clara)
                    Assert.That(mesh.sharedMesh.name, Does.Contain("Clearpane"));
                actor.UpdateView(Work(0), 3);
                Assert.That(renderer.enabled, Is.False);
                actor.ReturnToPool();
                Assert.That(mesh.sharedMesh, Is.Null);
                Assert.That(renderer.sharedMaterial, Is.Null);
            }
            finally
            {
                actor.ReturnToPool();
                Object.Destroy(actor.Root.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator LeavingTheSceneReleasesToolsEvenWithoutPooling()
        {
            var actor = new NpcRig(null);
            actor.SetModel(new NpcRigArt(NpcKind.Clara, 0, 0));
            actor.UpdateView(new NpcView(1, NpcKind.Clara, default, NpcAction.Work, 0, 0, 0, 192), 0);
            var tool = actor.Skin.bones[(int)NpcRigArt.Joint.LeftWrist].Find("Workshop tool");
            var mesh = tool.GetComponent<MeshFilter>().sharedMesh;
            var palette = tool.GetComponent<MeshRenderer>().sharedMaterial;
            Object.Destroy(actor.Root.gameObject);
            yield return null;
            yield return null;
            Assert.That(mesh == null, Is.True);
            Assert.That(palette == null, Is.True);
        }

        [TestCase(NpcKind.Clara)]
        [TestCase(NpcKind.Bram)]
        public void SeatedHipsReturnToRestWhenStanding(NpcKind kind)
        {
            var actor = new NpcRig(null);
            try
            {
                actor.SetModel(new NpcRigArt(kind, 0, 0));
                actor.Pose(kind, NpcAction.Sit, 2, 1, false);
                Assert.That(actor.Skin.rootBone.localPosition.y, Is.LessThan(-.1f));
                actor.Pose(kind, NpcAction.Idle, 3, 1, false);
                Assert.That(actor.Skin.rootBone.localPosition.y, Is.EqualTo(0).Within(.001f));
            }
            finally { Object.Destroy(actor.Root.gameObject); }
        }
    }
}
