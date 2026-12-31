using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Npc;
using Blockiverse.Voxel;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class TeleportLandingPlayModeTests
    {
        public sealed class OtherPlayer : MonoBehaviour, ITeleportOccupancy
        {
            public PlayerCapsule? Body { get; set; }
            public bool Occupied(in PlayerCapsule destination) =>
                Body is { } other && destination.Intersects(other);
        }

        [UnityTest]
        public IEnumerator LandingChecksTheSameActorPlayerAndLoadedSurfaceAfterPreview()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var rig = new GameObject("Aim");
            var slab = new GameObject("Ground") { layer = BlockiverseProject.InteractionLayerIndex };
            var resident = new GameObject("Tuftback");
            try
            {
                var eye = new GameObject("Eye");
                eye.transform.SetParent(rig.transform, false);
                eye.AddComponent<Camera>().fieldOfView = 95f;
                var body = rig.AddComponent<CharacterController>();
                BlockiverseInputRig.ConfigureCharacterController(body);
                var other = rig.AddComponent<OtherPlayer>();
                var ray = rig.AddComponent<XRRayInteractor>();
                var ground = slab.AddComponent<BoxCollider>();
                ground.size = new Vector3(10, 1, 10);
                slab.transform.position = new Vector3(4, .5f, 4);
                var target = slab.AddComponent<VoxelChunkTarget>();
                target.Configure(new VoxelWorld(new WorldBounds(16, 8, 16), 8, 77));
                var point = new Vector3(4.5f, 1, 4.5f);
                rig.transform.position = point - Vector3.forward * 3;
                Physics.SyncTransforms();
                Assert.That(ground.Raycast(new Ray(point + Vector3.up, Vector3.down), out var hit, 2), Is.True);
                foreach (float height in new[] { .8f, 1.1f, 1.7f, 2.1f })
                {
                    eye.transform.localPosition = Vector3.up * height;
                    eye.transform.LookAt(point);
                    Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out var landing), Is.True);
                    Assert.That(Vector3.Distance(point, landing), Is.LessThan(.001f));
                }
                other.Body = new PlayerCapsule(point.x + .5f, 1, point.z, PlayerCapsule.CrouchHeight);
                Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out _), Is.False, "Player crossed");
                other.Body = new PlayerCapsule(point.x + .65f, 1, point.z, PlayerCapsule.StandingHeight);
                Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out _), Is.True, "Adjacent player");
                resident.transform.position = point;
                var contact = NpcContactBody.Attach(resident.transform);
                contact.Bind(new NpcView(1, NpcKind.Tuftback, default, NpcAction.Walk, 0, 0, 1, 0));
                Physics.SyncTransforms();
                Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out _), Is.False, "Actor crossed");
                resident.SetActive(false);
                Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out _), Is.True, "Actor moved away");
                target.Configure(null);
                Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out _), Is.False, "Unloaded");
                target.Configure(new VoxelWorld(new WorldBounds(16, 8, 16), 8, 77));
                hit.normal = Vector3.right;
                Assert.That(VoxelTeleportationArea.TryAimLanding(ray, hit, out _), Is.False, "Vertical face");
            }
            finally
            {
                Object.DestroyImmediate(resident);
                Object.DestroyImmediate(slab);
                Object.DestroyImmediate(rig);
            }
        }

        [TestCase(.8f)]
        [TestCase(1.1f)]
        [TestCase(1.7f)]
        [TestCase(2.1f)]
        public void LevelProjectileReachesVisibleGroundWithAClearBend(float height)
        {
            float time = Mathf.Sqrt(2 * height / BlockiverseRayDefaults.TeleportAcceleration);
            float reach = time * BlockiverseRayDefaults.TeleportSpeed;
            float midHeight = height - .5f * BlockiverseRayDefaults.TeleportAcceleration * time * time * .25f;
            Assert.That(reach, Is.EqualTo(time * 8.5f * 1.5f).Within(.001f));
            Assert.That(midHeight - height / 2, Is.GreaterThan(.18f));
        }

        [UnityTest]
        public IEnumerator TiltedTeleportExtendsHorizontalTravelOnlyAndHonorsLandingLimits()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var rig = new GameObject("Treetop");
            var slab = new GameObject("Landing") { layer = BlockiverseProject.InteractionLayerIndex };
            try
            {
                var eye = new GameObject("Eye").AddComponent<Camera>();
                eye.transform.SetParent(rig.transform, false);
                eye.transform.localPosition = Vector3.up * 2.1f;
                var body = rig.AddComponent<CharacterController>();
                BlockiverseInputRig.ConfigureCharacterController(body);
                var aim = new GameObject("Tracked aim").transform;
                aim.SetParent(rig.transform, false);
                var launch = new GameObject("Launch").transform;
                launch.SetParent(aim, false);
                var ray = rig.AddComponent<XRRayInteractor>();
                BlockiverseRayDefaults.ConfigureTeleportRay(ray, aim, BlockiverseProject.VoxelGroundLayerMask);
                Assert.That(ray.additionalGroundHeight, Is.EqualTo(16f));
                foreach (float height in new[] { .8f, 1f, 1.7f })
                foreach (float elevation in new[] { -45f, -20f, 0f, 30f, 45f })
                {
                    aim.SetPositionAndRotation(Vector3.up * height, Quaternion.Euler(-elevation, 34f, 17f));
                    var old = aim.forward * 8.5f;
                    BlockiverseRayDefaults.AlignTeleportRay(ray, aim, launch);
                    var velocity = ray.rayOriginTransform.forward * ray.velocity;
                    Assert.That(ray.rayOriginTransform.position, Is.EqualTo(aim.position));
                    Assert.That(velocity.y, Is.EqualTo(old.y).Within(.0001f));
                    Assert.That(velocity.x, Is.EqualTo(old.x * 1.5f).Within(.0001f));
                    Assert.That(velocity.z, Is.EqualTo(old.z * 1.5f).Within(.0001f));
                    float Reach(Vector3 v)
                    {
                        float g = ray.acceleration;
                        float t = (v.y + Mathf.Sqrt(v.y * v.y + 2f * g * height)) / g;
                        return new Vector2(v.x, v.z).magnitude * t;
                    }
                    Assert.That(Reach(velocity), Is.EqualTo(Reach(old) * 1.5f).Within(.001f));
                }

                aim.SetPositionAndRotation(Vector3.up, Quaternion.Euler(-30, 0, 0));
                BlockiverseRayDefaults.AlignTeleportRay(ray, aim, launch);
                var box = slab.AddComponent<BoxCollider>();
                bool Allowed(float top)
                {
                    Vector3 target = new(0, top, 4);
                    slab.transform.position = target - Vector3.up * .5f;
                    eye.transform.LookAt(target);
                    Physics.SyncTransforms();
                    Assert.That(box.Raycast(new Ray(target + Vector3.up, Vector3.down), out var hit, 2), Is.True);
                    return VoxelTeleportationArea.TryAimLanding(ray, hit, out _);
                }
                // The old 30° launch rose 0.753 m from the controller.
                Assert.That(Allowed(1.75f), Is.True);
                Assert.That(Allowed(1.8f), Is.False);
                Assert.That(Allowed(-16f), Is.True);
                Assert.That(Allowed(-16.1f), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(slab);
                Object.DestroyImmediate(rig);
            }
        }

        [UnityTest]
        public IEnumerator AStepChecksHeightHeadroomAndInterveningWalls()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var rig = new GameObject("Step");
            var head = new GameObject("Eye");
            head.transform.SetParent(rig.transform, false);
            head.AddComponent<Camera>();
            head.transform.localPosition = Vector3.up * 1.7f;
            head.transform.localRotation = Quaternion.Euler(25, 90, 0);
            var body = rig.AddComponent<CharacterController>();
            BlockiverseInputRig.ConfigureCharacterController(body);
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.layer = BlockiverseProject.InteractionLayerIndex;
            box.transform.localScale = new Vector3(.78f, 1, 2);
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer = BlockiverseProject.InteractionLayerIndex;
            wall.transform.localScale = new Vector3(.06f, 2, 2);
            wall.SetActive(false);
            try
            {
                bool Place(float floor)
                {
                    box.transform.position = new Vector3(-.8f, floor - .5f, 0);
                    Physics.SyncTransforms();
                    return VoxelTeleportationArea.TryStep(body, Vector2.down, null, out _);
                }
                Assert.That(Place(-1.2f), Is.False);
                Assert.That(Place(-1f), Is.True);
                Assert.That(Place(1f), Is.True);
                Assert.That(Place(1.2f), Is.False);
                Assert.That(Place(0f), Is.True);
                wall.SetActive(true);
                wall.transform.position = new Vector3(-.4f, 1, 0);
                Assert.That(Place(0f), Is.False);
                wall.transform.position = new Vector3(-.8f, 2.4f, 0);
                Assert.That(Place(0f), Is.False);
                wall.SetActive(false);
                box.SetActive(false);
                Assert.That(Place(0f), Is.False);
            }
            finally
            {
                Object.DestroyImmediate(rig);
                Object.DestroyImmediate(box);
                Object.DestroyImmediate(wall);
            }
        }

        [UnityTest]
        public IEnumerator SurfaceStepsRequireALiveEnabledRigAndSupportingGround()
        {
            yield return BlockiversePlayModeSceneTestUtility.LoadEmptyPhysicsScene();
            var map = new GameObject("Footstep world");
            var player = new GameObject("Step feedback");
            var clip = AudioClip.Create("Contact step", 4800, 1, 48000, false);
            try
            {
                SwimRigFixture.CreateWorldWithADeepPool(map);
                var body = player.AddComponent<CharacterController>();
                BlockiverseInputRig.ConfigureCharacterController(body);
                var audio = player.AddComponent<BlockiverseAudioCuePlayer>();
                audio.ConfigureFootstepClips(clip);
                var feet = player.AddComponent<BlockiverseLocomotionFeedback>();
                feet.Configure(body, audio, world: map.GetComponent<CreativeWorldManager>());
                int steps = 0;
                audio.CuePlayed += (cue, _) => { if (cue == BlockiverseAudioCue.Footstep) ++steps; };

                int Step(Vector3 position)
                {
                    steps = 0;
                    player.transform.position = position;
                    Physics.SyncTransforms();
                    feet.PlaySurfaceStep();
                    return steps;
                }

                var grass = new Vector3(10.5f, 1.03f, 10.5f);
                Assert.That(Step(grass), Is.EqualTo(1));
                int deepWater = Step(new Vector3(4.5f, 9.02f, 4.5f));
                int midair = Step(grass + Vector3.up * 2f);
                feet.enabled = false;
                int disabled = Step(grass);
                feet.enabled = true;
                int resumed = Step(grass);
                Object.DestroyImmediate(map);
                int detached = Step(grass);
                Assert.That((deepWater, midair, disabled, resumed, detached), Is.EqualTo((0, 0, 0, 1, 0)),
                    "Only the resumed dry contact has a supporting floor and a live listener.");
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(clip);
                if (map != null)
                    Object.DestroyImmediate(map);
            }
        }

        [UnityTest]
        public IEnumerator ArrivalUsesTheNewGroundAndDoesNotPlayASecondEntryOverDeepWater()
        {
            var map = new GameObject("Landing world");
            var player = new GameObject("Arrival feedback");
            var clip = AudioClip.Create("Landing step", 4800, 1, 48000, false);
            try
            {
                SwimRigFixture.CreateWorldWithADeepPool(map);
                var body = player.AddComponent<CharacterController>();
                BlockiverseInputRig.ConfigureCharacterController(body);
                var settings = player.AddComponent<BlockiverseFeedbackSettings>();
                var pool = player.AddComponent<BlockiverseVfxPool>();
                var vfx = player.AddComponent<BlockiverseVfxCuePlayer>();
                vfx.Configure(pool, settings);
                var audio = player.AddComponent<BlockiverseAudioCuePlayer>();
                audio.ConfigureFootstepClips(clip);
                var feet = player.AddComponent<BlockiverseLocomotionFeedback>();
                feet.Configure(body, audio, world: map.GetComponent<CreativeWorldManager>());
                int steps = 0;
                audio.CuePlayed += (cue, _) =>
                {
                    if (cue == BlockiverseAudioCue.Footstep)
                        ++steps;
                };

                player.transform.position = new Vector3(10f, 1.03f, 10f);
                Physics.SyncTransforms();
                feet.PlayTeleportArrival();
                Assert.That(steps, Is.EqualTo(1));
                Assert.That(pool.PlayCount, Is.EqualTo(1));
                var particles = player.GetComponentsInChildren<ParticleSystem>();
                var samples = new ParticleSystem.Particle[16];
                Assert.That(particles[0].GetParticles(samples), Is.EqualTo(10));
                for (int i = 0; i < 10; ++i)
                {
                    var offset = samples[i].position - player.transform.position;
                    Assert.That(offset.y, Is.InRange(0f, .06f));
                    Assert.That(new Vector2(offset.x, offset.z).magnitude, Is.EqualTo(.16f).Within(.001f));
                    Assert.That(samples[i].startLifetime, Is.EqualTo(.3f).Within(.001f));
                }
                particles[0].Simulate(.35f, false, false, false);
                Assert.That(particles[0].particleCount, Is.Zero);

                settings.ReduceEffects = true;
                feet.PlayTeleportArrival();
                Assert.That(particles[1].particleCount, Is.EqualTo(5));
                pool.StopEnvironment();
                Assert.That(particles[1].particleCount, Is.Zero);
                player.transform.position = new Vector3(4.5f, 9.02f, 4.5f);
                Physics.SyncTransforms();
                feet.PlayTeleportArrival();
                Assert.That(steps, Is.EqualTo(2), "Swim entry owns the splash.");
                Assert.That(pool.PlayCount, Is.EqualTo(2), "Deep water cannot kick up dust.");

                // Reuse the same particle slot for a conventional burst.
                for (int i = 2; i <= pool.PrewarmedCount; ++i)
                    vfx.PlayCue(BlockiverseVfxCue.BlockPlacePuff, Vector3.zero);
                Assert.That(particles[0].emission.enabled, Is.True);
                particles[0].Simulate(.05f, false, false, false);
                Assert.That(particles[0].particleCount, Is.EqualTo(4));
                yield return null;
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(clip);
                Object.DestroyImmediate(map);
            }
        }
    }
}
