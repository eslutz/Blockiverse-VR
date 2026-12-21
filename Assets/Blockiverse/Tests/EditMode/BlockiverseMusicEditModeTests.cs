using Blockiverse.Gameplay;
using Blockiverse.Networking;
using NUnit.Framework;
using System.Reflection;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    public sealed class BlockiverseMusicEditModeTests
    {
        [Test]
        public void ResolveContextMapsMenuWorldStateAndTimeOfDay()
        {
            // No active world session → menu music regardless of the other inputs.
            Assert.That(BlockiverseMusicScheduling.ResolveContext(worldActive: false, underground: false, normalizedTime: 0.3f),
                Is.EqualTo(BlockiverseMusicContext.Menu));
            Assert.That(BlockiverseMusicScheduling.ResolveContext(worldActive: false, underground: true, normalizedTime: 0.9f),
                Is.EqualTo(BlockiverseMusicContext.Menu));

            // Underground wins over time of day.
            Assert.That(BlockiverseMusicScheduling.ResolveContext(worldActive: true, underground: true, normalizedTime: 0.3f),
                Is.EqualTo(BlockiverseMusicContext.Cave));

            // Above ground follows the shared day window.
            Assert.That(BlockiverseMusicScheduling.ResolveContext(worldActive: true, underground: false, normalizedTime: 0.3f),
                Is.EqualTo(BlockiverseMusicContext.Day));
            Assert.That(BlockiverseMusicScheduling.ResolveContext(worldActive: true, underground: false, normalizedTime: 0.7f),
                Is.EqualTo(BlockiverseMusicContext.Night));
            Assert.That(BlockiverseMusicScheduling.ResolveContext(worldActive: true, underground: false, normalizedTime: 0.01f),
                Is.EqualTo(BlockiverseMusicContext.Night));
        }

        [Test]
        public void MusicDayWindowMatchesTheSharedWorldClockWindow()
        {
            // Music and ambience must flip day/night together; both read WorldTimeClock.IsDay.
            Assert.That(WorldTimeClock.IsDay(WorldTimeClock.DayStartNormalizedTime), Is.True);
            Assert.That(WorldTimeClock.IsDay(WorldTimeClock.NightStartNormalizedTime), Is.False);
            Assert.That(WorldTimeClock.IsDay(0.30f), Is.True);
            Assert.That(WorldTimeClock.IsDay(0.95f), Is.False);
        }

        [Test]
        public void RolledGapsStayInsideTheConfiguredRange()
        {
            var rng = new System.Random(1234);
            for (int i = 0; i < 200; i++)
            {
                float gap = BlockiverseMusicScheduling.RollGapSeconds(rng);
                Assert.That(gap, Is.GreaterThanOrEqualTo(BlockiverseMusicScheduling.MinGapSeconds));
                Assert.That(gap, Is.LessThanOrEqualTo(BlockiverseMusicScheduling.MaxGapSeconds));
            }

            Assert.That(BlockiverseMusicScheduling.RollGapSeconds(null),
                Is.EqualTo(BlockiverseMusicScheduling.MinGapSeconds));
        }

        [Test]
        public void FadeEnvelopeRampsInHoldsAndRampsOut()
        {
            const float clipLength = 30.0f;

            // Silent outside the clip and at its exact boundaries.
            Assert.That(BlockiverseMusicScheduling.ResolveFadeLevel(0.0f, clipLength), Is.Zero);
            Assert.That(BlockiverseMusicScheduling.ResolveFadeLevel(clipLength, clipLength), Is.Zero);
            Assert.That(BlockiverseMusicScheduling.ResolveFadeLevel(5.0f, 0.0f), Is.Zero);

            // Mid-ramp values rise, hold at full, then fall into the tail.
            float duringFadeIn = BlockiverseMusicScheduling.ResolveFadeLevel(
                BlockiverseMusicScheduling.FadeInSeconds * 0.5f, clipLength);
            Assert.That(duringFadeIn, Is.GreaterThan(0.0f).And.LessThan(1.0f));

            Assert.That(BlockiverseMusicScheduling.ResolveFadeLevel(clipLength * 0.5f, clipLength), Is.EqualTo(1.0f));

            float duringFadeOut = BlockiverseMusicScheduling.ResolveFadeLevel(
                clipLength - BlockiverseMusicScheduling.FadeOutSeconds * 0.5f, clipLength);
            Assert.That(duringFadeOut, Is.GreaterThan(0.0f).And.LessThan(1.0f));
        }

        [Test]
        public void MusicVolumeFollowsTheMusicCategoryAndMute()
        {
            var settingsObject = new UnityEngine.GameObject("Feedback Settings");
            try
            {
                var settings = settingsObject.AddComponent<BlockiverseFeedbackSettings>();
                settings.MasterVolume = 0.8f;
                settings.MusicVolume = 0.5f;

                Assert.That(settings.ResolveVolume(BlockiverseAudioCategory.Music), Is.EqualTo(0.4f).Within(0.0001f));

                settings.MasterVolume = 0f;
                Assert.That(settings.ResolveVolume(BlockiverseAudioCategory.Music), Is.Zero);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settingsObject);
            }
        }

        [Test]
        public void MusicControllerRaisesContextChangedWhenResolvedContextChanges()
        {
            var musicObject = new GameObject("Music Controller");
            try
            {
                BlockiverseMusicController controller = musicObject.AddComponent<BlockiverseMusicController>();
                BlockiverseMusicContext? observed = null;
                controller.ContextChanged += context => observed = context;

                InvokePrivate(controller, "UpdateContext");

                Assert.That(observed, Is.EqualTo(BlockiverseMusicContext.Menu));
            }
            finally
            {
                Object.DestroyImmediate(musicObject);
            }
        }

        [TestCase(false, false, 50f, 130f)]
        [TestCase(true, false, 8f, 8f)]
        [TestCase(false, true, 8f, 8f)]
        public void EndOfTrackKeepsTheShortDelayForAChangingContext(
            bool fadingOut, bool changeOnLastFrame, float minDelay, float maxDelay)
        {
            var music = new GameObject("Completing music track");
            var clip = AudioClip.Create("Tail", 2400, 1, 48000, false);
            try
            {
                var controller = music.AddComponent<BlockiverseMusicController>();
                InvokePrivate(controller, "OnEnable");
                InvokePrivate(controller, "UpdateContext");
                var source = music.GetComponentInChildren<AudioSource>();
                Assert.That(source, Is.Not.Null);
                // A track whose audio just reached its end retains the clip but
                // reports isPlaying == false until the controller releases it.
                source.clip = clip;
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                FieldInfo Field(string name) => typeof(BlockiverseMusicController).GetField(name, flags);
                if (fadingOut)
                    Field("switchFadeEndTime").SetValue(controller, Time.time + .2f);
                if (changeOnLastFrame)
                    Field("currentContext").SetValue(controller, BlockiverseMusicContext.Day);

                InvokePrivate(controller, "Update");

                Assert.That(source.clip, Is.Null);
                float delay = (float)Field("nextTrackTime").GetValue(controller) - Time.time;
                Assert.That(delay, Is.InRange(minDelay - .01f, maxDelay + .01f));
                Assert.That((float)Field("switchFadeEndTime").GetValue(controller), Is.EqualTo(float.NegativeInfinity));
            }
            finally
            {
                Object.DestroyImmediate(music);
                Object.DestroyImmediate(clip);
            }
        }

        static void InvokePrivate(object target, string methodName)
        {
            MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, $"Missing private method {methodName}.");
            method.Invoke(target, null);
        }
    }
}
