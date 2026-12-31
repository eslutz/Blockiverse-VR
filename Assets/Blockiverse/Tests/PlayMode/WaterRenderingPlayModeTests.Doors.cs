#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using B = Blockiverse.Voxel.BlockRegistry;

namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class WaterRenderingPlayModeTests
    {
        [UnityTest]
        public IEnumerator DoorLightingFromBothSidesWithIsolatedSources()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WATER_PREVIEWS") != "1")
                yield break;

            BlockiverseRuntimeState.SetRouterState(false, true);
            CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            LoadWaterFreeWorld(manager);
            manager.SetWeather(WeatherState.Clear);
            var world = manager.World;
            var sill = new BlockPosition(8, 1, 8);
            var upper = new BlockPosition(8, 2, 8);
            var fire = new BlockPosition(8, 1, 6);
            var lumen = new BlockPosition(8, 1, 10);
            // A real two-cell doorway on a chunk seam. Only the interior
            // has a roof. Preserve the glass and both jambs across all shots.
            for (int x = 0; x < 16; ++x)
            {
                for (int z = 0; z < 16; ++z)
                {
                    world.SetBlock(new BlockPosition(x, 0, z), B.Graystone, false);
                    if (z <= 8) world.SetBlock(new BlockPosition(x, 4, z), B.WorkPlank, false);
                }
                for (int y = 1; y <= 3; ++y)
                    if (x != 8 || y == 3)
                        world.SetBlock(new BlockPosition(x, y, 8),
                            x == 5 && y == 2 ? B.ClearpaneGlass : B.WorkPlank, false);
            }
            world.SetBlock(sill, B.Doorleaf, false);
            world.SetBlock(upper, B.DoorleafUpper, false);
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .75f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = 50;
            camera.aspect = 1;
            camera.allowHDR = false;
            var terrain = BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject);
            terrain.Configure(world, B.Default, null, -1);
            var lights = managerObject.AddComponent<GlowwickLightManager>();
            lights.Configure(world, B.Default, camera);
            var report = new StringBuilder("mount,door,source,view,eye,acrossDoor,red,green,blue,changedPixels\n");
            var controls = new Dictionary<(bool, string), Color32[]>();
            bool previousCompilation = UnityEditor.ShaderUtil.allowAsyncCompilation;
            try
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = false;
                foreach (bool positive in new[] { true, false })
                foreach (bool open in new[] { false, true })
                {
                    string mount = positive ? "Outer" : "Inner";
                    string door = open ? "Open" : "Closed";
                    world.RegisterDoorFrame(sill, right: true, positiveZ: positive);
                    world.SetBlock(sill, open ? B.DoorleafOpen : B.Doorleaf);
                    world.SetBlock(upper, open ? B.DoorleafUpperOpen : B.DoorleafUpper);
                    controls.Clear();
                    foreach (var (source, warm, cool) in new[]
                    {
                        ("Off", false, false), ("Fire", true, false),
                        ("Lumen", false, true), ("Both", true, true)
                    })
                    {
                        world.SetBlock(fire, warm ? B.Campfire : B.Air);
                        world.SetBlock(lumen, cool ? B.LumenLamp : B.Air);
                        terrain.RebuildAll();
                        foreach (bool inside in new[] { true, false })
                        {
                            string side = inside ? "Interior" : "Exterior";
                            var head = inside ? new Vector3(7, 2.55f, 4) : new Vector3(10, 2.55f, 13);
                            MoveEyeTo(head);
                            camera.transform.rotation = Quaternion.LookRotation(new Vector3(8.5f, 2, 8.5f) - head);
                            yield return null;
                            yield return null;
                            Assert.That(lights.TryGetLight(fire, out _), Is.EqualTo(warm));
                            Assert.That(lights.TryGetLight(lumen, out _), Is.EqualTo(cool));
                            var across = inside ? lumen : fire;
                            bool acrossOn = inside ? cool : warm;
                            float direct = VoxelLightSampler.SampleEmitterReach(world, B.Default,
                                new BlockPosition(8, 1, inside ? 7 : 9), new BlockPosition(0, 1, 0), new[] { across });
                            string name = $"{mount}-{door}-{source}-{side}";
                            Assert.That(direct, Is.EqualTo(open && acrossOn ? 1f : 0f), name);
                            ReadStereoPair(camera, head, name, (eye, rgb, size) =>
                            {
                                var key = (inside, eye);
                                if (!warm && !cool) controls[key] = rgb;
                                var control = controls[key];
                                int red = 0, green = 0, blue = 0, count = 0, changed = 0;
                                // The centre covers the leaf and its immediate
                                // frame. Compare with the same door pose and eye.
                                for (int y = size / 4; y < 3 * size / 4; ++y)
                                for (int x = size / 3; x < 2 * size / 3; ++x)
                                {
                                    int index = y * size + x;
                                    var pixel = rgb[index];
                                    var before = control[index];
                                    red += pixel.r;
                                    green += pixel.g;
                                    blue += pixel.b;
                                    count++;
                                    if (Mathf.Abs(pixel.r - before.r) + Mathf.Abs(pixel.g - before.g) +
                                        Mathf.Abs(pixel.b - before.b) > 6) changed++;
                                }
                                report.AppendLine(System.FormattableString.Invariant(
                                    $"{mount},{door},{source},{side},{eye},{direct:F1},{red / (float)count:F2},{green / (float)count:F2},{blue / (float)count:F2},{changed}"));
                                if (inside ? warm : cool)
                                    Assert.That(changed, Is.Positive, $"{name} {eye} has no response to its local light.");
                                else if (!open && acrossOn)
                                    // Allow narrow highlights on hardware, never a lit door slab.
                                    Assert.That(changed, Is.LessThan(count / 20),
                                        $"{name} {eye} is lit by the source behind the closed door.");
                            }, 512, "Doors");
                        }
                    }
                }
                File.WriteAllText(Path.Combine("TestResults", "Unity", "Doors", "DoorLighting.csv"), report.ToString());
            }
            finally { UnityEditor.ShaderUtil.allowAsyncCompilation = previousCompilation; }
        }
    }
}
#endif
