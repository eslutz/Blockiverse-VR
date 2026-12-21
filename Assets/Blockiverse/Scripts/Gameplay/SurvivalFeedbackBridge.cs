using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Survival;
using Blockiverse.Voxel;
using UnityEngine;
using UnityEngine.Localization.Settings;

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
        [SerializeField] BlockiverseSubtitleToastPanel toastPanel;
        SceneBinding<BlockiverseSubtitleToastPanel> toastBinding;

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

        public void ConfigureToastPanel(BlockiverseSubtitleToastPanel panel)
        {
            toastBinding.Assign(ref toastPanel, panel);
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

            toastBinding.Resolve(this, ref toastPanel, FindObjectsInactive.Include);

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
                case SurvivalCommandKind.DropItem:
                    if (result.Accepted)
                        audioCuePlayer?.PlayCue(result.CommandKind == SurvivalCommandKind.PickupItem
                            ? BlockiverseAudioCue.PickupItem : BlockiverseAudioCue.UiSwap);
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

                case SurvivalCommandKind.StripLog:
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
            toastPanel?.ShowToast(Localize(key));
        }

        // Deliberately mirrors UiText rather than calling it: UiText lives in
        // Blockiverse.UI.Toolkit, which sits ABOVE this assembly, and referencing it from gameplay
        // code would invert the layering to save fifteen lines.
        //
        // The proper fix is to move subtitle DISPLAY out of Blockiverse.Gameplay entirely — the
        // bridge would raise an event and a UI-layer screen would render it, the way every other
        // player-facing string already works. That is a refactor of the subtitle plumbing rather
        // than a localization fix, so it is recorded here instead of attempted in passing.
        static UnityEngine.Localization.Tables.StringTable cachedSubtitleTable;
        static bool subtitleLocaleHookInstalled;

        static string Localize(string key)
        {
            if (string.IsNullOrEmpty(key))
                return string.Empty;

            UnityEngine.Localization.Tables.StringTable table = ResolveSubtitleTable();
            string localized = table?.GetEntry(key)?.GetLocalizedString();

            // Falls back to the key rather than throwing. A missing entry then shows as the raw
            // key, which is loud enough to notice and harmless enough to ship past.
            return string.IsNullOrEmpty(localized) ? key : localized;
        }

        // The bare GetLocalizedString(table, key) this used to call resolves only once a locale
        // SELECTION PASS has run, and that pass runs only in Play mode — so every context outside
        // it (EditMode tests, editor tooling) got the raw key back and the fallback above quietly
        // made that look intentional. UiText documents both requirements; this now actually
        // mirrors them instead of only claiming to.
        static UnityEngine.Localization.Tables.StringTable ResolveSubtitleTable()
        {
            if (cachedSubtitleTable != null)
                return cachedSubtitleTable;

            LocalizationSettings.InitializationOperation.WaitForCompletion();

            UnityEngine.Localization.Locale locale =
                LocalizationSettings.SelectedLocale
                ?? LocalizationSettings.ProjectLocale
                ?? LocalizationSettings.AvailableLocales?.GetLocale("en");

            if (locale == null)
                return null;

            cachedSubtitleTable = LocalizationSettings.StringDatabase
                .GetTableAsync(SubtitleKeys.TableName, locale)
                .WaitForCompletion();

            // Without this the cache outlives the locale and subtitles keep speaking the old
            // language after a switch, which is worse than the un-cached resolve it replaced.
            if (!subtitleLocaleHookInstalled)
            {
                LocalizationSettings.SelectedLocaleChanged += _ => cachedSubtitleTable = null;
                subtitleLocaleHookInstalled = true;
            }

            return cachedSubtitleTable;
        }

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
            public const string TableName = "UI";
            public const string InventoryFull = "ui.status.survival.inventory_full";
            public const string ToolTooWeak = "ui.status.survival.tool_too_weak";
            public const string PlayerJoined = "ui.status.multiplayer.player_joined";
            public const string PlayerLeft = "ui.status.multiplayer.player_left";
            public const string EdgeNear = "ui.status.world.edge_near";
        }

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
