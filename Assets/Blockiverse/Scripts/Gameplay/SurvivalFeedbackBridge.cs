using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Gameplay
{
    // Presentation bridge for survival commands and multiplayer presence: plays the audio/VFX
    // cues for the local player's harvest/place/strip/till/plant/consume results (the creative
    // path has its own bridge via CreativeInteractionController.BlockMutationApplied) and the
    // join/leave stingers for remote peers. Pure feedback — no game state.
    [DisallowMultipleComponent]
    public sealed class SurvivalFeedbackBridge : MonoBehaviour
    {
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        SceneBinding<MultiplayerSurvivalSync> syncBinding;
        [SerializeField] SurvivalVitalsRuntime vitalsRuntime;
        SceneBinding<SurvivalVitalsRuntime> vitalsBinding;
        [SerializeField] BlockiverseAudioCuePlayer audioCuePlayer;
        SceneBinding<BlockiverseAudioCuePlayer> audioBinding;
        [SerializeField] BlockiverseVfxCuePlayer vfxCuePlayer;
        SceneBinding<BlockiverseVfxCuePlayer> vfxBinding;
        public event System.Action<string> ToastRequested;

        [SerializeField] BlockiverseNetworkSession session;
        SceneBinding<BlockiverseNetworkSession> sessionBinding;

        bool subscribedToNetworking;
        bool subscribedToSync;
        bool subscribedToVitals;

        public void ConfigureVitalsFeedback(
            SurvivalVitalsRuntime runtime,
            BlockiverseAudioCuePlayer cuePlayer)
        {
            UnsubscribeVitals();
            vitalsBinding.Assign(ref vitalsRuntime, runtime);
            audioBinding.Assign(ref audioCuePlayer, cuePlayer);
            if (isActiveAndEnabled)
                SubscribeVitals();
        }

        CreativeWorldManager edgeSource;

        void OnEnable()
        {
            DiscoverDependencies();
            Subscribe();
            edgeSource = BlockiverseSceneLookup.Find<CreativeWorldManager>();
            if (edgeSource != null) edgeSource.EdgeApproached += OnEdgeApproached;
        }

        void OnDisable()
        {
            Unsubscribe();
            if (edgeSource != null) edgeSource.EdgeApproached -= OnEdgeApproached;
            edgeSource = null;
        }

        // ADR 0013: the streamed world ends 8,192 blocks from its centre.
        void OnEdgeApproached() => ShowToast(SubtitleKeys.EdgeNear);

        void DiscoverDependencies()
        {
            if (!Application.isPlaying)
                return;

            syncBinding.Resolve(this, ref survivalSync, FindObjectsInactive.Include);


            vitalsBinding.Resolve(this, ref vitalsRuntime, FindObjectsInactive.Include);

            audioBinding.Resolve(this, ref audioCuePlayer);

            vfxBinding.Resolve(this, ref vfxCuePlayer);


            sessionBinding.Resolve(this, ref session, FindObjectsInactive.Include);
        }

        void Subscribe()
        {
            if (survivalSync != null && !subscribedToSync)
            {
                survivalSync.CommandFeedback += OnCommandFeedback;
                subscribedToSync = true;
            }

            SubscribeVitals();

            if (session != null && !subscribedToNetworking)
            {
                session.ClientConnected += OnClientConnected;
                session.ClientDisconnected += OnClientDisconnected;
                subscribedToNetworking = true;
            }
        }

        void Unsubscribe()
        {
            if (survivalSync != null && subscribedToSync)
                survivalSync.CommandFeedback -= OnCommandFeedback;
            subscribedToSync = false;

            UnsubscribeVitals();

            if (session != null && subscribedToNetworking)
            {
                session.ClientConnected -= OnClientConnected;
                session.ClientDisconnected -= OnClientDisconnected;
                subscribedToNetworking = false;
            }
        }

        void SubscribeVitals()
        {
            if (subscribedToVitals || vitalsRuntime == null)
                return;

            vitalsRuntime.VitalWarningRaised += OnWarning;
            vitalsRuntime.LocalPlayerDamaged += OnLocalPlayerDamaged;
            vitalsRuntime.LocalPlayerLowHealth += OnLocalPlayerLowHealth;
            vitalsRuntime.LocalPlayerDied += OnLocalPlayerDied;
            vitalsRuntime.WorldDrinkTaken += OnWorldDrinkTaken;
            subscribedToVitals = true;
        }

        void UnsubscribeVitals()
        {
            if (!subscribedToVitals || vitalsRuntime == null)
            {
                subscribedToVitals = false;
                return;
            }

            vitalsRuntime.VitalWarningRaised -= OnWarning;
            vitalsRuntime.LocalPlayerDamaged -= OnLocalPlayerDamaged;
            vitalsRuntime.LocalPlayerLowHealth -= OnLocalPlayerLowHealth;
            vitalsRuntime.LocalPlayerDied -= OnLocalPlayerDied;
            vitalsRuntime.WorldDrinkTaken -= OnWorldDrinkTaken;
            subscribedToVitals = false;
        }

        void OnCommandFeedback(SurvivalCommandResult result, BlockPosition position)
        {
            Vector3 worldCenter = new(position.X + 0.5f, position.Y + 0.5f, position.Z + 0.5f);

            switch (result.CommandKind)
            {
                case SurvivalCommandKind.PickupItem:
                case SurvivalCommandKind.CollectItem:
                case SurvivalCommandKind.DropItem:
                    if (result.IsDuplicate || result.PendingHostValidation) break;
                    if (result.Accepted)
                    {
                        if (result.CommandKind == SurvivalCommandKind.DropItem)
                            audioCuePlayer?.PlayCue(BlockiverseAudioCue.UiSwap);
                        else if (result.Item.Count > 0)
                            audioCuePlayer?.PlayCueAt(BlockiverseAudioCue.PickupItem, worldCenter);
                    }
                    else if (result.CommandKind == SurvivalCommandKind.CollectItem) break;
                    else
                    {
                        audioCuePlayer?.PlayCue(BlockiverseAudioCue.ToolWrong);
                        if (result.FailureReason == SurvivalCommandFailureReason.InventoryFull &&
                            result.CommandKind == SurvivalCommandKind.PickupItem)
                            ShowToast(SubtitleKeys.InventoryFull);
                    }
                    break;
                case SurvivalCommandKind.HarvestResource:
                    if (result.Accepted)
                    {
                        PlayBlockCue(BlockiverseAudioCue.BlockBreak, result.AffectedBlock, worldCenter);
                        vfxCuePlayer?.PlayCue(BlockiverseVfxCue.BlockBreakDust, worldCenter);
                        vfxCuePlayer?.PlayCue(BlockiverseVfxCue.ResourceSpark, worldCenter);
                    }
                    else if (result.HarvestFailureReason == BlockHarvestFailureReason.InsufficientTool ||
                             result.HarvestFailureReason == BlockHarvestFailureReason.InventoryFull ||
                             result.FailureReason == SurvivalCommandFailureReason.InventoryFull)
                    {
                        audioCuePlayer?.PlayCue(BlockiverseAudioCue.ToolWrong);
                        ShowToast(DescribeHarvestRejection(result));
                    }
                    break;

                case SurvivalCommandKind.PlaceBlock:
                    if (result.Accepted)
                    {
                        PlayBlockCue(BlockiverseAudioCue.BlockPlace, result.AffectedBlock, worldCenter);
                        vfxCuePlayer?.PlayCue(BlockiverseVfxCue.BlockPlacePuff, worldCenter);
                    }
                    else
                        audioCuePlayer?.PlayCue(BlockiverseAudioCue.ToolWrong);
                    break;

                case SurvivalCommandKind.Refuel:
                    audioCuePlayer?.PlayCue(result.Accepted ? BlockiverseAudioCue.UiSwap : BlockiverseAudioCue.ToolWrong);
                    break;

                case SurvivalCommandKind.StripLog:
                case SurvivalCommandKind.SurfacePath:
                case SurvivalCommandKind.TillSoil:
                case SurvivalCommandKind.PlantSeed:
                    if (result.Accepted)
                    {
                        audioCuePlayer?.PlayCueAt(BlockiverseAudioCue.ToolHitSoft, worldCenter);
                        vfxCuePlayer?.PlayCue(BlockiverseVfxCue.BlockChipBurst, worldCenter);
                    }
                    else
                        audioCuePlayer?.PlayCue(BlockiverseAudioCue.ToolWrong);
                    break;

                case SurvivalCommandKind.UseConsumable:
                    if (result.Accepted)
                        audioCuePlayer?.PlayCue(ConsumeCueFor(result.Item.ItemId));
                    else
                        audioCuePlayer?.PlayCue(BlockiverseAudioCue.ToolWrong);
                    break;
            }
        }

        void PlayBlockCue(BlockiverseAudioCue cue, BlockId block, Vector3 worldCenter)
        {
            if (audioCuePlayer == null)
                return;

            if (block != BlockRegistry.Air)
            {
                audioCuePlayer.PlayMaterialCueAt(
                    cue,
                    BlockiverseBlockFeedbackCues.FamilyForBlock(BlockRegistry.Default, block),
                    worldCenter);
                return;
            }

            audioCuePlayer.PlayCueAt(cue, worldCenter);
        }

        // Scooping straight from a river or lake — the ruleset's deferred
        // `water_scoop` cue, which had no implementation at all before this.
        void OnWorldDrinkTaken()
        {
            audioCuePlayer?.PlayCue(BlockiverseAudioCue.WaterScoop);
        }

        static BlockiverseAudioCue ConsumeCueFor(ItemId itemId)
        {
            if (itemId == ItemId.FieldBandage)
                return BlockiverseAudioCue.Bandage;
            return itemId == ItemId.CleanWaterFlask
                ? BlockiverseAudioCue.Drink
                : BlockiverseAudioCue.Eat;
        }

        // The session raises these only for remote peers whose presence actually changed, so a
        // refused join, a duplicate host-side notification, and the peers already in the world
        // when we arrived all stay silent. Both cues reach client seats as well as the host.
        void OnClientConnected(ulong clientId)
        {
            audioCuePlayer?.PlayCue(BlockiverseAudioCue.MultiplayerJoin);
            ShowToast(SubtitleKeys.PlayerJoined);
        }

        void OnClientDisconnected(ulong clientId)
        {
            audioCuePlayer?.PlayCue(BlockiverseAudioCue.MultiplayerLeave);
            ShowToast(SubtitleKeys.PlayerLeft);
        }

        // Takes a table KEY, not a string. Every subtitle this bridge produced was hard-coded
        // English until 2026-08-25 — four of them — because Blockiverse.Gameplay had no
        // localization access at all, so there was nowhere to put a key even if someone had wanted
        // to. The package reference was added alongside this change; it breaks no project layering,
        // since this assembly already references TextMeshPro and uGUI.
        void ShowToast(string key)
        {
            LastToastKey = key;
            ToastRequested?.Invoke(GameTextTable.Entry(key)?.Value ?? GameTextTable.Fallback(key));
        }

        public string LastToastKey { get; private set; }

        static string DescribeHarvestRejection(SurvivalCommandResult result)
        {
            if (result.HarvestFailureReason == BlockHarvestFailureReason.InventoryFull ||
                result.FailureReason == SurvivalCommandFailureReason.InventoryFull)
            {
                return SubtitleKeys.InventoryFull;
            }

            return SubtitleKeys.ToolTooWeak;
        }

        // The harvest keys are the SAME entries the gameplay HUD's status toast uses, so the
        // subtitle and the on-screen message cannot drift apart in wording.
        static class SubtitleKeys
        {
            public const string InventoryFull = "ui.status.survival.inventory_full";
            public const string ToolTooWeak = "ui.status.survival.tool_too_weak";
            public const string PlayerJoined = "ui.status.multiplayer.player_joined";
            public const string PlayerLeft = "ui.status.multiplayer.player_left";
            public const string EdgeNear = "ui.status.world.edge_near";
        }

        void OnWarning(VitalWarning warning) =>
            audioCuePlayer?.PlayCue(warning.Critical ? BlockiverseAudioCue.VitalQuarter : BlockiverseAudioCue.VitalHalf);

        void OnLocalPlayerDamaged(HealthChangeResult result)
        {
            audioCuePlayer?.PlayCue(BlockiverseAudioCue.PlayerHurt);
        }

        void OnLocalPlayerLowHealth(HealthChangeResult result)
        {
            audioCuePlayer?.PlayCue(BlockiverseAudioCue.LowHealth);
        }

        void OnLocalPlayerDied()
        {
            audioCuePlayer?.PlayCue(BlockiverseAudioCue.PlayerDeath);
        }
    }
}
