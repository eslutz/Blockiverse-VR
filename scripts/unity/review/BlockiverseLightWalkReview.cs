#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using Blockiverse.WorldGen;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.TestTools;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using Object = UnityEngine.Object;

// Copy into an isolated PlayMode test assembly only. The input controllers are
// simulated. The Boot ray, inventory, mesher, hand, lighting and HUD are live.
namespace Blockiverse.Tests.PlayMode
{
    public sealed class BlockiverseLightWalkReview : BootScenePlayModeFixture
    {
        static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);

        XRSimulatedController input;
        XRSimulatedHMD view;
        CreativeWorldManager manager;
        BlockiverseInputRig rig;
        XROrigin origin;
        MultiplayerSurvivalSync survival;
        GlowwickLightManager lights;
        Transform hand;
        BlockiverseControllerRole role;
        bool Left => role == BlockiverseControllerRole.Left;
        string output;
        Camera camera;
        Texture2D pixels;
        RenderTexture buffer;
        int floor;
        Vector3 eye;
        int presses;
        Vector3 palmOffset = new(.39f, -.4f, .37f);
        Quaternion wrist = Quaternion.Euler(-68, 12, -3);
        int frameIndex;
        bool rolling;
        BlockiverseStereoCapture recording;
        string sequence;
        bool movie;
        readonly System.Text.StringBuilder soundLog = new();

        [UnityTest]
        public IEnumerator GripAndTriggerPlaceTheLastTwoLights()
        {
            output = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_LIGHT_WALK");
            if (string.IsNullOrWhiteSpace(output)) yield break;
            Directory.CreateDirectory(output);
            yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
            yield return null;
            var menu = Find<BlockiverseMenuController>();
            manager = Find<CreativeWorldManager>();
            rig = Find<BlockiverseInputRig>();
            survival = Find<MultiplayerSurvivalSync>();
            lights = Find<GlowwickLightManager>();
            origin = Find<XROrigin>();
            var originalHand = rig.ActingHand;
            role = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_LIGHT_WALK_LEFT") == "1"
                ? BlockiverseControllerRole.Left : BlockiverseControllerRole.Right;
            bool asyncCompile = ShaderUtil.allowAsyncCompilation;
            float previousDelta = Time.captureDeltaTime;
            GameObject observer = new("Boot eye replay");
            try
            {
                ShaderUtil.allowAsyncCompilation = false;
                Time.captureDeltaTime = 1f / 30;
                menu.EnterGameplay();
                manager.SetGameMode(WorldGameMode.Survival);
                survival.SetMode(PlayerModeState.Survival);
                survival.CommandFeedback += CountPlacement;
                rig.SetPreviewHand(role);
                yield return null;
                Assert.That(rig.ActingHand, Is.EqualTo(role));
                hand = Find<BlockiverseEquippedToolPresenter>().ToolHand.transform;
                if (Left) palmOffset.x *= -1;
                input = InputSystem.AddDevice<XRSimulatedController>();
                InputSystem.SetDeviceUsage(input, Left ? CommonUsages.LeftHand : CommonUsages.RightHand);
                view = InputSystem.AddDevice<XRSimulatedHMD>();
                var items = new Inventory(ItemRegistry.Default);
                items.SetSlot(0, new ItemStack(ItemId.Glowwick, 1));
                items.SetSlot(1, new ItemStack(ItemId.LumenLamp, 1));
                survival.RestoreLocalInventory(items, 2);
                yield return null;
                Workbench();
                var capsule = rig.CharacterController;
                capsule.enabled = false;
                origin.transform.SetPositionAndRotation(new Vector3(7, floor, 5.05f), Quaternion.identity);
                eye = new Vector3(7, floor + 1.64f, 5.05f);
                BlockiverseRigPlacement.NotifyRelocation(origin.transform);
                capsule.enabled = true;
                Physics.SyncTransforms();

                camera = observer.AddComponent<Camera>();
                camera.CopyFrom(origin.Camera);
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.nearClipPlane = .05f;
                camera.fieldOfView = 69;
                buffer = RenderTexture.GetTemporary(1280, 800, 24, RenderTextureFormat.ARGB32);
                camera.targetTexture = buffer;
                camera.aspect = buffer.width / (float)buffer.height;
                pixels = new Texture2D(buffer.width, buffer.height, TextureFormat.RGB24, false);
                yield return Pose(6, 12);
                Assert.That(rig.CanUseHand(role), Is.True);
                Assert.That(lights.CarriedLight, Is.Null);
                Capture("empty");
                movie = System.Environment.GetEnvironmentVariable("BLOCKIVERSE_WORKSHOP_MOVIE") == "1";
                Find<BlockiverseAudioCuePlayer>().CuePlayed += LogSound;
                Record("interaction");
                yield return Pose(6, 24);
                yield return Place(0, "glowwick", BlockRegistry.Glowwick, 6);
                yield return Place(1, "lumen_lamp", BlockRegistry.LumenLamp, 7);
                yield return Pose(7, 14);
                EndRecording(8);
                Assert.That(presses, Is.EqualTo(2));
                Assert.That(lights.IsTrackingEmitter(new BlockPosition(6, floor + 1, 7)), Is.True);
                Assert.That(lights.IsTrackingEmitter(new BlockPosition(7, floor + 1, 7)), Is.True);
                yield return Fittings();
                if (!Left) yield return LivingFalls(menu);
            }
            finally
            {
                recording?.Dispose();
                var player = Find<BlockiverseAudioCuePlayer>();
                if (player != null) player.CuePlayed -= LogSound;
                File.WriteAllText(Path.Combine(output, "sound.txt"), soundLog.ToString());
                survival.CommandFeedback -= CountPlacement;
                rig.SetPreviewHand(originalHand);
                if (camera != null) camera.targetTexture = null;
                if (buffer != null) RenderTexture.ReleaseTemporary(buffer);
                if (pixels != null) Object.Destroy(pixels);
                Object.Destroy(observer);
                if (input != null && input.added) InputSystem.RemoveDevice(input);
                if (view != null && view.added) InputSystem.RemoveDevice(view);
                ShaderUtil.allowAsyncCompilation = asyncCompile;
                Time.captureDeltaTime = previousDelta;
                menu.ShowTitleScreen();
            }
        }

        void CountPlacement(SurvivalCommandResult result, BlockPosition _)
        {
            if (result.Accepted && result.CommandKind == SurvivalCommandKind.PlaceBlock) presses++;
        }

        void Workbench()
        {
            var world = manager.World;
            floor = world.Bounds.Height - 6;
            for (int x = 3; x <= 10; x++)
            for (int z = 3; z <= 9; z++)
            for (int y = -1; y <= 4; y++)
            {
                bool post = x == 3 || x == 10 || z == 9 && (x == 5 || x == 8);
                var id = y == -1 || y == 4 ? BlockRegistry.WorkPlank :
                    post ? BlockRegistry.BranchwoodLog :
                    z == 9 || z == 3 ? BlockRegistry.Graystone :
                    z == 7 && y == 0 ? BlockRegistry.WorkPlank : BlockRegistry.Air;
                world.SetBlock(new BlockPosition(x, floor + y, z), id);
            }
            world.SetBlock(new BlockPosition(5, floor + 1, 7), BlockRegistry.PantryJar);
            world.SetBlock(new BlockPosition(8, floor + 1, 7), BlockRegistry.ReedBasket);
            for (int x = 6; x <= 7; x++)
            for (int y = 2; y <= 3; y++)
                world.SetBlock(new BlockPosition(x, floor + y, 9), BlockRegistry.ClearpaneGlass);
            for (int x = 5; x <= 8; x++)
            for (int z = 6; z <= 8; z++)
                world.SetBlock(new BlockPosition(x, floor + 4, z), BlockRegistry.Air);
            manager.WorldTimeClock.SetNormalizedTime(.55f);
            var renderer = ((BlockiverseWorldPresentation)manager.Presentation).Renderer;
            for (int i = 0; i < 64; i++)
            {
                manager.Presentation.RebuildDirty();
                if (renderer.PendingVisualRebuildCount == 0) break;
            }
            renderer.ProcessPendingColliderRebuilds(int.MaxValue);
            Assert.That(renderer.PendingVisualRebuildCount, Is.Zero);
        }

        IEnumerator Pose(int x, int frames, bool grip = false, bool trigger = false)
        {
            Vector3 from = palmOffset;
            Quaternion start = wrist;
            bool raised = !survival.EquippedItem.IsEmpty;
            Vector3 destination = grip ? new Vector3(.25f, -.17f, .49f) : !raised ?
                new Vector3(.39f, -.4f, .37f) : new Vector3(.36f, -.125f, .66f);
            if (Left) destination.x *= -1;
            var aim = new Vector3(x + .5f, floor + 1, 7.45f);
            // The simulated grip drives the controller. The pointing ray has
            // its own calibrated angle in the absence of a native aim pose.
            Quaternion rotation = !grip ? Quaternion.Euler(-68, Left ? -12 : 12, Left ? 3 : -3) :
                Quaternion.LookRotation(aim - eye - destination) * Quaternion.Inverse(
                    BlockiverseAimPoseRayOrigin.ResolveFallbackLocalRotation(role));
            for (int frame = 0; frame < frames; frame++)
            {
                var root = origin.CameraFloorOffsetObject.transform;
                var head = root.InverseTransformPoint(eye);
                var look = Quaternion.Euler(10, 0, 0);
                InputSystem.QueueStateEvent(view, new XRSimulatedHMDState
                {
                    devicePosition = head, deviceRotation = look,
                    centerEyePosition = head, centerEyeRotation = look,
                    leftEyePosition = head + Vector3.left * .032f, leftEyeRotation = look,
                    rightEyePosition = head + Vector3.right * .032f, rightEyeRotation = look,
                    isTracked = true, trackingState = 3
                });
                float t = Mathf.SmoothStep(0, 1, (frame + 1) / 14f);
                palmOffset = Vector3.Lerp(from, destination, t);
                wrist = Quaternion.Slerp(start, rotation, t);
                InputSystem.QueueStateEvent(input, new XRSimulatedControllerState
                {
                    devicePosition = root.InverseTransformPoint(eye + palmOffset),
                    deviceRotation = wrist,
                    isTracked = true, trackingState = 3,
                    grip = grip ? 1 : 0, trigger = trigger ? 1 : 0
                }.WithButton(ControllerButton.GripButton, grip).WithButton(ControllerButton.TriggerButton, trigger));
                yield return null;
                if (rolling)
                {
                    recording.Frame();
                    Capture(sequence + "/" + (frameIndex++).ToString("D4"));
                }
            }
        }

        IEnumerator Place(int slot, string name, BlockId block, int x)
        {
            survival.SetSelectedHotbarSlot(slot);
            yield return Pose(x, 40);
            Capture("carried_" + name);
            Assert.That(hand.Find(name), Is.Not.Null);
            Assert.That(lights.CarriedBlock, Is.EqualTo(block));
            Assert.That(survival.EquippedItem.Count, Is.EqualTo(1));
            var stand = new BlockPosition(x, floor, 7);
            var target = new BlockPosition(x, floor + 1, 7);
            Assert.That(manager.World.GetBlock(target), Is.EqualTo(BlockRegistry.Air));
            yield return Pose(x, 24);
            var ray = Left ? rig.LeftInteractionRay : rig.RightInteractionRay;
            Assert.That(ray.TryGetCurrent3DRaycastHit(out var hit), Is.True);
            Assert.That(hit.collider.GetComponentInParent<VoxelChunkTarget>().TryGetHitBlock(hit, out var actual), Is.True);
            Assert.That(actual, Is.EqualTo(stand), "Aim at the upper face of the bench.");
            Assert.That(hit.normal.y, Is.GreaterThan(.99f));
            var preview = System.Array.Find(Object.FindObjectsByType<PlacementPreview>(FindObjectsInactive.Include),
                candidate => candidate.IsVisible && candidate.CurrentPosition == target);
            Assert.That(preview, Is.Not.Null);
            Assert.That(preview.IsVisible, Is.True);
            Assert.That(preview.CurrentPosition, Is.EqualTo(target));
            Assert.That(preview.GetComponent<Collider>(), Is.Null);
            var mesh = preview.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh.bounds.size.x, Is.EqualTo(block == BlockRegistry.Glowwick ? .25f : .625f));
            Assert.That(preview.GetComponent<Renderer>().sharedMaterial.renderQueue, Is.GreaterThanOrEqualTo(3000));
            Capture("aim_" + name);
            int before = presses;
            yield return Pose(x, 3, trigger: true);
            yield return Pose(x, 34);
            Capture("placed_" + name);
            Assert.That(presses, Is.EqualTo(before + 1));
            Assert.That(manager.World.GetBlock(target), Is.EqualTo(block));
            Assert.That(lights.IsTrackingEmitter(target), Is.True);
            Assert.That(lights.CarriedLight, Is.Null);
            Assert.That(hand.Find(name), Is.Null);
            Assert.That(survival.EquippedItem.IsEmpty, Is.True);
        }

        IEnumerator Fittings()
        {
            // Move only the supports. An oblique spectator camera reveals the
            // gap behind the shaft and the lantern handle in the previous mesh.
            var world = manager.World;
            for (int x = 4; x <= 9; x++)
            {
                world.SetBlock(new BlockPosition(x, floor, 7), BlockRegistry.Air);
                if (x is not (6 or 7))
                    world.SetBlock(new BlockPosition(x, floor + 1, 7), BlockRegistry.Air);
                for (int y = 0; y <= 3; y++)
                    world.SetBlock(new BlockPosition(x, floor + y, 8), BlockRegistry.WorkPlank);
            }
            var target = new Vector3(7, floor + 1.48f, 7.55f);
            var vantage = new Vector3(4.65f, floor + 1.54f, 5.84f);
            camera.fieldOfView = 35;
            // Leave the player's eye panels behind the oblique view.
            eye.z -= .79f;
            for (int pass = 0; pass < 2; pass++)
            {
                if (pass == 1)
                {
                    for (int x = 6; x <= 7; x++)
                    {
                        world.SetBlock(new BlockPosition(x, floor + 1, 8), BlockRegistry.Air);
                        world.SetBlock(new BlockPosition(x, floor + 2, 7), BlockRegistry.BranchwoodLog);
                    }
                }
                manager.Presentation.RebuildDirty();
                yield return Pose(7, 6);
                Capture(pass == 0 ? "wall" : "ceiling", vantage, target);
            }
        }

        void LogSound(BlockiverseAudioCue cue, AudioClip clip)
        {
            // Keep setup and post-recording assertions out of the video frame numbers.
            string position = rolling ? $"{sequence} {frameIndex}" : $"offscreen {Time.frameCount}";
            soundLog.AppendLine($"{position} {cue} {clip.name}");
        }

        void Record(string id)
        {
            if (!movie) return;
            rolling = true;
            frameIndex = 0;
            sequence = id;
            Directory.CreateDirectory(Path.Combine(output, id));
            recording = new BlockiverseStereoCapture(Path.Combine(output, id + ".f32"));
        }

        void EndRecording(int seconds)
        {
            if (!rolling) return;
            rolling = false;
            recording.Dispose();
            soundLog.AppendLine($"{sequence} {frameIndex} frames {recording.Rate} Hz {recording.Samples} samples {recording.Peak} peak");
            Assert.That(frameIndex, Is.EqualTo(seconds * 30));
            recording.Check(sequence, seconds);
            recording = null;
        }

        IEnumerator LivingFalls(BlockiverseMenuController menu)
        {
            // Two separate basins at the same height. Let the real world clock
            // feed both columns, without directly calling the VFX or audio APIs.
            var player = Find<BlockiverseAudioCuePlayer>();
            var mix = player.FeedbackSettings;
            bool original = mix.ReduceEffects;
            var world = manager.World;
            eye.z += .79f;
            camera.fieldOfView = 69;
            var hot = new BlockPosition(5, floor + 4, 8);
            var cool = new BlockPosition(9, floor + 4, 8);
            for (int x = 3; x <= 11; x++)
            for (int z = 6; z <= 10; z++)
            for (int y = -1; y <= 4; y++)
            {
                bool pool = x != 3 && x != 7 && x != 11 && z != 6 && z != 10;
                var id = y > 0 ? BlockRegistry.Air :
                    y == -1 || !pool ? BlockRegistry.Graystone : x < 7 ? BlockRegistry.Emberflow : BlockRegistry.Brine;
                world.SetBlock(new BlockPosition(x, floor + y, z), id);
            }
            world.SetBlock(hot, BlockRegistry.Emberflow);
            world.SetBlock(cool, BlockRegistry.Brine);
            manager.Presentation.RebuildDirty();
            try
            {
                mix.ReduceEffects = false;
                yield return Pose(7, 135);
                var local = Find<BlockiverseLocalAtmosphere>();
                Assert.That(local, Is.Not.Null);
                void BothSounds()
                {
                    Assert.That(player.IsLoopActive(BlockiverseAudioCue.WaterfallLoop), Is.True, "Brine wash");
                    Assert.That(player.IsLoopActive(BlockiverseAudioCue.EmberfallLoop), Is.True, "Emberfall wash");
                    Assert.That(player.IsLoopActive(BlockiverseAudioCue.MoltenShore), Is.False);
                }
                BothSounds();
                Assert.That(local.SprayParticles, Is.Positive);
                Capture("both");
                Record("falls");
                yield return Pose(7, 90);
                mix.ReduceEffects = true;
                yield return Pose(7, 60);
                BothSounds();
                Assert.That(local.SprayParticles, Is.Zero, "Reduced effects should leave the sound alone.");
                mix.ReduceEffects = false;
                yield return Pose(7, 90);
                Assert.That(local.SprayParticles, Is.Positive);
                EndRecording(8);
                // Duck into the brine basin on the other side of the rim.
                // Both columns are still fed while the listener is underwater.
                Vector3 dry = eye;
                eye = new Vector3(8.5f, floor + .52f, 7.5f);
                yield return Pose(7, 18);
                Vector3 head = origin.Camera.transform.position;
                var submerged = WeatherExposure.Sample(world, VoxelWorldCoordinates.ToBlockPosition(head), head);
                Assert.That(submerged.IsSubmerged, Is.True, $"Head {head}, brine surface {floor + 1}");
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.SubmergedLoop), Is.True, "Underwater bed");
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.WaterfallLoop), Is.False, "Water muted below");
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.EmberfallLoop), Is.False, "Heat muted below");
                Assert.That(local.SprayParticles, Is.Zero);
                int pops = 0;
                void CountPop(BlockiverseAudioCue cue, AudioClip _)
                {
                    if (cue == BlockiverseAudioCue.EmberPop) pops++;
                }
                player.CuePlayed += CountPop;
                try { yield return Pose(7, 33); }
                finally { player.CuePlayed -= CountPop; }
                Assert.That(pops, Is.Zero, "No hot impacts underwater");
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.SubmergedLoop), Is.True);
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.WaterfallLoop), Is.False);
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.EmberfallLoop), Is.False);
                Assert.That(local.SprayParticles, Is.Zero);
                soundLog.AppendLine($"offscreen {Time.frameCount} Underwater impact voices and spray clear");
                eye = dry;
                yield return Pose(7, 27);
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.SubmergedLoop), Is.False, "Surfaced");
                BothSounds();
                Assert.That(local.SprayParticles, Is.Positive);
                soundLog.AppendLine($"offscreen {Time.frameCount} Resurfaced with both washes and spray");
                menu.OnMenuPressed();
                yield return null;
                yield return null;
                Assert.That(menu.IsActiveScreen(MenuActions.PauseScreen), Is.True);
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.WaterfallLoop), Is.False);
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.EmberfallLoop), Is.False);
                Assert.That(local.SprayParticles, Is.Zero);
                menu.OnMenuPressed();
                yield return Pose(7, 27);
                BothSounds();
                IEnumerator RemoveSource(BlockPosition cell, BlockiverseAudioCue cue)
                {
                    world.SetBlock(cell, BlockRegistry.Air);
                    var sample = new CascadeImpacts();
                    float start = Time.time;
                    // 200 ms to notice a change and 420 ms for the longest fade.
                    for (int i = 0; i < 4; i++)
                    {
                        yield return Pose(7, 6);
                        sample.Sample(world, camera.transform.position);
                        File.AppendAllText(Path.Combine(output, "settle.txt"),
                            $"{cue} t={Time.time-start:F3}, " +
                            $"water={sample.Water.Count}, ember={sample.Embers.Count}, " +
                            $"source={world.GetBlock(cell)}, lip={world.FlowLevel(new BlockPosition(cell.X, floor + 1, cell.Z))}, " +
                            $"playing={player.IsLoopActive(cue)}, particles={local.SprayParticles}\n");
                        Assert.That(cue == BlockiverseAudioCue.WaterfallLoop ?
                            sample.Water.Count : sample.Embers.Count, Is.Zero, "Detached stream");
                        if (!player.IsLoopActive(cue)) break;
                    }
                    Assert.That(player.IsLoopActive(cue), Is.False, cue.ToString());
                }
                yield return RemoveSource(cool, BlockiverseAudioCue.WaterfallLoop);
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.EmberfallLoop), Is.True);
                yield return RemoveSource(hot, BlockiverseAudioCue.EmberfallLoop);
                Assert.That(local.SprayParticles, Is.Zero);
                // The uncovered pool should retain its quiet shore and lose the roar.
                Assert.That(player.IsLoopActive(BlockiverseAudioCue.MoltenShore), Is.True);
                Capture("pools");
            }
            finally { mix.ReduceEffects = original; }
        }

        void Capture(string name, Vector3? vantage = null, Vector3? target = null)
        {
            var here = origin.Camera.transform;
            if (!rolling) Debug.Log($"[Light walk] {name} eye={here.position} hand={hand.position} carry={lights.CarriedBlock}");
            camera.transform.SetPositionAndRotation(vantage ?? here.position,
                target.HasValue ? Quaternion.LookRotation(target.Value - vantage.Value) : here.rotation);
            var previous = RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active = buffer;
                pixels.ReadPixels(new Rect(0, 0, buffer.width, buffer.height), 0, 0);
                pixels.Apply(false);
                File.WriteAllBytes(Path.Combine(output, name + ".png"), pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; }
        }
    }
}
#endif
