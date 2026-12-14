#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

// Copy to the isolated PlayMode assembly for the opt-in graphics review.
// No scene serialization, player builds or user save data are involved.
namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class BlockiverseWorkshopReview
    {
        const int Width = 1152, Height = 720, Rate = 30;
        string folder;
        bool legacy;
        bool movie;
        Camera camera;
        RenderTexture target;
        Texture2D image;
        Material atlas;
        Material particle;
        Texture2D tiles;
        Light sun;
        GameObject stage;
        VoxelWorldRenderer terrain;
        readonly CascadeImpacts impacts = new();

        CascadeImpacts SampleFalls()
        {
            impacts.Sample(world, camera.transform.position);
            return impacts;
        }
        GlowwickLightManager lights;
        BlockiverseLocalAtmosphere air;
        VoxelWorld world;

        [UnityTest]
        public IEnumerator MatchedViews() => SetUpStage(OriginalTakes);

        IEnumerator OriginalTakes(string filter)
        {
            bool Include(string name) => filter == "" || filter.Contains(name);
            foreach (var family in new[] { FluidFamily.Freshwater, FluidFamily.Brine, FluidFamily.Emberflow })
            {
                string name = family.ToString().ToLowerInvariant();
                if (Include(name)) yield return Water(family, name);
                if (Include("cycle") && movie && !legacy) yield return Water(family, name, comparison: true);
            }

            if (Include("shelf")) yield return Shelf();
            if (Include("lights")) yield return Placed();
            if (Include("carry") && !legacy) yield return Carry();
            if (Include("dip") && !legacy) yield return Waterline();
            if (Include("flood") && !legacy) yield return Flood();
            if (Include("pool")) yield return Pool();
            if (Include("signal") && !legacy) yield return Signal();
            if (Include("canopy") && !legacy) yield return Canopy();
        }

        IEnumerator SetUpStage(System.Func<string, IEnumerator> takes)
        {
            folder = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WORKSHOP_REVIEW");
            if (string.IsNullOrEmpty(folder)) yield break;
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            Directory.CreateDirectory(folder);
            legacy = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_PREVIOUS_ART") == "1";
            movie = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WORKSHOP_MOVIE") == "1";
            string filter = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WORKSHOP_FILTER") ?? "";
            var previous = RenderTexture.active;
            var clock = Time.captureDeltaTime;
            var ambient = RenderSettings.ambientMode;
            var sky = RenderSettings.ambientLight;
            bool fog = RenderSettings.fog;
            var fogMode = RenderSettings.fogMode;
            Color fogColor = RenderSettings.fogColor;
            float fogDensity = RenderSettings.fogDensity;
            bool compile = ShaderUtil.allowAsyncCompilation;
            var rig = new GameObject("Workshop review camera");
            var sunlight = new GameObject("Study sunlight");
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                Time.captureDeltaTime = 1f / Rate;
                BlockiverseRuntimeState.SetRouterState(false, true);
                RenderSettings.fog = false;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.54f, .62f, .68f);
                target = RenderTexture.GetTemporary(Width, Height, 24, RenderTextureFormat.ARGB32);
                image = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                camera = rig.AddComponent<Camera>();
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.targetTexture = target;
                camera.fieldOfView = 48;
                camera.nearClipPlane = .035f;
                camera.farClipPlane = 36;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.51f, .74f, .82f);
                sun = sunlight.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.color = new Color(1f, .94f, .82f);
                sun.transform.rotation = Quaternion.Euler(51, 25, 0);
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = .64f;

                atlas = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseChunkAtlas.mat");
                particle = AssetDatabase.LoadAssetAtPath<Material>("Assets/Blockiverse/Materials/BlockiverseVfxParticle.mat");
                tiles = AssetDatabase.LoadAssetAtPath<Texture2D>(BlockVisualAtlas.AtlasPathForTextureSet(legacy ? "enhanced" : "grove"));
                Assert.That(tiles, Is.Not.Null);
                Assert.That(particle, Is.Not.Null);
                yield return takes(filter);
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(image);
                Object.Destroy(rig);
                Object.Destroy(sunlight);
                Object.Destroy(stage);
                RenderSettings.ambientMode = ambient;
                RenderSettings.ambientLight = sky;
                RenderSettings.fog = fog;
                RenderSettings.fogMode = fogMode;
                RenderSettings.fogDensity = fogDensity;
                RenderSettings.fogColor = fogColor;
                Time.captureDeltaTime = clock;
                ShaderUtil.allowAsyncCompilation = compile;
                BlockiverseRuntimeState.Reset();
            }
        }

        void Begin(float sunPower)
        {
            Object.Destroy(stage);
            stage = new GameObject("Surface study");
            world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 31);
            sun.intensity = sunPower;
            camera.orthographic = false;
            camera.fieldOfView = 48;
            camera.transform.rotation = Quaternion.identity;
        }

        void Aim(Vector3 eye, Vector3 subject)
        {
            camera.transform.position = eye;
            camera.transform.LookAt(subject);
        }

        void Build()
        {
            terrain = stage.AddComponent<VoxelWorldRenderer>();
            terrain.Configure(world, BlockRegistry.Default, atlas, BlockiverseProject.InteractionLayerIndex,
                tiles, legacy ? "enhanced" : "grove");
            lights = stage.AddComponent<GlowwickLightManager>();
            lights.Configure(world, BlockRegistry.Default, camera);
            air = stage.AddComponent<BlockiverseLocalAtmosphere>();
        }

        void Render(string name, int frame = -1)
        {
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            image.Apply(false);
            string path = Path.Combine(folder, name);
            if (frame < 0)
            {
                File.WriteAllBytes(path + ".png", image.EncodeToPNG());
                return;
            }
            Directory.CreateDirectory(path);
            File.WriteAllBytes(Path.Combine(path, frame.ToString("D4") + ".jpg"), image.EncodeToJPG(96));
        }

        IEnumerator Record(string name, int seconds = 4, System.Action<float> motion = null)
        {
            // This disabled mono camera has no regular render loop. Prime its
            // URP passes before sampling the first transparent frame.
            camera.Render();
            for (int i = 0; i < 18; i++) yield return null;
            camera.Render();
            yield return null;
            Render(name);
            if (!movie) yield break;
            for (int i = 0; i < Rate * seconds; i++)
            {
                motion?.Invoke(i / (float)Rate);
                yield return null;
                Render(name, i);
            }
        }

        void Set(int x, int y, int z, BlockId id) => world.SetBlock(new BlockPosition(x, y, z), id, false);

        IEnumerator Water(FluidFamily family, string name, bool comparison = false)
        {
            bool lava = family == FluidFamily.Emberflow;
            Begin(lava ? .59f : 1.06f);
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                var rock = lava ? BlockRegistry.BlackBasalt :
                    (x + z * 2) % 7 < 3 ? BlockRegistry.Graystone : BlockRegistry.DarkSlate;
                bool wall = z >= 12 || (z >= 11 && (x < 7 || x > 9));
                bool bank = x < 5 || x > 11 || wall;
                int height = wall ? 8 : bank ? (x + z + x*z) % 3 + 1 : 0;
                for (int y = 0; y <= height; y++)
                {
                    var material = y == 0 && !lava && !bank ?
                        ((x + z * 5) % 9 < 6 ? BlockRegistry.PaleSand : BlockRegistry.RiverSilt) :
                        y == height && !lava && bank ? BlockRegistry.MeadowTurf :
                        (x*5 + y*11 + z) % 9 < 2 ? BlockRegistry.WarmGranite : rock;
                    Set(x, y, z, material);
                }
                if (!lava && bank && !wall && (x+z)%3 == 0)
                    Set(x, height+1, z, x%2 == 0 ? BlockRegistry.Reedgrass : BlockRegistry.WildflowerCluster);
            }
            for (int y = 1; y <= 4; y++)
            {
                Set(8, y, 11, BlockRegistry.DarkSlate);
                Set(7, y, 11, BlockRegistry.Graystone);
                Set(9, y, 11, BlockRegistry.Graystone);
            }
            for (int y = 5; y <= 7; y++)
            {
                Set(7, y, 11, lava ? BlockRegistry.BlackBasalt : BlockRegistry.Leafmoss);
                Set(9, y, 11, lava ? BlockRegistry.BlackBasalt : BlockRegistry.Leafmoss);
            }
            if (!comparison) Set(8, 5, 11, FluidBlocks.SourceOf(family));
            // A single exposed ledge, then a free fall into the channel.
            var flow = new FluidFlowService();
            flow.Configure(world, 31);
            world.BlockChanged += e => flow.OnBlockChanged(world, e);
            if (comparison)
            {
                flow.SyncToWorldTick(300);
                yield return Cycle(flow, family, true);
                yield break;
            }
            flow.Tick(world, 160);
            Aim(new Vector3(6.28f, 3.14f, 5.02f), new Vector3(8.42f, 3.12f, 9.22f));
            camera.fieldOfView = 65f;
            Build();
            yield return null;
            var hit = SampleFalls();
            if (!legacy)
            {
                Assert.That(hit.Any, Is.True, name);
                air.SetSources(camera.transform, particle, null, null, ThermalEffect.None, 0f, false, cascade: hit);
            }
            yield return Record(name);
            if (!legacy) Assert.That(air.SprayParticles, Is.Positive);
            camera.fieldOfView = 45f;
            Aim(new Vector3(6.75f, 2.75f, 7.38f), new Vector3(8.45f, 2.13f, 9.94f));
            yield return Record(name + "_lip", 3);
            Aim(new Vector3(5.49f, 1.99f, 3.62f), new Vector3(8.2f, 1.35f, 6.8f));
            yield return null;
            Render(name + "_tail");
            Aim(new Vector3(7.9f, 8.7f, 2.95f), new Vector3(8.5f, 1.75f, 7.20f));
            camera.fieldOfView = 62;
            yield return null;
            Render(name + "_bed");
            if (!legacy && movie && family == FluidFamily.Freshwater)
                yield return Cycle(flow, family, false);
        }

        // Same channel, camera and clock for all three families. Inspect the
        // simulated bed, including detached film that is no longer supported.
        IEnumerator Cycle(FluidFlowService flow, FluidFamily family, bool comparison)
        {
            int seconds = comparison ? 12 : 7;
            int closeFrame = comparison ? 192 : 119;
            var inlet = new BlockPosition(8, 5, 11);
            string file = comparison ? "cycle_" + family.ToString().ToLowerInvariant() : "drainage";
            if (comparison)
            {
                Aim(new Vector3(4.44f, 5.48f, 7.37f), new Vector3(8.45f, 3.48f, 7.4f));
                camera.fieldOfView = 72f;
                Build();
            }
            else
            {
                world.SetBlock(inlet, BlockRegistry.Air);
                flow.Tick(world, 300);
                terrain.RebuildDirty();
                air.StopImmediately();
                Aim(new Vector3(5.68f, 4.80f, 3.35f), new Vector3(8.48f, 2.2f, 8.2f));
                camera.fieldOfView = 58f;
            }

            int firstLanding = -1, lastWet = -1, longest = 0;
            var body = FluidBlocks.FlowOf(family);
            yield return Record(file, seconds, t =>
            {
                int frame = Mathf.RoundToInt(t * Rate);
                if (frame == 12) world.SetBlock(inlet, FluidBlocks.SourceOf(family));
                if (frame == closeFrame) world.SetBlock(inlet, BlockRegistry.Air);
                flow.Tick(world, 300 + frame * SimulationTime.TicksPerSecond / Rate);
                terrain.RebuildDirty();
                if (frame % 6 == 0)
                    air.SetSources(camera.transform, particle, null, null, ThermalEffect.None, 0f, false,
                        cascade: SampleFalls());

                int wet = 0;
                for (int z = 10; z >= 0; z--)
                    if (world.GetBlock(new BlockPosition(8, 1, z)) == body) wet++;
                if (wet != 0)
                {
                    if (firstLanding < 0) firstLanding = frame;
                    lastWet = frame;
                }
                longest = Mathf.Max(longest, wet);
                if (frame == closeFrame - 10)
                {
                    Assert.That(world.HasSupportedFlows, Is.True);
                    if (comparison)
                    {
                        Assert.That(air.SprayParticles, Is.Positive);
                        Render(file + "_full");
                    }
                }
            });
            Debug.Log($"[Channel] {file} first landing {firstLanding}, peak {longest}, last wet {lastWet}");
            Assert.That(firstLanding, Is.GreaterThan(12));
            Assert.That(longest, Is.EqualTo(FluidBlocks.FlowDistance(family)));
            Assert.That(lastWet, Is.InRange(closeFrame, seconds * Rate - 2));
            Assert.That(world.HasSupportedFlows, Is.False);
            Assert.That(flow.ActiveCellCount, Is.Zero);
            Assert.That(air.SprayParticles, Is.Zero);
        }

        void Bench(bool cave)
        {
            for (int x = 1; x < 15; x++)
            for (int z = 1; z < 14; z++)
            {
                bool back = z >= 11 || x < 3 || x > 12;
                Set(x, 0, z, cave ? BlockRegistry.Graystone : BlockRegistry.WorkPlank);
                if (cave) Set(x, 6, z, BlockRegistry.DarkSlate);
                if (back)
                {
                    for (int y = 1; y <= 6; y++)
                        Set(x, y, z, x % 4 == 0 && !cave ? BlockRegistry.BranchwoodLog :
                            (x + 3*y) % 7 < 4 ? BlockRegistry.DarkSlate : BlockRegistry.Graystone);
                }
                else if (z >= 9 && !cave)
                    Set(x, 1, z, BlockRegistry.WorkPlank);
            }
        }

        IEnumerator Shelf()
        {
            Begin(.92f);
            Bench(false);
            Set(7, 2, 9, BlockRegistry.PantryJar);
            Set(8, 2, 9, BlockRegistry.ReedBasket);
            Aim(new Vector3(8.43f, 3.36f, 7.33f), new Vector3(8, 2.42f, 9.5f));
            Build();
            yield return null;
            Render("shelf");
        }

        IEnumerator Placed()
        {
            foreach (var block in new[] { BlockRegistry.Glowwick, BlockRegistry.LumenLamp,
                BlockRegistry.SparkFlare, BlockRegistry.Campfire })
            {
                Begin(.42f);
                Bench(false);
                Set(8, 2, 9, block);
                float focus = block == BlockRegistry.Campfire ? 2.38f : block == BlockRegistry.SparkFlare ? 2.62f : 2.51f;
                Aim(new Vector3(9.24f, 3.14f, 7.62f), new Vector3(8.5f, focus, 9.5f));
                camera.fieldOfView = 46;
                Build();
                yield return null;
                lights.FindHeatSources(camera.transform.position, out var flame, out var wick, out _);
                bool signal = block == BlockRegistry.SparkFlare;
                if (legacy)
                {
                    if (wick.HasValue) wick = new Vector3(8.5f, 3.02f, 9.5f);
                    if (flame.HasValue) flame = new Vector3(8.5f, 3.02f, 9.5f);
                }
                air.SetSources(camera.transform, particle, flame, wick, ThermalEffect.None, .16f, false,
                    flare: !legacy && signal);
                yield return Record(block == BlockRegistry.Glowwick ? "glowwick" :
                    block == BlockRegistry.LumenLamp ? "lumen_lamp" : signal ? "spark_flare" : "campfire", 3);
            }
        }

        IEnumerator Pool()
        {
            Begin(.92f);
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                bool wall = x <= 2 || x >= 13 || z >= 13;
                Set(x, 0, z, (x + z * 3) % 7 < 2 ? BlockRegistry.RiverSilt : BlockRegistry.PaleSand);
                for (int y = 1; y <= 4; y++)
                    Set(x, y, z, !wall ? BlockRegistry.Freshwater :
                        (x + z + y) % 5 == 0 ? BlockRegistry.Graystone : BlockRegistry.DarkSlate);
                if (!wall) continue;
                Set(x, 5, z, BlockRegistry.MeadowTurf);
                if ((x + z) % 3 == 1) Set(x, 6, z, BlockRegistry.SaltReed);
            }
            Set(6, 1, 11, BlockRegistry.Graystone);
            Set(6, 2, 11, BlockRegistry.Graystone);
            Set(7, 1, 11, BlockRegistry.RiverSilt);
            Set(10, 1, 10, BlockRegistry.Graystone);
            Aim(new Vector3(8.3f, 6.38f, 5.2f), new Vector3(8.15f, 5, 7.12f));
            Build();
            var settings = new WorldGenerationSettings(16, 16, 16, 16, 31, 1, new BlockPosition(8, 6, 6));
            var host = new GameObject("Waterline");
            host.transform.SetParent(stage.transform);
            var manager = host.AddComponent<CreativeWorldManager>();
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default,
                settings, world, CreativeWorldGenerationPreset.FlatCreative));
            host.AddComponent<BlockiverseVfxPool>().ConfigureParticleMaterial(particle);
            var view = host.AddComponent<BlockiverseWaterView>();
            camera.enabled = true;
            view.Configure(manager, camera);
            yield return null;
            var point = new Vector3(8.15f, 4.94f, 7.12f);
            Assert.That(view.EmitSurfaceContact(point), Is.True);
            yield return new WaitForSeconds(.17f);
            Render("ripple");
            yield return Record("contacts", 3, t =>
            {
                int i = Mathf.RoundToInt(t * Rate);
                if (i % 12 == 0) view.EmitSurfaceContact(point + Vector3.right * (.5f * Mathf.Sin(t * 5f)));
                if (i % 4 == 0) view.EmitSurfaceContact(point + new Vector3(
                    Mathf.Sin(t * 14.3f) * .94f, 0, Mathf.Cos(t * 9.7f) * .59f), true);
            });
            Aim(new Vector3(8.3f, 2.77f, 5.76f), new Vector3(8.16f, 2.91f, 10));
            camera.fieldOfView = 68f;
            yield return new WaitForSeconds(1.2f);
            Assert.That(view.IsSubmerged && view.BubbleVolume != null, Is.True);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fog = true;
            RenderSettings.fogColor = view.UnderwaterFogColor;
            RenderSettings.fogDensity = view.UnderwaterFogDensity;
            view.EmitStroke();
            yield return Record("stroke", 4, t =>
            {
                if (Mathf.RoundToInt(t * Rate) % 24 == 0) view.EmitStroke();
            });
            Assert.That(view.BubbleVolume.LiveCount, Is.Positive);
            camera.transform.position += Vector3.up * 4f;
            yield return null;
            Assert.That(view.BubbleVolume.LiveCount, Is.Zero);
            camera.enabled = false;
        }

        GameObject Portable(BlockId block, string id)
        {
            var icons = stage.AddComponent<BlockiverseItemIconLibrary>();
            var icon = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Blockiverse/Art/Textures/Items/" + id + ".png");
            icons.Configure(new[] { id }, new[] { icon });
            icons.ConfigureHeldItems(atlas, null);
            Assert.That(icons.TryCreateHeldItem(id, stage.transform, out var model));
            Assert.That(model.GetComponent<MeshFilter>(), Is.Not.Null);
            model.transform.localScale = Vector3.one * HeldItemGeometry.GripScale(block);
            return model;
        }

        IEnumerator Waterline()
        {
            var pool = camera.gameObject.AddComponent<BlockiverseVfxPool>();
            pool.ConfigureParticleMaterial(particle);
            var view = camera.gameObject.AddComponent<BlockiverseWaterView>();
            camera.enabled = true;
            foreach (var block in new[] { BlockRegistry.Glowwick, BlockRegistry.LumenLamp })
            {
                Begin(.36f);
                Bench(true);
                for (int z = 5; z <= 10; z++)
                for (int x = 3; x <= 12; x++)
                {
                    Set(x, 0, z, (x + z) % 3 == 0 ? BlockRegistry.RiverSilt : BlockRegistry.PaleSand);
                    Set(x, 1, z, x == 7 || x == 10 || z == 10 ? BlockRegistry.Graystone : BlockRegistry.Freshwater);
                }
                Set(7, 2, 10, BlockRegistry.PantryJar);
                Set(9, 2, 10, BlockRegistry.ReedBasket);
                Aim(new Vector3(8.47f, 2.72f, 7.9f), new Vector3(8.52f, 2.04f, 8.98f));
                camera.fieldOfView = 51;
                var manager = stage.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(16, 16, 16, 16, 31, 1, new BlockPosition(8, 3, 6));
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                view.Configure(manager, camera);
                Build();
                yield return null;
                bool lantern = block == BlockRegistry.LumenLamp;
                string id = lantern ? "lumen_lamp" : "glowwick";
                var model = Portable(block, id);
                var filter = model.GetComponent<MeshFilter>();
                var dryMesh = filter.sharedMesh;
                void Move(float t)
                {
                    float down = Mathf.SmoothStep(0, 1, Mathf.Min(t - 1, 5 - t) / 1.35f);
                    var tip = new Vector3(8.58f + Mathf.Sin(t * Mathf.PI / 3) * .085f, 2.37f - down * .62f, 9.16f);
                    model.transform.rotation = lantern ? Quaternion.Euler(0, -24, 0) : Quaternion.Euler(26, 0, 16);
                    model.transform.position += tip - HeldItemGeometry.LightSocket(model.transform, block);
                }
                Move(0);
                lights.Carry(model.transform, block, true);
                yield return null;
                camera.Render();
                bool wet = false;
                int crossings = 0;
                for (int i = -18; i < 6 * Rate; i++)
                {
                    Move(Mathf.Max(0, i) / (float)Rate);
                    air.SetSources(camera.transform, particle, null, null, ThermalEffect.None, .1f,
                        false, movingWick: lights.MovingWick);
                    yield return null;
                    if (i < 0) continue;
                    bool wasWet = wet;
                    wet = HeldItemGeometry.LightSocket(model.transform, block).y < (wasWet ? 2.06f : 2f);
                    if (wet != wasWet)
                    {
                        Assert.That(view.RippleCount, Is.EqualTo(1));
                        crossings++;
                    }
                    Assert.That(lights.CarriedBlock, Is.EqualTo(lantern || !wet ? block : BlockRegistry.Air));
                    Assert.That(filter.sharedMesh, Is.Not.Null);
                    Assert.That(filter.sharedMesh == dryMesh, Is.EqualTo(lantern || !wet));
                    Assert.That(filter.sharedMesh.vertexCount, Is.EqualTo(dryMesh.vertexCount));
                    Assert.That(filter.sharedMesh.bounds, Is.EqualTo(dryMesh.bounds));
                    if (i == 0 || i == 3 * Rate || i == 6 * Rate - 1)
                    {
                        Assert.That(air.FireParticles > 0, Is.EqualTo(!lantern && !wet));
                        Render((wet ? "wet_" : i == 0 ? "dry_" : "lift_") + id);
                    }
                    if (movie) Render("dip_" + id, i);
                }
                Assert.That(crossings, Is.EqualTo(2));
                Assert.That(view.RippleCount, Is.Zero);
                lights.PutAway(model.transform);
                air.StopImmediately();
                Assert.That(lights.CarriedLight, Is.Null);
                Assert.That(air.FireParticles, Is.Zero);
            }
            camera.enabled = false;
            Object.Destroy(view);
            Object.Destroy(pool);
            yield return null;
        }

        // A scripted water-level change isolates placed lighting from the
        // separate spill test. The old capture uses the pre-fix game code.
        IEnumerator Flood()
        {
            bool earlier = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_EARLY_WICK") == "1";
            Begin(.21f);
            Bench(true);
            var torch = new BlockPosition(7, 1, 9);
            var lamp = new BlockPosition(9, 1, 9);
            world.SetBlock(torch, BlockRegistry.Glowwick);
            world.SetBlock(lamp, BlockRegistry.LumenLamp);
            Aim(new Vector3(8.47f, 2.04f, 6.54f), new Vector3(8.5f, 1.77f, 9.5f));
            camera.fieldOfView = 49;
            Build();
            yield return null;
            camera.Render();
            for (int i = -18; i < 6 * Rate; i++)
            {
                bool flooded = i >= 48 && i < 120;
                if (i == 48 || i == 120)
                {
                    for (int x = 6; x <= 10; x++)
                    for (int z = 8; z <= 10; z++)
                    for (int y = 1; y <= 2; y++)
                    {
                        var p = new BlockPosition(x, y, z);
                        if (p.Equals(torch) || p.Equals(lamp)) continue;
                        world.SetBlock(p, flooded ? BlockRegistry.Freshwater : BlockRegistry.Air);
                    }
                    terrain.RebuildDirty();
                }
                Assert.That(lights.TryGetLight(torch, out _), Is.EqualTo(!flooded || earlier));
                Assert.That(lights.TryGetLight(lamp, out _), Is.True);
                lights.FindHeatSources(camera.transform.position, out _, out var wick, out _);
                Assert.That(wick.HasValue, Is.EqualTo(!flooded));
                air.SetSources(camera.transform, particle, null, wick, ThermalEffect.None, 0f, false);
                yield return null;
                if (i == 18 || i == 105 || i == 160)
                {
                    Assert.That(air.FireParticles > 0, Is.EqualTo(!flooded));
                    Render(i == 18 ? "flood_dry" : flooded ? "flood_wet" : "flood_clear");
                }
                if (i >= 0 && movie) Render("flood", i);
            }
        }

        // An open line of sight behind the bench keeps the storm visible
        // against the dark trees. Rebuild the same clearing for both shots.
        void SignalClearing(bool covered)
        {
            Begin(.30f);
            const int side = 32;
            world = new VoxelWorld(new WorldBounds(side, 16, side), 16, 31);
            int Hill(int x, int z) => Mathf.Max(0, z - 18 + Mathf.Abs(x - 13) / 3) / 4;
            for (int x = 0; x < side; x++)
            for (int z = 8; z < side; z++)
            {
                int ground = Hill(x, z);
                for (int y = 0; y <= ground; y++)
                    Set(x, y, z, y == ground ? BlockRegistry.MeadowTurf : BlockRegistry.DarkSlate);
                if (x >= 13 && x <= 17 && z >= 13 && z <= 14)
                    Set(x, 1, z, BlockRegistry.WorkPlank);
                else
                    Set(x, ground + 1, z, BlockRegistry.SnowCover);
            }
            void Tree(int x, int z, int trunk)
            {
                int ground = Hill(x, z), top = ground + trunk + 4;
                for (int y = ground + 1; y < top; y++)
                    Set(x, y, z, BlockRegistry.BranchwoodLog);
                for (int dz = -2; dz <= 2; dz++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int radius = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz));
                    if (Mathf.Abs(dx) + Mathf.Abs(dz) == 4) continue;
                    int height = top - radius;
                    for (int y = height - 1; y <= height; y++)
                        Set(x + dx, y, z + dz, BlockRegistry.Leafmoss);
                    Set(x + dx, height + 1, z + dz, BlockRegistry.SnowDrift);
                }
            }
            Tree(8, 21, 1);
            Tree(19, 20, 1);
            Tree(15, 25, 2);
            Tree(5, 27, 3);
            Tree(23, 26, 2);
            Tree(10, 29, 2);
            for (int x = 13; x <= 17; x++)
            for (int z = 10; z <= 14; z++)
            {
                if (covered) Set(x, 4, z, BlockRegistry.WorkPlank);
                if ((x == 13 || x == 17) && z == 13)
                {
                    Set(x, 2, z, BlockRegistry.BranchwoodLog);
                    Set(x, 3, z, BlockRegistry.BranchwoodLog);
                }
            }
            camera.backgroundColor = new Color(.17f, .27f, .34f);
            Aim(new Vector3(16.10f, 2.84f, 10.5f), new Vector3(15.5f, 2.84f, 13.5f));
            camera.fieldOfView = 49;
        }

        // Compare two uninterrupted runs on the same clock, with only the
        // overhead shelter and the viewer's local precipitation changing.
        IEnumerator Signal()
        {
            foreach (bool covered in new[] { false, true })
            {
                SignalClearing(covered);
                var rig = new GameObject("Signal clock");
                rig.transform.SetParent(stage.transform);
                rig.SetActive(false);
                rig.AddComponent<WorldTimeClock>().Configure(1200f, .25f, 1f);
                var manager = rig.AddComponent<CreativeWorldManager>();
                var settings = new WorldGenerationSettings(32, 16, 32, 16, 31, 1, new BlockPosition(16, 2, 10));
                manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                    world, CreativeWorldGenerationPreset.FlatCreative));
                var authority = rig.AddComponent<MultiplayerChunkAuthoritySync>();
                authority.Configure(null, manager);
                var dynamics = rig.AddComponent<EnvironmentDynamicsController>();
                dynamics.Configure(manager, authority);
                manager.SetWeather(WeatherState.Blizzard);
                var cell = new BlockPosition(15, 2, 13);
                world.SetBlock(cell, BlockRegistry.SparkFlare);
                Assert.That(manager.SkyLight.HasSkyAccess(cell), Is.EqualTo(!covered));
                Build();
                if (!covered)
                {
                    var snowHost = new GameObject("Open sky snow");
                    snowHost.transform.SetParent(stage.transform);
                    var weather = snowHost.AddComponent<BlockiverseWeatherVolume>();
                    var snow = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Blockiverse/Art/Sprites/VFX/snowflake_particle.png");
                    Assert.That(snow, Is.Not.Null);
                    weather.Configure(camera.transform, particle, null, snow);
                    weather.SetPrecipitation(PrecipitationKind.Snow, 1f);
                }
                yield return null;
                camera.Render();
                string key = covered ? "signal_roof" : "signal_open";
                int previous = 0;
                int last = covered ? 900 : 675;
                int expired = 0;
                for (int frame = -5 * Rate; frame < 47 * Rate; frame++)
                {
                    int tick = Mathf.Max(0, frame) * SimulationTime.TicksPerSecond / Rate;
                    if (tick > previous)
                    {
                        dynamics.TickDynamics(tick - previous);
                        terrain.RebuildDirty();
                        previous = tick;
                    }
                    bool lit = tick < last;
                    BlockId observed = world.GetBlock(cell);
                    if (observed == BlockRegistry.Air && expired == 0) expired = tick;
                    Assert.That(observed, Is.EqualTo(lit ? BlockRegistry.SparkFlare : BlockRegistry.Air));
                    Assert.That(world.GetBlockState(cell), Is.EqualTo(lit ? tick * (covered ? 6 : 8) : 0));
                    Assert.That(lights.TryGetLight(cell, out _), Is.EqualTo(lit));
                    lights.FindHeatSources(camera.transform.position, out _, out var wick, out _);
                    Assert.That(wick.HasValue, Is.EqualTo(lit));
                    air.SetSources(camera.transform, particle, null, wick, ThermalEffect.None, .16f, false, flare: lit);
                    yield return null;
                    if (frame < 0) continue;
                    if (frame == Rate || frame == 36 * Rate || frame == 46 * Rate)
                    {
                        Assert.That(air.FireParticles > 0, Is.EqualTo(lit));
                        Render(key + "_" + (frame / Rate));
                    }
                    if (movie) Render(key, frame);
                }
                Assert.That(expired, Is.EqualTo(last));
                Assert.That(lights.ActiveEmitterCount, Is.Zero);
                Assert.That(air.FireParticles, Is.Zero);
            }
        }

        // Use the same shape and viewing angle as the first Grove snow study.
        // Target the 49 visible columns so all three depths and the thaw fit
        // in one take. The game controls eligibility, mutations and geometry.
        IEnumerator Canopy()
        {
            Begin(.88f);
            const int side = 32, height = 128, floor = 79, start = 12;
            bool Tundra(int candidate)
            {
                var biomes = new SurvivalBiomeResolver(candidate, height);
                for (int x = start; x < start + 7; x++)
                for (int z = start; z < start + 7; z++)
                    if (biomes.BiomeIndexAt(x, z) != SurvivalBiomeResolver.TundraBiomeIndex)
                        return false;
                return true;
            }
            int seed = 1;
            while (seed < 2048 && !Tundra(seed)) seed++;
            Assert.That(seed, Is.LessThan(2048));
            world = new VoxelWorld(new WorldBounds(side, height, side), 16, seed);
            bool Crown(int x, int z) => x >= 14 && x <= 16 && z >= 15 && z <= 17;
            for (int x = start; x < start + 7; x++)
            for (int z = start; z < start + 7; z++)
            {
                Set(x, floor, z, BlockRegistry.MeadowTurf);
                if (Crown(x, z)) Set(x, floor + 2, z, BlockRegistry.Leafmoss);
            }
            Set(15, floor + 1, 16, BlockRegistry.BranchwoodLog);
            var simulation = new GameObject("Snow column study");
            simulation.transform.SetParent(stage.transform);
            simulation.SetActive(false);
            simulation.AddComponent<WorldTimeClock>().Configure(1200f, .25f, 1f);
            var manager = simulation.AddComponent<CreativeWorldManager>();
            var settings = new WorldGenerationSettings(side, height, side, 16, seed, floor,
                new BlockPosition(1, floor + 1, 1));
            manager.InitializeGeneratedWorld(new GeneratedCreativeWorld(BlockRegistry.Default, settings,
                world, CreativeWorldGenerationPreset.SurvivalLite));
            var authority = simulation.AddComponent<MultiplayerChunkAuthoritySync>();
            authority.Configure(null, manager);
            var dynamics = simulation.AddComponent<EnvironmentDynamicsController>();
            dynamics.Configure(manager, authority);
            manager.SetWeather(WeatherState.HeavySnow);
            Assert.That(manager.TryEvaluateEnvironment(new BlockPosition(15, floor, 13), out var climate), Is.True);
            Assert.That(climate.Precipitation, Is.EqualTo(PrecipitationKind.Snow));
            Assert.That(climate.Temperature, Is.LessThanOrEqualTo(WeatherService.FreezingTemperatureC));

            var focus = new Vector3(15.5f, floor + 2.20f, 15.5f);
            camera.orthographic = true;
            camera.orthographicSize = 3.28f;
            camera.backgroundColor = new Color(.18f, .28f, .33f);
            camera.transform.rotation = Quaternion.Euler(22, -28, 0);
            camera.transform.position = focus - camera.transform.forward * 13f;
            sun.transform.rotation = Quaternion.Euler(55, 28, 0);
            Build();
            var anchor = new GameObject("Snow volume center").transform;
            anchor.SetParent(stage.transform);
            anchor.position = focus;
            var weatherObject = new GameObject("Snow");
            weatherObject.transform.SetParent(stage.transform);
            var weather = weatherObject.AddComponent<BlockiverseWeatherVolume>();
            var flake = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Blockiverse/Art/Sprites/VFX/snowflake_particle.png");
            Assert.That(flake, Is.Not.Null);
            weather.Configure(anchor, particle, null, flake);
            weather.SetPrecipitation(climate.Precipitation, climate.PrecipitationIntensity);
            yield return null;
            camera.Render();
            for (int i = 0; i < Rate * 5; i++) yield return null;

            // Five seconds between visits to each column. Speed up the
            // clear-weather visits for the second half of this comparison.
            int[] visits = { 30, 180, 330, 510, 570, 630 };
            int[] checks = { 15, 95, 245, 404, 552, 612, 690 };
            int check = 0;
            for (int frame = 0; frame < Rate * 24; frame++)
            {
                if (frame == 426)
                {
                    manager.SetWeather(WeatherState.Clear);
                    weather.SetPrecipitation(PrecipitationKind.None, 0f);
                }
                foreach (int visit in visits)
                {
                    int phase = frame - visit;
                    if (phase < 0 || phase >= Rate) continue;
                    for (int slot = phase; slot < 49; slot += Rate)
                    {
                        int index = slot * 17 % 49;
                        int x = start + index % 7, z = start + index / 7;
                        bool changed = visit <= 330 ? dynamics.TryAccumulateSnowAt(world, x, z) :
                            dynamics.TryMeltSnowAt(world, x, z);
                        Assert.That(changed, Is.True, $"Frame {frame}, column {x}, {z}");
                    }
                    terrain.RebuildDirty();
                }
                yield return null;
                if (check < checks.Length && frame == checks[check])
                {
                    int depth = Mathf.Min(check, 6 - check);
                    for (int x = start; x < start + 7; x++)
                    for (int z = start; z < start + 7; z++)
                    {
                        bool crown = Crown(x, z);
                        int y = floor + (crown ? 3 : 1);
                        var layer = world.GetBlock(new BlockPosition(x, y, z));
                        Assert.That(BlockRegistry.SnowDepth(layer), Is.EqualTo(depth));
                        Assert.That(world.GetBlock(new BlockPosition(x, y + 1, z)), Is.EqualTo(BlockRegistry.Air));
                        if (crown)
                            Assert.That(world.GetBlock(new BlockPosition(x, floor + 1, z)),
                                Is.EqualTo(x == 15 && z == 16 ? BlockRegistry.BranchwoodLog : BlockRegistry.Air));
                        if (depth == 3) Assert.That(dynamics.TryAccumulateSnowAt(world, x, z), Is.False);
                    }
                    Assert.That(weather.CurrentEmissionRate > 0f, Is.EqualTo(check < 4));
                    Render("canopy_" + check++);
                }
                if (movie) Render("canopy", frame);
            }
            Assert.That(check, Is.EqualTo(checks.Length));
            Assert.That(weather.GetComponent<ParticleSystem>().particleCount, Is.Zero);
            Debug.Log($"[Canopy] 49 columns, seed {seed}, three growth steps and three clear-weather steps.");
        }

        IEnumerator Carry()
        {
            foreach (var block in new[] { BlockRegistry.Glowwick, BlockRegistry.LumenLamp })
            {
                Begin(.24f);
                Bench(true);
                Set(8, 1, 10, BlockRegistry.StorageCrate);
                Set(7, 1, 9, BlockRegistry.PantryJar);
                Set(9, 1, 10, BlockRegistry.ReedBasket);
                Aim(new Vector3(8.08f, 2.55f, 7.24f), new Vector3(8.46f, 2.02f, 10.37f));
                camera.fieldOfView = 66;
                Build();
                yield return null;
                bool lantern = block == BlockRegistry.LumenLamp;
                string id = lantern ? "lumen_lamp" : "glowwick";
                var model = Portable(block, id);
                void Move(float t)
                {
                    float sweep = Mathf.Sin(t * Mathf.PI * .5f);
                    Vector3 offset = new(.235f + sweep * .132f, -.077f + Mathf.Sin(t * Mathf.PI) * .034f,
                        .639f - .034f * sweep);
                    model.transform.SetPositionAndRotation(camera.transform.TransformPoint(offset),
                        lantern ? Quaternion.Euler(0, -18 + sweep * 34, 0) : Quaternion.Euler(17, 0, 13 + sweep * 16));
                }
                Move(0f);
                lights.Carry(model.transform, block, true);
                yield return null;
                yield return null;
                Assert.That(lights.CarriedBlock, Is.EqualTo(block));
                air.SetSources(camera.transform, particle, null, null, ThermalEffect.None, .1f,
                    false, movingWick: lights.MovingWick);
                yield return Record("carry_" + id, 4, Move);
                lights.PutAway(model.transform);
                model.SetActive(false);
                air.StopImmediately();
                yield return null;
                Render("stow_" + id);
            }
        }
    }
}
#endif
