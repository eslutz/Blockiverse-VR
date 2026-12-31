using System.Collections;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class NpcWorkshopRigTests
    {
        [TestCase(NpcKind.Nell)]
        [TestCase(NpcKind.Lamptender)]
        [TestCase(NpcKind.Tuftback)]
        public void NearbyOutdoorBodiesCanShareTheMainShadowMap(NpcKind kind)
        {
            var art = new NpcRigArt(kind, 0, 0);
            Assert.That(art.Surface.FindPass("ShadowCaster"), Is.GreaterThanOrEqualTo(0));
            Assert.That(NpcWorldPresenter.CanCastShadow(kind, 0, 1), Is.True);
            Assert.That(NpcWorldPresenter.CanCastShadow(kind, 0, .5f), Is.False);
            Assert.That(NpcWorldPresenter.CanCastShadow(kind, 1, 1), Is.False);
            Assert.That(NpcWorldPresenter.CanCastShadow(kind, 2, 1), Is.False);
        }

        [Test]
        public void SleepingClothesAreAvailableForEveryResidentAndHairStyle()
        {
            foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
            {
                if (!kind.Worker() && !kind.Named()) continue;
                for (int style = 0; style < kind.AppearanceCount(); ++style)
                for (int lod = 0; lod < 3; ++lod)
                {
                    var art = new NpcRigArt(kind, style, lod);
                    Assert.That(art.Sleeping, Is.Not.Null, $"{kind} {style} LOD {lod}");
                    Assert.That(art.Sleeping.bindposeCount, Is.EqualTo(art.Mesh.bindposeCount));
                    Assert.That(art.Sleeping.vertexCount, Is.LessThan(art.Mesh.vertexCount));
                    if (kind != NpcKind.Nell || !art.Mesh.isReadable) continue;
                    foreach (var mesh in new[] { art.Mesh, art.Sleeping })
                    {
                        var faces = mesh.triangles;
                        int ring = faces[0], caps = 0;
                        for (int i = 0; i < faces.Length; i += 3)
                            if (faces[i] < ring && faces[i + 1] < ring && faces[i + 2] < ring) caps++;
                        Assert.That(caps, Is.EqualTo(ring - 3), $"Nell's chin at LOD {lod}");
                    }
                }
            }
        }

        [Test]
        public void WalkingAnimalClearanceEnclosesAllAuthoredLongitudinalBounds()
        {
            foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
            {
                if (NpcCatalog.Get(kind).Family != NpcFamily.Land) continue;
                var shape = new NpcFootprint(kind, NpcAction.Idle);
                for (int lod = 0; lod < 3; lod++)
                {
                    var bounds = new NpcRigArt(kind, 0, lod).Mesh.bounds;
                    float half = shape.Horizontal ? shape.Length * .5f : .5f;
                    Assert.That(bounds.min.z, Is.GreaterThanOrEqualTo(shape.Forward - half), $"{kind} rear LOD {lod}");
                    Assert.That(bounds.max.z, Is.LessThanOrEqualTo(shape.Forward + half), $"{kind} front LOD {lod}");
                }
            }
        }

        [TestCase(NpcKind.Della, false)]
        [TestCase(NpcKind.Nell, false)]
        [TestCase(NpcKind.Mara, true)]
        public void ARecliningBodyReceivesLightFromTheFootEndOfItsActualBed(NpcKind kind, bool roll)
        {
            var host = new GameObject("Sleeper light");
            try
            {
                host.AddComponent<WorldTimeClock>();
                var manager = host.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(width: 16, height: 32, depth: 16, chunkSize: 16, seed: 6401, groundHeight: 4);
                var world = new VoxelWorld(settings.Bounds, settings.ChunkSize, settings.Seed);
                var head = new BlockPosition(6, 4, 8);
                int step = roll ? -1 : 1;
                var foot = new BlockPosition(6, 4, 8 + step);
                world.SetBlock(head, roll ? BlockRegistry.Bedroll : BlockRegistry.WoodenBed);
                if (!roll) world.SetBlock(foot, BlockRegistry.WoodenBedFoot);
                manager.InitializeGeneratedWorld(BlockRegistry.CreateDefault(), settings, world, CreativeWorldGenerationPreset.FlatCreative);
                var view = new NpcView(1, kind, new BlockPosition(5, 4, 8), NpcAction.Sleep, 2, 0, 10, 0, furniture: 2);
                Assert.That(NpcWorldPresenter.ActorLight(manager, view).y, Is.Zero);
                world.SetBlock(new BlockPosition(6, 5, 8 + step * 2), BlockRegistry.LumenLamp);
                var pool = manager.PresentationLight(new BlockPosition(foot.X, 5, foot.Z)).y;
                Assert.That(Mathf.Abs(pool), Is.GreaterThan(0));
                Assert.That(Mathf.Abs(NpcWorldPresenter.ActorLight(manager, view).y), Is.GreaterThanOrEqualTo(Mathf.Abs(pool)));
                world.SetBlock(foot, BlockRegistry.Table);
                Assert.That(NpcWorldPresenter.ActorLight(manager, view), Is.EqualTo(manager.PresentationLight(view.Feet)));
            }
            finally { Object.Destroy(host); }
        }

        static IEnumerable ResidentAndWorkerKinds()
        {
            foreach (NpcKind kind in System.Enum.GetValues(typeof(NpcKind)))
                if (kind.Named() || kind.Worker()) yield return kind;
        }

        [TestCaseSource(nameof(ResidentAndWorkerKinds))]
        public void SleeperSupportsTheHeadAboveThePillowAndRestsBothWrists(NpcKind kind)
        {
            var rig = new NpcRig(null);
            try
            {
                var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 77);
                var approach = new BlockPosition(2, 1, 3);
                world.SetBlock(new BlockPosition(3, 1, 3), BlockRegistry.WoodenBed);
                world.SetBlock(new BlockPosition(3, 1, 4), BlockRegistry.WoodenBedFoot);
                var sleep = new NpcView(1, kind, approach, NpcAction.Sleep, 2, 0, 10, 0, furniture: 2);
                for (int lod = 0; lod < 3; lod++)
                {
                    rig.SetModel(new NpcRigArt(kind, 0, lod));
                    rig.UpdateView(sleep, 0, world);
                    rig.Animate(1, 1);
                    var bones = rig.Skin.bones;
                    Assert.That(rig.HeadPosition.y, Is.GreaterThan(1f + 10.3f / 16), $"{kind} neck at LOD {lod}");
                    foreach (var ankle in new[] { NpcRigArt.Joint.LeftAnkle, NpcRigArt.Joint.RightAnkle })
                    {
                        float above = bones[(int)ankle].position.y - 1 - FurnitureGeometry.MattressTop / 16;
                        Assert.That(above, Is.InRange(.05f, .1f), $"{kind} {ankle} at LOD {lod}");
                    }
                    foreach (var wrist in new[] { NpcRigArt.Joint.LeftWrist, NpcRigArt.Joint.RightWrist })
                    {
                        var hand = bones[(int)wrist];
                        Assert.That(hand.position.y, Is.InRange(1.559f, 1.64f), $"{kind} {wrist} at LOD {lod}");
                        Assert.That(Mathf.Abs(hand.position.x - 3.5f), Is.InRange(.19f, .394f));
                    }
                }
                world.SetBlock(new BlockPosition(3, 1, 4), BlockRegistry.Air);
                rig.UpdateView(sleep, 2, world);
                rig.Animate(3, 1);
                Assert.That(rig.Root.up.y, Is.GreaterThan(.99f));
                Assert.That(rig.HeadPosition.y, Is.GreaterThan(2f));
            }
            finally { Object.Destroy(rig.Root.gameObject); }
        }

        [TestCase(NpcKind.Nell)]
        [TestCase(NpcKind.Lamptender)]
        public void ResidentsReachTheBedBeforeRecliningAndHoverLeavesGroundedPropsStill(NpcKind kind)
        {
            var actor = new NpcRig(null);
            try
            {
                var art = new NpcRigArt(kind, 0, 0);
                actor.SetModel(art);
                var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 77);
                var approach = new BlockPosition(2, 1, 3);
                world.SetBlock(new BlockPosition(3, 1, 3), BlockRegistry.WoodenBed);
                world.SetBlock(new BlockPosition(3, 1, 4), BlockRegistry.WoodenBedFoot);
                var awake = new NpcView(1, kind, approach, NpcAction.Idle, 2, 0, 10, 0);
                var asleep = new NpcView(1, kind, approach, NpcAction.Sleep, 2, 0, 10, 0, furniture: 2);
                actor.UpdateView(awake, 0, world, 0);
                actor.UpdateView(asleep, 1, world, 20);
                for (int i = 0; i <= 60; ++i)
                {
                    actor.Animate(1 + i / 60f, 1 / 60f);
                    if (i < 15) Assert.That(actor.Root.up.y, Is.GreaterThan(.99f));
                    Assert.That(actor.HeadPosition.z, Is.GreaterThan(3.14f), $"Headboard at frame {i}");
                }
                Assert.That(actor.Root.position.y, Is.EqualTo(1.65f).Within(.015f));
                Assert.That(Vector3.Dot(actor.Root.up, Vector3.back), Is.GreaterThan(.99f));
                var bones = actor.Skin.bones;
                foreach (var joint in new[] { NpcRigArt.Joint.LeftWrist, NpcRigArt.Joint.RightWrist })
                    Assert.That(bones[(int)joint].position.y, Is.LessThan(actor.Root.position.y + .26f));
                var prop = actor.Root.GetComponentInChildren<MeshRenderer>();
                Assert.That(prop, Is.Not.Null);
                Assert.That(prop.bounds.min.y, Is.EqualTo(1.01f).Within(.01f));
                Assert.That(actor.Skin.sharedMesh, Is.SameAs(art.Sleeping));
                Assert.That(prop.enabled, Is.EqualTo(kind == NpcKind.Nell));
                if (kind == NpcKind.Nell)
                    Assert.That(Vector3.Dot(prop.transform.up, Vector3.up), Is.GreaterThan(.999f));
                var chest = bones[(int)NpcRigArt.Joint.Back];
                float before = chest.position.y;
                var skull = bones[(int)NpcRigArt.Joint.Head];
                var contact = new Vector3(0, .1f, -NpcRigArt.HeadSupport - art.Pivots[(int)NpcRigArt.Joint.Head].z);
                float pillow = 1 + (FurnitureGeometry.MattressTop + FurnitureGeometry.PillowRise) / 16;
                Assert.That(skull.TransformPoint(contact).y, Is.EqualTo(pillow).Within(.002f));
                actor.Animate(2.86f, .86f);
                Assert.That(Mathf.Abs(chest.position.y - before), Is.GreaterThan(.0001f));
                Assert.That(skull.TransformPoint(contact).y, Is.EqualTo(pillow).Within(.002f));
                var point = prop.bounds.center;
                var head = actor.HeadPosition;
                actor.Attend(kind, actor.Root.position + Vector3.right, 2.9f, .5f, NpcMood.Angry, true, true, .02f);
                Assert.That(actor.HeadPosition, Is.EqualTo(head));
                Assert.That(prop.bounds.center, Is.EqualTo(point));
                actor.UpdateView(awake, 3, world, 60);
                actor.Animate(3.2f, .2f);
                Assert.That(actor.Root.position.x, Is.GreaterThan(3f), "Should rise before leaving the bed");
                actor.Animate(3.6f, .4f);
                Assert.That(actor.Root.up.y, Is.GreaterThan(.99f));
                Assert.That(actor.Root.position.x, Is.EqualTo(2.5f).Within(.01f));
                Assert.That(prop.transform.localPosition.sqrMagnitude, Is.LessThan(.00001f));
                Assert.That(prop.enabled, Is.True);
                Assert.That(actor.Skin.sharedMesh, Is.SameAs(art.Mesh));
            }
            finally { Object.Destroy(actor.Root.gameObject); }
        }

        [Test]
        public void TalkTopicsHoverAndLeaveKeepFeetPlantedAndSeatedPropsOnTheSurface()
        {
            var actor = new NpcRig(null);
            try
            {
                const NpcKind kind = NpcKind.Nell;
                actor.SetModel(new NpcRigArt(kind, 0, 0));
                var world = new VoxelWorld(new WorldBounds(16, 8, 16), 8, 77);
                var feet = new BlockPosition(2, 1, 2);
                world.SetBlock(new BlockPosition(3, 1, 2), BlockRegistry.Bench);
                var viewer = new Vector3(4, 2.4f, 3);
                foreach (bool seated in new[] { false, true })
                {
                    byte furniture = seated ? (byte)2 : (byte)0;
                    var normal = new NpcView(1, kind, feet, seated ? NpcAction.Sit : NpcAction.Idle,
                        0, 0, 10, 0, furniture: furniture);
                    actor.UpdateView(normal, 0, world, 0);
                    actor.Animate(1, 1);
                    var root = actor.Root.position;
                    var rotation = actor.Root.rotation;
                    var prop = actor.Root.GetComponentInChildren<MeshRenderer>();
                    var anchor = prop.bounds.center;
                    for (int i = 0; i < 90; ++i)
                    {
                        float t = 1 + i / 72f;
                        bool talking = i >= 25 && i < 65;
                        var sample = talking && !seated ? new NpcView(1, kind, feet, NpcAction.Talk, 2, 0, 10, 0) : normal;
                        actor.UpdateView(sample, t, world, 20 + i / 4);
                        actor.Move(t, 1 / 72f);
                        if (talking)
                            actor.Converse(kind, viewer, t, .4f, NpcMood.Grateful,
                                i < 45 ? "nod" : "wave", .7f, 1 / 72f);
                        else if (i < 25)
                            actor.Attend(kind, viewer, t, .4f, NpcMood.Calm, true, false, 1 / 72f);
                        else actor.PoseBody(t, 1 / 72f);
                        Assert.That(actor.Root.position, Is.EqualTo(root));
                        Assert.That(Quaternion.Angle(rotation, actor.Root.rotation), Is.LessThan(.01f));
                        if (seated) Assert.That(Vector3.Distance(anchor, prop.bounds.center), Is.LessThan(.001f));
                    }
                    TestContext.Progress.WriteLine($"Talk feet={feet} displayed={root} aim={viewer} seated={seated} " +
                        $"prop={prop.transform.parent.name} anchor={anchor} hz=72 frames=90");
                }
            }
            finally { Object.Destroy(actor.Root.gameObject); }
        }

        [Test]
        public void ASpeakerTurnsOnceToAListenerBehindAndThenKeepsTheFeetPlanted()
        {
            var actor = new NpcRig(null);
            try
            {
                const NpcKind kind = NpcKind.Nell;
                actor.SetModel(new NpcRigArt(kind, 0, 0));
                var feet = new BlockPosition(2, 1, 2);
                NpcView View(NpcAction action, byte facing) => new(1, kind, feet, action, facing, 0, 10, 0);
                actor.UpdateView(View(NpcAction.Work, 0), 0, sampleTick: 0);
                actor.Animate(1, 1);
                var root = actor.Root.position;
                var listener = new Vector3(2.5f, 2.6f, .5f);
                for (int i = 0; i < 144; ++i)
                {
                    float t = 1 + i / 72f;
                    // Crossing the edge between two headings cannot shuffle the feet again.
                    byte facing = i < 72 ? (byte)4 : (byte)(3 + i / 4 % 3);
                    actor.UpdateView(View(NpcAction.Talk, facing), t, sampleTick: 20 + i / 4);
                    actor.Move(t, 1 / 72f);
                    actor.Converse(kind, listener, t, .4f, NpcMood.Calm, "nod", .7f, 1 / 72f);
                    Assert.That(actor.Root.position, Is.EqualTo(root));
                    if (i >= 48)
                        Assert.That(Vector3.Angle(actor.Root.forward, Vector3.back), Is.LessThan(.01f), $"Frame {i}");
                }
            }
            finally { Object.Destroy(actor.Root.gameObject); }
        }

        [Test]
        public void KateSwingsBothArmsAndTracksAuthoritativeCadenceAcrossRepeatedSamples()
        {
            var actor = new NpcRig(null);
            try
            {
                const NpcKind kind = NpcKind.Kate;
                actor.SetModel(new NpcRigArt(kind, 0, 0));
                NpcView Step(int z) => new(1, kind, new BlockPosition(3, 1, z), NpcAction.Walk, 0, 0, 10, 0);
                actor.UpdateView(Step(1), 0, sampleTick: 0);
                actor.UpdateView(Step(2), .6f, sampleTick: 12);
                actor.Animate(1.2f, .6f);
                var bones = actor.Skin.bones;
                var left = bones[(int)NpcRigArt.Joint.LeftArm];
                var right = bones[(int)NpcRigArt.Joint.RightArm];
                var arms = Vector2.zero;
                var startLeft = left.localRotation;
                var startRight = right.localRotation;
                int contacts = 0;
                for (int i = 0; i <= 36; i++)
                {
                    float t = 1.2f + i / 60f;
                    actor.UpdateView(Step(3), t, sampleTick: 24);
                    actor.Animate(t, 1 / 60f);
                    if (actor.StepContact) contacts++;
                    arms.x = Mathf.Max(arms.x, Quaternion.Angle(startLeft, left.localRotation));
                    arms.y = Mathf.Max(arms.y, Quaternion.Angle(startRight, right.localRotation));
                    Assert.That(actor.Root.position.z, Is.EqualTo(2.5f + i / 36f).Within(.001f));
                }
                Assert.That(arms.x, Is.GreaterThan(10));
                Assert.That(arms.y, Is.GreaterThan(10));
                Assert.That(contacts, Is.EqualTo(2));
                TestContext.Progress.WriteLine($"Kate cell={Step(3).Feet} root={actor.Root.position} gait=1.67m/s " +
                    $"age=0.6s arms={arms} contacts={contacts}");
            }
            finally { Object.Destroy(actor.Root.gameObject); }
        }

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
