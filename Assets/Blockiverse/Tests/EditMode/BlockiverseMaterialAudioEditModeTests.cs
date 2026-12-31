using System.Collections.Generic;
using Blockiverse.Gameplay;
using Blockiverse.Voxel;
using NUnit.Framework;
using UnityEngine;

namespace Blockiverse.Tests.EditMode
{
    /// <summary>
    /// Material-aware block audio, per-surface footsteps, and the Classic Block
    /// Sounds setting (voxel_audio_vfx_ruleset.md §5, §13).
    /// </summary>
    public sealed class BlockiverseMaterialAudioEditModeTests
    {
        readonly List<GameObject> objectsToDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject target in objectsToDestroy)
            {
                if (target != null)
                    Object.DestroyImmediate(target);
            }

            objectsToDestroy.Clear();
        }

        // ── Family classification ───────────────────────────────────────────

        [TestCase("meadow_turf", BlockiverseMaterialFamily.Soil)]
        [TestCase("loose_loam", BlockiverseMaterialFamily.Soil)]
        [TestCase("graystone", BlockiverseMaterialFamily.Stone)]
        [TestCase("dark_slate", BlockiverseMaterialFamily.Stone)]
        [TestCase("pale_sand", BlockiverseMaterialFamily.GravelSand)]
        [TestCase("shingle_gravel", BlockiverseMaterialFamily.GravelSand)]
        [TestCase("branchwood_log", BlockiverseMaterialFamily.Wood)]
        [TestCase("work_plank", BlockiverseMaterialFamily.Wood)]
        [TestCase("storage_crate", BlockiverseMaterialFamily.Wood)]
        [TestCase("leafmoss", BlockiverseMaterialFamily.Leaf)]
        [TestCase("reedgrass", BlockiverseMaterialFamily.Leaf)]
        [TestCase("clearpane_glass", BlockiverseMaterialFamily.Glass)]
        [TestCase("lumen_quartz_cluster", BlockiverseMaterialFamily.Crystal)]
        [TestCase("staropal_geode", BlockiverseMaterialFamily.Crystal)]
        [TestCase("embercoal_seam", BlockiverseMaterialFamily.OreMetal)]
        [TestCase("rustcore_ore", BlockiverseMaterialFamily.OreMetal)]
        [TestCase("snowpack", BlockiverseMaterialFamily.Snow)]
        [TestCase("snowcap_turf", BlockiverseMaterialFamily.Snow)]
        public void CanonicalBlockIdsMapToTheirAcousticFamily(string canonicalId,
                                                              BlockiverseMaterialFamily expected)
        {
            Assert.That(BlockRegistry.Default.TryGetByCanonicalId(canonicalId, out BlockDefinition definition),
                Is.True, $"{canonicalId} should be registered.");
            Assert.That(BlockiverseBlockFeedbackCues.FamilyForBlock(BlockRegistry.Default, definition.Id),
                Is.EqualTo(expected));
        }

        [Test]
        public void EveryRegisteredSolidBlockResolvesToAFamily()
        {
            // The table is keyed on canonical IDs, so a newly registered block that
            // nobody remembered to map still has to land somewhere sensible rather
            // than throwing or going silent.
            // CachedDefinitions is a fixed-size lookup array, so unused slots are null.
            foreach (BlockDefinition definition in BlockRegistry.Default.CachedDefinitions)
            {
                if (definition == null || definition.Id == BlockRegistry.Air || FluidBlocks.IsFluid(definition.Id))
                    continue;

                BlockiverseMaterialFamily family =
                    BlockiverseBlockFeedbackCues.FamilyForBlock(BlockRegistry.Default, definition.Id);
                Assert.That(System.Enum.IsDefined(typeof(BlockiverseMaterialFamily), family), Is.True,
                    $"{definition.CanonicalId} resolved to an undefined family.");
            }
        }

        [Test]
        public void UnmappedBlocksFallBackWithoutThrowing()
        {
            // BlockId values outside the registry happen in practice (a save from a
            // future registry, a corrupt chunk). Feedback must degrade, not crash.
            var unknown = new BlockId(30000);
            Assert.That(() => BlockiverseBlockFeedbackCues.FamilyForBlock(BlockRegistry.Default, unknown),
                Throws.Nothing);
            Assert.That(() => BlockiverseBlockFeedbackCues.SurfaceForBlock(BlockRegistry.Default, unknown),
                Throws.Nothing);
        }

        // ── Surface classification ──────────────────────────────────────────

        [TestCase("meadow_turf", BlockiverseSurfaceFamily.Soil)]
        [TestCase("graystone", BlockiverseSurfaceFamily.Stone)]
        [TestCase("shingle_gravel", BlockiverseSurfaceFamily.GravelSand)]
        [TestCase("work_plank", BlockiverseSurfaceFamily.Wood)]
        [TestCase("leafmoss", BlockiverseSurfaceFamily.Leaf)]
        [TestCase("snowpack", BlockiverseSurfaceFamily.Snow)]
        [TestCase("snow_dust", BlockiverseSurfaceFamily.Snow)]
        [TestCase("snow_cover", BlockiverseSurfaceFamily.Snow)]
        [TestCase("snow_drift", BlockiverseSurfaceFamily.Snow)]
        [TestCase("loose_loam", BlockiverseSurfaceFamily.PackedEarth)]
        [TestCase("pale_sand", BlockiverseSurfaceFamily.Sand)]
        [TestCase("clearpane_glass", BlockiverseSurfaceFamily.Glass)]
        [TestCase("rustcore_ore", BlockiverseSurfaceFamily.Metal)]
        [TestCase("charred_log", BlockiverseSurfaceFamily.Wood)]
        [TestCase("snow_block", BlockiverseSurfaceFamily.Snow)]
        [TestCase("mirror_pane", BlockiverseSurfaceFamily.Glass)]
        [TestCase("frostglass", BlockiverseSurfaceFamily.Glass)]
        public void BlocksMapToTheSurfaceTheySoundLikeUnderfoot(string canonicalId,
                                                                BlockiverseSurfaceFamily expected)
        {
            Assert.That(BlockRegistry.Default.TryGetByCanonicalId(canonicalId, out BlockDefinition definition), Is.True);
            Assert.That(BlockiverseBlockFeedbackCues.SurfaceForBlock(BlockRegistry.Default, definition.Id),
                Is.EqualTo(expected));
        }

        [Test]
        public void ContactFollowsTheCenterUntilOnlyTheCapsuleEdgeHasSupport()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 1);
            world.SetBlock(new BlockPosition(4, 3, 5), BlockRegistry.WorkPlank);
            world.SetBlock(new BlockPosition(5, 3, 5), BlockRegistry.Graystone);

            AssertContact(world, 4.99f, 5.5f, BlockiverseSurfaceFamily.Wood);
            AssertContact(world, 5f, 5.5f, BlockiverseSurfaceFamily.Stone);
            AssertContact(world, 5.01f, 5.5f, BlockiverseSurfaceFamily.Stone);
            // The capsule is still supported by the plank. The plant ahead has no collision.
            world.SetBlock(new BlockPosition(5, 3, 5), BlockRegistry.Reedgrass);
            AssertContact(world, 5.08f, 5.5f, BlockiverseSurfaceFamily.Wood);
            AssertContact(world, 5.12f, 6.12f, BlockiverseSurfaceFamily.Wood);
            Assert.That(BlockiverseLocomotionFeedback.TryResolveSurface(world, Capsule(5.18f, 6.18f), out _), Is.False,
                "A box probe would reach the corner, a circular footprint does not.");
        }

        [TestCase(PathSurface.Dirt, BlockiverseSurfaceFamily.PackedEarth)]
        [TestCase(PathSurface.Gravel, BlockiverseSurfaceFamily.GravelSand)]
        [TestCase(PathSurface.Stone, BlockiverseSurfaceFamily.Stone)]
        public void PathFootstepsRespectCoverAndRecoverTheHostAfterLifting(PathSurface path,
            BlockiverseSurfaceFamily expected)
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 2);
            var floor = new BlockPosition(6, 3, 5);
            var cover = new BlockPosition(6, 4, 5);
            world.SetBlock(floor, BlockRegistry.MeadowTurf, false, BlockState.PathState(path));
            AssertContact(world, 6.5f, 5.5f, expected);
            world.SetBlock(cover, BlockRegistry.Brine);
            AssertContact(world, 6.5f, 5.5f, BlockiverseSurfaceFamily.Water);
            world.SetBlock(cover, BlockRegistry.SnowLichen);
            AssertContact(world, 6.5f, 5.5f, BlockiverseSurfaceFamily.Snow);
            world.SetBlock(cover, BlockRegistry.Air);
            AssertContact(world, 6.5f, 5.5f, expected);
            world.SetBlock(floor, BlockRegistry.MeadowTurf, false, BlockState.ClearedPath);
            AssertContact(world, 6.5f, 5.5f, BlockiverseSurfaceFamily.Soil);
        }

        [Test]
        public void BurningFuelNeverChangesTheSoundOfAFireplaceUnderfoot()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 2);
            var floor = new BlockPosition(6, 3, 5);
            var expected = BlockiverseBlockFeedbackCues.SurfaceForBlock(BlockRegistry.Default, BlockRegistry.Fireplace);
            var decoded = new System.Collections.Generic.HashSet<PathSurface>();
            for (int ticks = 0; ticks < 8; ticks++)
            {
                int fuel = FireplaceFuel.Burn(FireplaceFuel.FullState, ticks, WorldDifficulty.Normal, SimulationTime.TicksPerDay);
                decoded.Add(BlockState.Surface(fuel));
                world.SetBlock(floor, BlockRegistry.Fireplace, false, fuel);
                AssertContact(world, 6.5f, 5.5f, expected);
            }
            Assert.That(decoded.Count, Is.EqualTo(4), "The fuel must pass through every path finish's bits.");
        }

        [Test]
        public void GroundCoverAndWadingChangeTheFirstStepAndClearWithoutCaching()
        {
            var world = new VoxelWorld(new WorldBounds(16, 16, 16), 16, 2);
            world.SetBlock(new BlockPosition(6, 3, 5), BlockRegistry.WorkPlank);
            var cover = new BlockPosition(6, 4, 5);
            foreach (var pair in new[]
            {
                (BlockRegistry.Freshwater, BlockiverseSurfaceFamily.Water),
                (BlockRegistry.BrineFlow, BlockiverseSurfaceFamily.Water),
                (BlockRegistry.Emberflow, BlockiverseSurfaceFamily.Wood),
                (BlockRegistry.FallenLeaves, BlockiverseSurfaceFamily.Leaf),
                (BlockRegistry.SnowLichen, BlockiverseSurfaceFamily.Snow),
                (BlockRegistry.SnowDust, BlockiverseSurfaceFamily.Snow),
                (BlockRegistry.SnowCover, BlockiverseSurfaceFamily.Snow),
                (BlockRegistry.SnowDrift, BlockiverseSurfaceFamily.Snow),
                (BlockRegistry.Air, BlockiverseSurfaceFamily.Wood)
            })
            {
                world.SetBlock(cover, pair.Item1);
                AssertContact(world, 6.5f, 5.5f, pair.Item2);
            }
        }

        static Bounds Capsule(float x, float z) =>
            new(new Vector3(x, 4.81f, z), new Vector3(0.4f, 1.6f, 0.4f));

        static void AssertContact(VoxelWorld world, float x, float z, BlockiverseSurfaceFamily expected)
        {
            Assert.That(BlockiverseLocomotionFeedback.TryResolveSurface(world, Capsule(x, z), out var surface), Is.True);
            Assert.That(surface, Is.EqualTo(expected));
        }

        [Test]
        public void OnlyAqueousFluidsResolveToTheWaterSurface()
        {
            Assert.That(BlockiverseBlockFeedbackCues.SurfaceForBlock(BlockRegistry.Default, BlockRegistry.Emberflow),
                Is.Not.EqualTo(BlockiverseSurfaceFamily.Water));
            foreach (BlockId fluid in new[] { BlockRegistry.Freshwater, BlockRegistry.Brine, BlockRegistry.BrineFlow })
            {
                Assert.That(BlockiverseBlockFeedbackCues.SurfaceForBlock(BlockRegistry.Default, fluid),
                    Is.EqualTo(BlockiverseSurfaceFamily.Water));
            }
        }

        // ── Clip resolution ─────────────────────────────────────────────────

        [Test]
        public void BreakCueUsesTheClipForTheBlocksMaterialFamily()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            player.ConfigureClip(BlockiverseAudioCue.BlockBreak, CreateClip("block_break"));
            player.ConfigureMaterialBanks(new[]
            {
                Bank(BlockiverseMaterialFamily.Stone, "block_break_stone", "block_place_stone"),
                Bank(BlockiverseMaterialFamily.Wood, "block_break_wood", "block_place_wood"),
            });

            Assert.That(player.ResolveMaterialClip(BlockiverseAudioCue.BlockBreak, BlockiverseMaterialFamily.Stone).name,
                Is.EqualTo("block_break_stone"));
            Assert.That(player.ResolveMaterialClip(BlockiverseAudioCue.BlockPlace, BlockiverseMaterialFamily.Wood).name,
                Is.EqualTo("block_place_wood"));
        }

        [Test]
        public void UnmappedFamilyFallsBackToTheGenericBlockCue()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            player.ConfigureClip(BlockiverseAudioCue.BlockBreak, CreateClip("block_break"));
            player.ConfigureMaterialBanks(new[]
            {
                Bank(BlockiverseMaterialFamily.Stone, "block_break_stone", "block_place_stone"),
            });

            Assert.That(player.ResolveMaterialClip(BlockiverseAudioCue.BlockBreak, BlockiverseMaterialFamily.Snow).name,
                Is.EqualTo("block_break"));
        }

        [Test]
        public void FootstepClipsRotateWithinTheirSurfaceBank()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            player.ConfigureFootstepBanks(new[]
            {
                new BlockiverseFootstepBank
                {
                    Surface = BlockiverseSurfaceFamily.Snow,
                    Clips = new[] { CreateClip("snow_a"), CreateClip("snow_b") },
                },
                new BlockiverseFootstepBank
                {
                    Surface = BlockiverseSurfaceFamily.Wood,
                    Clips = new[] { CreateClip("wood_a") },
                },
            });

            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Snow).name, Is.EqualTo("snow_a"));
            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Snow).name, Is.EqualTo("snow_b"));
            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Snow).name, Is.EqualTo("snow_a"));

            // Rotation is tracked per surface: stepping onto wood must not consume
            // snow's position in its own bank.
            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Wood).name, Is.EqualTo("wood_a"));
            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Snow).name, Is.EqualTo("snow_b"));
        }

        [Test]
        public void SurfaceWithNoBankResolvesToNullSoTheCallerCanFallBack()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            player.ConfigureFootstepBanks(new[]
            {
                new BlockiverseFootstepBank
                {
                    Surface = BlockiverseSurfaceFamily.Snow,
                    Clips = new[] { CreateClip("snow_a") },
                },
            });

            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Water), Is.Null);
        }

        // ── Classic Block Sounds ────────────────────────────────────────────

        [Test]
        public void MaterialBankIsUsedEvenAfterAProfilePreviouslySelectedClassic()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            BlockiverseFeedbackSettings settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);
            player.ConfigureClip(BlockiverseAudioCue.BlockBreak, CreateClip("block_break"));
            player.ConfigureClip(BlockiverseAudioCue.BlockPlace, CreateClip("block_place"));
            player.ConfigureMaterialBanks(new[]
            {
                Bank(BlockiverseMaterialFamily.Stone, "block_break_stone", "block_place_stone"),
            });
            Assert.That(typeof(BlockiverseFeedbackSettings).GetProperty("ClassicBlockSoundsEnabled"), Is.Null);
            Assert.That(player.ResolveMaterialClip(BlockiverseAudioCue.BlockBreak, BlockiverseMaterialFamily.Stone).name,
                Is.EqualTo("block_break_stone"));
            Assert.That(player.ResolveMaterialClip(BlockiverseAudioCue.BlockPlace, BlockiverseMaterialFamily.Stone).name,
                Is.EqualTo("block_place_stone"));
        }

        [Test]
        public void UiConfirmAndFootstepsStillResolveIndependently()
        {
            BlockiverseAudioCuePlayer player = CreateCuePlayer();
            BlockiverseFeedbackSettings settings = player.gameObject.AddComponent<BlockiverseFeedbackSettings>();
            player.ConfigureFeedbackSettings(settings);

            player.ConfigureClip(BlockiverseAudioCue.UiConfirm, CreateClip("ui_confirm"));
            player.ConfigureFootstepBanks(new[]
            {
                new BlockiverseFootstepBank
                {
                    Surface = BlockiverseSurfaceFamily.Soil,
                    Clips = new[] { CreateClip("footstep_soil_01") },
                },
            });

            var played = new List<string>();
            player.CuePlayed += (_, clip) => played.Add(clip.name);
            player.PlayCue(BlockiverseAudioCue.UiConfirm);

            Assert.That(played, Is.EqualTo(new[] { "ui_confirm" }));
            Assert.That(player.ResolveSurfaceFootstepClip(BlockiverseSurfaceFamily.Soil).name,
                Is.EqualTo("footstep_soil_01"));
        }


        // ── Helpers ─────────────────────────────────────────────────────────

        static BlockiverseMaterialBank Bank(BlockiverseMaterialFamily family, string breakName, string placeName)
        {
            return new BlockiverseMaterialBank
            {
                Family = family,
                BreakClip = CreateClip(breakName),
                PlaceClip = CreateClip(placeName),
            };
        }

        BlockiverseAudioCuePlayer CreateCuePlayer()
        {
            var gameObject = new GameObject("Audio Cue Player");
            objectsToDestroy.Add(gameObject);
            gameObject.AddComponent<AudioSource>();
            return gameObject.AddComponent<BlockiverseAudioCuePlayer>();
        }

        static AudioClip CreateClip(string name)
        {
            return AudioClip.Create(name, 16, 1, 44100, false);
        }
    }
}
