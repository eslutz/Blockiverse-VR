using Blockiverse.MetaPlatform;
using NUnit.Framework;
using Oculus.Platform;

namespace Blockiverse.Tests.EditMode.MetaPlatform
{
    public sealed class BlockiverseUserAgeCategoryPolicyEditModeTests
    {
        [TestCase(AccountAgeCategory.Ch, DetailedAgeCategory.Unknown, BlockiverseUserAgeCategory.Child)]
        [TestCase(AccountAgeCategory.Ch, DetailedAgeCategory.Child, BlockiverseUserAgeCategory.Child)]
        [TestCase(AccountAgeCategory.Tn, DetailedAgeCategory.Unknown, BlockiverseUserAgeCategory.Teen)]
        [TestCase(AccountAgeCategory.Tn, DetailedAgeCategory.EarlyTeen, BlockiverseUserAgeCategory.Teen)]
        [TestCase(AccountAgeCategory.Tn, DetailedAgeCategory.LateTeen, BlockiverseUserAgeCategory.Teen)]
        [TestCase(AccountAgeCategory.Ad, DetailedAgeCategory.Adult, BlockiverseUserAgeCategory.Adult)]
        [TestCase(AccountAgeCategory.Ad, DetailedAgeCategory.Unknown, BlockiverseUserAgeCategory.Adult)]
        [TestCase(AccountAgeCategory.Unknown, DetailedAgeCategory.Adult, BlockiverseUserAgeCategory.Unknown)]
        [TestCase(AccountAgeCategory.Ad, DetailedAgeCategory.LateTeen, BlockiverseUserAgeCategory.Unknown)]
        [TestCase(AccountAgeCategory.Tn, DetailedAgeCategory.Child, BlockiverseUserAgeCategory.Unknown)]
        [TestCase(AccountAgeCategory.Ch, DetailedAgeCategory.Adult, BlockiverseUserAgeCategory.Unknown)]
        [TestCase(AccountAgeCategory.Ad, DetailedAgeCategory.Child, BlockiverseUserAgeCategory.Unknown)]
        [TestCase(AccountAgeCategory.Tn, (DetailedAgeCategory)77, BlockiverseUserAgeCategory.Unknown)]
        [TestCase((AccountAgeCategory)88, DetailedAgeCategory.LateTeen, BlockiverseUserAgeCategory.Unknown)]
        public void LiveSignalsMustAgreeWhenBothAreAvailable(AccountAgeCategory group,
            DetailedAgeCategory detailed, BlockiverseUserAgeCategory expected)
        {
            Assert.That(OculusUserAgeCategoryClient.ResolveCategory(group, detailed), Is.EqualTo(expected));
        }

        [Test]
        public void ChildAvoidsMetaProfileLookup()
        {
            Assert.That(
                BlockiversePlatformFeaturePolicy.ShouldAvoidMetaProfileLookup(BlockiverseUserAgeCategory.Child),
                Is.True);
        }

        [Test]
        public void TeenAdultAndUnknownDoNotBlockBaseGame()
        {
            Assert.That(
                BlockiversePlatformFeaturePolicy.ShouldKeepBaseGamePlayable(BlockiverseUserAgeCategory.Unknown),
                Is.True);
            Assert.That(
                BlockiversePlatformFeaturePolicy.ShouldKeepBaseGamePlayable(BlockiverseUserAgeCategory.Teen),
                Is.True);
            Assert.That(
                BlockiversePlatformFeaturePolicy.ShouldKeepBaseGamePlayable(BlockiverseUserAgeCategory.Adult),
                Is.True);
        }

        [Test]
        public void ChildSocialFeaturesAreDisabled()
        {
            Assert.That(
                BlockiversePlatformFeaturePolicy.CanUseMetaSocialFeature(BlockiverseUserAgeCategory.Child),
                Is.False);
            Assert.That(
                BlockiversePlatformFeaturePolicy.CanUseMetaSocialFeature(BlockiverseUserAgeCategory.Teen),
                Is.True);
            Assert.That(
                BlockiversePlatformFeaturePolicy.CanUseMetaSocialFeature(BlockiverseUserAgeCategory.Adult),
                Is.True);
        }
    }
}
