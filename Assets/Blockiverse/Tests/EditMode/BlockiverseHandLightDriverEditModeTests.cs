using System.Reflection;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.VR;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    // The grip, garden and particle paths share the terrain's world-light terms.
    public sealed class BlockiverseHandLightDriverEditModeTests
    {
        [Test]
        public void ImpactsFollowTheWeatherAndSkyWithoutDimmingTheirAlphaTwice()
        {
            Color authored = new Color(.78f, .88f, 1, .55f);
            var noon = WorldMediumSample.Daylight;
            var night = new WorldMediumSample(LightingCycleEvaluator.Evaluate(.75f), .8f);
            var clear = noon.ParticleTint(authored, 1f, true);
            var shade = noon.ParticleTint(authored, .25f, true);
            var dark = night.ParticleTint(authored, .25f, true);
            var streak = night.ParticleTint(authored, .25f, false);
            Assert.That(clear.b, Is.GreaterThan(shade.b));
            Assert.That(shade.b, Is.GreaterThan(dark.b));
            Assert.That(streak.b, Is.GreaterThan(dark.b));
            Assert.That(dark.a, Is.EqualTo(clear.a));
            Assert.That(dark, Is.EqualTo(night.ParticleTint(authored, .25f, true)));
        }

        [Test]
        public void EveryPlayerSeesTheSameHandColour()
        {
            // There used to be an owner/remote split. It disambiguated nothing -- your own hands
            // are always the pair attached to your view -- and it put the local player's hands in
            // a blue that did not read as a hand at all.
            var host = new GameObject("Hand Colour Rig");

            try
            {
                BlockiverseNetworkAvatarRig rig = host.AddComponent<BlockiverseNetworkAvatarRig>();
                rig.ConfigureFirstPersonFallbackVisuals(true);
                rig.SetMetaAvatarAvailable(false);

                Assert.That(
                    typeof(BlockiverseNetworkAvatarRig).GetField(
                        "ownerFallbackColor", BindingFlags.Instance | BindingFlags.NonPublic),
                    Is.Null,
                    "The owner/remote colour split should be gone, not merely unused.");

                Renderer handRenderer = rig.LeftHandAnchor.GetComponentInChildren<Renderer>(includeInactive: true);
                Color rendered = handRenderer.sharedMaterial.color;

                Assert.That(rendered.r, Is.GreaterThan(rendered.b), "Hands should read warm, not blue.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void SealedCellsAreDarkerThanOpenSkyButNeverFullyBlack()
        {
            // Same sampler the voxel shader's bake uses, so the hands and the walls around them
            // agree about how dark the room is.
            BlockRegistry registry = BlockRegistry.CreateDefault();
            var world = new VoxelWorld(new WorldBounds(16, 32, 16), chunkSize: 16, seed: 7);

            // A sealed pocket: solid stone everywhere, one air cell in the middle.
            for (int x = 0; x < 16; x++)
            {
                for (int y = 0; y < 20; y++)
                {
                    for (int z = 0; z < 16; z++)
                        world.SetBlock(new BlockPosition(x, y, z), BlockRegistry.Graystone, trackChange: false);
                }
            }

            var sealedCell = new BlockPosition(8, 8, 8);
            world.SetBlock(sealedCell, BlockRegistry.Air, trackChange: false);

            float sealedLight = VoxelLightSampler.SampleAirLight(world, registry, sealedCell);
            float openLight = VoxelLightSampler.SampleAirLight(world, registry, new BlockPosition(8, 25, 8));

            Assert.That(openLight, Is.GreaterThan(sealedLight),
                "Fixture guard: open sky must sample brighter than a sealed pocket.");
            Assert.That(sealedLight, Is.LessThan(0.5f), "A sealed stone pocket should be dark.");

            // The floor is what stops the player losing their own hands. Losing sight of your only
            // body in a dark cave is disorienting in a way the world going dark is not.
            Assert.That(BlockiverseHandLightDriver.MinimumHandLight, Is.GreaterThan(0.0f));
            Assert.That(BlockiverseHandLightDriver.MinimumHandLight, Is.LessThan(0.25f),
                "The floor must be a hint of shape, not a light source.");
        }

        [Test]
        public void SamplingIsThrottledAndBlended()
        {
            // SampleAirLight walks up to six directions for several steps per call, so it must not
            // run per hand per frame; and an unblended step pops both hands between two
            // brightnesses in a single frame when crossing a cave mouth.
            Assert.That(BlockiverseHandLightDriver.SampleIntervalSeconds, Is.GreaterThan(0.0f));
            Assert.That(BlockiverseHandLightDriver.SampleIntervalSeconds, Is.LessThanOrEqualTo(0.2f),
                "Too coarse and the hands visibly lag the player through a doorway.");
            Assert.That(BlockiverseHandLightDriver.BlendSeconds, Is.GreaterThan(0.0f));
        }

        [TestCase(72)]
        [TestCase(90)]
        [TestCase(120)]
        public void CaveBrightnessBlendsBetweenSamplesAndIsIndependentOfRefreshRate(int hz)
        {
            const float target = BlockiverseHandLightDriver.MinimumHandLight;
            float light = 1f;
            float dt = 1f / hz;
            float first = BlockiverseHandLightDriver.BlendLight(light, target, dt);
            Assert.That(first, Is.LessThan(1f).And.GreaterThan(0.8f));
            Assert.That(BlockiverseHandLightDriver.BlendLight(first, target, dt), Is.LessThan(first));

            for (int frame = 0; frame < hz / 2; frame++)
                light = BlockiverseHandLightDriver.BlendLight(light, target, dt);
            Assert.That(light, Is.EqualTo(target));
            for (int frame = 0; frame < hz / 2; frame++)
                light = BlockiverseHandLightDriver.BlendLight(light, 1f, dt);
            Assert.That(light, Is.EqualTo(1f));

            float step = BlockiverseHandLightDriver.BlendSeconds / hz;
            for (int frame = 0; frame < hz; frame++)
                light = BlockiverseHandLightDriver.BlendLight(light, target, step);
            Assert.That(light, Is.EqualTo(target + (1f - target) * .1f).Within(0.0001f));
        }

        [Test]
        public void TheFallbackHandMaterialKeepsItsShading()
        {
            // Deliberately LIT. Unlit did fix the cave brightness, but it also flattened the hands
            // into cut-outs. The cave gate comes from the driver scaling albedo instead, so the
            // shading can stay.
            var host = new GameObject("Hand Light Driver Rig");

            try
            {
                BlockiverseNetworkAvatarRig rig = host.AddComponent<BlockiverseNetworkAvatarRig>();
                rig.ConfigureFirstPersonFallbackVisuals(true);
                rig.SetMetaAvatarAvailable(false);

                Renderer handRenderer = rig.LeftHandAnchor.GetComponentInChildren<Renderer>(includeInactive: true);

                Assert.That(handRenderer, Is.Not.Null, "Fixture guard: the left hand should have a renderer.");
                Assert.That(handRenderer.sharedMaterial, Is.Not.Null);
                Assert.That(
                    handRenderer.sharedMaterial.shader.name,
                    Does.Not.Contain("Unlit"),
                    "Unlit hands read as flat cut-outs; the darkness gate belongs in the albedo.");
            }
            finally
            {
                Object.DestroyImmediate(host);
            }
        }
    }
}
