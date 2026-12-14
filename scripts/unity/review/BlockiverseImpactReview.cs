#if UNITY_EDITOR
// Install alongside BlockiverseWorkshopReview.cs in an isolated PlayMode test
// project. Frames and the stereo Unity mixer are captured on the same clock.
using System.Collections;
using System.IO;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed partial class BlockiverseWorkshopReview
    {
        BlockiverseAudioCuePlayer sound;
        readonly CascadeFeedback falls = new();
        int takeFrame;
        System.Text.StringBuilder log;

        [UnityTest, Timeout(900000)]
        public IEnumerator SoundTakes() => SetUpStage(SoundStage);

        IEnumerator SoundStage(string filter)
        {
            Assert.That(legacy, Is.False);
            var selection = filter.Split(',');
            bool Include(string id) => filter.Length == 0 || selection.Contains(id);
            var listeners = Object.FindObjectsByType<AudioListener>(FindObjectsSortMode.None)
                .Where(l => l.enabled).ToArray();
            foreach (var listener in listeners) listener.enabled = false;
            camera.gameObject.AddComponent<AudioListener>();
            var rig = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Blockiverse/Prefabs/BlockiverseXRRig.prefab");
            var mix = camera.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            EditorUtility.CopySerialized(rig.GetComponent<BlockiverseFeedbackSettings>(), mix);
            sound = camera.gameObject.AddComponent<BlockiverseAudioCuePlayer>();
            sound.enabled = false;
            EditorUtility.CopySerialized(rig.GetComponent<BlockiverseAudioCuePlayer>(), sound);
            var props = new SerializedObject(sound);
            props.FindProperty("audioSource").objectReferenceValue = camera.GetComponent<AudioSource>();
            props.FindProperty("interactionController").objectReferenceValue = null;
            props.FindProperty("feedbackSettings").objectReferenceValue = mix;
            props.ApplyModifiedPropertiesWithoutUndo();
            sound.enabled = true;
            sound.CuePlayed += (cue, clip) => log?.AppendLine($"{takeFrame} {cue} {clip.name}");
            File.WriteAllText(Path.Combine(folder, "mix.txt"),
                $"Stereo f32le {AudioSettings.outputSampleRate} Hz / {Rate} fps. Master {mix.MasterVolume} weather {mix.WeatherVolume} effects {mix.EffectsVolume}.");
            try
            {
                foreach (var name in new[] { "torch", "campfire", "carry", "freshwater", "emberflow", "brine", "curtain", "crossing" })
                {
                    if (!Include(name)) continue;
                    if (name == "torch" || name == "campfire" || name == "carry") yield return FireTake(name);
                    else yield return FallTake(name);
                    falls.Stop(sound);
                    sound.StopAllLoops();
                    air.StopImmediately();
                    Assert.That(air.SprayParticles + air.FireParticles, Is.Zero);
                    yield return null;
                }
            }
            finally
            {
                falls.Stop(sound);
                sound.StopAllLoops();
                foreach (var listener in listeners) if (listener != null) listener.enabled = true;
            }
        }

        IEnumerator StereoTake(string name, int seconds, System.Action<int> tick)
        {
            camera.Render();
            log = new System.Text.StringBuilder();
            using var audio = new BlockiverseStereoCapture(Path.Combine(folder, name + ".f32"));
            try
            {
                for (takeFrame = -30; takeFrame < Rate * seconds; takeFrame++)
                {
                    tick(takeFrame);
                    yield return null;
                    audio.Frame(takeFrame >= 0);
                    if (takeFrame < 0) continue;
                    if (takeFrame == Rate || takeFrame == Rate * 4 || takeFrame == Rate * 6)
                        Render(name + "-" + takeFrame);
                    Render(name, takeFrame);
                }
            }
            finally
            {
                log.AppendLine($"Frames {takeFrame} samples {audio.Samples} stereo peak {audio.Peak}");
                File.WriteAllText(Path.Combine(folder, name + ".txt"), log.ToString());
                log = null;
            }
            audio.Check(name, seconds);
        }

        IEnumerator FireTake(string name)
        {
            bool hand = name == "carry";
            bool fire = name == "campfire";
            Begin(.34f);
            Bench(false);
            var id = fire ? BlockRegistry.Campfire : BlockRegistry.Glowwick;
            if (!hand) Set(8, 2, 9, id);
            Set(6, 2, 10, BlockRegistry.PantryJar);
            Set(10, 2, 10, BlockRegistry.ReedBasket);
            var subject = new Vector3(8.5f, fire ? 2.48f : 2.62f, 9.5f);
            var eye = new Vector3(9.24f, 3.14f, 7.62f);
            Aim(eye, subject);
            camera.fieldOfView = hand ? 51 : 42;
            Build();
            yield return null;
            GameObject model = null;
            if (hand)
            {
                model = Portable(BlockRegistry.Glowwick, "glowwick");
                model.transform.position = eye + camera.transform.forward * .75f;
                lights.Carry(model.transform, BlockRegistry.Glowwick, true);
                yield return null;
            }
            lights.FindHeatSources(eye, out var flame, out var torch, out _);
            Assert.That(hand ? lights.MovingWick != null : fire ? flame.HasValue : torch.HasValue, Is.True);
            yield return StereoTake(name, 6, frame =>
            {
                float phase = Mathf.Max(frame, 0) * Mathf.PI / (3 * Rate);
                if (hand)
                {
                    Vector3 tip = eye + camera.transform.forward * .79f +
                        camera.transform.up * (-.014f + .026f * Mathf.Sin(phase)) +
                        camera.transform.right * (.18f * Mathf.Cos(phase));
                    model.transform.rotation = Quaternion.Euler(23 + Mathf.Sin(phase) * 13, -17, Mathf.Cos(phase) * 21);
                    model.transform.position += tip - HeldItemGeometry.LightSocket(model.transform, id);
                }
                else Aim(eye + new Vector3(Mathf.Sin(phase) * .48f, Mathf.Sin(phase) * .15f, 0), subject);
                if (frame % 6 == 0)
                {
                    air.SetSources(camera.transform, particle, flame, torch, ThermalEffect.None, .14f, false,
                        movingWick: hand ? lights.MovingWick : null);
                    sound.BlendLoop(fire ? BlockiverseAudioCue.CampfireLoop : BlockiverseAudioCue.TorchLoop,
                        fire ? 1 : .70f, worldPosition: hand ? lights.MovingWick.position : fire ? flame : torch);
                }
                if (frame == Rate) Assert.That(air.FireParticles, Is.Positive);
            });
        }

        IEnumerator FallTake(string name)
        {
            bool hot = name == "emberflow";
            bool wide = name == "curtain";
            bool crossing = name == "crossing";
            var family = hot ? FluidFamily.Emberflow : name == "brine" ? FluidFamily.Brine : FluidFamily.Freshwater;
            Begin(hot ? .43f : .91f);
            for (int z = 0; z < 16; z++)
            for (int x = 0; x < 16; x++)
            {
                bool bank = x < 3 || z < 3 || x > 13 || z > 13 || crossing && x == 8;
                Set(x, 0, z, hot ? BlockRegistry.DarkSlate : (x + z) % 4 == 0 ? BlockRegistry.RiverSilt : BlockRegistry.PaleSand);
                if (bank)
                {
                    int height = crossing && x == 8 ? 2 : 2 + ((17*x + 37*z + x*z) % 4);
                    for (int y = 1; y <= height; y++)
                        Set(x, y, z, y == height && !hot ? BlockRegistry.MeadowTurf :
                            (x+y+z) % 3 == 1 ? BlockRegistry.Graystone : BlockRegistry.DarkSlate);
                }
                else Set(x, 1, z, FluidBlocks.SourceOf(crossing && x < 8 ? FluidFamily.Emberflow : family));
            }
            var left = new BlockPosition(crossing ? 6 : 8, 6, 8);
            var right = new BlockPosition(crossing ? 10 : 9, 6, 8);
            if (wide)
                for (int y = 2; y <= 6; y++)
                for (int x = 7; x <= 10; x++) Set(x, y, 9, BlockRegistry.DarkSlate);
            var flow = new FluidFlowService();
            flow.Configure(world, 31);
            world.BlockChanged += e => flow.OnBlockChanged(world, e);
            if (!crossing) world.SetBlock(left, FluidBlocks.SourceOf(family));
            if (wide) world.SetBlock(right, FluidBlocks.SourceOf(family));
            flow.Tick(world, 150);
            var focus = new Vector3(wide ? 9f : 8.5f, 2.60f, 8.5f);
            var eye = new Vector3(6.73f, 3.53f, 5.61f);
            Aim(eye, focus);
            camera.fieldOfView = 56;
            Build();
            yield return null;
            yield return StereoTake(name, crossing ? 11 : 8, frame =>
            {
                if (crossing)
                {
                    Aim(new Vector3(8.5f, 4.1f, 4.45f), focus);
                    camera.fieldOfView = 61;
                    if (frame == 18) world.SetBlock(right, BlockRegistry.Freshwater);
                    if (frame == 93) world.SetBlock(left, BlockRegistry.Emberflow);
                    if (frame == 201) world.SetBlock(right, BlockRegistry.Air);
                    if (frame == 267) world.SetBlock(left, BlockRegistry.Air);
                    if (frame >= 0) flow.Tick(world, 150 + frame * 2);
                    terrain.RebuildDirty();
                }
                else if (wide) Aim(new Vector3(7.32f, 3.64f, 5.22f), focus);
                else
                {
                    // Three fixed views. Finish directly overhead so a thick
                    // column cannot occlude its back spray, even in molten rock.
                    if (frame < 3*Rate) Aim(eye, focus);
                    else if (frame < 5*Rate) Aim(new Vector3(10.54f, 3.44f, 10.90f), focus);
                    else
                    {
                        camera.orthographic = true;
                        camera.orthographicSize = 1.78f;
                        camera.transform.SetPositionAndRotation(new Vector3(8.5f, 7.48f, 8.5f),
                            Quaternion.LookRotation(Vector3.down, Vector3.forward));
                    }
                    camera.fieldOfView = 53;
                }
                if (frame % 6 == 0)
                {
                    falls.Sample(world, camera.transform.position, null, sound);
                    air.SetSources(camera.transform, particle, null, null, ThermalEffect.None, 0, false,
                        cascade: falls.Impacts);
                    var n = falls.Impacts.Water.Count;
                    var m = falls.Impacts.Embers.Count;
                    if (frame >= 0) log.AppendLine($"{frame} Water {n} Hot {m} Live {air.SprayParticles}");
                    if (!crossing && frame >= 0)
                        Assert.That(n + m, Is.EqualTo(4), name);
                }
                falls.Tick(Time.time, sound, air);
                if (!crossing && frame == Rate) Assert.That(air.SprayParticles, Is.Positive);
            });
        }
    }
}
#endif
