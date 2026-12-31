using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class LamptenderPoseTests
    {
        [TestCase(0, 0, false)]
        [TestCase(1, 2, false)]
        [TestCase(2, 4, false)]
        [TestCase(2, 6, false)]
        [TestCase(1, 0, true)]
        public void FlaskFollowsTheGraspReachesTheMountAndWithdraws(int height, int facing, bool post)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 6401);
            var stand = new BlockPosition(7, 2, 7);
            NpcView View(byte tick) => new(11, NpcKind.Lamptender, stand, NpcAction.Work, (byte)facing,
                0, 0, 64, refuelHeight: (byte)height, refuelTicks: tick);
            var lamp = View(0).RefuelTarget;
            world.SetBlock(lamp + new BlockPosition(0, -1, 0), post ? BlockRegistry.LanternPost : BlockRegistry.CutstoneBlock);
            world.SetBlock(lamp, BlockRegistry.Lantern);
            var host = new GameObject("Lamptender");
            var actor = new NpcRig(host.transform);
            try
            {
                actor.SetModel(new NpcRigArt(NpcKind.Lamptender, 0, 0));
                void Pose(byte tick)
                {
                    float t = tick / (float)SimulationTime.TicksPerSecond;
                    actor.UpdateView(View(tick), t, world);
                    actor.Animate(t, .1f);
                }
                Pose(0);
                var flask = actor.Root.GetComponentsInChildren<MeshFilter>()
                    .Single(f => f.sharedMesh?.name == "Lantern Oil flask");
                var hand = flask.transform.parent;
                Assert.That(hand.name, Is.EqualTo("RightWrist"));
                Vector3 start = hand.position;
                Vector3 grip = flask.transform.localPosition;
                var elbow = hand.parent;
                var shoulder = elbow.parent;
                float length = Vector3.Distance(shoulder.position, elbow.position) + Vector3.Distance(elbow.position, start);
                Pose(10);
                actor.Animate(.625f, .125f);
                var partialReach = hand.position;
                actor.UpdateView(View(10), .625f, world);
                actor.Animate(.625f, 0f);
                Assert.That(Vector3.Distance(partialReach, hand.position), Is.LessThan(.001f),
                    "The hand must not rewind when the same snapshot is redrawn.");
                Pose(35);
                Assert.That(Vector3.Distance(start, hand.position), Is.GreaterThan(.28f));
                Assert.That(Vector3.Distance(shoulder.position, hand.position), Is.LessThanOrEqualTo(length + .001f));
                Assert.That(flask.transform.localPosition, Is.EqualTo(grip));
                Assert.That(flask.GetComponent<MeshRenderer>().enabled);
                var oil = actor.Root.Find("Lamp oil stream");
                var stream = oil.GetComponent<MeshRenderer>();
                Assert.That(stream.enabled);
                var points = oil.GetComponent<MeshFilter>().sharedMesh.vertices;
                var startOil = oil.TransformPoint(points[0]);
                var endOil = oil.TransformPoint(points[points.Length - 1]);
                Assert.That(startOil.y, Is.GreaterThan(endOil.y + (post ? .02f : .04f)));
                Assert.That(Vector3.Distance(endOil, new Vector3(lamp.X + .5f, lamp.Y + (post ? .67f : .23f), lamp.Z + .5f)),
                    Is.LessThan(.077f), "The spout must pour into the cap.");
                if (height == 2 || post)
                    Assert.That(actor.Root.Find("Lamptender brass pump").GetComponent<MeshRenderer>().enabled);
                else
                    Assert.That(Vector3.Distance(startOil, flask.transform.TransformPoint(new Vector3(0,.074f,.18f))),
                        Is.LessThan(.016f));
                Pose(58);
                Assert.That(stream.enabled, Is.False);
                Assert.That(Vector3.Distance(start, hand.position), Is.LessThan(.12f));
                Pose(35);
                actor.UpdateView(new NpcView(11, NpcKind.Lamptender, stand, NpcAction.Idle, 0, 0, 0, 0), 4, world);
                Assert.That(stream.enabled || flask.GetComponent<MeshRenderer>().enabled, Is.False);
                actor.ReturnToPool();
            }
            finally { Object.DestroyImmediate(host); }
        }
    }
}
