#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        public IEnumerator HearthSmokeRendersInTheRoomOrAboveTheChimney()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null ||
                System.Environment.GetEnvironmentVariable("BLOCKIVERSE_HEARTH_PREVIEWS") != "1")
                yield break;

            BlockiverseRuntimeState.SetRouterState(false, true);
            CreateFixture(withLightingCycle: true);
            var manager = managerObject.GetComponent<CreativeWorldManager>();
            LoadWaterFreeWorld(manager);
            manager.SetWeather(WeatherState.Clear);
            var world = manager.World;
            var fire = new BlockPosition(8, 1, 10);
            var cap = new BlockPosition(8, 6, 10);
            var extension = new BlockPosition(7, 1, 10);
            for (int x = 5; x <= 11; ++x)
            for (int z = 4; z <= 11; ++z)
            for (int y = 0; y <= 4; ++y)
            {
                if (y == 0 || y == 4)
                    world.SetBlock(new BlockPosition(x, y, z), B.WorkPlank, false);
                else if (x == 5 || x == 11 || z == 4 || z == 11)
                    world.SetBlock(new BlockPosition(x, y, z), B.CutstoneBlock, false);
            }
            world.SetBlock(fire, B.Fireplace, false, FireplaceFuel.FullState);
            for (int y = 2; y <= 5; ++y)
                world.SetBlock(new BlockPosition(8, y, 10), B.Chimney, false);
            var clock = lightingObject.GetComponent<WorldTimeClock>();
            clock.Configure(WorldTimeClock.DefaultDayLengthSeconds, .5f, 0f);
            var camera = cameraObject.GetComponent<Camera>();
            camera.fieldOfView = 54;
            camera.aspect = 1;
            camera.allowHDR = false;
            var terrain = BlockiversePlayModeSceneTestUtility.AddTestRenderer(managerObject);
            terrain.Configure(world, B.Default, null, -1);
            var lights = managerObject.AddComponent<GlowwickLightManager>();
            lights.Configure(world, B.Default, camera);
            var air = managerObject.AddComponent<BlockiverseLocalAtmosphere>();
            var material = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(BlockiverseProject.VfxParticleMaterialPath);
            var fires = new List<BlockPosition>();
            var volume = new HearthSmokeVolume();
            var sky = new VoxelSkyLightMap(world, B.Default);
            var prior = UnityEditor.ShaderUtil.allowAsyncCompilation;
            try
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = false;
                var east = new BlockPosition(9, 1, 10);
                foreach (string shot in new[] { "Blocked", "Cleared", "Chimney", "Joined", "SharedStack", "Split",
                    "RaisedHood", "TallHood", "RaisedStack" })
                {
                    bool outside = shot is "Chimney" or "SharedStack" or "RaisedStack";
                    bool raised = shot is "RaisedHood" or "TallHood" or "RaisedStack";
                    bool joined = raised || shot is "Joined" or "SharedStack";
                    world.SetBlock(extension, joined ? B.Fireplace : B.Air, true, joined ? FireplaceFuel.FullState : 0);
                    if (raised)
                    {
                        world.SetBlock(east, B.Fireplace, true, FireplaceFuel.FullState);
                        int rise = shot == "RaisedHood" ? 1 : 2;
                        for (int row = 1; row <= rise; ++row)
                        {
                            world.SetBlock(extension + new BlockPosition(0, row, 0), B.Chimney);
                            world.SetBlock(east + new BlockPosition(0, row, 0), B.Chimney);
                        }
                        Assert.That(HearthLayout.Describe(world, fire).Rise, Is.EqualTo(rise));
                    }
                    world.SetBlock(cap, shot == "Blocked" ? B.CutstoneBlock : B.Air);
                    terrain.RebuildAll();
                    sky.Rebuild();
                    volume.Invalidate();
                    var head = outside ? new Vector3(6, 7, 5) : new Vector3(7, 2.38f, 6);
                    MoveEyeTo(head);
                    camera.transform.rotation = Quaternion.LookRotation(
                        (outside ? new Vector3(8.5f, 6, 10.5f) : new Vector3(8.5f, 2, 10.5f)) - head);
                    yield return null;
                    yield return null;
                    lights.FindHeatSources(head, out var flame, out _, out _, fires);
                    Assert.That(fires, Is.EquivalentTo(raised ? new[] { fire, extension, east } :
                        joined ? new[] { fire, extension } : new[] { fire }));
                    Assert.That(lights.TryGetLight(fire, out _), Is.True);
                    air.SetSources(camera.transform, material, flame, null, ThermalEffect.None, 0, false);
                    for (int i = 0; i < 200; ++i) volume.Step(world, sky, fires);
                    Assert.That(volume.OutletCount, Is.EqualTo(shot == "Blocked" ? 0 : 1));
                    if (volume.OutletCount > 0)
                        Assert.That(volume.OutletLoad(0), Is.EqualTo(fires.Count));
                    ParticleSystem system = null;
                    for (int i = 0; i < 10; ++i)
                    {
                        air.RenderSmoke(volume, material, true);
                        if (system == null)
                            system = air.GetComponentsInChildren<ParticleSystem>().Single(p => p.name == "Hearth smoke");
                        system.Simulate(.2f, false, false, false);
                    }
                    Assert.That(air.SmokeParticles, Is.Positive);
                    var draw = system.GetComponent<ParticleSystemRenderer>();
                    var controls = new Dictionary<string, Color32[]>();
                    draw.enabled = false;
                    ReadStereoPair(camera, head, null, (eye, rgb, _) => controls[eye] = rgb, 448);
                    draw.enabled = true;
                    ReadStereoPair(camera, head, shot, (eye, rgb, _) =>
                    {
                        int changed = 0;
                        var reference = controls[eye];
                        for (int i = 0; i < rgb.Length; ++i)
                            if (Mathf.Abs(rgb[i].r - reference[i].r) + Mathf.Abs(rgb[i].g - reference[i].g) +
                                Mathf.Abs(rgb[i].b - reference[i].b) > 6) ++changed;
                        if (!outside && shot != "Blocked") Assert.That(changed, Is.LessThan(100), eye);
                        else Assert.That(changed, Is.GreaterThan(100), eye);
                    }, 448, "Hearth");
                    air.StopImmediately();
                }
            }
            finally
            {
                UnityEditor.ShaderUtil.allowAsyncCompilation = prior;
            }
        }
    }
}
#endif
