using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Blockiverse.Core;
using Blockiverse.Gameplay;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using Blockiverse.UI.Toolkit;
using UnityEngine;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace Blockiverse.UI
{
    // UI Toolkit port of BlockiverseMultiplayerSessionMenu (matrix row 14). The uGUI component
    // stays in the scene as the development fallback; this controller mirrors its flow against
    // the same dependencies (BlockiverseNetworkSession, BlockiverseLanDiscovery,
    // BlockiverseWorldSessionController, the bookmark store and the auth gate) and the same
    // ui.status.lan.* copy, resolved through UiText for byte-parity with the uGUI shim.
    //
    // The three hazards this port exists to not lose (matrix §4 items 4, 7, 8):
    //  - Discovery browsing is keyed on ROUTED VISIBILITY (OnShown/OnHidden), never
    //    OnEnable/OnDisable — a UI Toolkit screen hides by collapsing its root, so Unity
    //    lifecycle callbacks fire once at scene load; keying on them left a UDP browse socket
    //    open for a whole headset session in the uGUI era.
    //  - A discovered host's advertised port is adopted into the session config BEFORE joining,
    //    and the join dials the explicit host:port. The port is signed into the approval
    //    payload, so skipping either half makes the host refuse the join it just advertised.
    //  - Discovery-slot click closures are registered with exact-subscription bookkeeping
    //    (clear-then-add against remembered buttons); rebuilding them per refresh makes a slot
    //    fire N times per click with no exception and no warning.
    [UiToolkitScreen(
        MenuActions.LanMultiplayerScreen,
        "Assets/Blockiverse/UI/Documents/LanMultiplayerScreen.uxml",
        1170,
        896,
        UiToolkitPlacementProfile.Menu)]
    public sealed class LanMultiplayerScreenController : UiToolkitScreenController
    {
        public const int DiscoverySlotCount = 4;

        // Saved-server rows shown at once. The store keeps up to 16 most-recent-first; four
        // rows cover the recent rotation without growing the panel, and an older bookmark
        // resurfaces the moment it is rejoined by address.
        public const int BookmarkSlotCount = 4;

        // Table keys shared with the uGUI panel — the copy contract. Values must match
        // BlockiverseLocalization.Keys verbatim; the keys are wire-stable per CLAUDE.md, and
        // duplicating the strings here keeps this assembly's screens off the uGUI shim.
        static class Keys
        {
            public const string Unavailable = "ui.status.lan.unavailable";
            public const string StartingHost = "ui.status.lan.starting_host";
            public const string StartHostFailed = "ui.status.lan.start_host_failed";
            public const string Joining = "ui.status.lan.joining";
            public const string JoinFailed = "ui.status.lan.join_failed";
            public const string Hosting = "ui.status.lan.hosting";
            public const string Connected = "ui.status.lan.connected";
            public const string Stopping = "ui.status.lan.stopping";
            public const string Stopped = "ui.status.lan.stopped";
            public const string StoppedWithDefault = "ui.status.lan.stopped_with_default";
            public const string StopFailed = "ui.status.lan.stop_failed";
            public const string StopFailedWithReason = "ui.status.lan.stop_failed_with_reason";
            public const string StoppingWithoutShutdownSave = "ui.status.lan.stopping_without_shutdown_save";
            public const string HostDisconnected = "ui.status.lan.host_disconnected";
            public const string UnableToReach = "ui.status.lan.unable_to_reach";
            public const string LastDisconnect = "ui.status.lan.last_disconnect";
            public const string AgePolicyNotice = "ui.status.lan.age_policy_notice";
            public const string Failed = "ui.status.lan.failed";
            public const string RejectedPlayerHelloRequired = "ui.status.lan.rejected.player_hello_required";
            public const string RejectedSecretRequired = "ui.status.lan.rejected.secret_required";
            public const string RejectedSecretRejected = "ui.status.lan.rejected.secret_rejected";
            public const string RejectedIdentityRequired = "ui.status.lan.rejected.identity_required";
            public const string RejectedIdentityRejected = "ui.status.lan.rejected.identity_rejected";
            public const string RejectedBanned = "ui.status.lan.rejected.banned";
            public const string InvalidAddress = "ui.status.lan.invalid_address";
            public const string RejectedProtocolMismatch = "ui.status.lan.rejected.protocol_mismatch";
            public const string RejectedGameVersionMismatch = "ui.status.lan.rejected.game_version_mismatch";
            public const string RejectedBlockRegistryMismatch = "ui.status.lan.rejected.block_registry_mismatch";
            public const string RejectedItemRegistryMismatch = "ui.status.lan.rejected.item_registry_mismatch";
            public const string RejectedRecipeRegistryMismatch = "ui.status.lan.rejected.recipe_registry_mismatch";
            public const string RejectedUnsupportedWorldVersion = "ui.status.lan.rejected.unsupported_world_version";
            public const string RejectedSessionFull = "ui.status.lan.rejected.session_full";
            public const string RejectedInvalidJoinPayload = "ui.status.lan.rejected.invalid_join_payload";
            public const string DiscoverySearching = "ui.status.lan.discovery.searching";
            public const string DiscoveryNoneFound = "ui.status.lan.discovery.none_found";
            public const string DiscoveryUnavailable = "ui.status.lan.discovery.unavailable";
            public const string SavedServers = "ui.generated.lan.saved_servers";
            public const string DiscoveryEntry = "ui.generated.lan.discovery_entry";
            public const string DiscoveryEntryFull = "ui.generated.lan.discovery_entry_full";
            public const string JoinAddressPlaceholder = "ui.generated.lan.join_address_placeholder";
            public const string JoinSecretPlaceholder = "ui.generated.lan.join_secret_placeholder";
            public const string SuspendSinglePlayerFailed = "ui.status.world.suspend_single_player_failed";

            // Requested new entries (no existing key carries these uGUI-hardcoded labels).
            // Until they land in the table UiText.Get falls back to the key string.
            public const string HostAction = "ui.action.lan.host";
            public const string JoinAction = "ui.action.lan.join";
            public const string StopAction = "ui.action.lan.stop";
            public const string EncryptionToggle = "ui.generated.lan.encryption_toggle";
            public const string RememberPasswords = "ui.lan.remember_passwords";
            public const string ClearPasswordsPrompt = "ui.lan.clear_passwords_prompt";
            public const string ClearPasswords = "ui.lan.clear_passwords";
            public const string ClearPasswordsFailed = "ui.status.lan.clear_passwords_failed";
            public const string Cancel = "ui.action.confirm.cancel";
        }

        [SerializeField] BlockiverseNetworkSession session;
        [SerializeField] BlockiverseWorldSessionController worldSessionController;
        [SerializeField] BlockiverseLanDiscovery discovery;
        TextField addressField;
        string pendingServer;
        string pendingPassword;
        bool pendingTls;
        BlockiverseServerAuthGate pendingAuth;
        IReadOnlyList<BlockiverseServerBookmark> savedServers = Array.Empty<BlockiverseServerBookmark>();
        TextField secretField;
        Toggle encryptionToggle;
        Toggle rememberPasswordsToggle;
        Toggle personalEverlight, storyToggle, needsToggle;
        Button biomeButton, timeButton;
        WorldCreationOptions creation;
        void CycleBiome()
        {
            creation = new WorldCreationOptions((StartingBiome)(((int)creation.Biome + 1) % 8), creation.Time,
                needsToggle.value, storyToggle.value);
            RememberCreationOptions();
            RefreshCreationLabels();
        }
        void CycleTime()
        {
            creation = new WorldCreationOptions(creation.Biome, (StartingTime)(((int)creation.Time + 1) % 5),
                needsToggle.value, storyToggle.value);
            RememberCreationOptions();
            RefreshCreationLabels();
        }
        void RefreshCreationLabels()
        {
            if (biomeButton != null) biomeButton.text = UiText.Get("ui.generated.new_world.biome") + " · " +
                UiText.Get("ui.value.canonical." + creation.Biome.ToString().ToLowerInvariant());
            if (timeButton != null) timeButton.text = UiText.Get("ui.generated.new_world.time") + " · " +
                UiText.Get("ui.value.canonical." + creation.Time.ToString().ToLowerInvariant());
            if (needsToggle != null) needsToggle.label = UiText.Get("ui.generated.new_world.needs");
            if (storyToggle != null) storyToggle.label = UiText.Get("ui.generated.new_world.story");
        }
        // New-host preferences only. Continuing a save restores the saved rules.
        void RememberCreationOptions()
        {
            if (session != null && session.TryGetComponent<MultiplayerWorldPersistence>(out var persistence))
                persistence.NewWorldOptions = creation;
        }
        void NeedsChanged(ChangeEvent<bool> evt)
        {
            creation = new WorldCreationOptions(creation.Biome, creation.Time, evt.newValue, creation.StoryEnabled);
            RememberCreationOptions();
            PlayFeedback(BlockiverseAudioCue.UiSetting);
        }
        void StoryChanged(ChangeEvent<bool> evt)
        {
            creation = new WorldCreationOptions(creation.Biome, creation.Time, creation.HungerAndThirstEnabled, evt.newValue);
            RememberCreationOptions();
            PlayFeedback(BlockiverseAudioCue.UiSetting);
            if (personalEverlight != null)
                personalEverlight.style.display = evt.newValue ? DisplayStyle.Flex : DisplayStyle.None;
        }
        Button hostButton;
        Button inviteButton;
        Button cancelInviteButton;
        string displayedLobby;
        BlockiverseDiscoveredSession displayedHost;
        bool showingInvites;
        string inviteAddress;
        Button joinButton;
        Button reconnectButton;
        Button stopButton;
        Button closeButton;
        Label statusLabel;
        string statusMessage;
        bool displayedProfileAvailable;
        Label discoveryStatusLabel;
        readonly List<Button> discoveryButtons = new();

        // Reused rows keep their element and focus. A press belongs to the
        // endpoint that was displayed, even if discovery refreshes during it.
        UiBoundAction<(BlockiverseDiscoveredSession host, string lobby, bool open)>[] discoveryActions;
        UiBoundAction<(string lobby, BlockiverseDiscoveredSession host)> inviteAction, dismissAction;

        // Saved servers (the bookmark store), same slot mechanics as discovery.
        Label bookmarkHeadingLabel;
        readonly List<Button> bookmarkButtons = new();
        UiBoundAction<(string address, bool tls)>[] bookmarkActions;

        bool discoveryListening;
        float nextSessionSearchTime;
        BlockiverseConnectionState lastDisplayedState;

        // The transport connects before the dedicated server has checked the room
        // password and player policy. The host withholds the world until admission.
        // Keep the joining controls, status and world input on the same boundary.
        BlockiverseConnectionState DisplayState =>
            session.CurrentState == BlockiverseConnectionState.ConnectedClient &&
            !session.HasInitialClientState
                ? BlockiverseConnectionState.StartingClient
                : session.CurrentState;

        NetworkSessionMode lastDisplayedMode;
        string lastDisplayedDisconnectReason = string.Empty;
        bool lastAppliedCanStart;
        bool lastAppliedCanStop;
        bool enteredGameplayForCurrentSession;
        bool sessionEndedRouteRequested;

        public override string ScreenId => MenuActions.LanMultiplayerScreen;

        public BlockiverseNetworkSession Session => session;
        public BlockiverseLanDiscovery Discovery => discovery;
        public string LastJoinAddress { get; private set; }
        public IReadOnlyList<BlockiverseDiscoveredSession> DiscoveredSessions =>
            discovery != null ? discovery.DiscoveredSessions : Array.Empty<BlockiverseDiscoveredSession>();
        public bool IsShowingSessionEndedMessage => session != null &&
            session.CurrentState == BlockiverseConnectionState.Disconnected &&
            session.HasConnectedAsClient;

        public void Configure(BlockiverseNetworkSession targetSession)
        {
            if (session != targetSession)
            {
                CancelPreparation();
                ClearPendingBookmark();
                enteredGameplayForCurrentSession = false;
                sessionEndedRouteRequested = false;
            }

            session = targetSession;
            RefreshStatus();
        }

        public void ConfigureWorldSessionController(BlockiverseWorldSessionController controller)
        {
            worldSessionController = controller;
        }

        // The slot buttons come from the document, so unlike the uGUI Configure this only swaps
        // the discovery component. Configuring while routed-visible starts browsing immediately —
        // the polled visibility check that covered that case in the uGUI menu no longer exists.
        public void ConfigureDiscovery(BlockiverseLanDiscovery targetDiscovery)
        {
            if (discovery != null)
            {
                if (discoveryListening)
                    discovery.StopListening();

                discovery.DiscoveredSessionsChanged -= RefreshDiscoveryList;
            }

            discoveryListening = false;
            discovery = targetDiscovery;

            if (discovery != null)
            {
                discovery.Configure(session);
                discovery.DiscoveredSessionsChanged -= RefreshDiscoveryList;
                discovery.DiscoveredSessionsChanged += RefreshDiscoveryList;
            }

            if (IsVisible)
                StartDiscoveryListening();

            RefreshDiscoveryList();
        }

        protected override void OnAwake()
        {
            DiscoverSession();
            DiscoverWorldSessionController();
            DiscoverDiscovery();
        }

        protected override bool OnAttach(VisualElement root)
        {
            bool allFound = true;

            addressField = Require<TextField>(root, "bv-lan-address", ref allFound);
            secretField = Require<TextField>(root, "bv-lan-secret", ref allFound);
            if (secretField != null)
                secretField.isPasswordField = true;
            encryptionToggle = Require<Toggle>(root, "bv-lan-encryption", ref allFound);
            needsToggle = Require<Toggle>(root, "bv-lan-needs", ref allFound);
            storyToggle = Require<Toggle>(root, "bv-lan-story", ref allFound);
            biomeButton = Require<Button>(root, "bv-lan-biome", ref allFound);
            timeButton = Require<Button>(root, "bv-lan-time", ref allFound);
            needsToggle?.SetValueWithoutNotify(true);
            storyToggle?.SetValueWithoutNotify(true);
            personalEverlight = Require<Toggle>(root, "bv-lan-everlight", ref allFound);
            rememberPasswordsToggle = Require<Toggle>(root, "bv-lan-remember-passwords", ref allFound);
            rememberPasswordsToggle?.SetValueWithoutNotify(BlockiverseServerBookmarkStore.RememberPasswords);
            hostButton = Require<Button>(root, "bv-lan-host", ref allFound);
            if (hostButton != null && QuestInvites.Platform != null)
            {
                inviteButton = InviteControl(hostButton, "bv-quest-invite");
                cancelInviteButton = InviteControl(hostButton, "bv-quest-dismiss");
            }
            joinButton = Require<Button>(root, "bv-lan-join", ref allFound);
            reconnectButton = Require<Button>(root, "bv-lan-reconnect", ref allFound);
            stopButton = Require<Button>(root, "bv-lan-stop", ref allFound);
            closeButton = Require<Button>(root, "bv-lan-close", ref allFound);
            statusLabel = Require<Label>(root, "bv-lan-status", ref allFound);
            discoveryStatusLabel = Require<Label>(root, "bv-lan-discovery-status", ref allFound);

            discoveryButtons.Clear();
            for (int slot = 0; slot < DiscoverySlotCount; slot++)
                discoveryButtons.Add(Require<Button>(root, $"bv-lan-discovery-slot-{slot + 1}", ref allFound));

            bookmarkHeadingLabel = Require<Label>(root, "bv-lan-bookmark-heading", ref allFound);
            bookmarkButtons.Clear();
            for (int slot = 0; slot < BookmarkSlotCount; slot++)
                bookmarkButtons.Add(Require<Button>(root, $"bv-lan-bookmark-slot-{slot + 1}", ref allFound));

            ApplyRuntimeTexts();
            RefreshStatus();
            return allFound;
        }

        protected override void OnRegisterCallbacks()
        {
            if (inviteButton != null)
            {
                inviteAction = new(inviteButton, UseInvite);
                dismissAction = new(cancelInviteButton, CancelInvite);
            }
            if (hostButton != null)
                hostButton.clicked += StartLanHost;

            if (joinButton != null)
                joinButton.clicked += JoinLanSession;

            if (reconnectButton != null)
                reconnectButton.clicked += ReconnectLanSession;

            if (stopButton != null)
                stopButton.clicked += StopSession;

            if (closeButton != null)
                closeButton.clicked += OnCloseClicked;

            addressField?.RegisterValueChangedCallback(AddressChanged);
            encryptionToggle?.RegisterValueChangedCallback(TransportChanged);
            if (biomeButton != null) biomeButton.clicked += CycleBiome;
            if (timeButton != null) timeButton.clicked += CycleTime;
            needsToggle?.RegisterValueChangedCallback(NeedsChanged);
            storyToggle?.RegisterValueChangedCallback(StoryChanged);
            personalEverlight?.RegisterValueChangedCallback(PersonalEverlightChanged);
            rememberPasswordsToggle?.RegisterValueChangedCallback(RememberPasswordsChanged);
            discoveryActions = UiBoundAction<(BlockiverseDiscoveredSession, string, bool)>
                .Wire(discoveryButtons, JoinDisplayedSession);
            bookmarkActions = UiBoundAction<(string, bool)>.Wire(bookmarkButtons, JoinRememberedServer);
            RefreshDiscoveryList();
            RefreshBookmarkList();

            // Dynamic text set through UiText goes stale on a live language switch; static
            // labels update through their native bindings and need nothing here.
            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready += OnSelectedLocaleChanged;
        }

        protected override void OnUnregisterCallbacks()
        {
            inviteAction?.Unbind();
            dismissAction?.Unbind();
            inviteAction = dismissAction = null;
            if (hostButton != null)
                hostButton.clicked -= StartLanHost;

            if (joinButton != null)
                joinButton.clicked -= JoinLanSession;

            if (reconnectButton != null)
                reconnectButton.clicked -= ReconnectLanSession;

            if (stopButton != null)
                stopButton.clicked -= StopSession;

            if (closeButton != null)
                closeButton.clicked -= OnCloseClicked;

            addressField?.UnregisterValueChangedCallback(AddressChanged);
            encryptionToggle?.UnregisterValueChangedCallback(TransportChanged);
            if (biomeButton != null) biomeButton.clicked -= CycleBiome;
            if (timeButton != null) timeButton.clicked -= CycleTime;
            needsToggle?.UnregisterValueChangedCallback(NeedsChanged);
            storyToggle?.UnregisterValueChangedCallback(StoryChanged);
            personalEverlight?.UnregisterValueChangedCallback(PersonalEverlightChanged);
            rememberPasswordsToggle?.UnregisterValueChangedCallback(RememberPasswordsChanged);
            if (discoveryActions != null)
                foreach (var action in discoveryActions) action?.Unbind();
            if (bookmarkActions != null)
                foreach (var action in bookmarkActions) action?.Unbind();
            discoveryActions = null;
            bookmarkActions = null;

            if (LocalizationSettings.HasSettings)
                GameTextTable.Ready -= OnSelectedLocaleChanged;
        }

        protected override void OnDetach()
        {
            addressField = null;
            secretField = null;
            encryptionToggle = null;
            rememberPasswordsToggle = null;
            personalEverlight = null;
            hostButton = null;
            joinButton = null;
            reconnectButton = null;
            stopButton = null;
            closeButton = null;
            statusMessage = null;
            statusLabel = null;
            discoveryStatusLabel = null;
            discoveryButtons.Clear();
            bookmarkHeadingLabel = null;
            bookmarkButtons.Clear();
        }

        // Routed visibility is the browse lifecycle (matrix §4 item 7). OnEnable/OnDisable fire
        // once at scene load because screens hide by collapsing their root, so keying the socket
        // on them would leave a UDP receive loop running for the whole session.
        protected override void OnShown()
        {
            rememberPasswordsToggle?.SetValueWithoutNotify(BlockiverseServerBookmarkStore.RememberPasswords);
            if (session != null && session.TryGetComponent<MultiplayerWorldPersistence>(out var persistence))
            {
                creation = persistence.NewWorldOptions;
                needsToggle?.SetValueWithoutNotify(creation.HungerAndThirstEnabled);
                storyToggle?.SetValueWithoutNotify(creation.StoryEnabled);
                personalEverlight?.SetValueWithoutNotify(persistence.NewWorldPersonalEverlight);
                if (personalEverlight != null) personalEverlight.style.display = creation.StoryEnabled ? DisplayStyle.Flex : DisplayStyle.None;
                RefreshCreationLabels();
            }
            // The store may have gained entries since the screen last showed, and it exists
            // independently of discovery (its whole point is servers discovery cannot find).
            RefreshBookmarkList();

            DiscoverDiscovery();

            if (discovery == null)
                return;

            discovery.Configure(session);
            discovery.DiscoveredSessionsChanged -= RefreshDiscoveryList;
            discovery.DiscoveredSessionsChanged += RefreshDiscoveryList;
            StartDiscoveryListening();
        }

        protected override void OnHidden()
        {
            secretField?.SetValueWithoutNotify(string.Empty);
            StopDiscoveryListening();
        }

        void OnDestroy()
        {
            CancelPreparation();
            ClearPendingBookmark();
            StopDiscoveryListening();

            if (discovery != null)
                discovery.DiscoveredSessionsChanged -= RefreshDiscoveryList;
        }

        static Button InviteControl(Button host, string name)
        {
            var row = host.parent;
            var button = row.Q<Button>(name);
            if (button == null)
            {
                button = new Button { name = name };
                button.AddToClassList("hs-button");
                button.AddToClassList("lan-command");
                row.Insert(row.IndexOf(host), button);
            }
            button.style.display = DisplayStyle.None;
            return button;
        }

        void RefreshInvites()
        {
            if (inviteButton == null || !IsVisible) return;
            var invites = discovery != null ? discovery.Invites : null;
            ComputeControlState(out bool offline, out _);
            bool host = invites?.CanHost == true;
            bool guest = offline && invites?.Pending != null;
            bool show = host || guest;
            bool leaveFirst = !offline && !host && invites?.Pending != null;
            if (!show && !leaveFirst && !showingInvites) return;
            showingInvites = show || leaveFirst;
            hostButton.style.display = show ? DisplayStyle.None : DisplayStyle.Flex;
            inviteButton.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            bool cancel = guest || (host && (invites.Lobby != null || invites.Busy));
            cancelInviteButton.style.display = cancel ? DisplayStyle.Flex : DisplayStyle.None;
            reconnectButton.style.display = cancel ? DisplayStyle.None : DisplayStyle.Flex;
            if (!show)
            {
                inviteAction?.Bind(default);
                dismissAction?.Bind(default);
                if (leaveFirst && discoveryStatusLabel != null)
                    discoveryStatusLabel.text = "Quest invite waiting. Save and exit before joining.";
                else
                    RefreshDiscoveryList();
                return;
            }
            int slot = guest ? invites.Match(DiscoveredSessions, Time.realtimeSinceStartupAsDouble) : -1;
            displayedLobby = guest ? invites.Pending : null;
            if (slot >= 0 && !displayedHost.Equals(DiscoveredSessions[slot]))
            {
                displayedHost = DiscoveredSessions[slot];
                inviteAddress = $"Quest invite · {displayedHost.Address}:{displayedHost.Port} · Same Wi-Fi required";
            }
            if (slot < 0) displayedHost = default;
            var target = (guest ? displayedLobby : invites.Lobby, displayedHost);
            inviteAction?.Bind(target);
            dismissAction?.Bind(target);
            inviteButton.text = guest ? "Join invite" : invites.Busy ? "Opening…" : "Invite on Quest";
            inviteButton.SetEnabled(guest ? slot >= 0 : !invites.Busy);
            cancelInviteButton.text = guest ? "Decline" : "Stop invites";
            if (discoveryStatusLabel != null)
                discoveryStatusLabel.text = guest
                    ? slot < 0 ? "No unique open host. Check Wi-Fi or join manually."
                        : inviteAddress
                    : invites.Failed ? "Invites unavailable. Use LAN or retry." : "Same Wi-Fi required";
        }

        void UseInvite()
        {
            if (discovery == null) return;
            var invites = discovery.Invites;
            double now = Time.realtimeSinceStartupAsDouble;
            if (displayedLobby == null)
            {
                invites.Invite(now);
                return;
            }
            ComputeControlState(out bool offline, out _);
            int slot = invites.Match(DiscoveredSessions, now);
            if (!offline || slot < 0 || displayedLobby != invites.Pending ||
                !displayedHost.Equals(DiscoveredSessions[slot])) return;
            invites.Dismiss();
            JoinDiscoveredSession(slot);
        }

        void CancelInvite()
        {
            if (discovery == null) return;
            if (displayedLobby == null) discovery.Invites.Stop();
            else discovery.Invites.Dismiss();
        }

        void Update()
        {
            RefreshInvites();
            TryCompleteBookmark();
            // Ownership and age can resolve while the connection state is unchanged.
            // Reformat the existing message so a pending error is not replaced.
            if (IsVisible && statusMessage != null)
            {
                bool available = BlockiverseMetaSocialPolicy.CanUseMetaSocialFeature;
                if (displayedProfileAvailable != available)
                    UpdateStatusText(available);
            }
            if (session == null)
            {
                DiscoverSession();
                if (session != null)
                    RefreshStatus();
                return;
            }

            if (lastDisplayedState != DisplayState ||
                lastDisplayedMode != session.CurrentMode ||
                lastDisplayedDisconnectReason != session.LastDisconnectReason)
            {
                RefreshStatus();
                return;
            }

            if (IsShowingSessionEndedMessage)
                EnsureSessionEndedMenuAvailable();

            // NetworkManager listening/shutdown flags can flip without a CurrentState transition
            // (e.g. ShutdownInProgress clearing after a host disconnect), so the control gating is
            // still polled — but only re-applied when the derived values change, to avoid dirtying
            // element state every frame.
            ComputeControlState(out bool canStart, out bool canStop);
            if (canStart != lastAppliedCanStart || canStop != lastAppliedCanStop)
                RefreshControls();
        }

        // ── Host / join / stop flow (ported verbatim from the uGUI menu) ─────────────

        public void StartLanHost()
        {
            if (session == null)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            if (session.TryGetComponent<MultiplayerWorldPersistence>(out var persistence))
            {
                persistence.NewWorldOptions = new WorldCreationOptions(creation.Biome, creation.Time,
                    needsToggle?.value != false, storyToggle?.value != false);
                persistence.NewWorldPersonalEverlight = personalEverlight?.value == true && storyToggle?.value != false;
            }
            BeginPreparation(null);
        }

        void HostPrepared(bool started)
        {
            if (!started && MenuController != null && MenuController.IsActiveScreen(MenuActions.WorldLoadingScreen))
                MenuController.Router.PopScreen();
            SetStatus(started
                ? UiText.Get(Keys.StartingHost)
                : UiText.Format(Keys.StartHostFailed, DescribeSessionState()));
            PlayFeedback(started ? BlockiverseAudioCue.UiConfirm : BlockiverseAudioCue.UiCancel);
            RefreshStatus();
            if (!started && MenuController != null &&
                session.TryGetComponent<MultiplayerWorldPersistence>(out var persistence) &&
                persistence.CanCreateFreshLanWorld)
            {
                MenuController.RequestConfirm(WorldSaveService.IncompatibleMap,
                    UiText.Get(BlockiverseLocalization.Keys.TitleNewWorld), UiText.Get(Keys.Cancel), accepted =>
                    {
                        if (accepted && this != null && persistence != null && persistence.SelectFreshLanWorld())
                            StartLanHost();
                    });
            }
        }

        public void JoinLanSession()
        {
            if (session == null)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            string address = ResolveJoinAddress();
            JoinSessionInternal(address);
        }

        public void ReconnectLanSession()
        {
            if (session == null)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            if (string.IsNullOrWhiteSpace(LastJoinAddress))
            {
                SetStatus(UiText.Get(Keys.StoppedWithDefault));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            if (!string.Equals(ResolveJoinAddress(), LastJoinAddress, StringComparison.OrdinalIgnoreCase))
                SetDestination(LastJoinAddress);
            JoinSessionInternal(LastJoinAddress);
        }

        public void StopSession()
        {
            if (session == null)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            if (preparing)
            {
                CancelPreparation();
                if (MenuController != null && MenuController.IsActiveScreen(MenuActions.WorldLoadingScreen))
                    MenuController.ShowTitleScreen();
                RefreshStatus();
                return;
            }
            bool wasActive = session.NetworkManager.IsListening || session.NetworkManager.ShutdownInProgress;
            session.StopSession();
            SetStatus(DescribeStopSessionResult(wasActive));
            PlayFeedback(BlockiverseAudioCue.UiCancel);
            RefreshControls();
        }

        void JoinSessionInternal(string address)
        {
            // The field carries "host" or "host:port". A dedicated server on a non-default port is
            // unreachable otherwise, and one field is one pass with the system keyboard rather
            // than two, which matters in a headset.
            if (session == null)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            if (!BlockiverseServerAddress.TryParse(address, out BlockiverseServerAddress parsed))
            {
                SetStatus(UiText.Get(Keys.InvalidAddress));
                statusLabel?.EnableInClassList("hs-status--rejected", true);
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            BeginPreparation(() => StartJoin(address, parsed));
        }

        void StartJoin(string address, BlockiverseServerAddress parsed)
        {
            // Applied before StartClient: the transport reads the port from the session config.
            // Always update to parsed.Port, INCLUDING the default inferred for a host-only address.
            // After joining host-a:7788, joining host-b without a port must reset to 7777, not stay on 7788.
            if (parsed.Port != session.Config.Port)
                session.Configure(session.Config.WithPort(parsed.Port));

            LastJoinAddress = address;
            address = parsed.Host;
            ClearPendingBookmark();
            pendingServer = parsed.ToString();
            pendingPassword = TypedSecretOrNull();
            pendingAuth = session.GetComponent<BlockiverseServerAuthGate>();
            ApplySecurityForJoin(parsed);
            bool started = session.StartClient(address);
            SetStatus(started
                ? UiText.Format(Keys.Joining, address, PortText(session.Config.Port))
                : UiText.Format(
                    Keys.JoinFailed,
                    address,
                    PortText(session.Config.Port),
                    DescribeSessionState()));
            if (!started)
                ClearPendingBookmark();

            PlayFeedback(started ? BlockiverseAudioCue.UiConfirm : BlockiverseAudioCue.UiCancel);
            RefreshStatus();
        }

        // A transport start says nothing about admission. The world snapshot
        // only arrives after the host has accepted this client's credentials.
        void TryCompleteBookmark()
        {
            if (pendingServer == null)
                return;
            if (session == null ||
                session.CurrentState is not (BlockiverseConnectionState.StartingClient or
                                             BlockiverseConnectionState.ConnectedClient))
            {
                ClearPendingBookmark();
                return;
            }
            if (!session.HasInitialClientState)
                return;

            BlockiverseServerBookmarkStore.Remember(pendingServer,
                secret: pendingAuth != null && pendingAuth.AnsweredSecretChallenge ? pendingPassword : null,
                useTls: pendingTls);
            ClearPendingBookmark();
            RefreshBookmarkList();
        }

        void ClearPendingBookmark()
        {
            if (pendingAuth != null)
                pendingAuth.ConfigureClientSecret(null);
            pendingServer = null;
            pendingPassword = null;
            pendingAuth = null;
        }

        // Servers this player has joined before, most recent first. LAN discovery cannot find a
        // server across the internet, which is the case a dedicated server exists for.
        public static IReadOnlyList<BlockiverseServerBookmark> RememberedServers() =>
            BlockiverseServerBookmarkStore.Load();

        public void JoinRememberedServer(int index)
        {
            IReadOnlyList<BlockiverseServerBookmark> servers = BlockiverseServerBookmarkStore.Load();
            if (index < 0 || index >= servers.Count || servers[index] == null ||
                index >= savedServers.Count || savedServers[index] == null ||
                savedServers[index].address != servers[index].address || savedServers[index].useTls != servers[index].useTls)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            string address = servers[index].address;
            if (addressField != null)
                addressField.SetValueWithoutNotify(address);
            // Seed the security controls from the bookmark so what is about to be used is what
            // the player sees, and a re-join with a changed password is one edit away.
            if (secretField != null)
                secretField.SetValueWithoutNotify(servers[index].secret ?? string.Empty);
            if (encryptionToggle != null)
                encryptionToggle.SetValueWithoutNotify(servers[index].useTls);

            JoinSessionInternal(address);
        }

        void AddressChanged(ChangeEvent<string> evt) => ResetSecurityFields(evt.newValue);

        void PersonalEverlightChanged(ChangeEvent<bool> evt)
        {
            // A new-host preference only. Continuing a save restores its own rule.
            if (session != null && session.TryGetComponent<MultiplayerWorldPersistence>(out var persistence))
                persistence.NewWorldPersonalEverlight = evt.newValue;
            PlayFeedback(BlockiverseAudioCue.UiSetting);
        }

        void RememberPasswordsChanged(ChangeEvent<bool> evt)
        {
            bool previous = BlockiverseServerBookmarkStore.RememberPasswords;
            if (evt.newValue == previous)
                return;

            // The prompt may be dismissed with Back, without invoking a callback.
            // Keep showing the committed value until the file has been updated.
            rememberPasswordsToggle.SetValueWithoutNotify(previous);
            if (evt.newValue)
            {
                ApplyPasswordPreference(true);
                return;
            }

            if (MenuController != null)
                MenuController.RequestConfirm(UiText.Get(Keys.ClearPasswordsPrompt), UiText.Get(Keys.ClearPasswords),
                    UiText.Get(Keys.Cancel), accepted =>
                    {
                        if (accepted && this != null && rememberPasswordsToggle != null)
                            ApplyPasswordPreference(false);
                    });
        }

        void ApplyPasswordPreference(bool remember)
        {
            if (!BlockiverseServerBookmarkStore.TrySetRememberPasswords(remember))
            {
                SetStatus(UiText.Get(Keys.ClearPasswordsFailed));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            rememberPasswordsToggle.SetValueWithoutNotify(remember);
            if (!remember)
                secretField?.SetValueWithoutNotify(string.Empty);
            RefreshBookmarkList();
            // Clearing saved passwords was already confirmed by the dialog.
            if (remember)
                PlayFeedback(BlockiverseAudioCue.UiSetting);
        }

        void TransportChanged(ChangeEvent<bool> evt)
        {
            // A password prefilled for a protected endpoint must not follow a downgrade.
            PlayFeedback(BlockiverseAudioCue.UiSetting);
            if (!evt.newValue)
                secretField?.SetValueWithoutNotify(string.Empty);
        }

        void SetDestination(string address)
        {
            if (addressField != null)
                addressField.SetValueWithoutNotify(address);
            ResetSecurityFields(address);
        }

        void ResetSecurityFields(string address)
        {
            // Never carry a typed or prefilled password to a different host. Match
            // the saved transport preference without reading disk on each keystroke.
            secretField?.SetValueWithoutNotify(string.Empty);
            if (encryptionToggle == null || !BlockiverseServerAddress.TryParse(address, out var parsed))
                return;

            foreach (BlockiverseServerBookmark entry in savedServers)
            {
                if (entry != null && parsed.Matches(entry.address))
                {
                    encryptionToggle.SetValueWithoutNotify(entry.useTls);
                    return;
                }
            }
        }

        string TypedSecretOrNull()
        {
            string typed = secretField != null ? secretField.value : null;
            return string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();
        }

        // Sets up the join-secret answer and transport security for one join. The typed secret
        // wins over the bookmarked one so a changed server password is a matter of retyping it,
        // and both fall through to empty, which leaves the challenge unanswered and the server
        // free to say "secret required". TLS prefers the toggle, falling back to the bookmark:
        // pinned CA when the operator supplied one, the shipped public roots otherwise.
        void ApplySecurityForJoin(BlockiverseServerAddress parsed)
        {
            BlockiverseServerBookmark bookmark = BlockiverseServerBookmarkStore.Find(parsed.ToString());

            bool useTls = encryptionToggle != null
                ? encryptionToggle.value
                : bookmark != null && bookmark.useTls;
            pendingTls = useTls;
            if (pendingAuth != null)
            {
                string remembered = bookmark != null && bookmark.useTls == useTls ? bookmark.secret : null;
                pendingAuth.ConfigureClientSecret(pendingPassword ?? remembered ?? string.Empty);
            }
            string serverName = !string.IsNullOrWhiteSpace(bookmark?.tlsServerName)
                ? bookmark.tlsServerName.Trim()
                : parsed.Host;
            string caBundle = !string.IsNullOrWhiteSpace(bookmark?.tlsPinnedCaPem)
                ? bookmark.tlsPinnedCaPem
                : BlockiverseTrustedRoots.CaBundlePem;

            try
            {
                session.ConfigureClientTransportSecurity(useTls, serverName, caBundle);
            }
            catch (InvalidOperationException)
            {
                // A live session's transport is immutable; StartClient will fail on its own
                // terms and the status text explains it.
            }
        }

        public string ResolveJoinAddress()
        {
            if (addressField == null || string.IsNullOrWhiteSpace(addressField.value))
                return BlockiverseNetworkConfig.DefaultAddress;

            return addressField.value.Trim();
        }

        // ── Discovery (matrix §4 items 4 and 8) ──────────────────────────────────────

        /// <summary>Joins the session in a discovery slot. Ignores an empty or stale slot.</summary>
        public void JoinDiscoveredSession(int slot)
        {
            IReadOnlyList<BlockiverseDiscoveredSession> sessions = DiscoveredSessions;

            if (slot < 0 || slot >= sessions.Count)
                return;

            BlockiverseDiscoveredSession discovered = sessions[slot];

            if (session == null)
            {
                SetStatus(UiText.Get(Keys.Unavailable));
                PlayFeedback(BlockiverseAudioCue.UiCancel);
                return;
            }

            if (!TryAdoptDiscoveredPort(discovered))
            {
                // A session started between listing and clicking; the refresh shows what
                // actually happened rather than dialling a port we could not apply.
                RefreshStatus();
                return;
            }

            // Joined with the EXPLICIT host:port, not the bare address: a bare address means
            // "default port" to JoinSessionInternal, which would immediately undo the port this
            // method just adopted from the beacon. The address field is filled in as well, so a
            // failed auto-join leaves the player one Join press away from retrying rather than
            // back at a blank field.
            string joinTarget = discovered.Port != 0
                ? $"{discovered.Address}:{PortText(discovered.Port)}"
                : discovered.Address;
            SetDestination(joinTarget);

            JoinSessionInternal(joinTarget);
        }

        // Applies a discovered host's advertised game port to the session config before joining.
        // Without this, StartClient dials the locally configured port — and that port is also
        // signed into the approval payload, so a host on a non-default port would be listed with
        // the right port and then refuse the join as an invalid payload.
        bool TryAdoptDiscoveredPort(BlockiverseDiscoveredSession discovered)
        {
            if (session == null)
                return false;

            if (discovered.Port == 0 || discovered.Port == session.Config.Port)
                return true;

            try
            {
                session.Configure(session.Config.WithPort(discovered.Port));
                return true;
            }
            catch (InvalidOperationException)
            {
                // Config is immutable while a session is live.
                return false;
            }
        }

        public void RefreshDiscoveryList()
        {
            IReadOnlyList<BlockiverseDiscoveredSession> sessions = DiscoveredSessions;

            for (int index = 0; index < discoveryButtons.Count; index++)
            {
                Button button = discoveryButtons[index];
                if (button == null)
                    continue;

                bool hasSession = index < sessions.Count;
                button.style.display = hasSession ? DisplayStyle.Flex : DisplayStyle.None;
                // A full session stays listed but unjoinable — seeing it greyed out explains
                // more than it silently vanishing.
                var host = hasSession ? sessions[index] : default;
                discoveryActions?[index]?.Bind((host, host.Lobby, hasSession && host.HasRoom));
                button.SetEnabled(hasSession && host.HasRoom);

                if (!hasSession)
                    continue;

                BlockiverseDiscoveredSession discovered = host;
                button.text = discovered.HasRoom
                    ? UiText.Format(
                        Keys.DiscoveryEntry,
                        discovered.HostName,
                        discovered.Address,
                        PortText(discovered.Port),
                        discovered.PlayerCount,
                        discovered.MaxPlayers)
                    : UiText.Format(
                        Keys.DiscoveryEntryFull,
                        discovered.HostName,
                        discovered.Address,
                        PortText(discovered.Port));
            }

            if (discoveryStatusLabel == null)
                return;

            if (discovery == null)
            {
                discoveryStatusLabel.text = UiText.Get(Keys.DiscoveryUnavailable);
                return;
            }

            if (sessions.Count > 0)
            {
                discoveryStatusLabel.text = string.Empty;
                return;
            }

            discoveryStatusLabel.text = UiText.Get(discovery.IsListening
                ? Keys.DiscoverySearching
                : Keys.DiscoveryNoneFound);
        }

        // The bookmark menu (voxel_survival_menus: "rejoining is one tap"). Rows mirror the
        // store's most-recent-first order, so row index == store index and a click routes
        // straight through JoinRememberedServer. Rows render identifiers (nickname/address),
        // which are pre-stringified invariant and deliberately unlocalized.
        public void RefreshBookmarkList()
        {
            savedServers = BlockiverseServerBookmarkStore.Load();
            IReadOnlyList<BlockiverseServerBookmark> servers = savedServers;
            ComputeControlState(out bool canStart, out _);
            int visibleCount = 0;

            for (int index = 0; index < bookmarkButtons.Count; index++)
            {
                Button button = bookmarkButtons[index];
                if (button == null)
                    continue;

                BlockiverseServerBookmark bookmark = index < servers.Count ? servers[index] : null;
                bool hasBookmark = bookmark != null && !string.IsNullOrWhiteSpace(bookmark.address);
                bookmarkActions?[index]?.Bind(hasBookmark ? (bookmark.address, bookmark.useTls) : default);
                button.style.display = hasBookmark ? DisplayStyle.Flex : DisplayStyle.None;
                button.SetEnabled(hasBookmark && canStart);

                if (!hasBookmark)
                    continue;

                visibleCount++;
                // "Nickname — address" when the operator named the server; the bare address
                // otherwise (Remember defaults the nickname to the address).
                string address = BlockiverseNetworkDisplayText.SingleLine(bookmark.address, 96);
                button.text = !string.IsNullOrWhiteSpace(bookmark.nickname) &&
                    !string.Equals(bookmark.nickname, bookmark.address, StringComparison.OrdinalIgnoreCase)
                    ? BlockiverseNetworkDisplayText.SingleLine(bookmark.nickname, 32) + " — " + address
                    : address;
            }

            if (bookmarkHeadingLabel != null)
                bookmarkHeadingLabel.style.display = visibleCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void JoinDisplayedSession(int slot)
        {
            var hosts = DiscoveredSessions;
            if (slot < 0 || slot >= hosts.Count) return;
            var host = hosts[slot];
            if (!host.HasRoom || !discoveryActions[slot].Matches((host, host.Lobby, true))) return;
            JoinDiscoveredSession(slot);
        }

        void StartDiscoveryListening()
        {
            if (discovery == null || discoveryListening)
                return;

            discovery.Configure(session);
            // Opening the screen is the natural retry point for a socket that failed to bind
            // earlier — the failure latches so it cannot spin, but it should not be permanent.
            discovery.ResetSocketFailure();
            discovery.StartListening();
            discoveryListening = true;
            RefreshDiscoveryList();
        }

        void StopDiscoveryListening()
        {
            if (discovery != null && discoveryListening)
                discovery.StopListening();

            discoveryListening = false;
        }

        // ── Status copy (byte-parity with the uGUI menu via the shared table entries) ─

        public void RefreshStatus()
        {
            TryCompleteBookmark();
            ApplyPlaceholders();

            if (session == null)
            {
                enteredGameplayForCurrentSession = false;
                sessionEndedRouteRequested = false;
                SetStatus(UiText.Get(Keys.Unavailable));
                RefreshControls();
                return;
            }

            SetStatus(DescribeSessionState());
            if (!IsShowingSessionEndedMessage)
                sessionEndedRouteRequested = false;

            TryEnterGameplayForConnectedSession();
            EnsureSessionEndedMenuAvailable();
            RefreshControls();
            lastDisplayedState = DisplayState;
            lastDisplayedMode = session.CurrentMode;
            lastDisplayedDisconnectReason = session.LastDisconnectReason;
        }

        string DescribeSessionState()
        {
            if (session == null)
                return UiText.Get(Keys.Unavailable);

            return DisplayState switch
            {
                BlockiverseConnectionState.StartingHost => UiText.Get(Keys.StartingHost),
                BlockiverseConnectionState.Hosting => session.LastStopRequestSucceeded
                    ? UiText.Format(
                        Keys.Hosting,
                        DescribeHostJoinAddresses(),
                        PortText(session.Config.Port))
                    : DescribeStopSessionResult(wasActive: true),
                BlockiverseConnectionState.StartingClient => UiText.Format(
                    Keys.Joining,
                    DescribeJoinHost(),
                    PortText(session.Config.Port)),
                BlockiverseConnectionState.ConnectedClient => UiText.Format(
                    Keys.Connected,
                    DescribeJoinHost(),
                    PortText(session.Config.Port)),
                BlockiverseConnectionState.Disconnecting => DescribeStoppingState(),
                BlockiverseConnectionState.Disconnected => DescribeDisconnectedState(),
                BlockiverseConnectionState.Failed => DescribeFailedState(),
                _ => UiText.Format(
                    Keys.StoppedWithDefault,
                    BlockiverseNetworkConfig.DefaultAddress),
            };
        }

        string DescribeStopSessionResult(bool wasActive)
        {
            if (session == null)
                return UiText.Get(Keys.Unavailable);

            if (!session.LastStopRequestSucceeded)
            {
                return string.IsNullOrWhiteSpace(session.LastDisconnectReason)
                    ? UiText.Get(Keys.StopFailed)
                    : UiText.Format(Keys.StopFailedWithReason, DescribeDisconnectReason(session.LastDisconnectReason));
            }

            if (session.LastStopForcedAfterPreparationFailure)
                return UiText.Format(Keys.StoppingWithoutShutdownSave, DescribeDisconnectReason(session.LastDisconnectReason));

            return wasActive
                ? UiText.Get(Keys.Stopping)
                : UiText.Get(Keys.Stopped);
        }

        string DescribeStoppingState()
        {
            if (session != null && session.LastStopForcedAfterPreparationFailure)
                return UiText.Format(Keys.StoppingWithoutShutdownSave, DescribeDisconnectReason(session.LastDisconnectReason));

            return UiText.Get(Keys.Stopping);
        }

        string DescribeDisconnectedState()
        {
            // A successful transport connection can still be refused by the room.
            string refusal = RejectionKey(session.LastDisconnectReason);
            if (refusal != null)
                return UiText.Get(refusal);

            if (!IsShowingSessionEndedMessage)
                return DescribeUnableToReachHostState();

            string reconnectMessage = UiText.Format(
                Keys.HostDisconnected,
                DescribeJoinHost(),
                PortText(session.Config.Port));

            return string.IsNullOrWhiteSpace(session.LastDisconnectReason)
                ? reconnectMessage
                : UiText.Format(
                    Keys.LastDisconnect,
                    reconnectMessage,
                    DescribeDisconnectReason(session.LastDisconnectReason));
        }

        string DescribeUnableToReachHostState()
        {
            string retryMessage = UiText.Format(
                Keys.UnableToReach,
                DescribeJoinHost(),
                PortText(session.Config.Port));

            return string.IsNullOrWhiteSpace(session.LastDisconnectReason)
                ? retryMessage
                : UiText.Format(
                    Keys.LastDisconnect,
                    retryMessage,
                    DescribeDisconnectReason(session.LastDisconnectReason));
        }

        string DescribeJoinHost()
        {
            // Localized status templates already include the port. Preserve IPv6
            // brackets and keep the reconnect destination stable while typing.
            return BlockiverseServerAddress.TryParse(LastJoinAddress ?? ResolveJoinAddress(), out var server)
                ? server.DisplayHost
                : BlockiverseNetworkConfig.DefaultAddress;
        }

        string DescribeHostJoinAddresses()
        {
            if (session == null)
                return BlockiverseNetworkConfig.DefaultAddress;

            string listenAddress = session.Config.ListenAddress;
            return BlockiverseLanAddressUtility.IsWildcardListenAddress(listenAddress)
                ? BlockiverseLanAddressUtility.DescribeLocalIPv4Addresses(BlockiverseNetworkConfig.DefaultAddress)
                : listenAddress.Trim();
        }

        string DescribeFailedState()
        {
            if (string.IsNullOrWhiteSpace(session.LastDisconnectReason))
                return UiText.Get(Keys.Failed);

            return DescribeDisconnectReason(session.LastDisconnectReason);
        }

        // Match the exact protocol names. Unknown peer messages remain plain text.
        static string RejectionKey(string reason)
        {
            return reason?.Trim() switch
            {
                BlockiverseServerAuthGate.ReasonPlayerHelloRequired => Keys.RejectedPlayerHelloRequired,
                BlockiverseServerAuthGate.ReasonSecretRequired => Keys.RejectedSecretRequired,
                BlockiverseServerAuthGate.ReasonSecretRejected => Keys.RejectedSecretRejected,
                BlockiverseServerAuthGate.ReasonIdentityRequired => Keys.RejectedIdentityRequired,
                BlockiverseServerAuthGate.ReasonIdentityRejected => Keys.RejectedIdentityRejected,
                BlockiverseServerAuthGate.ReasonBanned => Keys.RejectedBanned,
                nameof(BlockiverseJoinRejectionReason.ProtocolMismatch) => Keys.RejectedProtocolMismatch,
                nameof(BlockiverseJoinRejectionReason.GameVersionMismatch) => Keys.RejectedGameVersionMismatch,
                nameof(BlockiverseJoinRejectionReason.BlockRegistryMismatch) => Keys.RejectedBlockRegistryMismatch,
                nameof(BlockiverseJoinRejectionReason.ItemRegistryMismatch) => Keys.RejectedItemRegistryMismatch,
                nameof(BlockiverseJoinRejectionReason.RecipeRegistryMismatch) => Keys.RejectedRecipeRegistryMismatch,
                nameof(BlockiverseJoinRejectionReason.UnsupportedWorldVersion) => Keys.RejectedUnsupportedWorldVersion,
                nameof(BlockiverseJoinRejectionReason.SessionFull) => Keys.RejectedSessionFull,
                nameof(BlockiverseJoinRejectionReason.InvalidJoinPayload) => Keys.RejectedInvalidJoinPayload,
                _ => null,
            };
        }

        public static string DescribeDisconnectReason(string disconnectReason)
        {
            string key = RejectionKey(disconnectReason);
            return key != null ? UiText.Get(key) : BlockiverseNetworkDisplayText.SingleLine(disconnectReason, 96);
        }

        void SetStatus(string message)
        {
            statusMessage = message;
            UpdateStatusText(BlockiverseMetaSocialPolicy.CanUseMetaSocialFeature);

            UpdateStatusTone();
        }

        // The uGUI panel's status badge (green/amber/red/grey Image tint) maps onto the
        // Hearthstone status modifiers instead of custom colours: confirmed = live session,
        // refused (ochre) = transitioning, rejected = failed or session-ended, bare = idle.
        // The status sentence itself is the accompanying word the signal system requires.
        void UpdateStatusTone()
        {
            if (statusLabel == null)
                return;

            bool connected = false;
            bool transitioning = false;
            bool failed = false;

            if (session != null)
            {
                switch (DisplayState)
                {
                    case BlockiverseConnectionState.Hosting:
                    case BlockiverseConnectionState.ConnectedClient:
                        connected = true;
                        break;
                    case BlockiverseConnectionState.StartingHost:
                    case BlockiverseConnectionState.StartingClient:
                    case BlockiverseConnectionState.Disconnecting:
                        transitioning = true;
                        break;
                    case BlockiverseConnectionState.Failed:
                        failed = true;
                        break;
                    case BlockiverseConnectionState.Disconnected:
                        failed = IsShowingSessionEndedMessage || RejectionKey(session.LastDisconnectReason) != null;
                        break;
                }
            }

            statusLabel.EnableInClassList("hs-status--confirmed", connected);
            statusLabel.EnableInClassList("hs-status--refused", transitioning);
            statusLabel.EnableInClassList("hs-status--rejected", failed);
        }

        void UpdateStatusText(bool profileAvailable)
        {
            displayedProfileAvailable = profileAvailable;
            if (statusLabel != null)
                statusLabel.text = profileAvailable
                    ? statusMessage
                    : UiText.Format(Keys.AgePolicyNotice, statusMessage);
        }

        static string PortText(ushort port) => port.ToString(CultureInfo.InvariantCulture);

        // ── Control gating ───────────────────────────────────────────────────────────

        void ComputeControlState(out bool canStart, out bool canStop)
        {
            canStart = session != null && session.isActiveAndEnabled && !preparing &&
                !session.NetworkManager.IsListening &&
                !session.NetworkManager.ShutdownInProgress;
            canStop = session != null &&
                (preparing || session.NetworkManager.IsListening || session.NetworkManager.ShutdownInProgress);
        }

        void RefreshControls()
        {
            ComputeControlState(out bool canStart, out bool canStop);
            lastAppliedCanStart = canStart;
            lastAppliedCanStop = canStop;

            if (hostButton != null)
                hostButton.SetEnabled(canStart);

            if (joinButton != null)
                joinButton.SetEnabled(canStart);

            if (reconnectButton != null)
                reconnectButton.SetEnabled(canStart && !string.IsNullOrWhiteSpace(LastJoinAddress));

            if (stopButton != null)
                stopButton.SetEnabled(canStop);

            if (addressField != null)
                addressField.SetEnabled(canStart);
            secretField?.SetEnabled(canStart);
            encryptionToggle?.SetEnabled(canStart);
            rememberPasswordsToggle?.SetEnabled(canStart);
            personalEverlight?.SetEnabled(canStart);
            biomeButton?.SetEnabled(canStart);
            timeButton?.SetEnabled(canStart);
            needsToggle?.SetEnabled(canStart);
            storyToggle?.SetEnabled(canStart);

            // Bookmark rows share the join gate: rejoining is meaningless mid-session.
            foreach (Button button in bookmarkButtons)
            {
                if (button != null && button.style.display != DisplayStyle.None)
                    button.SetEnabled(canStart);
            }
        }

        // ── Routing side-effects (ported latches; verbs go through the menu controller) ─

        readonly WorldTransitionCoordinator transition = new();
        Coroutine preparation;
        bool preparing;

        void CancelPreparation()
        {
            transition.Cancel();
            if (preparation != null && session != null) session.StopCoroutine(preparation);
            preparation = null;
            preparing = false;
        }

        void BeginPreparation(Action join)
        {
            ComputeControlState(out bool canStart, out _);
            if (!canStart) return;
            DiscoverWorldSessionController();
            if (join != null && (worldSessionController == null || !worldSessionController.HasActiveSession))
            {
                join();
                return;
            }
            preparing = true;
            RefreshControls();
            if (join == null && MenuController != null)
                MenuController.ShowWorldLoadingScreen();
            else
                SetStatus(join == null ? UiText.Get(Keys.StartingHost) :
                    BlockiverseLocalization.Text(BlockiverseLocalization.Keys.StatusLoadingWorld));
            // The loading route may hide or deactivate this screen. The bound
            // session owns preparation until it finishes, stops or is replaced.
            preparation = session.StartCoroutine(PrepareSession(join));
        }

        IEnumerator PrepareSession(Action join)
        {
            try
            {
                yield return null;
                if (worldSessionController != null && worldSessionController.HasActiveSession)
                {
                    var owner = worldSessionController;
                    var write = owner.RequestMenuSave();
                    while (write != null && !write.IsCompleted)
                        yield return null;
                    if (write == null || !write.IsCompletedSuccessfully || owner == null ||
                        owner != worldSessionController || !owner.ReleaseSavedSession())
                    {
                        if (MenuController != null && MenuController.IsActiveScreen(MenuActions.WorldLoadingScreen))
                            MenuController.Router.PopScreen();
                        SetStatus(UiText.Get(Keys.SuspendSinglePlayerFailed));
                        PlayFeedback(BlockiverseAudioCue.UiCancel);
                        yield break;
                    }
                }
                if (session == null)
                    yield break;
                if (join != null)
                    join();
                else if (session.TryGetComponent<MultiplayerWorldPersistence>(out var persistence) &&
                         persistence.isActiveAndEnabled)
                    yield return persistence.StartLanHost(transition, HostPrepared);
                else
                    HostPrepared(session.StartHost());
            }
            finally
            {
                preparation = null;
                preparing = false;
                if (this != null)
                    RefreshControls();
            }
        }

        void TryEnterGameplayForConnectedSession()
        {
            if (session == null)
                return;

            if (!IsGameplaySessionState(DisplayState))
            {
                enteredGameplayForCurrentSession = false;
                return;
            }

            if (enteredGameplayForCurrentSession)
                return;

            BlockiverseMenuController controller = MenuController;
            if (controller == null)
                return;

            enteredGameplayForCurrentSession = true;
            controller.EnterMultiplayerGameplay(session);
        }

        static bool IsGameplaySessionState(BlockiverseConnectionState state)
        {
            return state == BlockiverseConnectionState.Hosting ||
                state == BlockiverseConnectionState.ConnectedClient;
        }

        // Host vanished while this peer was a client: route somewhere interactive, once per
        // episode. The uGUI menu also re-enabled its canvases here; a routed UI Toolkit screen
        // becomes visible through the host's router push, so no equivalent is needed.
        void EnsureSessionEndedMenuAvailable()
        {
            if (!IsShowingSessionEndedMessage)
                return;
            if (sessionEndedRouteRequested)
                return;

            BlockiverseMenuController controller = MenuController;

            // Wait for the old world and its HUD to leave the stack. Closing
            // the reconnect screen must always land on a usable title screen.
            if (controller == null || controller.InMultiplayerGameplay)
                return;

            sessionEndedRouteRequested = true;
            controller.ShowLanMultiplayerScreen();
        }

        void OnCloseClicked()
        {
            PlayFeedback(BlockiverseAudioCue.UiCancel);

            // Same routing the bootstrapper wires for the uGUI close button: a persistent
            // listener on BlockiverseMenuController, not an action id through HandleAction.
            BlockiverseMenuController controller = MenuController;
            if (controller != null)
                controller.CloseLanMultiplayerScreen();
        }

        // ── Runtime text ─────────────────────────────────────────────────────────────

        void ApplyRuntimeTexts()
        {
            ApplyPlaceholders();

            if (hostButton != null)
                hostButton.text = UiText.Get(Keys.HostAction);

            if (joinButton != null)
                joinButton.text = UiText.Get(Keys.JoinAction);

            if (stopButton != null)
                stopButton.text = UiText.Get(Keys.StopAction);

            if (encryptionToggle != null)
                encryptionToggle.label = UiText.Get(Keys.EncryptionToggle);

            RefreshCreationLabels();
            if (personalEverlight != null)
                personalEverlight.label = UiText.Get("ui.lantern.personal");
            if (rememberPasswordsToggle != null)
                rememberPasswordsToggle.label = UiText.Get(Keys.RememberPasswords);

            if (bookmarkHeadingLabel != null)
                bookmarkHeadingLabel.text = UiText.Get(Keys.SavedServers);
        }

        void ApplyPlaceholders()
        {
            if (addressField != null)
                addressField.textEdition.placeholder = UiText.Get(Keys.JoinAddressPlaceholder);

            if (secretField != null)
                secretField.textEdition.placeholder = UiText.Get(Keys.JoinSecretPlaceholder);
        }

        void OnSelectedLocaleChanged(Locale locale)
        {
            // UiText subscribes its cache flush before this controller registers, so these
            // re-reads already resolve against the new locale's table.
            ApplyRuntimeTexts();
            RefreshStatus();
            RefreshDiscoveryList();
        }

        // ── Dependency discovery (rig-prefab panels cannot serialize scene references) ─

        void DiscoverSession()
        {
            if (session != null || !Application.isPlaying || Time.unscaledTime < nextSessionSearchTime)
                return;

            nextSessionSearchTime = Time.unscaledTime + 1.0f;
            session = FindNetworkComponent<BlockiverseNetworkSession>();
        }

        void DiscoverWorldSessionController()
        {
            if (worldSessionController != null || !Application.isPlaying)
                return;

            worldSessionController = FindRigComponent<BlockiverseWorldSessionController>();
        }

        void DiscoverDiscovery()
        {
            if (discovery != null || !Application.isPlaying)
                return;

            discovery = FindNetworkComponent<BlockiverseLanDiscovery>();
        }

        void PlayFeedback(BlockiverseAudioCue cue)
        {
            PlayUiFeedback(cue);
        }
    }
}
