using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Blockiverse.Core;
using Blockiverse.Networking;
using Blockiverse.Persistence;
using Blockiverse.Voxel;
using UnityEngine;

namespace Blockiverse.Server
{
    // Entry point for the headless dedicated server. Lives on the server scene's network root and
    // is the only thing in the build that starts a session without a menu.
    //
    // Order matters here and is not incidental:
    //   1. logging first, so a configuration failure is visible
    //   2. configuration next, and fatal on any problem
    //   3. save-root registration BEFORE persistence is configured, since the policy seals later
    //   4. session start last
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-8000)]
    public sealed class BlockiverseDedicatedServerBootstrap : MonoBehaviour
    {
        public const int ExitConfigurationError = 78; // EX_CONFIG
        public const string DefaultConfigFileName = "blockiverse-server.properties";
        public const string CleanShutdownMarkerName = ".clean-shutdown";
        public const string HeartbeatFileName = ".heartbeat";
        const float HeartbeatIntervalSeconds = 10.0f;

        [SerializeField] BlockiverseNetworkSession session;
        [SerializeField] MultiplayerWorldPersistence persistence;
        [SerializeField] MultiplayerSurvivalSync survivalSync;
        [UnityEngine.Serialization.FormerlySerializedAs("startOnAwake")]
        [SerializeField] bool startAutomatically = true;

        BlockiverseServerOptions options;
        BlockiverseServerAdminConsole adminConsole;
        string worldDirectory;
        float lastHeartbeat;
        bool stopping;

        internal BlockiverseNetworkSession Session => session;
        internal MultiplayerWorldPersistence Persistence => persistence;
        internal MultiplayerSurvivalSync Survival => survivalSync;
        public BlockiverseServerOptions Options => options;
        public bool IsRunning { get; private set; }

        // NGO registers message handlers and variable serializers at AfterSceneLoad.
        // On a cold player launch Awake runs before those hooks. Start runs after them
        // and after each network component has resolved dependencies and subscribed.
        void Start()
        {
            if (!startAutomatically)
                return;

            if (!Application.isBatchMode)
            {
                // The server scene should never be entered from the editor's Play button by
                // accident; that would bind a port and start writing to a world directory.
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Bootstrap,
                    "Dedicated server bootstrap is present outside batch mode; not starting automatically.",
                    this);
                return;
            }

            try
            {
                StartServerFromEnvironment();
            }
            catch (Exception exception)
            {
                // A process with no listener must exit so a service manager can recover.
                // Environment and argument values can contain credentials.
                BlockiverseLog.Error(BlockiverseLogCategory.Bootstrap,
                    $"Dedicated server startup failed ({exception.GetType().Name}).");
                adminConsole?.Stop();
                Quit(1);
            }
        }

        public void StartServerFromEnvironment()
        {
            string[] commandLine = Environment.GetCommandLineArgs();
            var arguments = new List<string>(commandLine.Length);
            for (int index = 1; index < commandLine.Length; index++)
                arguments.Add(commandLine[index]);

            var environment = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
            {
                string key = Convert.ToString(entry.Key);
                if (key != null && key.StartsWith(BlockiverseServerOptionsResolver.EnvironmentPrefix, StringComparison.OrdinalIgnoreCase))
                    environment[key] = Convert.ToString(entry.Value);
            }

            Run(arguments, environment);
        }

        // Split from StartServerFromEnvironment so tests can drive it without a process.
        public void Run(IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment)
        {
            var problems = new List<string>();
            Dictionary<string, string> fileValues = ReadConfigFile(arguments, environment, problems);

            BlockiverseServerOptionsResolver.Resolution resolution =
                BlockiverseServerOptionsResolver.Resolve(arguments, environment, fileValues);
            problems.AddRange(resolution.Problems);

            options = resolution.Options;
            ConfigureLogging(options);

            if (problems.Count > 0)
            {
                foreach (string problem in problems)
                    BlockiverseLog.Error(BlockiverseLogCategory.Bootstrap, $"configuration: {problem}");

                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"Refusing to start with {problems.Count} configuration problem(s). Nothing was written.");
                Quit(ExitConfigurationError);
                return;
            }

            foreach (string line in options.Describe().Split('\n'))
            {
                if (line.Length > 0)
                    BlockiverseLog.Info(BlockiverseLogCategory.Bootstrap, line);
            }

            foreach (string advisory in options.Advisories())
                BlockiverseLog.Warning(BlockiverseLogCategory.Bootstrap, advisory);

            if (!PrepareWorldDirectory())
                return;

            ApplyRuntimeSettings();

            // Install access checks before opening the listener. Start the console only once
            // the server is actually running.
            adminConsole = new BlockiverseServerAdminConsole(this, options);
            if (!ApplySessionConfiguration())
                return;

            if (!StartSession())
                return;

            adminConsole.Start();
            IsRunning = true;
        }

        static Dictionary<string, string> ReadConfigFile(
            IReadOnlyList<string> arguments,
            IReadOnlyDictionary<string, string> environment,
            List<string> problems)
        {
            string path = null;

            for (int index = 0; index < arguments.Count; index++)
            {
                string argument = arguments[index];
                if (argument == null)
                    continue;

                // Both --config <path> and --config=<path>. Matching only the exact token would
                // silently discard the inline form: the resolver skips it, this never sees it, and
                // the operator's named file is ignored with no problem reported.
                if (argument.StartsWith(BlockiverseServerOptionsResolver.ConfigFileArgument + "=", StringComparison.OrdinalIgnoreCase))
                {
                    path = argument.Substring(BlockiverseServerOptionsResolver.ConfigFileArgument.Length + 1);
                    continue;
                }

                if (!string.Equals(argument, BlockiverseServerOptionsResolver.ConfigFileArgument, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (index + 1 < arguments.Count &&
                    !arguments[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    path = arguments[index + 1];
                }
                else
                {
                    problems.Add($"argument: '{BlockiverseServerOptionsResolver.ConfigFileArgument}' needs a value");
                }
            }

            if (path == null && environment != null &&
                environment.TryGetValue(BlockiverseServerOptionsResolver.ConfigFileEnvironmentName, out string fromEnvironment))
            {
                path = fromEnvironment;
            }

            // An explicitly named config file that is missing is a mistake worth failing on. The
            // default one being absent is normal -- everything has a default.
            bool explicitlyRequested = path != null;
            path ??= DefaultConfigFileName;

            try
            {
                if (!File.Exists(path))
                {
                    if (explicitlyRequested)
                        problems.Add($"config file '{path}' not found");

                    return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                }

                return BlockiverseServerOptionsResolver.ParseConfigText(ReadSettingsFile(path), problems);
            }
            catch (Exception exception)
            {
                problems.Add($"could not read config file '{path}' ({exception.GetType().Name})");
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        static void ConfigureLogging(BlockiverseServerOptions options)
        {
            // Info is suppressed in batch mode by default, which would hide every lifecycle and
            // persistence line the operator needs. The server decides its own level.
            BlockiverseLog.DevelopmentInfoEnabled = options.LogLevel >= BlockiverseServerLogLevel.Info;
            BlockiverseLog.SetSink(new BlockiverseServerLogSink(options.LogLevel, options.LogFormat));
        }

        bool PrepareWorldDirectory()
        {
            try
            {
                worldDirectory = Path.GetFullPath(options.WorldDirectory);
                Directory.CreateDirectory(worldDirectory);
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"Could not create world directory '{options.WorldDirectory}': {exception.Message}");
                Quit(ExitConfigurationError);
                return false;
            }

            // Prove the directory is WRITABLE, not merely present. A bind-mounted /data keeps the
            // host's ownership -- the image's chown only seeds named volumes -- so the unprivileged
            // server can find the directory and still be unable to write it. Without this probe the
            // first sign is a failed autosave minutes later, or a lost world at shutdown.
            try
            {
                string probe = Path.Combine(worldDirectory, Path.GetRandomFileName());
                using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 1, FileOptions.DeleteOnClose);
                stream.WriteByte(1);
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"World directory '{worldDirectory}' is not writable: {exception.Message}. " +
                    "If this is a bind-mounted volume, its ownership comes from the host, not the image: " +
                    "run `chown -R 10001:10001 <host-dir>` (or mount a named volume) and start again.");
                Quit(ExitConfigurationError);
                return false;
            }

            // Must happen before persistence is configured: the policy seals once a session is
            // listening, and a save path outside a registered root is refused.
            if (!BlockiverseSavePathPolicy.TryRegisterAdditionalRoot(worldDirectory, out string failureReason))
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"World directory '{worldDirectory}' is not usable as a save root: {failureReason}");
                Quit(ExitConfigurationError);
                return false;
            }

            string marker = Path.Combine(worldDirectory, CleanShutdownMarkerName);
            if (!File.Exists(marker))
            {
                // Either this is a first run, or the previous one did not stop cleanly. Say so:
                // an operator who does not know a stop was unclean cannot judge what was lost.
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"No clean-shutdown marker in '{worldDirectory}'. Either this world is new, or the last run " +
                    "ended without saving. Up to one autosave interval of progress may be missing.");
            }
            else
            {
                TryDelete(marker);
            }

            return true;
        }

        void ApplyRuntimeSettings()
        {
            // Without a frame cap a headless loop spins as fast as it can and burns a core for
            // nothing. Tick counts are frame-rate independent -- WorldTimeClock accumulates and
            // emits whole ticks -- so this only bounds wasted work.
            Application.targetFrameRate = options.FrameRate;
            QualitySettings.vSyncCount = 0;
            // WorldTimeClock hard-returns while paused, and nothing on a server ever unpauses it.
            BlockiverseRuntimeState.SetRouterState(isGamePaused: false, allowWorldInput: true);
        }

        // Returns false when configuration failed fatally. Application.Quit only takes effect at
        // the end of the frame, so a fatal path MUST also stop the caller -- otherwise the server
        // carries on and binds the port anyway.
        bool ApplySessionConfiguration()
        {
            if (session == null || persistence == null || persistence.WorldContext == null ||
                persistence.gameObject != session.gameObject || survivalSync == null ||
                survivalSync.gameObject != session.gameObject)
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Bootstrap,
                    "The dedicated server scene needs one bound network session, inventory and persistent world.");
                Quit(ExitConfigurationError);
                return false;
            }

            // The secret deliberately does NOT become the approval-payload HMAC key. The
            // approval payload is a single predictable message with no round trip: keying it
            // with the secret is replayable, offline-attackable, and rejects every stock
            // client before any better mechanism can run. The default key stays, approval
            // passes, and the post-connect challenge gate (below) is what the secret feeds.
            var networkConfig = new BlockiverseNetworkConfig(
                address: options.ListenAddress,
                listenAddress: options.ListenAddress,
                port: options.Port,
                maxPlayers: options.MaxPlayers,
                joinCode: null);

            session.Configure(networkConfig);

            if (options.TlsEnabled && !ApplyTransportSecurity())
                return false;

            // The join secret is enforced post-connect by the challenge gate, not by the
            // approval payload: approval has no round trip, so a static signature there would
            // be replayable. The gate withholds world state until the challenge passes and
            // disconnects clients that fail or stall.
            var authGate = session.GetComponent<BlockiverseServerAuthGate>();
            if (authGate == null)
            {
                BlockiverseLog.Error(BlockiverseLogCategory.Bootstrap,
                    "Cannot start the dedicated server without its player admission components.");
                Quit(ExitConfigurationError);
                return false;
            }

            authGate.ConfigurePlayerAccess(adminConsole.AccessControl.IsAllowed, adminConsole.AccessControl.HasAllowlist);
            authGate.ConfigureServer(options.Secret, options.RequireSecret || !string.IsNullOrWhiteSpace(options.Secret));
            if (options.RequiresMetaIdentity && !ConfigureMetaIdentity(authGate))
                return false;

            survivalSync.ConfigureMaxStashedPlayers(options.MaxStashedPlayers);

            // Set before persistence subscribes so the first autosave already uses the operator's
            // cadence rather than the five-minute in-headset default.
            WorldSaveService.AutoSaveIntervalSeconds = options.AutoSaveSeconds;

            string savePath = Path.Combine(worldDirectory, MultiplayerWorldPersistence.DefaultSaveFileName);
            // Set BEFORE Configure: host-start preparation creates the world, and it reads this.
            persistence.NewWorldOptions = new WorldCreationOptions(
                Enum.Parse<StartingBiome>(options.StartingBiome, true),
                Enum.Parse<StartingTime>(options.StartingTime, true),
                options.HungerAndThirstEnabled, options.StoryEnabled);
            persistence.FreshWorldOverride = new MultiplayerWorldPersistence.FreshWorldSpec
            {
                Preset = options.WorldPreset,
                Seed = options.WorldSeed,
                GameMode = string.Equals(options.GameMode, "creative", StringComparison.OrdinalIgnoreCase)
                    ? WorldGameMode.Creative
                    : WorldGameMode.Survival,
            };

            persistence.Configure(session, persistence.WorldContext, targetSavePath: savePath, targetWorldName: options.WorldName);

            return true;
        }

        // Config, certificates, keys and app secrets are small text files. Reject
        // an accidental save archive or device path before passing it to a parser.
        static string ReadSettingsFile(string path)
        {
            using var stream = File.OpenRead(path);
            long length = stream.CanSeek ? stream.Length : -1;
            if (length < 0 || length > 1024 * 1024)
                throw new InvalidDataException("Expected a settings file of at most 1 MiB.");
            var characters = new char[(int)length];
            using var reader = new StreamReader(stream);
            int count = reader.ReadBlock(characters, 0, characters.Length);
            if (reader.Read() != -1)
                throw new InvalidDataException("Settings file grew during startup.");
            return new string(characters, 0, count);
        }

        bool ApplyTransportSecurity()
        {
            try
            {
                string certificate = ReadSettingsFile(options.TlsCertificatePath);
                session.ConfigureTransportSecurity(
                    enabled: true,
                    serverCertificate: certificate,
                    serverPrivateKey: ReadSettingsFile(options.TlsKeyPath),
                    serverCommonName: options.TlsServerName,
                    clientCaCertificate: certificate);
                return true;
            }
            catch (Exception exception)
            {
                // Falling through here would bind the port in plaintext for an operator who
                // explicitly asked for encryption -- the worst possible failure mode.
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"Could not load TLS material ({exception.GetType().Name}). Refusing to start unencrypted.");
                Quit(ExitConfigurationError);
                return false;
            }
        }

        BlockiverseMetaIdentityValidator metaIdentityValidator;

        bool ConfigureMetaIdentity(BlockiverseServerAuthGate authGate)
        {
            string appSecret;
            try
            {
                appSecret = ReadSettingsFile(options.MetaAppSecretPath).Trim();
            }
            catch (Exception exception)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"Could not read the Meta app secret ({exception.GetType().Name}). Check security.meta.app_secret_path.");
                Quit(ExitConfigurationError);
                return false;
            }

            if (string.IsNullOrWhiteSpace(appSecret))
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"The Meta app secret file '{options.MetaAppSecretPath}' is empty.");
                Quit(ExitConfigurationError);
                return false;
            }

            metaIdentityValidator = new BlockiverseMetaIdentityValidator(options.MetaAppId, appSecret);
            authGate.ConfigureIdentityRequirement(
                required: true,
                validator: metaIdentityValidator.Validate,
                banCheck: id => adminConsole != null && adminConsole.AccessControl.IsBanned(id));
            return true;
        }

        bool StartSession()
        {
            if (session == null)
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    "No BlockiverseNetworkSession on the server scene; nothing to start.");
                Quit(ExitConfigurationError);
                return false;
            }

            if (!session.StartServer())
            {
                BlockiverseLog.Error(
                    BlockiverseLogCategory.Bootstrap,
                    $"Dedicated server failed to start: {session.LastDisconnectReason}");
                Quit(1);
                return false;
            }

            BlockiverseSavePathPolicy.SealForSession();
            BlockiverseLog.Info(
                BlockiverseLogCategory.Bootstrap,
                $"Listening on {options.ListenAddress}:{options.Port}/udp for up to {options.MaxPlayers} player(s).");
            return true;
        }

        void Update()
        {
            adminConsole?.DrainPendingCommands();

            // A file whose mtime advances is something a container healthcheck can read without a
            // client, which a UDP game port cannot offer.
            if (IsRunning && Time.unscaledTime - lastHeartbeat >= HeartbeatIntervalSeconds)
            {
                lastHeartbeat = Time.unscaledTime;
                TouchHeartbeat();
            }
        }

        void TouchHeartbeat()
        {
            if (string.IsNullOrEmpty(worldDirectory))
                return;

            try
            {
                File.WriteAllText(Path.Combine(worldDirectory, HeartbeatFileName), DateTime.UtcNow.ToString("O"));
            }
            catch (Exception)
            {
                // A healthcheck that cannot be written is not worth failing the server over.
            }
        }

        // The clean way down: save, disconnect, mark, exit. Callable from the admin console.
        public void RequestStop()
        {
            if (stopping)
                return;

            stopping = true;
            StartCoroutine(StopSequence());
        }

        IEnumerator StopSequence()
        {
            BlockiverseLog.Info(
                BlockiverseLogCategory.Bootstrap,
                options.SaveOnStop
                    ? "Stopping: saving world and disconnecting players."
                    : "Stopping: persistence.save_on_stop is false, so the world will NOT be saved.");
            bool saveFailed = false;

            // An operator who turned this off has accepted losing everything since the last
            // autosave; say so above rather than doing it quietly.
            if (session != null && !options.SaveOnStop)
            {
                session.StopSession();
            }
            else if (session != null)
            {
                // StopSession runs shutdown preparation, which is what writes the world.
                session.StopSession();

                float deadline = Time.realtimeSinceStartup + 30.0f;
                while (!session.LastStopRequestSucceeded && Time.realtimeSinceStartup < deadline)
                {
                    session.StopSession();
                    yield return null;
                }

                if (!session.LastStopRequestSucceeded)
                {
                    BlockiverseLog.Error(
                        BlockiverseLogCategory.Persistence,
                        "Shutdown preparation did not succeed within 30s; stopping anyway. The world may be stale.");
                    saveFailed = true;
                }

                // StopSession FORCES the shutdown through on the second consecutive preparation
                // failure and reports success, so LastStopRequestSucceeded alone cannot tell us the
                // world was written. This flag is the only signal that it was not.
                if (session.LastStopForcedAfterPreparationFailure)
                {
                    BlockiverseLog.Error(
                        BlockiverseLogCategory.Persistence,
                        "Shutdown was forced after repeated save-preparation failures. The world on disk is stale.");
                    saveFailed = true;
                }
            }

            // Only claim an orderly stop when the world was actually written. Writing the marker
            // after a failed save suppresses the next boot's warning, which is the only notice an
            // operator would ever get that they lost progress.
            if (!saveFailed)
                WriteCleanShutdownMarker();
            IsRunning = false;
            adminConsole?.Stop();
            Quit(0);
        }

        void WriteCleanShutdownMarker()
        {
            if (string.IsNullOrEmpty(worldDirectory))
                return;

            try
            {
                File.WriteAllText(
                    Path.Combine(worldDirectory, CleanShutdownMarkerName),
                    DateTime.UtcNow.ToString("O"));
            }
            catch (Exception exception)
            {
                BlockiverseLog.Warning(
                    BlockiverseLogCategory.Persistence,
                    $"Could not write the clean-shutdown marker: {exception.Message}");
            }
        }

        void OnApplicationQuit()
        {
            // Covers the paths that do not go through RequestStop: a container SIGTERM Unity does
            // surface, or an editor stop. Persistence saves on this signal already; the marker
            // records that the stop was orderly -- only if the save actually succeeded.
            adminConsole?.Stop();
            if (IsRunning && persistence != null && persistence.LastApplicationPauseSaveSucceeded)
                WriteCleanShutdownMarker();
        }

        static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception)
            {
                // Best effort; a stale marker only weakens a warning.
            }
        }

        static void Quit(int exitCode)
        {
            if (Application.isBatchMode)
                Application.Quit(exitCode);
        }
    }
}
