#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.UI;
using Blockiverse.Voxel;
using Blockiverse.VR;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blockiverse.Tests.PlayMode
{
    public sealed class WorldResumePlayModeTests : BootScenePlayModeFixture
    {
        [UnityTest]
        public IEnumerator CreativeFlightRestoresBeforeGravityAndReleasesWhenTheSessionEnds()
        {
            string root = BlockiversePlayerStorage.Root;
            Assert.That(root, Is.Not.EqualTo(Application.persistentDataPath));
            string path = Path.Combine(root, "Saves", "Airborne.vxlworld");
            Assert.That(Directory.Exists(path), Is.False);
            var generated = WorldSaveGeneration.GenerateNewWorld(WorldPresetIds.FlatBuilder, 745, 96, 96);
            var state = new SavedPlayerState
            {
                PositionX = 45.5f, PositionY = 25, PositionZ = 51.5f, CreativeFlight = true,
                Health = 100, Hunger = 100, Thirst = 100, Stamina = 100
            };
            var service = new WorldSaveService();
            service.Save(path, "Airborne", generated.World, gameMode: "creative",
                worldPreset: WorldPresetIds.FlatBuilder, extras: new WorldSaveExtras { PlayerState = state });
            try
            {
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                yield return null;
                var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
                var session = Object.FindAnyObjectByType<BlockiverseWorldSessionController>();
                var flight = Object.FindAnyObjectByType<BlockiverseCreativeFlightController>();
                var vitals = Object.FindAnyObjectByType<SurvivalVitalsRuntime>();
                Assert.That(flight.IsFlightActive, Is.False);
                menu.ShowTitleScreen();
                session.RefreshSaveList();
                menu.DispatchAction(MenuActions.TitleContinue);
                float deadline = Time.realtimeSinceStartup + 30;
                while (menu.Router.InputTarget != MenuActions.GameplayHudScreen && Time.realtimeSinceStartup < deadline)
                    yield return null;

                Assert.That(session.CurrentWorldName, Is.EqualTo("Airborne"));
                Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.GameplayHudScreen));
                Assert.That(flight.IsFlightActive, Is.True);
                for (int frame = 0; frame < 45; frame++) yield return null;
                Assert.That(vitals.BuildPlayerSaveState().PositionY, Is.EqualTo(25f).Within(.1f));
                Assert.That(session.TrySuspendActiveSessionForMultiplayer(out var error), Is.True, error);
                Assert.That(flight.IsFlightActive, Is.False);
                Assert.That(service.Load(path).Data.PlayerState.CreativeFlight, Is.True);
            }
            finally
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, true);
            }
        }

        [UnityTest]
        public IEnumerator ContinueBakesEditedGroundUnderAPlayerFarFromSpawnBeforeMovement()
        {
            string root = BlockiversePlayerStorage.Root;
            Assert.That(root, Is.Not.EqualTo(Application.persistentDataPath));
            string path = Path.Combine(root, "Saves", "Remote shore.vxlworld");
            Assert.That(Directory.Exists(path), Is.False);
            var generated = WorldSaveGeneration.GenerateNewWorld(WorldPresetIds.FlatBuilder, 513, 112, 192);
            var support = new BlockPosition(87, WorldSaveGeneration.FlatBuilderGroundHeight + 1, 161);
            generated.World.SetBlock(support, BlockRegistry.Graystone);
            var state = new SavedPlayerState
            {
                PositionX = support.X + 0.53f, PositionY = support.Y + 1, PositionZ = support.Z + 0.98f,
                CreativeFlight = true, // Ignore an invalid flight request in a Survival save.
                Health = 94, Hunger = 100, Thirst = 100, Stamina = 100
            };
            new WorldSaveService().Save(path, "Remote shore", generated.World,
                gameMode: "survival", worldPreset: WorldPresetIds.FlatBuilder,
                extras: new WorldSaveExtras { PlayerState = state });
            try
            {
                yield return BlockiversePlayModeSceneTestUtility.LoadSceneSingle("Boot");
                yield return null;
                var menu = Object.FindAnyObjectByType<BlockiverseMenuController>();
                var session = Object.FindAnyObjectByType<BlockiverseWorldSessionController>();
                var vitals = Object.FindAnyObjectByType<SurvivalVitalsRuntime>();
                menu.ShowTitleScreen();
                session.RefreshSaveList();
                menu.DispatchAction(MenuActions.TitleContinue);
                float deadline = Time.realtimeSinceStartup + 30;
                while (menu.Router.InputTarget != MenuActions.GameplayHudScreen && Time.realtimeSinceStartup < deadline)
                    yield return null;

                Assert.That(session.CurrentWorldName, Is.EqualTo("Remote shore"));
                Assert.That(menu.Router.InputTarget, Is.EqualTo(MenuActions.GameplayHudScreen));
                Assert.That(Object.FindAnyObjectByType<BlockiverseCreativeFlightController>().IsFlightActive, Is.False);
                Physics.SyncTransforms();
                var origin = new Vector3(state.PositionX, state.PositionY + 1, state.PositionZ);
                Assert.That(Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.25f,
                    BlockiverseProject.VoxelGroundLayerMask), Is.True, "Edited ground must be solid on the first playable frame.");
                Assert.That(hit.point.y, Is.EqualTo(state.PositionY).Within(0.001f));
                for (int i = 0; i < 45; i++)
                    yield return null;

                SavedPlayerState restored = vitals.BuildPlayerSaveState();
                Assert.That(restored.PositionX, Is.EqualTo(state.PositionX).Within(0.1f));
                Assert.That(restored.PositionY, Is.EqualTo(state.PositionY).Within(0.1f));
                Assert.That(restored.PositionZ, Is.EqualTo(state.PositionZ).Within(0.1f));
                Assert.That(restored.Health, Is.AtLeast(state.Health));
            }
            finally
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, true);
            }
        }
    }
}
#endif
