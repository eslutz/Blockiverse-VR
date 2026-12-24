using Blockiverse.Core;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Blockiverse.Gameplay;
using Blockiverse.WorldGen;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    // The delay between seeing a bolt and hearing it is the strongest distance cue the game has,
    // and it is the one part of the thunder work that cannot be tested in EditMode -- the drain
    // runs on Update, and EditMode has no frame loop.
    public sealed class ThunderDelayPlayModeTests
    {
        readonly List<GameObject> objectsToDestroy = new();
        readonly List<AudioClip> clips = new();

        [SetUp]
        public void SetUp() => BlockiverseRuntimeState.SetRouterState(false, true);

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.Destroy(target);
            }

            objectsToDestroy.Clear();
            foreach (AudioClip clip in clips)
                Object.Destroy(clip);
            clips.Clear();
            BlockiverseRuntimeState.Reset();
        }

        (WeatherFeedbackController controller, List<BlockiverseAudioCue> played) CreateController()
        {
            var audioObject = new GameObject("Thunder Audio Cue Player");
            objectsToDestroy.Add(audioObject);
            if (Object.FindAnyObjectByType<AudioListener>() == null)
                audioObject.AddComponent<AudioListener>();
            audioObject.AddComponent<AudioSource>();
            audioObject.AddComponent<BlockiverseFeedbackSettings>();
            BlockiverseAudioCuePlayer audio = audioObject.AddComponent<BlockiverseAudioCuePlayer>();
            clips.Add(AudioClip.Create("thunder_near", 32000, 1, 8000, stream: false));
            clips.Add(AudioClip.Create("thunder_far", 32000, 1, 8000, stream: false));
            audio.ConfigureClip(BlockiverseAudioCue.ThunderNear, clips[0]);
            audio.ConfigureClip(BlockiverseAudioCue.ThunderFar, clips[1]);

            var played = new List<BlockiverseAudioCue>();
            audio.CuePlayed += (cue, _) => played.Add(cue);

            var controllerObject = new GameObject("Weather Feedback Under Test");
            objectsToDestroy.Add(controllerObject);
            WeatherFeedbackController controller = controllerObject.AddComponent<WeatherFeedbackController>();
            controller.Configure(audio);

            return (controller, played);
        }

        [UnityTest]
        public IEnumerator NearbyClapContinuesUnderDistantClapAndBothFollowWeatherVolume()
        {
            var (controller, played) = CreateController();
            var settings = objectsToDestroy[0].GetComponent<BlockiverseFeedbackSettings>();
            settings.WorldVolume = 1f;
            controller.QueueThunder(2f);
            controller.QueueThunder(43f);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (played.Count < 2 && Time.realtimeSinceStartup < deadline)
                yield return null;

            var voices = PlayingThunder();
            Assert.That(voices.Length, Is.EqualTo(2), "Playing the far cue cut off the nearby clap.");
            var near = voices.Single(s => s.clip.name == "thunder_near");
            var far = voices.Single(s => s.clip.name == "thunder_far");
            Assert.That(near.volume, Is.GreaterThan(far.volume));
            Assert.That(far.volume, Is.GreaterThan(0f));
            float nearVolume = near.volume;
            float farVolume = far.volume;
            settings.WorldVolume = .25f;
            yield return null;
            Assert.That(near.volume, Is.EqualTo(nearVolume * .25f).Within(.001f));
            Assert.That(far.volume, Is.EqualTo(farVolume * .25f).Within(.001f));
            settings.WorldVolume = 0f;
            yield return null;
            Assert.That(near.volume + far.volume, Is.Zero);
            Assert.That(near.mute && far.mute, Is.True);
            controller.enabled = false;
            Assert.That(near.clip == null && far.clip == null, Is.True);
        }

        [UnityTest]
        public IEnumerator PauseCancelsPlayingThunderEvenAfterTheDelayQueueDrains()
        {
            var (controller, _) = CreateController();
            controller.QueueThunder(0f);
            yield return null;
            Assert.That(controller.PendingThunderCount, Is.Zero);
            var voice = PlayingThunder().Single();
            BlockiverseRuntimeState.SetRouterState(true, false);
            yield return null;
            Assert.That(voice.isPlaying, Is.False);
            Assert.That(voice.clip, Is.Null);
        }

        AudioSource[] PlayingThunder() =>
            objectsToDestroy[0].GetComponentsInChildren<AudioSource>().Where(source =>
                source.isPlaying && source.clip != null && source.clip.name.StartsWith("thunder_")).ToArray();

        [UnityTest]
        public IEnumerator DisablingWeatherStopsTheLiveLoopAndCancelsPendingThunder()
        {
            var (controller, _) = CreateController();
            var audio = objectsToDestroy[0].GetComponent<BlockiverseAudioCuePlayer>();
            var rain = AudioClip.Create("test_rain", 8000, 1, 8000, stream: false);
            audio.ConfigureClip(BlockiverseAudioCue.RainHeavyLoop, rain);
            controller.SendMessage("UpdatePrecipitationLoop", new EnvironmentState
            {
                Precipitation = PrecipitationKind.Rain,
                PrecipitationIntensity = 1f
            });
            controller.QueueThunder(85f);
            Assert.That(audio.ActiveLoopCount, Is.EqualTo(1));
            controller.enabled = false;
            yield return null;
            Assert.That(audio.ActiveLoopCount, Is.Zero);
            Assert.That(controller.PendingThunderCount, Is.Zero);
            Object.Destroy(rain);
        }

        [UnityTest]
        public IEnumerator OpeningANonPausingPanelPreservesLiveAndScheduledThunder()
        {
            var (controller, _) = CreateController();
            controller.QueueThunder(0f);
            yield return null;
            var voice = PlayingThunder().Single();
            controller.QueueThunder(120f);
            BlockiverseRuntimeState.SetRouterState(false, false);
            yield return null;
            Assert.That(controller.PendingThunderCount, Is.EqualTo(1));
            Assert.That(voice.isPlaying, Is.True);
            BlockiverseRuntimeState.SetRouterState(true, false);
            yield return null;
            Assert.That(controller.PendingThunderCount, Is.Zero);
            Assert.That(voice.isPlaying, Is.False);
            BlockiverseRuntimeState.SetRouterState(false, false);
            controller.QueueThunder(0f);
            yield return null;
            Assert.That(PlayingThunder(), Has.Length.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator PausingCancelsInFlightThunder()
        {
            var (controller, played) = CreateController();
            controller.QueueThunder(85f);
            BlockiverseRuntimeState.SetRouterState(true, false);
            yield return null;
            yield return null;
            Assert.That(controller.PendingThunderCount, Is.Zero);
            Assert.That(played, Is.Empty);
        }

        [UnityTest]
        public IEnumerator DistantThunderStaysSilentUntilItsDueTimeAndThenFiresOnce()
        {
            (WeatherFeedbackController controller, List<BlockiverseAudioCue> played) = CreateController();
            yield return null;

            const float distance = 34.0f;
            float expectedDelay = BlockiverseThunderScheduling.ResolveDelaySeconds(distance);
            Assert.That(expectedDelay, Is.EqualTo(1.0f).Within(0.01f), "Fixture guard on the chosen distance.");

            controller.QueueThunder(distance);
            Assert.That(controller.PendingThunderCount, Is.EqualTo(1));

            // Well before the clap is due, nothing may have played -- the old behaviour fired
            // immediately at full volume no matter how far away the strike was.
            float quietDeadline = Time.time + expectedDelay * 0.5f;
            while (Time.time < quietDeadline)
            {
                Assert.That(played, Is.Empty, "Thunder arrived before its travel time had elapsed.");
                yield return null;
            }

            float fireDeadline = Time.time + expectedDelay;
            while (Time.time < fireDeadline && played.Count == 0)
                yield return null;

            Assert.That(played, Has.Count.EqualTo(1), "The clap never arrived.");
            Assert.That(controller.PendingThunderCount, Is.Zero);

            // And it must not repeat afterwards.
            float settleDeadline = Time.time + 0.3f;
            while (Time.time < settleDeadline)
                yield return null;

            Assert.That(played, Has.Count.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OverlappingStrikesEachGetTheirOwnClap()
        {
            // A list rather than a single next-time field, because a distant strike still
            // travelling must not be cancelled by a closer one behind it.
            (WeatherFeedbackController controller, List<BlockiverseAudioCue> played) = CreateController();
            yield return null;

            controller.QueueThunder(85.0f);
            controller.QueueThunder(12.0f);

            Assert.That(controller.PendingThunderCount, Is.EqualTo(2));

            float deadline = Time.time + BlockiverseThunderScheduling.ResolveDelaySeconds(85.0f) + 0.5f;
            while (Time.time < deadline && controller.PendingThunderCount > 0)
                yield return null;

            Assert.That(played, Has.Count.EqualTo(2));

            // The near strike is closer, so its clap arrives first even though it was queued
            // second -- and it uses the near clip.
            Assert.That(played[0], Is.EqualTo(BlockiverseAudioCue.ThunderNear));
            Assert.That(played[1], Is.EqualTo(BlockiverseAudioCue.ThunderFar));
        }
    }
}
