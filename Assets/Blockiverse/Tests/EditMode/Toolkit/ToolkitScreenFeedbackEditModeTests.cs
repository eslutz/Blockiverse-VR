using System.Collections.Generic;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Survival;
using Blockiverse.UI;
using Blockiverse.VR;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blockiverse.Tests.EditMode
{
    // The audio/haptic half of the uGUI survival panels, ported at the uGUI cutover. Both
    // tests here came from SurvivalUiEditModeTests and neither had a UI Toolkit mirror:
    // grepping Tests/EditMode/Toolkit for `BlockiverseAudioCue.` before this file returned
    // nothing, while CraftingScreenController fires CraftSuccess/CraftFail from six call
    // sites. Craft feedback could have stopped entirely with every screen test still green.
    public sealed class ToolkitScreenFeedbackEditModeTests
    {
        const string CraftingDocumentPath = "Assets/Blockiverse/UI/Documents/CraftingScreen.uxml";

        readonly List<Object> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (Object target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        T CreateComponent<T>(string name) where T : Component
        {
            var gameObject = new GameObject(name);
            objectsToDestroy.Add(gameObject);
            return gameObject.AddComponent<T>();
        }

        BlockiverseAudioCuePlayer CreateCuePlayer()
        {
            var gameObject = new GameObject("Audio Cue Player");
            objectsToDestroy.Add(gameObject);
            gameObject.AddComponent<AudioSource>();
            return gameObject.AddComponent<BlockiverseAudioCuePlayer>();
        }

        AudioClip CreateClip(string name)
        {
            var clip = AudioClip.Create(name, 16, 1, 44100, false);
            objectsToDestroy.Add(clip);
            return clip;
        }

        // Ported from SurvivalUiEditModeTests.CraftingPanelPlaysSuccessAndFailureFeedback.
        // The ORDER is the assertion, not the membership: a screen that plays both cues on
        // every attempt, or that plays success after the inventory is already empty, sounds
        // wrong in the headset and reads fine in a set-based test.
        [Test]
        public void CraftingScreenPlaysSuccessAndFailureFeedback()
        {
            ItemRegistry itemRegistry = ItemRegistry.CreateDefault();
            CraftingRecipeBook recipeBook = CraftingRecipeBook.CreateDefault(itemRegistry);
            var inventory = new Inventory(itemRegistry);
            // One log allows exactly one Work Plank craft; the second attempt fails.
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));

            CraftingScreenController controller = CreateComponent<CraftingScreenController>("Crafting Screen Under Test");
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(CraftingDocumentPath);
            Assert.That(tree, Is.Not.Null, $"Document failed to load: {CraftingDocumentPath}");
            controller.AttachForTest(tree.Instantiate());

            BlockiverseAudioCuePlayer audioCuePlayer = CreateCuePlayer();
            BlockiverseInteractionHaptics haptics = CreateComponent<BlockiverseInteractionHaptics>("Interaction Haptics");
            var playedCues = new List<BlockiverseAudioCue>();
            var patterns = new List<BlockiverseHapticPattern>();

            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.CraftSuccess, CreateClip("craft_success"));
            audioCuePlayer.ConfigureClip(BlockiverseAudioCue.CraftFail, CreateClip("craft_fail"));
            audioCuePlayer.CuePlayed += (cue, _) => playedCues.Add(cue);
            haptics.PatternRequested += patterns.Add;

            controller.ConfigureFeedback(audioCuePlayer, haptics);
            controller.Bind(recipeBook, inventory, itemRegistry, CraftingStation.None);

            CraftingResult success = controller.TryCraftByOutput(ItemId.WorkPlank);
            CraftingResult failure = controller.TryCraftByOutput(ItemId.WorkPlank);

            Assert.That(success.Succeeded, Is.True);
            Assert.That(failure.Succeeded, Is.False);
            Assert.That(playedCues, Is.EqualTo(new[]
            {
                BlockiverseAudioCue.CraftSuccess,
                BlockiverseAudioCue.CraftFail
            }));
            Assert.That(patterns, Is.EqualTo(new[]
            {
                BlockiverseHapticPattern.CraftSuccess,
                BlockiverseHapticPattern.CraftFail
            }), "Crafting feedback must be distinct and must not double-pulse.");
        }

        [Test]
        public void HeightResetFollowsTheMenuEvenWhenThePanelMovesToAnotherRig()
        {
            var first = CreateComponent<BlockiverseMenuController>("First player");
            var second = CreateComponent<BlockiverseMenuController>("Second player");
            var firstOrigin = HeightOwner(first);
            var secondOrigin = HeightOwner(second);
            var host = CreateComponent<UiToolkitMenuHost>("Menu host");
            host.Configure(first);
            var screen = CreateComponent<ComfortSettingsScreenController>("Comfort");
            screen.transform.SetParent(second.transform);
            screen.ConfigureHost(host);
            screen.ResetPlayerHeight();
            Assert.That(firstOrigin.CameraYOffset, Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight));
            Assert.That(secondOrigin.CameraYOffset, Is.EqualTo(1.1f));
            host.Configure(second);
            screen.ResetPlayerHeight();
            Assert.That(secondOrigin.CameraYOffset, Is.EqualTo(BlockiverseComfortSettings.FixedStandingEyeHeight));

            static XROrigin HeightOwner(BlockiverseMenuController menu)
            {
                var origin = menu.gameObject.AddComponent<XROrigin>();
                origin.CameraFloorOffsetObject = new GameObject("Floor");
                origin.CameraFloorOffsetObject.transform.SetParent(menu.transform, false);
                origin.CameraYOffset = 1.1f;
                menu.gameObject.AddComponent<BlockiverseHeightReset>().Configure(origin, null);
                return origin;
            }
        }

        [Test]
        public void ReparentedScreenFollowsItsMenuAndReleasesAReplacedHapticReceiver()
        {
            var audio = new List<(string rig, BlockiverseAudioCue cue)>();
            var pulses = new List<(string rig, BlockiverseHapticPattern pulse)>();
            var first = Player("first");
            var second = Player("second");
            var host = CreateComponent<UiToolkitMenuHost>("Host");
            host.Configure(first);
            var screen = CreateComponent<CraftingScreenController>("Wrist panel");
            screen.ConfigureHost(host);
            screen.transform.SetParent(second.transform);
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(CraftingDocumentPath);
            screen.AttachForTest(tree.Instantiate());
            var items = ItemRegistry.CreateDefault();
            var inventory = new Inventory(items);
            inventory.SetSlot(0, new ItemStack(ItemId.BranchwoodLog, 1));
            screen.Bind(CraftingRecipeBook.CreateDefault(items), inventory, items, CraftingStation.None);

            Assert.That(screen.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.True);
            host.Configure(second);
            Assert.That(screen.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.False);
            Object.DestroyImmediate(second.GetComponent<BlockiverseInteractionHaptics>());
            second.gameObject.AddComponent<BlockiverseInteractionHaptics>().PatternRequested += p =>
                pulses.Add(("replacement", p));
            Assert.That(screen.TryCraftByOutput(ItemId.WorkPlank).Succeeded, Is.False);

            Assert.That(audio, Is.EqualTo(new[]
            {
                ("first", BlockiverseAudioCue.CraftSuccess),
                ("second", BlockiverseAudioCue.CraftFail),
                ("second", BlockiverseAudioCue.CraftFail)
            }));
            Assert.That(pulses, Is.EqualTo(new[]
            {
                ("first", BlockiverseHapticPattern.CraftSuccess),
                ("second", BlockiverseHapticPattern.CraftFail),
                ("replacement", BlockiverseHapticPattern.CraftFail)
            }));

            BlockiverseMenuController Player(string name)
            {
                var player = CreateCuePlayer();
                player.gameObject.AddComponent<BlockiversePlayerRigAnchor>();
                player.ConfigureClip(BlockiverseAudioCue.CraftSuccess, CreateClip(name + " ok"));
                player.ConfigureClip(BlockiverseAudioCue.CraftFail, CreateClip(name + " fail"));
                player.CuePlayed += (cue, _) => audio.Add((name, cue));
                player.gameObject.AddComponent<BlockiverseInteractionHaptics>().PatternRequested +=
                    pulse => pulses.Add((name, pulse));
                return player.gameObject.AddComponent<BlockiverseMenuController>();
            }
        }

        // Ported from SurvivalUiEditModeTests.UiPanelsUseSharedFeedbackHelper, re-pointed from
        // the seven deleted uGUI panels at the Toolkit screens that inherited the behaviour.
        // It is a source-text invariant because the failure it guards is a REGRESSION IN SHAPE,
        // not in output: a screen that re-adds its own DiscoverFeedback() lookup still plays
        // the right cue in a test and silently reintroduces the per-screen scene scan the
        // shared helper exists to centralise.
        [Test]
        public void ToolkitScreensUseSharedFeedbackHelper()
        {
            // The five availability-filtered menus inherit their click handling.
            foreach (System.Type type in new[] { typeof(TitleScreenController), typeof(PauseScreenController),
                typeof(DeathScreenController), typeof(SettingsHubScreenController), typeof(GameplayScreensScreenController) })
                Assert.That(typeof(ActionListScreenController).IsAssignableFrom(type), Is.True, type.Name);

            string[] sourceFiles =
            {
                "../ActionListScreenController.cs",
                "StationScreenController.cs",
                "ConfirmDialogController.cs",
                "ErrorDialogController.cs",
                "WorldDetailsScreenController.cs",
                "ComfortSettingsScreenController.cs",
                "InventoryScreenController.cs",
                "CrateScreenController.cs",
                "CraftingScreenController.cs",
                "GameplayHudController.cs",
                "LanMultiplayerScreenController.cs",
            };

            string shared = File.ReadAllText(Path.Combine(Application.dataPath, "Blockiverse", "Scripts", "UI",
                "ToolkitScreens", "UiToolkitScreenController.cs"));
            Assert.That(shared, Does.Contain("BlockiverseUiFeedback.Play("));
            foreach (string sourceFile in sourceFiles)
            {
                string source = File.ReadAllText(Path.Combine(
                    Application.dataPath, "Blockiverse", "Scripts", "UI", "ToolkitScreens", "Screens", sourceFile));

                Assert.That(source, Does.Contain("PlayUiFeedback("), sourceFile);
                Assert.That(source, Does.Not.Contain("FindObjectsByType<MonoBehaviour>"), sourceFile);
                Assert.That(source, Does.Not.Contain("FindAll<MonoBehaviour>"), sourceFile);
                Assert.That(source, Does.Not.Contain("void DiscoverFeedback("), sourceFile);
            }
        }
    }
}
