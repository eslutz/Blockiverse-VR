using Blockiverse.Core;
using Blockiverse.MetaPlatform;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode.MetaPlatform
{
    public sealed class BlockiverseUserAgeCategoryCacheEditModeTests
    {
        [SetUp]
        public void SetUp()
        {
            BlockiverseUserAgeCategoryCache.ClearForTests();
        }

        [TearDown]
        public void TearDown()
        {
            BlockiverseUserAgeCategoryCache.ClearForTests();
        }

        [Test]
        public void EmptyCacheReturnsFalse()
        {
            Assert.That(BlockiverseUserAgeCategoryCache.TryLoad(out _), Is.False);
        }

        [TestCase("99", "42")]
        [TestCase("2", "42")]
        [TestCase("Adult", "0")]
        [TestCase("Teen", "-3")]
        [TestCase("Adult", "broken")]
        [TestCase("Child", "9223372036854775807")]
        public void InvalidOrFutureMetadataIsNotTrusted(string category, string timestamp)
        {
            BlockiversePlayerStorage.SetString("Blockiverse.MetaPlatform.UserAgeCategory", category);
            BlockiversePlayerStorage.SetString("Blockiverse.MetaPlatform.UserAgeCategoryTimestamp", timestamp);
            Assert.That(BlockiverseUserAgeCategoryCache.TryLoad(out _), Is.False);
        }

        [Test]
        public void KnownCategoryRoundTripsAsCached()
        {
            var live = new BlockiverseUserAgeCategoryState(
                BlockiverseUserAgeCategory.Teen,
                BlockiverseUserAgeCategorySource.LiveApi,
                1234,
                "live");

            BlockiverseUserAgeCategoryCache.Save(live);

            Assert.That(BlockiverseUserAgeCategoryCache.TryLoad(out var cached), Is.True);
            Assert.That(cached.Category, Is.EqualTo(BlockiverseUserAgeCategory.Teen));
            Assert.That(cached.Source, Is.EqualTo(BlockiverseUserAgeCategorySource.Cached));
            Assert.That(cached.UnixSeconds, Is.EqualTo(1234));
        }

        [Test]
        public void UnknownCategoryIsNotCached()
        {
            BlockiverseUserAgeCategoryCache.Save(BlockiverseUserAgeCategoryState.Unknown(
                BlockiverseUserAgeCategorySource.LiveApi,
                "unknown"));

            Assert.That(BlockiverseUserAgeCategoryCache.TryLoad(out _), Is.False);
        }
    }
}
