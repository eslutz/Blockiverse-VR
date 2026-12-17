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

// Optional in-engine review. Only install in an isolated PlayMode test assembly
// together with BlockiverseStereoCapture. The last shot stages one encounter
// by the survey camp. Movement, light, poses, audio and terrain are live.
namespace Blockiverse.Tests.PlayMode
{
    public sealed class BlockiverseLivingWalk : BootScenePlayModeFixture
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
        int serial;
        bool proof;
        static Vector3 Center(BlockPosition at) => new(at.X + .5f, at.Y, at.Z + .5f);

        [UnityTest]
        public IEnumerator RecordTheWickkeeperAndTheNightRoad()
        {
            output = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_LIVING_WALK");
            if (string.IsNullOrWhiteSpace(output)) yield break;
            proof = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WALK_PROOF") == "1";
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
                form.Q<TextField>("bv-seed-field").value = "6401";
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
                camera.fieldOfView = 47;
                buffer = RenderTexture.GetTemporary(1280, 720, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = buffer;
                camera.aspect = 16f / 9;
                pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);

                var nell = sync.ExportPopulation().actors.Single(a => a.kind == NpcKind.Nell);
                var spot = Center(nell.Feet);
                Stand(spot + new Vector3(0, 1.6f, -2));
                yield return null;
                Assert.That(sync.TryInteractNpc(nell.id, NpcRequest.Talk), Is.True);
                Step();
                yield return null;
                Stand(spot + new Vector3(0, 1.6f, -5));
                yield return Settle();
                yield return Film("camp", 3, spot + new Vector3(-.57f, 1.39f, -2.65f),
                    spot + new Vector3(.15f, 1.25f, -2.29f), spot + new Vector3(0, .87f, 0));

                Assert.That(world.Sites.TryFind(WorldSites.Village, out var village), Is.True);
                var garden = Center(village);
                Stand(garden + new Vector3(-4, 1.65f, 6));
                Step();
                yield return Settle();
                var flock = sync.ExportPopulation().actors.Where(a => a.kind == NpcKind.Tuftback &&
                    Distance2(village, a.Feet) < 110).ToArray();
                Assert.That(flock.Length, Is.GreaterThanOrEqualTo(2));
                var lamb = (Center(flock[0].Feet) + Center(flock[1].Feet)) * .5f;
                Debug.Log("[Living walk] Pasture " + lamb + " village " + garden);
                // Look in from the water. The caretaker crosses between the
                // Tuftbacks and the garden gate on the opposite side.
                yield return Film("pasture", 3, lamb + new Vector3(-4.12f, 1.86f, -.78f),
                    lamb + new Vector3(-3.4f, 1.45f, -.06f), lamb + Vector3.up * .86f);

                var kate = sync.ExportPopulation().actors.Single(a => a.kind == NpcKind.Kate);
                spot = Center(kate.Feet);
                Stand(spot + new Vector3(0, 1.6f, 2));
                yield return null;
                Assert.That(sync.TryInteractNpc(kate.id, NpcRequest.Talk), Is.True);
                Step();
                yield return null;
                Stand(spot + new Vector3(0, 1.6f, 6));
                yield return Settle();
                yield return Film("kate", 3, spot + new Vector3(1.02f, 1.36f, 2.55f),
                    spot + new Vector3(-.32f, 1.33f, 2.5f), spot + Vector3.up * .96f);

                clock.SetNormalizedTime(.44f);
                Stand(garden + new Vector3(0, 1.6f, 8));
                for (int t = 0; t < 920; t++)
                {
                    Step();
                    yield return null;
                    if (sync.VisibleNpcs.Any(a => a.Kind == NpcKind.Clara && a.Action == NpcAction.Talk) &&
                        sync.VisibleNpcs.Any(a => a.Kind == NpcKind.Della && a.Action == NpcAction.Talk)) break;
                }
                var clara = sync.VisibleNpcs.Single(a => a.Kind == NpcKind.Clara);
                var della = sync.VisibleNpcs.Single(a => a.Kind == NpcKind.Della);
                Assert.That(Distance2(clara.Feet, della.Feet), Is.LessThanOrEqualTo(9),
                    $"Clara stopped at {clara.Feet}. Della stopped at {della.Feet}.");
                Assert.That(clara.Action, Is.EqualTo(NpcAction.Talk));
                Assert.That(della.Action, Is.EqualTo(NpcAction.Talk));
                var pair = (Center(clara.Feet) + Center(della.Feet)) * .5f;
                yield return Settle();
                yield return Film("garden", 3, pair + new Vector3(.61f, 1.43f, 3.49f),
                    pair + new Vector3(-.29f, 1.31f, 3.16f), pair + Vector3.up * .92f);

                Assert.That(world.Sites.TryFind(WorldSites.Kiln, out var yard), Is.True);
                camera.fieldOfView = 41;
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
                var target = Center(Offset(yard, -1, 0, 4));
                yield return Film("night", 6, target + new Vector3(.4f, 2.2f, 6.15f),
                    target + new Vector3(-.25f, 1.7f, 5.9f), target + Vector3.up * .76f, wick);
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

        IEnumerator Film(string name, int seconds, Vector3 from, Vector3 to, Vector3 target, BlockPosition? wick = null)
        {
            bool escaped = false, lit = false;
            int warning = -1;
            int frames = seconds * Fps;
            Debug.Log($"[Living walk] {name} at frame {serial}");
            using var sound = new BlockiverseStereoCapture(Path.Combine(output, name + ".f32"));
            for (int frame = 0; frame < frames; frame++)
            {
                if (wick.HasValue && frame % 6 == 0)
                {
                    var animal = sync.VisibleNpcs.Single(a => a.Kind == NpcKind.Veilpaw);
                    Debug.Log($"[Living walk] {frame} {animal.Feet} {animal.Action} light {animal.Light} health {animal.Hp}");
                    Assert.That(animal.Hp, Is.EqualTo(NpcCatalog.Get(animal.Kind).Health));
                    if (warning < 0 && animal.Action == NpcAction.Telegraph) warning = frame;
                    if (warning >= 0 && !lit && frame - warning >= 6)
                    {
                        world.World.SetBlock(wick.Value, BlockRegistry.Glowwick);
                        world.Presentation.RebuildDirty();
                        lit = true;
                    }
                    if (lit && animal.Action == NpcAction.Retreat) escaped = true;
                    Step();
                }
                yield return null;
                sound.Frame();
                float t = Mathf.SmoothStep(0, 1, frame / (float)(frames - 1));
                var eye = Vector3.Lerp(from, to, t);
                camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                if (!proof || frame % 15 == 0 || frame == frames - 1) Capture();
                serial++;
            }
            Debug.Log($"[Living walk] {name} audio {sound.Rate} Hz peak {sound.Peak} samples {sound.Samples}");
            if (wick.HasValue) Assert.That(escaped, Is.True);
        }

        void Capture()
        {
            var previous = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = buffer;
                pixels.ReadPixels(new Rect(0, 0, buffer.width, buffer.height), 0, 0);
                pixels.Apply(false);
                File.WriteAllBytes(Path.Combine(output, $"image-{serial:D4}.png"), pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; }
        }
    }
}
#endif
