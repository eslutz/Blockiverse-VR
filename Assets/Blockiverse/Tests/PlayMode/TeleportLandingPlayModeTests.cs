using System.Collections;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class TeleportLandingPlayModeTests
    {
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
