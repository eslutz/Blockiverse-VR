# Meta XR Simulator And MCP Validation

This document covers local validation with Unity CLI, Meta VR CLI, Meta XR Simulator and the XR Operator MCP proxy. The runtime proxy connects to a running OpenXR session. Unity CLI controls the Editor.

The smoke script below is historical evidence from the earlier temporary validation world. New simulator checks should use the canonical rulesets in `../rulesets/`, especially `survival_terrain`, `flat_builder`, canonical registry IDs, and the unified save schema.

## Installed Tooling

Validated 2026-12-13 on Windows with the project pinned to [Unity 6000.7.0f1](https://unity.com/releases/editor/whats-new/6000.7.0f1) (`ea2b73bb28cf`). Android and Linux Dedicated Server modules came from the same editor installation. The earlier Mac setup and Windows setup sections below are historical records.

- Unity CLI `1.3.0` replaced `1.0.0-beta.14` in place. The current editor discovery command is `unity pipeline editors`. Use `unity editors running` as well, including in a clean checkout without the local-only Pipeline `1.1.0`. [Unity CLI reference](https://docs.unity.com/en-us/unity-cli/unity-cli-reference)
- Meta XR Simulator `207.1` runs with Core 210's desktop API layer and the standalone XR Operator proxy `207.0.1`. The two distributions include different layer binaries. Use the layer supplied with this project's Core version.
- [Meta VR CLI](https://developers.meta.com/vr/essentials/metavr-overview/) `1.12.0.48.6` supplies both the `metavr` command and the `hzdb` compatibility alias. Check for updates with `metavr update --dry-run`. On Windows, verify both commands resolve to the same version after an interrupted update.
- Meta XR Core, Interaction, Interaction OVR and Platform use `210.0.0`. Avatars stays at `40.0.1`. Core is embedded under `Packages/com.meta.xr.sdk.core` for the compatibility patch below.
- URP `17.7.0`, Input System `6.7.0`, XR Interaction Toolkit `3.7.0`, OpenXR `1.19.0`, Meta OpenXR `2.7.0`, XR Hands `1.10.0`, Composition Layers `2.6.1` and Netcode for GameObjects `3.3.0` are resolved by the project lockfile.

The stable validation package set does not commit local editor automation packages such as `com.besty.unity-skills`, `com.unity.ai.assistant`, or `com.meta.xr.unity-mcp.extension`. Those editor tooling packages previously produced non-gameplay Unity warnings in batchmode validation: the Meta MCP extension referenced Interaction SDK assemblies when Interaction SDK was absent, and Unity AI Assistant bundled a duplicate `System.Runtime.CompilerServices.Unsafe.dll`. Keep Unity MCP/AI Assistant packages isolated to a local tooling profile or temporary branch when editor MCP work requires them, then re-run clean package validation before treating simulator/headset logs as stable signal.

### Windows XR Operator after a Core upgrade or new worktree

The MCP proxy can list tools while the XR server is offline. The server lives in an
active OpenXR session. Launch the simulator, open Boot in the Editor, enter Play
Mode and wait for `[MetaXROperator] Registered` in the Editor log. Then query
`openxr_get_session_info` and `openxr_get_frame_info` through the registered
proxy. A focused session and a composited eye capture establish runtime access.
After Play Mode ends the server goes offline again.
[Meta's simulator setup](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/xr-simulator/)

On Windows the Standalone API Layers setting can outlive the binaries it points
to. OpenXR copies the DLL and JSON under the ignored `Assets/XR/APILayers~` tree.
They can be absent in a linked checkout or left over from a previous Core release.
`XR_ERROR_API_LAYER_NOT_PRESENT` before tool registration is a loader error.
Check the two files in the affected checkout with PowerShell.

```powershell
$source = 'Packages/com.meta.xr.sdk.core/Editor/MetaXROperator/x64'
$installed = 'Assets/XR/APILayers~/WindowsLayers/x64'
foreach ($file in 'XrApiLayer_METAX_operator.dll', 'XrApiLayer_METAX_operator.json') {
    $copy = Join-Path $installed $file
    if (!(Test-Path -LiteralPath $copy) -or
        (Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath (Join-Path $source $file)).Hash) {
        Write-Warning "Missing or out-of-date local XR Operator file $file"
    }
}
```

If needed, stop Play Mode, use Meta's **Deactivate**, then **Activate** for XR
Operator and restart the Editor. Confirm the Standalone x64 registration and
repeat the check. Keep Operator disabled for Android. Leave global loader paths
alone. The test runner can resolve the embedded layer directly in an isolated
checkout with the local Standalone feature enabled. Running tests that way alone
does not verify the files used by a regular GUI launch.

The 2026-12-12 simulator run reproduced the missing layer in an isolated checkout.
After refreshing both local copies from the checksum-verified Core 210 archive,
the Editor started without a manual `XR_API_LAYER_PATH`, reached `FOCUSED` and
returned both eyes. Simulator 207.1 did reject an optional Touch
`trigger/proximity_fb` binding. The observed grip, trigger, stick and menu actions
worked. A headset is still needed for physical input, performance and legibility.

## Historical macOS MCP configuration

The global Codex MCP config is `/Users/ericslutz/.codex/config.toml`. A pre-edit backup from the initial M3 setup is `/Users/ericslutz/.codex/config.toml.bak-m3-wave0`.

```toml
[mcp_servers.meta-horizon-mcp]
command = "hzdb"
args = ["mcp", "server"]
startup_timeout_sec = 120

[mcp_servers.unity-mcp]
command = "/Users/ericslutz/.unity/relay/relay_mac_arm64.app/Contents/MacOS/relay_mac_arm64"
args = ["--mcp"]
startup_timeout_sec = 120
```

Codex loads global MCP server definitions when a Codex process or session starts. Restart or reload Codex after changing this config if the tools are not visible in a current session.

## Historical verification commands

Run these commands from any project checkout:

```sh
test -d /Applications/MetaXRSimulator.app
node --version
which hzdb
hzdb --version
npm list -g --depth=0 @meta-quest/hzdb --prefix /Users/ericslutz/.nvm/versions/node/v22.12.0
test -x /Users/ericslutz/.unity/relay/relay_mac_arm64.app/Contents/MacOS/relay_mac_arm64
/Users/ericslutz/.unity/relay/relay_mac_arm64.app/Contents/MacOS/relay_mac_arm64 --version
/Users/ericslutz/.unity/relay/relay_mac_arm64.app/Contents/MacOS/relay_mac_arm64 --mcp
```

Expected results:

- `hzdb --version` prints `hzdb 1.2.1.2.140`.
- `npm list` prints `@meta-quest/hzdb@1.2.1`.
- The Unity relay prints `Unity AI Relay` version `1.0.11`.
- `--mcp` starts the Unity MCP server and exits cleanly when stdin closes.

Use `hzdb mcp server` to smoke-test Horizon Debug Bridge MCP startup. If run outside an MCP client, it starts the stdio server and then exits when the initialize request never arrives; this is expected for a terminal-only startup check.

## Unity Package Notes

The [Meta XR SDK 210](https://developers.meta.com/vr/release-notes/?search_key=unity) registry archive for Core has SHA-256 `5ec7cf53b44fe797109d1d4aa24d496872facd243886ac45fe19fc534ac35ea6`. The old 205 editor `instanceId` patch is retired. The 205 `Editor/MCPBridge/HttpMcpServer.cs` file no longer ships in this package.

A pristine 210 import with NGO 3 fails on the obsolete `ServerRpc.RequireOwnership` property and the old NGO editor assembly. The embedded package differs from the archive in eleven files.

- In the five optional NGO building-block scripts for colocation, ownership transfer, avatar and name tags, preserve the original ownership behavior with `[Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]`, `RpcParams` and the `Rpc` method suffix. None of those blocks grants access to Blockiverse gameplay. Game commands still pass through the project's authorization and world checks.
- Use the `Unity.Netcode.GameObjects.Editor` namespace and assembly reference in `NetworkManagerNGOSetupRules.cs` and `Meta.XR.MultiplayerBlocks.NGO.Editor.asmdef`.
- In `Editor/AgentBridge/AgentBridgeManager.cs`, skip automatic remote agent startup in batch mode, asset import workers and simulator replays that set `BLOCKIVERSE_ENVIRONMENT_REVIEW`. An interactive editor can opt into Meta’s AI tools. A build or test run on the same account must never inherit that listener or start an ADB tunnel. The OpenXR operator uses a separate API layer.

- Keep [Immersive Debugger AI Assistant](https://developers.meta.com/vr/documentation/unity/immersivedebugger-ai-assistant/) settings local to the editor. The SDK's `DevAgentBuildProcessor.cs` copied a desktop credential and a network address into a [Resources asset](https://docs.unity3d.com/6000.7/Documentation/Manual/LoadingResourcesatRuntime.html) even when disabled. That hook is removed. `Settings.cs` skips automatic credential synchronization during unattended startup, instrumented desktop replays and when the assistant is off. In `RuntimeSettings.cs` all 11 saved fields are editor-only. Players keep disabled defaults and cannot inherit an old server address, token, voice configuration or enabled bit from a previous import. The developer's saved editor settings stay intact.

At each SDK update, try the unmodified package first in an isolated checkout. Drop the embed when it compiles, resolves, keeps unattended runs free of the listener, excludes all local agent settings from players and passes the multiplayer and Android checks. Avoid changes under `Library/PackageCache`.

#### Checking the player boundary

Use a disposable project profile. Keep the assistant and voice input off.
With the editor closed, put **distinct, harmless text markers** in the ignored
`Assets/Resources/DevAgentSettings.asset` fields `serverAddress`,
`witClientAccessToken` and `accessToken`. Use a reserved `.invalid` domain for
the address. Never use an actual credential. Verify the markers still exist in
the test asset after building. Use the following fixture values in that order.

| Field | Test value |
| --- | --- |
| `serverAddress` | `blockiverse-editor-check.invalid` |
| `witClientAccessToken` | `Blockiverse-Wit-Do-Not-Package` |
| `accessToken` | `Blockiverse-Agent-Do-Not-Package` |

Leave `enabled` and `useVoiceSdkForInput` at `0`. Use
[the boundary checker](../../scripts/unity/review/check_player_boundary.py)
only on the corresponding local builds. For example, after the editor closes,
point the checker at the disposable project, the full Unity logs and the
directory or APK produced by each build.

```powershell
$check = 'scripts/unity/review/check_player_boundary.py'
$extract = Join-Path (Split-Path -Parent $env:UNITY_EDITOR) 'Data/Tools/WebExtract.exe'
python $check --project .tmp/Q --log $serverLog --player $serverDirectory --web-extract $extract
python $check --project .tmp/Q --log $androidLog --player $apk --web-extract $extract
```

The offline tests put controlled markers into a simulated APK, its
extracted resources and the contents of a packed Addressables bundle
on both targets. They also test a marker split between reads and reject
evidence with a missing fixture, log entry, resources file or unpacked
bundle. The checker copies each bundle to a private temporary directory
before extraction. The built player stays unchanged.

Check for the absence of the injection message in the build log without
copying log lines that may contain private data. Inspect the local Linux
player files, the decompressed APK entries and the Unity files inside
`assets/bin/Data/data.unity3d` using the matching editor's `WebExtract`.
Include both the packed and expanded Addressables files on each platform.
The markers must be absent in UTF-8 and UTF-16LE, including in
`resources.assets`. The object name can still appear with no saved fields.
Drop the test copy after review. Treat older artifacts as private. If an
affected build was distributed, replace it and rotate any affected
Agent Bridge or voice credentials.

Meta's [Android operator](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/quest/) includes a capture service. The project omits that development AAR from Android builds and checks the finished APK. The generated manifest uses [Android manifest merger overrides](https://developer.android.com/build/manage-manifests) to exclude unused microphone, audio-control and Bluetooth capabilities. Party voice remains external.

Historical (superseded): the project previously pinned Core/Platform/Interaction OVR
at `81.0.1` because, as of June 14, 2026, `203.0.0` had invalid preprocessor placement
in `RuntimeOptimizerPlugin.cs`, `201.0.0` crashed Linux GameCI via the `OVRProjectConfig`
static initializer, and `83.0.0`–`85.0.0` failed GameCI compilation in
`Editor/MetaXRSimulator/Installer.cs`. Quest CI still runs the Android editor image with
`-buildTarget Android` so Meta editor assemblies compile with Quest target symbols.

If Unity MCP is needed for a local editor automation session, install or restore Unity AI Assistant and the Meta XR Unity MCP Extension outside the clean validation baseline. The Unity MCP package stores a relay payload under `Packages/com.unity.ai.assistant/RelayApp~`. On macOS Apple Silicon the payload is a zip named `relay_mac_arm64`. Unity normally unpacks it into `~/.unity/relay/relay_mac_arm64.app` when the relay service starts. If batchmode only creates `~/.unity/relay/relay.json`, unpack it manually, adjusting the package-cache hash to the locally resolved AI Assistant package:

```sh
ditto -x -k Library/PackageCache/com.unity.ai.assistant@<package-cache-hash>/RelayApp~/relay_mac_arm64 /Users/ericslutz/.unity/relay
/bin/chmod +x /Users/ericslutz/.unity/relay/relay_mac_arm64.app/Contents/MacOS/relay_mac_arm64
```

## Unity CLI and Editor connections

Updated 2026-12-12 for Unity CLI 1.3. Run `unity pipeline editors` and
`unity editors running` before batchmode. An interactive editor holds the
project lock even when Pipeline is missing. Work in a separate checkout or
close that editor gracefully before a batch run. Use the
[committed test and build scripts](README.md) for acceptance. For CLI-only
diagnostics, inspect `unity test --help` and `unity build --help`. Always
check for fresh results and the exit status of the actual command.

For live editor commands use `unity command --project-path <checkout>` with
the approved local Pipeline 1.1.0 package. Check the target path and whether
the server is reachable. A dormant editor may appear in cached discovery.
Keep this package local. The old Core 205 HTTP editor bridge and its tool
names are historical. Core 210 no longer contains that directory.

For the runtime XR session use the registered XR Operator stdio proxy.
During this pass the installed Windows proxy was standalone-public v207.0.1
from Meta VR CLI. Windows can redirect the roaming AppData path into the
desktop app's package cache. Check the path visible to the launching process.
When the configured proxy path is missing in the shell, check `metavr tools info xroperator`.
Use [Meta's installation command](https://developers.meta.com/vr/documentation/unity/meta-xr-operator/getting-started/)
`metavr tools install xroperator` in the affected Windows profile and check the configured path again.
Leave the desktop API layer on the version from Core. Tool discovery alone cannot
confirm a live connection. Verify the application name and a focused session.
Run only one operator client against a session. The [environment replay](environment-effects.md)
uses an isolated editor and the desktop simulator identified in its log.

## Meta XR Operator (Runtime Agent Validation)

Added 2026-08-13. Meta XR Operator (experimental, Core SDK `205+`) runs an MCP
server inside the app during Play mode, giving agents runtime access to session
state, frame/composition-layer info, composited eye captures, head/controller
poses, and input injection. Docs: https://developers.meta.com/horizon/documentation/unity/meta-xr-operator/

Historical macOS setup for the 205 SDK. Use the current Windows instructions above.

1. One-time: `Meta > Meta XR Operator > Activate` (persists in EditorPrefs).
2. Per editor session: `Meta > Meta XR Simulator > Activate`.
3. Enter Play mode. On macOS the editor sets `XR_API_LAYER_PATH` /
   `XR_ENABLE_API_LAYERS` automatically at Play entry when activated.
4. Connect through the proxy `~/meta-xr-operator/meta-xr-operator-mcp-proxy`
   (stdio MCP; registered with `claude mcp add meta-xr-operator` in the local
   project config). The editor-side Agent Bridge is registered separately as
   `meta-xr-unity-runtime`.

Hard-learned constraints:

- **Do not open or probe raw connections to `http://localhost:8720/sse` while the
  layer is starting.** Aborted/early SSE connections double-faulted
  `libXrApiLayer_METAX_operator` and crashed the entire editor twice on
  2026-08-13. Wait for `[MetaXROperator] Registered ... tool` lines in the
  project `Logs/Editor.log`, then connect via the proxy only.
- The server exists only during Play mode; it dies with the XR session. If the
  simulator frontend disconnects, restart the simulator app before re-entering
  Play.
- The AI Tools panel's "Run Command" registration buttons fail because Unity's
  process PATH lacks the `claude` CLI; run the `claude mcp add ...` commands from
  a terminal instead.
- Simulator-injected controller input via `openxr_set_controller_input` reaches
  the OpenXR layer but has not been observed to trigger app-level input actions
  (e.g. the pause menu). Use simulator keyboard/mouse or on-device input for
  menu-flow validation.

- **Controllers only track in the simulator if the Touch Plus/Pro interaction profiles are
  enabled for the Standalone target.** The simulator presents Touch Plus/Pro controllers and the
  runtime binds `/interaction_profiles/meta/touch_controller_plus` (or `facebook/touch_controller_pro`);
  with only the legacy Oculus Touch profile enabled, Unity's `<XRController>{Hand}/...` actions stay
  unbound — Operator reports tracked poses while the rig's controllers never move. The bootstrapper
  enables the three Touch profiles for Standalone since 2026-08-19; check with
  `openxr_get_active_interaction_profile` and by reading a controller transform in Play mode.
- **Do not leave `adb forward tcp:8720 tcp:8720` active while targeting the editor.** The forward
  binds `127.0.0.1:8720` on the host and the proxy then reaches the (absent) device server instead of
  the editor's; the proxy reports `Server unavailable / offline`. Remove it with
  `adb forward --remove tcp:8720` before editor sessions, add it for on-device sessions.
- Operator MCP tools are not mounted in every agent session. The proxy is a stdio MCP server that
  takes the backend URL as its first argument (`meta-xr-operator-mcp-proxy http://127.0.0.1:8720`),
  so a small JSON-RPC-over-stdio client works when the registered tools are missing. Bundled tools
  include `openxr_get_controller_pose` with `pose_type: grip|aim` and `base_space`, which is how the
  grip→aim offset for the pointer ray was measured (recorded in the commit history, 2026-08-19).
- On-device Operator sessions need a Development build, `adb shell setprop
  debug.oculus.experimentalEnabled 1`, the forward above, a worn headset (session must reach
  `FOCUSED`), and — for captures — `adb shell setprop debug.meta_xr_operator.request_capture_permission 1`.
  `openxr_set_head_pose` is unavailable on a headset. Details: `.claude/skills/meta-xr-operator-unity-meta-quest`.

Validation evidence 2026-08-13: with Unity 6000.5.8f1 + Meta XR 205.0.0 +
Composition Layers 2.5.0 and the world-space menu baseline, Operator inspection in
the simulator showed the session reaching `FOCUSED`, a single healthy projection
layer at frame end (splash layer released, no rogue quad layers), and composited
captures rendering world, UI, and hands — the July "black screen after splash"
symptom did not reproduce. On-device validation remains outstanding.

## Meta XR Simulator Validation Flow

Use Computer Use for editor-facing validation. Unity MCP may also be used from a local tooling profile when available, but it should not be required for the clean simulator/headset validation signal.

1. Open the Unity project in the target worktree.
2. Activate the simulator from `Meta > Meta XR Simulator > Activate`.
3. Enter Play mode in the `Boot` scene.
4. Drive keyboard/mouse input or forwarded controllers.
5. Capture screenshots for PR evidence.
6. Collect simulator logs from `~/Library/Application Support/MetaXR/MetaXrSimulator/logs` when that directory exists.
7. If session capture is stable locally, capture the session for debugging only. Do not commit `.vrs` or other recording artifacts.

MQDH and physical Touch controller forwarding are only needed when keyboard/mouse input is insufficient for a validation case.

## Historical Temporary-World Smoke Script

Use this script only when validating legacy migration behavior from old temporary saves or fixtures:

1. Start a Survival Lite session from `Boot`.
2. Verify spawn is safe and generated terrain is visible.
3. Collect Timber and Slate.
4. Craft a Workbench from 4 Timber.
5. Craft a Storage Crate from 6 Timber and 2 Slate.
6. Place the Storage Crate and move at least one item stack into and out of it.
7. Craft or acquire a Recovery Wrap from 2 Leafmass and 1 Torchbud.
8. Enter a hazard volume and verify health decreases.
9. Use the Recovery Wrap and verify health increases by 25, capped at max health.
10. Force death, verify respawn at the generated safe spawn, and confirm vitals reset to the intended state.
11. Save and reload. Verify game mode, inventory, hotbar, vitals, and crate contents persist.
12. Re-run the relevant Creative Mode smoke check to confirm M2 placement, breaking, hotbar selection, undo, and save/load did not regress.

For new gameplay, record the worktree branch, linked issue, affected rulesets, Unity test commands, APK build command if run, simulator screenshots/log paths, and residual risk in the PR and linked GitHub issue.

## Sources

- [Unity MCP overview](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.9/manual/unity-mcp-overview.html)
- [Unity MCP setup](https://docs.unity3d.com/Packages/com.unity.ai.assistant@2.9/manual/unity-mcp-get-started.html)
- [Meta AI tooling overview](https://developers.meta.com/horizon/documentation/unity/ts-ai-tooling-overview/)
- [Horizon Debug Bridge MCP](https://developers.meta.com/horizon/documentation/unity/ts-mqdh-mcp/)
- [Meta XR Unity MCP Extension](https://developers.meta.com/horizon/documentation/unity/unity-mcp-extension/)
- [Meta AI solutions](https://developers.meta.com/horizon/documentation/unity/ai-solutions/)
- [Unity CLI reference](https://docs.unity.com/en-us/unity-cli/unity-cli-reference)
- [Meta XR Operator](https://developers.meta.com/horizon/documentation/unity/meta-xr-operator/)
- [Meta XR Simulator overview](https://developers.meta.com/horizon/documentation/unity/xrsim-intro/)
- [Meta XR Simulator setup](https://developers.meta.com/horizon/documentation/unity/xrsim-getting-started/)
- [Meta XR Simulator session capture](https://developers.meta.com/horizon/documentation/unity/xrsim-session-capture/)
- [Meta XR Simulator logs](https://developers.meta.com/horizon/documentation/unity/xrsim-logs/)

## Historical Windows setup (2026-10-22)

The earlier installed-tooling inventory describes the Mac. This checkout is now
`C:\Users\erics\Developer\Blockiverse-VR`. Windows Codex MCP entries are in
`C:\Users\erics\.codex\config.toml` (restart Codex to load them):

| Server | Command / endpoint | Verified state |
| --- | --- | --- |
| `hzosdevmcp` | `C:/Users/erics/.metavr/bin/metavr.exe mcp server` | MCP initialize and discovery: 38 tools |
| `blender` | `C:/Users/erics/AppData/Roaming/uv/tools/mcp-for-blender/Scripts/python.exe -c "from blender_mcp.server import main; main()"` | Post-restart MCP add-on/scene queries and FBX export verified; Unity imported the scratch model |
| `meta-xr-operator` | Proxy under `%APPDATA%/metavr/tools/meta-xr-operator/meta-xr-operator-standalone-public-v207.0.1/windows/`, argument `http://127.0.0.1:8720` | Post-restart live session/frame/controller queries and composited eye capture verified |
Unity editor control uses CLI commands, not a local Unity MCP server. The `unity-mcp` registration was removed at Eric's request on 2026-10-22. Unity CLI `1.0.0-beta.14` is installed at `%LOCALAPPDATA%/Unity/bin/unity.exe`; its update check confirms it is current. `unity pipeline install` added official `com.unity.pipeline@0.9.0-exp.1` to the manifest. The exact Editor `6000.5.8f1` is now installed at
`%LOCALAPPDATA%/Unity/Editors/6000.5.8f1`, with Android Build Support. Pipeline
imported successfully and `Packages/packages-lock.json` now resolves it.
`unity status --project-path C:/Users/erics/Developer/Blockiverse-VR --format json`
reports `ready` on port 7800. A live read-only `unity command eval` returned
`6000.5.8f1 | C:/Users/erics/Developer/Blockiverse-VR/Assets`, and a second eval
confirmed Unity uses the installed SDK, NDK and OpenJDK folders under
`Editor/Data/PlaybackEngines/AndroidPlayer`.

Android tooling was installed from the official exact-version release manifest
(`https://services.api.unity.com/unity/editor/release/v1/releases?version=6000.5.8f1`):
OpenJDK 17.0.18+8, NDK r27c (27.2.12479018), SDK build-tools/platform-tools 36.0.0,
SDK platforms 34/36/37.0, command-line tools 16.0, and CMake 3.22.1.
`java -version`, `adb version`, and `sdkmanager --list_installed` succeeded.
Installer signatures were verified as valid Unity Technologies SF signatures.
CLI portable Editor installation hit Windows error 123; direct official installers
completed after human UAC approval. Install the Android module before extracting
SDK dependencies: its cleanup otherwise conflicts with existing SDK files.
Long archive paths required Windows extended-length paths during extraction.

Initial import also found three missing metadata files in registry URP packages:
`ReadonlyMaterialConverter.MaterialReferenceBuilder.cs.meta`,
`ReadonlyMaterialConverter.MaterialReferenceChanger.cs.meta` (Core), and
`ReadonlyMaterialConverterTests.MaterialReferenceChanger.cs.meta` (Universal).
Unity ignored their existing source files because immutable packages lacked metadata.
Restored only these cache files from the matching paths under
`https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.5/staging/Packages/`.
This is a local cache repair; package-cache regeneration may require repeating it.
No gameplay code was changed. Unity compilation and live CLI commands succeeded;
no APK build or full game test suite was run for this tooling setup.

Installed Meta VR CLI `1.8.0.17.10` (the current name for Horizon Debug Bridge,
with `hzdb.exe` retained as an alias), uv `0.13.5`, and MCP for Blender `2.2.2`.
Blender `5.2.3` was already installed through Microsoft Store. The Blender add-on
was copied to `%APPDATA%/Blender Foundation/Blender/5.2/scripts/addons/blender_mcp.py`.
The Store app could not see the externally copied add-on because its filesystem
view is virtualized. Running the add-on installer Python through
`%LOCALAPPDATA%/Microsoft/WindowsApps/blender-launcher.exe --background --python <script>`
created the add-on in Blender's own `bpy.utils.user_resource('SCRIPTS')/addons`.
Saved enabled preferences with `bpy.ops.preferences.addon_enable(module='blender_mcp')`
and `bpy.ops.wm.save_userpref()`. A GUI launch with the add-on enabled now listens
on `127.0.0.1:9876`. Post-Codex-restart MCP verification passed (see verification results below).
The registered
server uses its working Python interpreter directly because the generated uv
console launcher failed with Windows error 4551. Telemetry is disabled for that
MCP entry via `DISABLE_TELEMETRY=true`.

Meta XR Simulator `207.1` is fully installed at
`C:/Program Files/MetaXRSimulator/v207.1`. The elevated official MSI install
completed with exit 0 after Eric approved UAC. `metavr tools info xrsim --json`
recognizes the installed version, and `metavr xrsim app launch --app-path
"C:/Program Files/MetaXRSimulator/v207.1/MetaXRSimulator.exe" --json` succeeded.
The frontend listens on `::1:33794`. The per-user `xrsim://` handler was updated
to this installed executable; Unity's `XR_RUNTIME_JSON` now points at its
`meta_openxr_simulator.json`. Earlier administrative extraction was incomplete
and its frontend failed to start; do not use that old AppData copy.
Installer logs and scratch setup scripts remain ignored under `.tmp/tooling/`.

Simulator and Operator were validated in this checkout's Boot Play-mode session.
Pipeline import and live CLI command verification are complete.
No Quest device appeared in `metavr adb devices`. Meta CLI also reports a pre-existing
malformed telemetry consent file; it defaults to essential-only telemetry.

Upstream references: [Meta VR CLI](https://developers.meta.com/vr/essentials/metavr-install/),
[MCP for Blender](https://github.com/ahujasid/mcp-for-blender),
[uv installation](https://docs.astral.sh/uv/getting-started/installation/),
[Codex MCP configuration](https://developers.openai.com/codex/mcp).


### Post-restart verification (2026-10-22)

Eric restarted Codex and the freshly loaded MCP tools passed these checks:

- Blender `get_addon_status` reported Blender 5.2.3 LTS and matching protocol 14;
  `get_scene_info` read the live scene. `execute_blender_code` exported a temporary
  11,356-byte FBX under `.tmp/tooling/`. Unity CLI imported it as a model with four
  triangles (12 imported vertices due to split normals), then removed the temporary
  Unity asset. Existing Blender objects/selection were preserved.
- Unity CLI targeted this checkout explicitly, opened Boot, activated the installed
  simulator, and entered Play mode. The frame count advanced from 719 to 1642 and
  Pipeline reported `playerLoopTicking: true`.
- Meta VR CLI reported connected simulator runtime 207.1.0.43.123, Quest 3 with
  active left/right controllers, user present, and approximately 72 Hz.
- Operator MCP identified application `Blockiverse VR`, enabled layer
  `XR_APILAYER_METAX_operator`, and session `XR_SESSION_STATE_FOCUSED`.
  Both controller queries returned valid/tracked poses. Frame inspection returned
  `should_render: true` with one projection layer. A composited left-eye capture
  visibly showed the world, comfort-settings panel and hands.
- Horizon OS MCP responded to its software inventory tool. Its generic scanner
  does not find the custom-installed Unity 6000.5.8f1 SDK/JDK; their actual paths
  were separately verified inside Unity via `AndroidExternalToolsSettings`.

Operator's EditorPrefs activation flag was initially true while its Standalone
API Layers feature was disabled/empty. Reapplying Meta > Meta XR Operator > Deactivate,
then Activate (through Unity CLI) registered and enabled the layer. Keep the resulting
relative layer registration in `Assets/XR/Settings/OpenXR Package Settings.asset`;
no absolute machine paths are stored there. A transient CLI disconnect occurred
immediately after leaving Play mode; the Editor remained alive and recovered.

All three MCP entries have 120-second startup timeouts. The local Pipeline server
preferences generated during verification are ignored. The Editor is left running
Boot in Play mode so Operator tools remain usable. Stop Play mode through Unity CLI
when finished; that intentionally makes the Operator runtime unavailable.
Never probe raw port 8720/SSE. Logs and scratch FBX remain ignored under `.tmp/tooling/`.
No physical-headset test, APK build, or full gameplay test suite was run.

### Meta AI Tools Bridge registration with Codex (2026-10-23)

Meta SDK 205's AI Tools panel generates unsupported Codex flags (`--transport`
and `--header`). Register its separate bridge with supported Codex syntax:

```powershell
codex mcp add meta-xr-unity-runtime --url http://127.0.0.1:48736/mcpbridge/ --bearer-token-env-var META_XR_UNITY_TOKEN
```

This computer's user environment variable `META_XR_UNITY_TOKEN` contains the
existing Editor's shared AgentBridge token. Keep its value outside this repo.
Regenerating the token requires refreshing that variable. Fully quit and reopen
Codex after registration or credential changes so it inherits the variable and
loads the server. The SDK's Enable button still generates the incompatible command.

On this Windows setup, Unity launched from Codex's command runner closed when
Codex restarted. A Windows Shell.Application launch also failed to survive the
next restart on 2026-10-23. Both launches passed CLI/bridge readiness beforehand;
the Editor log did not establish why it exited. Have the user launch the project
directly from Unity Hub/Explorer, outside Codex, before retrying Codex startup.
Native Meta bridge tools remain absent from the chat; do not claim this gate passed.

Subsequently launched the Editor using `Invoke-CimMethod Win32_Process Create`;
confirmed its parent was `WmiPrvSE.exe`, rather than a Codex-launched process.
Unity CLI readiness and authenticated `ToolHelp.ListTools` passed afterward.
This service-parented Editor (PID 54632) survived the next Codex restart.

Codex's startup log then established a separate handshake failure: it rejected
the bridge's JSON-RPC reply to `notifications/initialized` (null response ID).
The Python MCP client tolerated that response, so its successful check alone
did not establish Codex compatibility. Patched embedded SDK `HttpMcpServer.cs`
to accept ID-less `notifications/` messages with empty HTTP 202 responses.
The focused HTTP assertion failed before the patch (HTTP 200, 39-byte body)
and passed afterward (HTTP 202, empty body). Unity recompile reported zero errors
and warnings; authenticated tool discovery and `ToolHelp.ListTools` still passed.
Enabled the SDK via `Settings.EnableAndInitialize()` so activation persists
through domain reloads. Native Codex tools still need rediscovery/restart after
this fix; do not declare that final integration check complete until called.

Verified against this checkout's Unity 6000.5.8f1 Editor: Unity CLI status ready,
CLI C# evaluation successful, authenticated MCP initialization successful,
16 tools discovered, and `ToolHelp.ListTools` returned without an MCP error.
Final post-restart verification also passed through Codex's native
`mcp__meta_xr_unity_runtime` namespace: `ToolHelp.ListTools` returned success with
all 16 tool groups. Unity CLI simultaneously reported the same service-launched
Editor PID 54632 ready for this checkout. No further restart is needed. This
supersedes the pending checks above. Continue using Unity CLI for general Editor
operations; this registration is for Meta's requested AI tools. Preserve the
notification fix until the embedded SDK's upstream implementation supports it.

### Blender, Simulator and Operator recheck (2026-10-23)

All three passed live project integration checks through their actual MCP tools
and Unity CLI. Blender 5.2.3 LTS reported protocol 14 matching its server,
exported a temporary 11,340-byte FBX with four triangles, and Unity imported it
as a mesh with 12 vertices and four triangles. The scratch Unity folder was
deleted afterward; Blender's original Cube/Camera/Light and selection remained.

This checkout's Boot scene ran with the installed Simulator 207.1 manifest as
the Editor process runtime. Unity's XR display subsystem reported running, and
frame count advanced from 608 to 1921. Simulator reported Quest 3 at 72 Hz with
headset and both controllers active; observed current performance was about
69 fps, not a performance acceptance gate.

Operator's native MCP tools reported application `Blockiverse VR`, enabled
`XR_APILAYER_METAX_operator`, session 65584 FOCUSED, valid tracked headset and both
controller poses, and `should_render: true` with one projection layer. Its
composited left-eye screenshot showed the world, hands and comfort settings.
Some optional Meta extension lookups/bindings logged unsupported errors; these
checks establish the core render/tracking path, not support for every SDK feature.
No physical Quest test or gameplay suite was run. Blender, Simulator and Unity
are left open, with Unity in Boot Play mode so Operator remains usable.
