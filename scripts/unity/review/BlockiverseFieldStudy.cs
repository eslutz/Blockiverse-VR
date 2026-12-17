#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Npc;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Blockiverse.Npc.NpcNavigation;
using Object = UnityEngine.Object;

// Optional in-engine review. Copy into an isolated PlayMode assembly only.
// Film actors from NpcWorldPresenter. No prefab or mesh is substituted here.
namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class BlockiverseFieldStudy : BootScenePlayModeFixture
    {
        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
        const int Fps = 30;
        CreativeWorldManager world;
        MultiplayerSurvivalSync sync;
        XROrigin origin;
        Camera camera;
        RenderTexture buffer;
        Texture2D pixels;
        string output;

        static Vector3 Center(BlockPosition at) => new(at.X + .5f, at.Y, at.Z + .5f);

        [UnityTest]
        public IEnumerator ObserveFieldModelsInSurvival() => InSurvival(6401);

        IEnumerator InSurvival(int seed, System.Func<IEnumerator> survey = null)
        {
            output = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_FIELD_STUDY");
            if (string.IsNullOrWhiteSpace(output)) yield break;
            Directory.CreateDirectory(output);
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            world = Find<CreativeWorldManager>();
            sync = Find<MultiplayerSurvivalSync>();
            var rig = Find<BlockiverseInputRig>();
            origin = rig.GetComponent<XROrigin>();
            var observer = new GameObject("Field camera");
            bool original = rig.CharacterController.enabled;
            float delta = Time.captureDeltaTime;
            bool compiling = ShaderUtil.allowAsyncCompilation;
            try
            {
                menu.ShowTitleScreen();
                menu.DispatchAction(MenuActions.TitleNewWorld);
                yield return null;
                var form = Find<NewWorldScreenController>().Root;
                form.Q<TextField>("bv-name-field").value = "Field camera";
                form.Q<TextField>("bv-seed-field").value = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
                menu.DispatchAction(MenuActions.NewWorldCreate);
                double deadline = Time.realtimeSinceStartupAsDouble + 90;
                while (Time.realtimeSinceStartupAsDouble < deadline && (!BlockiverseRuntimeState.AllowWorldInput ||
                    rig.LocomotionSuppressed || sync.Journal == null || world.Sites == null)) yield return null;
                Assert.That(sync.Journal, Is.Not.Null);
                yield return new WaitForSecondsRealtime(1);
                ShaderUtil.allowAsyncCompilation = false;
                Time.captureDeltaTime = 1f / Fps;
                rig.CharacterController.enabled = false;
                var clock = world.WorldTimeClock;
                clock.SetTimeScale(0);
                clock.SetNormalizedTime(.28f);
                camera = observer.AddComponent<Camera>();
                camera.CopyFrom(origin.Camera);
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.nearClipPlane = .05f;
                camera.fieldOfView = 42;
                buffer = RenderTexture.GetTemporary(1600, 900, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = buffer;
                camera.aspect = 16f / 9;
                pixels = new Texture2D(1600, 900, TextureFormat.RGB24, false);

                if (survey != null)
                {
                    Assert.That(world.World.Seed, Is.EqualTo(seed));
                    yield return survey();
                    yield break;
                }

                if (System.Environment.GetEnvironmentVariable("BLOCKIVERSE_FIELD_RESIDENTS") == "1")
                {
                    var nav = new NpcNavigation(world.World, BlockRegistry.Default);
                    foreach (var kind in NpcCatalog.Residents)
                    {
                        var resident = sync.ExportPopulation().actors.Single(a => a.kind == kind);
                        Stand(Center(Approach(nav, resident.Feet)) + Vector3.up * 1.57f);
                        Step();
                        yield return Settle();
                        // A resident can take a scheduled step while the new
                        // chunk becomes visible. Keep the real range and wall test.
                        var settled = sync.ExportPopulation().actors.Single(a => a.id == resident.id);
                        Stand(Center(Approach(nav, settled.Feet)) + Vector3.up * 1.57f);
                        yield return null;
                        Assert.That(sync.TryInteractNpc(settled.id, NpcRequest.Talk), Is.True, kind.ToString());
                        Step();
                        yield return Settle();
                        yield return Actor(kind, NpcCatalog.Get(kind).Id);
                    }
                    yield break;
                }

                var clara = sync.ExportPopulation().actors.Single(a => a.kind == NpcKind.Clara);
                var market = Center(clara.Feet);
                Stand(market + new Vector3(0, 1.57f, 2));
                Step();
                yield return Settle();
                Assert.That(sync.TryInteractNpc(clara.id, NpcRequest.Talk), Is.True);
                Step();
                yield return Settle();
                yield return Actor(NpcKind.Clara, "glassway");

                Assert.That(world.Sites.TryFind(WorldSites.Village, out var village), Is.True);
                var flock = sync.ExportPopulation().actors.First(a => a.kind == NpcKind.Tuftback &&
                    Distance2(village, a.Feet) < 110);
                Stand(Center(flock.Feet) + new Vector3(0, 1.65f, 3));
                Step();
                yield return Settle();
                yield return Actor(NpcKind.Tuftback, "pasture");

                // One staged night encounter using the real host simulation.
                Assert.That(world.Sites.TryFind(WorldSites.Kiln, out var yard), Is.True);
                clock.RestoreElapsedTicks(4L * WorldConstants.TicksPerDay);
                clock.SetNormalizedTime(.58f);
                var start = Offset(yard, 3, 0, 4);
                var traveler = Offset(yard, -5, 0, 4);
                var wick = Offset(yard, -4, 0, 5);
                Stand(Center(traveler) + Vector3.up * 1.55f);
                yield return null;
                var save = sync.ExportPopulation();
                foreach (var p in save.players) p.safeUntil = 0;
                save.nextSpawn = clock.TotalElapsedTicks + 10000;
                var cat = new NpcActor { id = save.nextId++, Feet = start, Home = start, kind = NpcKind.Veilpaw,
                    hp = NpcCatalog.Get(NpcKind.Veilpaw).Health, facing = 6 };
                save.actors = new[] { cat };
                Debug.Log("[Living walk] Night " + yard + " start light " + world.LightAt(start) +
                    " traveler light " + world.LightAt(traveler) + " wick site " + world.World.GetBlock(wick));
                sync.RestorePopulation(save);
                Step();
                yield return Settle();
                yield return Actor(NpcKind.Veilpaw, "night");

                bool lit = false;
                for (int sample = 0; sample < 28; sample++)
                {
                    var view = sync.VisibleNpcs.Single(a => a.Kind == NpcKind.Veilpaw);
                    Debug.Log($"[FieldStudy] Night {sample}: {view.Action}, light {view.Light}, HP {view.Hp}");
                    Assert.That(view.Hp, Is.EqualTo(NpcCatalog.Get(NpcKind.Veilpaw).Health));
                    if (view.Action == NpcAction.Telegraph && !lit)
                    {
                        yield return Actor(NpcKind.Veilpaw, "warning");
                        world.World.SetBlock(wick, BlockRegistry.Glowwick);
                        world.Presentation.RebuildDirty();
                        lit = true;
                    }
                    if (lit && view.Action == NpcAction.Retreat)
                    {
                        yield return Actor(NpcKind.Veilpaw, "retreat");
                        yield break;
                    }
                    Step();
                    yield return Settle();
                }
                Assert.Fail("Veilpaw never reached a telegraphed pounce and light-driven retreat.");
            }
            finally
            {
                rig.CharacterController.enabled = original;
                ShaderUtil.allowAsyncCompilation = compiling;
                Time.captureDeltaTime = delta;
                if (camera != null) camera.targetTexture = null;
                if (buffer != null) RenderTexture.ReleaseTemporary(buffer);
                Object.Destroy(observer);
                if (pixels != null) Object.Destroy(pixels);
            }
        }

        static BlockPosition Approach(NpcNavigation nav, BlockPosition feet)
        {
            // At the Copper Kettle the original fixed offset can put the
            // observer behind a wall. Look for clear floor around the speaker.
            for (int reach = 2; reach >= 1; reach--)
                for (int dz = reach; dz >= -reach; dz--)
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        if (Mathf.Abs(dx) + Mathf.Abs(dz) != reach) continue;
                        var floor = Offset(feet, dx, 0, dz);
                        if (nav.Walkable(floor) &&
                            nav.Clear(Offset(floor, 0, 1, 0), Offset(feet, 0, 1, 0))) return floor;
                    }
            throw new System.InvalidOperationException($"No clear approach to {feet}");
        }

        void Stand(Vector3 eye)
        {
            origin.MoveCameraToWorldLocation(eye);
            BlockiverseRigPlacement.NotifyRelocation(origin.transform);
        }

        void Step()
        {
            var clock = world.WorldTimeClock;
            clock.RestoreElapsedTicks(clock.TotalElapsedTicks + NpcSimulation.Period);
        }

        IEnumerator Settle()
        {
            for (int i = 0; i < 40; i++) yield return null;
        }

        IEnumerator Actor(NpcKind kind, string name)
        {
            var mesh = Object.FindObjectsByType<SkinnedMeshRenderer>()
                .Where(r => r.enabled && r.sharedMesh != null && r.sharedMesh.name.StartsWith(NpcCatalog.Get(kind).Id + "_"))
                .OrderBy(r => Vector3.Distance(r.transform.position, origin.Camera.transform.position)).First();
            Assert.That(mesh.sharedMaterial.shader.name, Is.EqualTo("Blockiverse/Field Surface"));
            var root = mesh.transform;
            var forward = root.forward;
            bool human = kind.Named();
            var feet = root.position;
            Debug.Log($"[FieldStudy] {name} {mesh.sharedMesh.name} at {feet} heading {forward}");
            // Moving the player during the night approach would move the target away from the wick.
            if (kind != NpcKind.Veilpaw) Stand(feet - root.right * 4.5f + Vector3.up * 1.6f);
            yield return null;
            float[] angles = human
                ? new[] { -21f, 26f, 0f, 54f, -53f, 145f, 180f, -36f }
                : new[] { -21f, 26f, 0f, 54f, -53f };
            for (int index = 0; index < angles.Length; index++)
            {
                float angle = angles[index];
                bool rear = Mathf.Abs(angle) > 90f;
                bool close = index == 1 || index == 2 || index == 7;
                float height = NpcCatalog.Get(kind).Height;
                float distance = human ? height * 1.57f : 2.47f;
                float level = human ? 1.43f : 1.21f;
                float aim = human ? height * .507f : .49f;
                if (rear)
                {
                    // Include the pack base and the embroidery below it.
                    distance = 1.58f;
                    level = height * .91f;
                    aim = height * .677f;
                }
                else if (close)
                {
                    distance = human ? 1.16f : 1.98f;
                    level = human ? height * .925f : .81f;
                    aim = human ? height * .774f : .49f;
                }
                var target = feet + Vector3.up * aim;
                if (!human) target += forward * .13f;
                var eye = feet + Vector3.up * level + Quaternion.Euler(0, angle, 0) * forward * distance;
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                yield return null;
                Capture(name + "-" + index);
            }
        }

        void Capture(string shot)
        {
            var previous = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = buffer;
                pixels.ReadPixels(new Rect(0, 0, buffer.width, buffer.height), 0, 0);
                pixels.Apply(false);
                File.WriteAllBytes(Path.Combine(output, shot + ".png"), pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; }
        }
    }
}
#endif
