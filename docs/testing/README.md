# Testing

See the [Alpha 56 remediation register](alpha56-remediation.md) for the December 30 changes, evidence and remaining walkthrough.

See [Streamed worlds on Quest](streamed-worlds-alpha.md) for the Alpha 48–52
save matrix, the current seed 6401 route, multiplayer and resident controls.

See [Living settlements](living-settlements.md) for the fresh-world route,
animated models, recordings, relationship and gathering checks, encounters,
underwater gardens, private journals and paired desktop XR review. The
[offline review site](living-settlements.md#offline-review-site) runs locally.

See [Grove art and gameplay review](grove-art-review.md) for texture pack
archives, paired tool views, stereo recording and checks for snow, lights
and liquids.

Use the [player capability table](../architecture/player-capabilities.md)
for session permissions, control recovery and release verification.

## C# diagnostics and review receipts

Use `scripts/unity/run-local-validation.sh` with a licensed editor. It checks
project-owned C# source and retains fresh EditMode, PlayMode and Android logs
in the Unity results directory. On success, `validation.json` records their
hashes, test counts, APK digest and separate counts for project and external
compiler diagnostics. The local gate uses graphics for both complete suites.
Archive logs locally only. They can contain machine identifiers.

The Alpha 55 baseline included Unity UAC0009 in debug menu settings and
preferences. The [Unity 6.7 upgrade guide](https://docs.unity.com/en-us/engine/6000.7/manual/upgrade-guides/upgrade-guide-unity66)
separates managed code variants from Development Build. The overlay now uses
[Debug.isDebugBuild](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/debug/isdebugbuild)
for menu availability and persistence, including when a development install
is replaced in place by a release player.

The gate allows zero emitted C# warnings or errors in owned sources. It
checks spaces for indentation and rejects deprecated development-build
directives even on an incremental compile. Unity supplies the compiler and
analyzers. Only warnings emitted during these runs appear in the receipt.
For a full diagnostics baseline, run on a freshly imported checkout. The
[EditorConfig](../../.editorconfig) scopes formatting and IDE suggestions
to project C# files. Review disposal, repeated enumeration, captured locals,
nullable references and Unity object lifetime before accepting automated
edits. Serialized fields and Unity callbacks can have external callers.
Keep those entry points, and edit generators or package inputs when
generated files or vendor code need correction. No suppression applies to
the project as a whole.

Unity's compilation pipeline checks the actual Editor assembly set and the
Android player assembly set without tests. Select Android for the build
check. Player scripts must receive `UNITY_ANDROID` and exclude `UNITY_EDITOR`.
The build also rejects Editor and test assemblies in the player. Hosted
checks validate prefab references for Quest and Linux server configurations.
Run both checks when changing assembly references or scripting symbols.

## Quest 72 Hz performance standards

Use the following targets for Blockiverse Alpha on Quest. They are project
criteria. Store eligibility, graphics quality and worn comfort need their
own checks. Compare equivalent routes, settings and builds. A previous
personal best is context, not an acceptance threshold.

| Signal | Good | Monitor | Investigate |
| --- | --- | --- | --- |
| Mean application FPS per scene | ≥71.5 | 70 to below 71.5 | below 70 |
| Precision-adjusted late intervals per scene | ≤1% | above 1% through 2% | above 2% |
| Repeated refreshes across the run | ≤0.5% | above 0.5% through 1% | above 1% |
| Repeated refreshes per scene | ≤1% | above 1% through 2% | above 2% |
| Longest reported consecutive repeats | 0–3 | 4–6 | 7 or more |
| Missing terrain frames | 0 | — | any |
| Thermal throttling | none | isolated | sustained |
| Player-reported stutter | none | isolated | reproducible |

Use unrounded values. Divide repeat counts by 72 times the number of
eligible one-second runtime samples. Sum numerators and denominators
before calculating the route rate. Count actual reported bursts separately.
Do not add app lateness to compositor repeats. Use the adjusted counter
that allows 0.001 ms for clock rounding. Keep strict counts for diagnosis.
A positive end-of-scene thermal status is a warning signal. Two consecutive
positive scene readings trigger investigation as a proxy for sustained
pressure. Confirm throttling separately during longer battery testing.

The worst rating wins. Good and monitor pass the automated check.
Monitor calls for watching the affected moments in ordinary play.
Investigate blocks automatic acceptance. An incomplete measurement
needs valid evidence. Unassessed player comfort stays open. Reproducible
hitches or discomfort override a numerical pass. Stop if uncomfortable.
Assess dynamic resolution by visible blur, distraction, time reduced and
depth of reduction. A brief minimum by itself does not fail the check.

Run the [Quest diagnostics](../../scripts/diagnostics/README.md) at
meaningful milestones. Use the integrated 12-scene route for comparison.
An unattended test cannot establish physical acceptance.

## Survival mining on Quest

- Start with fresh preferences. Confirm Swing, strike a Branchwood Log with alternating
  hands, then try a tool and a plant. Confirm each intentional impact gives one pulse
  on the correct hand. Check light, regular and strong hits against the §6.1 work curve.
- Check seated reach and single-controller mode on both sides. Resting contact, a
  distant pointer, glide, teleport, UI use and tracking recovery must award no work.
- With Swing enabled and disabled, press either Grip once for one block, again
  to cancel and hold to tunnel. Check brief aim loss, changing hands, pickup,
  Trigger use and placement. Check Creative breaking and mixed undo. Restart
  to confirm the Swing preference.
- Repeat as a guest after reconnect. Verify matching progress, one drop and one
  durability charge on completion. Check host rejection and interrupted strikes.

Use the checks that cover the affected systems. The [December desktop review](quest-modernization.md) includes an [environment and sound checklist](environment-effects.md), the [journal sound and swing regressions](quest-modernization.md#journal-sounds-and-mining) and [a native avatar graphics control](quest-modernization.md#native-avatar-graphics-control).

- Repository checks for markdown, shell syntax, release workflow conventions, and tracked-file policy
- GitHub-hosted Quest CI for repository and Unity project checks
- Targeted local Unity validation for changed fixtures and subsystems
- Full local Unity validation before review or merge for Unity-impacting changes
- Development APK and Quest-device validation when Android, headset, release, or Quest performance behavior changes
- Meta XR Simulator and XR Operator for in-game replays and eye captures
- Unity CLI for diagnostics, scene inspection and local test runs
- Release channel workflow checks that upload alpha builds and promote selected tested Meta build IDs through beta, RC, and store channels
- EditMode tests for pure C# logic
- PlayMode tests for Unity-connected systems
- Multiplayer Play Mode tests for local multi-client behavior, then [two Boot instances](quest-modernization.md#two-boot-instances) and the [dedicated Linux client](quest-modernization.md#linux-client-and-server-compatibility) for end-to-end changes
- Manual Quest 3 and Quest 3S smoke tests
- OVR Metrics performance captures
- Store-readiness validation before submission

Performance reports belong in `docs/testing/performance/`.

Meta XR Simulator setup, MCP configuration, and historical smoke-script notes are documented in [Meta XR Simulator And MCP Validation](meta-xr-simulator-and-mcp.md). New smoke scripts should use the canonical world presets and rulesets in `../rulesets/`.

### Choosing the editor and simulator

Run `unity pipeline editors` and `unity editors running` first. Match the
checkout path. An editor can hold the project lock without a live Pipeline
connection. Use [Unity CLI](https://docs.unity.com/en-us/unity-cli/unity-cli-reference)
for editor diagnostics. For a live editor with the local Pipeline package,
scope `unity command` to the intended project with `--project-path`.
Keep editor automation local. This project uses the committed scripts
for the full test suite and builds.

Use the [XR Operator runbook](meta-xr-simulator-and-mcp.md#windows-xr-operator-after-a-core-upgrade-or-new-worktree)
for controller input and eye captures in the desktop runtime. The registered
Operator proxy connects during Play Mode. Keep the retired editor bridges
disabled. Unity Agent Skills are written guidance and have no local server.

A domain reload can log `Call to StopSubsystems without an initialized manager`
from `XRManagerSettings.OnDisable()` if the editor had no active loader. Keep
Android OpenXR automatic loading and running enabled. Investigate a repeat
in player logs or an actual failure to initialize the loader.

Use the [multiplayer ruleset](../rulesets/voxel_multiplayer_networking_ruleset.md) for host and guest validation. Record game and protocol versions, join and resync results, simulated latency and packet loss, active edit bandwidth and device type. Editor results do not establish headset acceptance.

### Startup and rendering regression checks

On a fresh launch verify that the title UI is visible in both eyes, the camera renders the world, no loading fade remains and input works on the first interactive frame. Check the log for startup errors. For streamed worlds, measure first render, mesh and collider work, light updates and allocations. For multiplayer, include avatar stream sizing, stale pose recovery and session end behavior. Verify comfort settings and locomotion on hardware before signoff.

### Multiplayer Play Mode (two virtual players in one editor)

`com.unity.multiplayer.playmode` is a committed dependency (`Packages/manifest.json`). It runs
additional virtual players against the same project, which is the fastest way to reproduce
anything that only goes wrong with a real second peer — late join into a played world, join
refusals, avatar pose, disconnect handling.

1. Open the project and `Window > Multiplayer > Multiplayer Play Mode`.
2. Activate one virtual player. Leave the main editor as the host.
3. Enter Play Mode, host from the LAN panel in the main editor, and join from the virtual player
   (LAN discovery lists the host, or enter `127.0.0.1`).

Use it for iteration, not as an acceptance gate: `scripts/unity/run-tests.sh` and the on-device
Quest pass remain the gates. Two virtual players on one machine share a clock and a network
stack, so they cannot tell you anything about real Wi-Fi behaviour.

### LAN discovery on a real network

The host broadcasts a signed UDP beacon on port 7778 once per second while hosting; clients
listen only while the LAN panel is open. Some access points drop broadcast traffic between
clients ("client isolation" / "AP isolation"), and on those networks the session list stays
empty by design — manual address entry is the documented fallback, and the panel says so. When
validating discovery on device, confirm both the discovered-list path and the typed-address path.

Runtime diagnostics use local Unity and player logs only. For a separately
authorized device session, use the installed [Meta VR CLI](https://developers.meta.com/vr/essentials/metavr-overview/).
`hzdb` is its compatibility alias. Check the path with `Get-Command hzdb` on
Windows or `command -v hzdb` on macOS. The standalone installation has no
Node prerequisite. Document any direct ADB fallback. These commands show
recent Unity messages on a connected headset.

```sh
hzdb log --tag Unity --level I --lines 200
hzdb log --tag Unity --level W --lines 200
```

Verbose gameplay tracing is available only in the Unity Editor and development builds. Enable it by setting `PlayerPrefs["Blockiverse.Diagnostics.VerboseTraceEnabled"]` to `1` or by creating the marker file `Diagnostics/enable-verbose-trace` under `Application.persistentDataPath`. When enabled, the game writes rolling JSONL files named `blockiverse-trace-<session>-NNN.jsonl` under `Application.persistentDataPath/Diagnostics` with timed player snapshots and sanitized interaction, audio/VFX, haptic, environment, and world-event records. Unity/player logs only receive trace start/stop/file summary lines.

Attach relevant excerpts to issues or pull requests when they are needed as validation evidence. Do not commit local device logs, screenshots, recordings, traces, APKs, or other generated validation artifacts unless a tracked artifact is explicitly required.

## GitHub Workflows

`quest-ci.yml` runs on pull requests and manual dispatch. **Repository checks** covers scripts, release conventions and server configuration. **Unity validation** checks package inputs, Netcode parity, art, audio, render resources, player data and resident recordings. Neither job launches Unity, builds an APK or receives Meta credentials. Run EditMode and PlayMode locally. For Android changes, use the local development build to catch import, compilation and packaging errors before merge.

`quest-alpha.yml` runs on pushes to `main` and manual dispatch of a trusted branch, tag, or commit. It pulls Git LFS assets, caches only public `Library/PackageCache` dependencies, activates Unity Personal with GameCI, computes Android version metadata, release signs the APK, uploads the artifact bundle to GitHub Actions, and publishes the APK directly to Meta `alpha`.

`quest-promote.yml` runs by manual dispatch only. It requires the tested Meta build ID, promotes that selected build through `alpha -> beta`, `beta -> rc`, or `rc -> store`, and uploads a promotion record artifact. It does not rebuild APKs.

Automated GitHub Actions validation is optimized for deterministic signals on GitHub-hosted runners:

- `quest-ci.yml` checks repository conventions and Unity project inputs for pull requests.
- `quest-alpha.yml` builds and uploads a release-signed APK to Meta `alpha` after merge or manual trusted dispatch.
- `quest-promote.yml` promotes an existing tested Meta build ID without rebuilding.

Local validation is optimized for behavior:

- `scripts/unity/run-tests.sh` runs the full local EditMode and PlayMode test gate.
- `scripts/unity/run-local-validation.sh` runs the licensed validation gate and records a [review receipt](#c-diagnostics-and-review-receipts).
- `scripts/unity/build-development-apk.sh` produces a development APK for smoke installation.
- Release-signed APKs are produced by `.github/workflows/quest-alpha.yml` only, using GitHub Actions secrets and the `meta-alpha` environment.

### Fresh test reports

The local runner moves the requested XML files to `.xml.previous` before
launch. When running both suites it does this for both reports up front.
An early EditMode failure cannot leave a prior PlayMode result looking current.

Unity 6.7 also loads the Performance Testing package. Its default callback
writes a second XML to the shared player profile. Two editors ending together
can collide there even when each has its own NUnit destination. The runner
uses `-perfTestResults` with a sibling `<name>-performance.json` for each XML.
That file is optional when there are no performance samples. The runner
moves stale performance and temporary files aside along with their XML.
Use distinct result names or folders for concurrent processes. Set `GIT_BASH`
to the Git for Windows Bash executable for the shell regression on Windows.

The runner propagates editor failures, checks XML with Python 3 and requires
the requested platform, a passing run and actual cases matching the summary.
It checks the full assembly set on each unfiltered platform. Filtered runs can
contain a subset. Use `python3 scripts/unity/test_unity_results.py` to exercise
the report checks without launching an editor.

Save the editor log so a compile or license problem is easy to diagnose. Run
the two editor discovery commands first and use a checkout without an active
editor.

```sh
unity pipeline editors
unity editors running
scripts/unity/run-tests.sh > gate.txt 2>&1
```

If the gate fails, inspect `gate.txt` and the current XML. Missing results mean
that platform did not complete. A prior report is historical evidence only.

Texture-pack compositing splits deliberately for testability: the pixel arithmetic
(`BlockiverseTexturePackAtlasBuilder`) is pure `Color32[]` and is covered by EditMode tests under
`-nographics`, while the GPU readback and PNG decode sit behind `IBlockiverseAtlasPixelSource` so
tests substitute a fake. The two failure modes that remain device-only — the sRGB round trip and
mip coverage — both present as *looking slightly wrong at distance* rather than as a test failure,
so a headset pass is still required when either is touched.


## Required GitHub Configuration

Repository secrets:

- `UNITY_LICENSE` - the Unity Personal `.ulf` license file contents.
- `UNITY_EMAIL` - the Unity account email used for Unity Personal activation.
- `UNITY_PASSWORD` - the Unity account password used for Unity Personal activation.
- `ANDROID_KEYSTORE_BASE64` - base64-encoded Android release keystore.
- `ANDROID_KEYSTORE_PASSWORD` - Android keystore password.
- `ANDROID_KEY_ALIAS` - Android key alias.
- `ANDROID_KEY_PASSWORD` - Android key password.
- `META_APP_ID` - Meta Horizon app ID for Blockiverse VR.
- `META_APP_SECRET` - Meta app secret used by OVR Platform Utility for upload and promotion.

Repository variables:

- `META_AGE_GROUP` must match the app’s [self-certified audience](https://developers.meta.com/vr/resources/age-groups/). This repository uses `MIXED_AGES`. Alpha and promotion reject missing or unrecognized values before signing or installing the upload utility.
- `OVR_PLATFORM_UTIL_LINUX_URL` - Linux OVR Platform Utility download URL.
- `OVR_PLATFORM_UTIL_LINUX_SHA256` - checksum for the downloaded utility.

Unity Personal activation follows the GameCI model: activate Unity Personal once locally, copy the generated `.ulf` file into `UNITY_LICENSE`, and provide `UNITY_EMAIL` and `UNITY_PASSWORD`. Do not commit, log, or upload the Unity license file.

## Quest interaction checks

Use [the Quest validation matrix](quest-modernization.md) and [the environment and gait replay](environment-effects.md) alongside the automated gates. The desktop simulator exercises tracked input and actual world-space menus. It cannot establish headset comfort, account access, speaker output or sustained GPU cost.

EditMode and PlayMode fixtures use a temporary data root and preference namespace through `BlockiversePlayerStorage`. Keep test worlds, reconnect keys and saved endpoints inside that scope. Scene tests dispose idle network roots before loading Boot because NGO preserves the old root across scene loads. Never delete a developer's runtime action bindings to reset a test.

## Validation Tiers

### Docs/Repo

Use this tier for documentation-only, governance-only, PR-template, issue-template, and markdown-only policy changes that do not alter Unity project behavior:

```sh
git diff --check
bash -n scripts/unity/*.sh
```

### Audio Assets

Run this whenever anything under `Assets/Blockiverse/Audio` or `scripts/audio/` changes. It
validates the committed WAVs — format, channel layout, level, loop continuity, and that every
cue traces to a source and a license — rather than the generator's output:

```sh
python3 scripts/audio/validate-audio-assets.py      # gates what actually ships
python3 scripts/audio/validate-generated-audio.py   # generator still reproducible
python3 -m unittest discover -s scripts/unity/review -p 'test_environment_*.py'
```

The [mixer tests](environment-effects.md#reading-the-evidence) compare all
44 footstep attacks, detect a missing thunder clap and reject invalid audio. They run
in CI alongside the committed audio check. Actual game recordings are checked
locally. Rebuilding the cues needs the source packs staged outside the repository. See
[`docs/audio/audio-asset-manifest.md`](../audio/audio-asset-manifest.md) for the full
pipeline and `scripts/audio/build-audio-assets.py --check` to confirm sources resolve
before anything is written.

### Targeted Unity

Use targeted Unity validation while iterating on Unity-impacting changes. Prefer the smallest fixture, test fullname, or subsystem filter that covers the changed behavior:

```sh
scripts/unity/run-tests.sh \
  --platform EditMode \
  --filter Blockiverse.Tests.EditMode.BlockiverseInputActionAssetTests \
  --results-name validation-editmode-smoke

scripts/unity/run-tests.sh \
  --platform PlayMode \
  --filter Blockiverse.Tests.PlayMode.BootScenePlayModeTests.BootSceneLoadsWithXrRigAndCamera \
  --results-name validation-playmode-smoke
```

`scripts/unity/run-tests.sh` supports `--platform EditMode|PlayMode|all`, `--filter <test-filter>`, `--results-name <slug>`, and `--results-dir <path>`. Named single-platform runs write `TestResults/Unity/<slug>.xml`; named `--platform all` runs write `TestResults/Unity/<slug>-EditMode.xml` and `TestResults/Unity/<slug>-PlayMode.xml`.

EditMode runs use `-nographics`. PlayMode runs use the Unity graphics device by default because URP and composition-layer tests can fail under NullGfx even when runtime behavior is valid. Set `UNITY_PLAYMODE_NOGRAPHICS=1` only for focused diagnostics that are known to be graphics-independent.

#### Generated Input Wiring

The bootstrapper owns the Unity Input System action catalog and generated XR wiring. `Assets/Blockiverse/Settings/BlockiverseInputActions.inputactions` uses deterministic map, action, and binding IDs, and every action has a tracked `InputActionReference` asset under `Assets/Blockiverse/Settings/InputActionReferences/`.

When adding or changing input actions, update the bootstrapper catalog, run `Blockiverse.Editor.BlockiverseProjectBootstrapper.Run`, and keep the regenerated input-action asset plus generated reference assets. Generated scenes and prefabs should reference those assets; they should not store scene-local `InputActionReference` objects or serialized inline `InputAction` instances for project-owned XRI actions.

Use the focused input guards while iterating:

```sh
scripts/unity/run-tests.sh \
  --platform EditMode \
  --filter Blockiverse.Tests.EditMode.BlockiverseInputActionAssetTests \
  --results-name input-action-determinism

scripts/unity/run-tests.sh \
  --platform EditMode \
  --filter Blockiverse.Tests.EditMode.BlockiverseRigPrefabTests \
  --results-name input-reference-wiring
```

### Iterating: Filtered Runs, Not Full Gates

**The full gate (`scripts/unity/run-tests.sh` with no arguments) is expensive — 15-30 minutes,
scaling with machine load from concurrent sessions/worktrees — and using it as the iteration loop
is what makes development grind to a halt.** Measured 2026-08-25: a session doing normal
write-code / write-test / verify-the-test-can-fail / revert work ran the full gate roughly a dozen
times in one session, several of them purely to re-confirm green after an unrelated one-line fix.

**Use a filtered run for every iteration inside a change.** Reserve the full gate for the *last*
check before commit/PR, and for anything touching save schema, networking, or authority (see Test
Selection Rules below — those still want the full gate before review because cross-subsystem
regressions do not show up in a filter).

```sh
# Iterating on a class (or several, semicolon-separated): seconds, not minutes.
scripts/unity/run-tests.sh --platform EditMode   --filter "Blockiverse.Tests.EditMode.BlockiverseCloudDeckEditModeTests;Blockiverse.Tests.EditMode.VoxelSkyLightCanopyEditModeTests"   --results-name focus

# Only run PlayMode when the change actually touches Unity-connected systems. Most mutation/revert
# cycles on pure C# logic never need it — running it anyway roughly doubles the wait for nothing.
```

**Known gap: some EditMode tests are order- and scene-dependent and give false failures when
filtered.** Anything that resolves `Camera.main` (`BlockiverseRigPlacement.*`, at least) returns
whatever camera the *session* happens to have loaded, not the one the test just built, so the same
test passes in the full suite and fails when filtered — including tests nobody touched. Treat a
filtered failure in one of these as inconclusive, not as a regression, until confirmed against the
full suite. Fixing the underlying order-dependence (inject the camera rather than resolving
`Camera.main`) removes the exception; until then, don't chase a filtered-only failure as if it were
real.

**Never delete `Library/ScriptAssemblies` to "fix" a mismatch between what the code says and what a
test observed.** It is almost never staleness — Unity recompiles automatically on a batchmode
launch — and reaching for it is how a real bug gets waved through as an environment problem.
Confirm with `grep 'error CS' <log>` and a fresh results XML mtime before suspecting the build at
all; only after that, and only as a last resort, consider a clean reimport.

### Mutation-Verify Loop (proving an assertion can fail)

Per "Writing Tests That Can Actually Fail" below, a new assertion is not evidence until you have
watched it go red. Doing this ONE MUTATION AT A TIME against the full gate is the single biggest
avoidable source of gate runs. Batch it instead:

1. Write every planned mutation as a scripted, reversible text swap (a small Python script using
   exact-count anchored replacements, not sed) BEFORE writing any of them by hand. For each
   mutation, name the exact test(s) it must turn red. Keep the mutation script itself outside
   `Assets/` (the scratchpad, not the repo) — it is scaffolding, not shipped code.
2. Apply every mutation for the current unit of work in one pass.
3. Run ONE filtered EditMode pass over just the affected test classes (not the full gate — a
   mutation that only breaks EditMode-visible behavior does not need PlayMode to prove it).
4. Diff observed failures against the prediction. Anything predicted-but-green is a test that
   cannot fail; anything red-but-not-predicted is either a wrong prediction or a real bug the
   mutation exposed by accident — resolve before proceeding, don't wave it through.
5. Revert all mutations in one pass (the same script, `revert` instead of `apply`) and confirm
   `git diff` is byte-identical to before step 1 — the anchored-replacement approach makes this
   exact rather than "close enough."
6. Only THEN run the full gate once, as the final confirmation — not once per mutation.

This turns "N mutations -> N full gates" into "N mutations -> 1 filtered run + 1 full gate,"
independent of N.

### Unity Full Gate

Run the full local Unity gate before moving any Unity-impacting pull request to review or merge, before creating a known-good `kg/...` checkpoint for Unity work, and before release-candidate validation:

```sh
scripts/unity/run-tests.sh
```

With no arguments, the script remains the canonical full gate. It runs EditMode then PlayMode and writes `TestResults/Unity/EditMode.xml` and `TestResults/Unity/PlayMode.xml`.

#### Test Suite Discovery Check

A green run is not proof the whole suite ran. **An asmdef whose reference fails to resolve drops out
of test discovery entirely rather than failing to compile loudly** — the assembly is simply absent,
every test that did run passed, and the gate reports success against a silently smaller suite.
Totals do not reliably catch it either, because a change that adds cases can net out an assembly
that vanished.

Run this after the gate whenever a change touches assembly definitions, moves files between
assemblies, or adds a new one:

```sh
scripts/unity/check-test-suites.py
```

Each full run checks the ten expected assemblies, eight EditMode and two
PlayMode, including the Addressables test assembly. The checker compares the
actual case count with the advertised count in each assembly, so a filtered
report cannot silently become a full baseline. It does not write a new
baseline after a failed check.

To also catch a single test class failing to compile while its assembly survives, compare
per-assembly counts against a recorded baseline. Counts are branch-specific, so the baseline is
local rather than committed:

```sh
scripts/unity/check-test-suites.py --record --against /tmp/suite-baseline.json   # before
scripts/unity/check-test-suites.py --against /tmp/suite-baseline.json            # after; fails if any shrank
```

Add `--exact` when the change should add no tests at all, so an unexpected growth also fails.

Run the combined local validation wrapper before moving a Unity-impacting pull request to review or merge when an APK build is also needed:

```sh
scripts/unity/run-local-validation.sh /tmp/blockiverse-vr-development.apk
```

### APK/Quest Gate

From a fresh checkout with Git LFS assets present and the project's Unity editor and Android modules installed, run `scripts/unity/build-development-apk.sh` (use Git Bash on Windows). The default APK and adjacent build log are in `Builds/Android/`. You can pass a different output path or set `UNITY_EDITOR` for a custom installation.

The command prepares the Meta SDK preset directory before launching Unity. The Android build removes the SDK's two generated Quest sample copies from build staging while retaining imported source archives. It stops if the SDK's destination was occupied before staging began. Success requires a valid Android SDK signature, the ARM64 Unity player, the Addressables catalog and exactly one nonempty bundle for each canonical equipped-tool ID. An unexpected preset archive anywhere in the APK fails verification. The same check rejects an Android XR Operator layer or a permission outside the network allowlist. Run `aapt dump permissions` on the finished APK and expect `android.permission.INTERNET` plus optional `android.permission.ACCESS_NETWORK_STATE`. Verify ZIP alignment with `zipalign -c 4` and the signature with `apksigner verify --verbose` from Android SDK Build Tools. The editor simulator uses the desktop operator independently.

Building and inspecting the APK requires no attached device. Run this in the
isolated checkout after the test suites.

```sh
scripts/unity/build-development-apk.sh /tmp/blockiverse-vr-development.apk
```

`scripts/unity/build-development-apk.sh` does **not** stamp a version (ADR 0005).
A development APK keeps whatever `ProjectSettings.asset` already carries, so
every local build reports the same version and the file stops churning. Set
`UNITY_ANDROID_VERSION_NAME` and `UNITY_ANDROID_VERSION_CODE` when a test
genuinely requires specific package metadata; the script forwards them only
when they are set.

One-time transition: a headset still carrying a build from before this policy has a
timestamped `versionCode` far higher than the committed one, so Android refuses the
install as `INSTALL_FAILED_VERSION_DOWNGRADE`. Pass `--downgrade` once:

```sh
hzdb app install -r -g --downgrade Builds/Android/BlockiverseVR-development.apk
```

After that every local build shares the committed code and a plain `-r` replace works,
because Android rejects only a LOWER code, never an equal one.

Build the host and guest from the same commit. The approval protocol stays at 1
until the first official release, so two local builds that share an
`Application.version` can connect with different wire formats. See the [multiplayer rules](../rulesets/voxel_multiplayer_networking_ruleset.md).

The scripted entry point is
`Blockiverse.Editor.BlockiverseBuildSmoke.BuildDevelopmentAndroid()`.
Use the same method for an interactive build. Run a separate copy of the
project for batch checks when another editor is open.

#### Optional physical validation

Reserve this stage for a device pass. Check the installed CLI and the
specific destination before performing device operations. Record installation
and launch as separate results. A Quest system controller dialog can prevent
a successful launch even if installation succeeded. Record any performance
measurements under `docs/testing/performance/` and keep media local.

For Quest pointer changes use the ordinary game from Title through New World.
Run [the paired walkthrough](paired-quest-walkthrough.md) with each controller.

- Verify direct world-space menus with no shared composition Quad. Only the
  startup splash uses a composition layer.
- Each tracked hand has one guide and at most one dot. A miss has no dot.
- Keep the same hit through a menu, a wrist control, a visit card in front of
  a resident, a dialog, a recycled row and a world target. Pass through
  passive labels and the read-only wrist band. Keep the world behind a
  routed panel out of reach. Verify one action for one press.
- Run `UiToolkitBootstrapEditModeTests` and `XrUiToolkitConfigurationEditModeTests`
  against the generated Boot scene. Exercise real controller events and
  rendered hits in `NpcVisitCardRayClickPlayModeTests`. A test that directly
  invokes a menu action cannot establish ray picking or cursor visibility.

For opt-in desktop images, set `BLOCKIVERSE_JOURNAL_PREVIEWS=1` for the
graphics-enabled PlayMode run. The tracked-input fixture saves 95-degree
centre-eye frames in `TestResults/Unity/Pointers` and logs the projected
pixel and depth with `[PointerPreview]`. The Journal fixture uses the
same camera helper for the player view and orthographic page close-ups
in `TestResults/Unity/Journal`. The visibility assertions run without
the export flag. Only the synthetic editor fixtures write these files.
Manual camera renders can miss Unity’s pre-render event. The tracked
fixture invokes XRI’s registered line update before sampling each aim.
It checks the resulting guide start, direction, width and length without
writing any points or changing controller reach.

Remove any temporary ray diagnostic scenes or build scripts once the issue is reproduced in the real game path. Stub ray worlds are not part of the validation gate.

## Writing Tests That Can Actually Fail

A green suite only means something if each test could have gone red. Several tests in
this repo have passed for reasons unrelated to the behaviour they named, and they are
indistinguishable from real passes: same colour, same duration, same everything.

**The check: when a test passes, ask what it would have looked like had the behaviour
been broken. If the answer is "exactly the same", it is not a test yet.**

Shapes this has actually taken here:

- **Asserting a tautology.** A registry-hash test built two identical registries and
  asserted their hashes matched. It could not fail. The real test builds two registries
  that differ only in the field under test and asserts the hash separates them.
- **Measuring outside the window.** A snapshot-pacing test sampled per-frame send counts
  only after the transfer had begun, so a regression that sent everything in one burst
  would have finished before sampling started and every sample would have read zero.
  Sampling now spans the whole operation, and the test asserts it observed the work in
  flight rather than trusting that it did.
- **A fixture too small to reach the behaviour.** That same test used a world whose
  changed-block count fitted inside a single frame's batch budget, so pacing was never
  exercised. Fixtures for a threshold must cross it, and it is worth asserting the
  fixture reached the size it intended.
- **Testing a function nothing calls.** A helper can be correct, thoroughly covered, and
  wired to nothing. Unit coverage of the helper cannot detect that; a test one level up
  that drives the real entry point can.
- **Correct per unit, wrong per path.** Each snapshot batch was individually within the
  transport payload limit while the burst of them overflowed the send queue. Where a
  limit applies to an aggregate, assert against the aggregate.

The common thread is that the assertion sat at a different level from the behaviour. When
a bug is found in tested code, the useful question is not only "what was wrong" but
"what level was the test measuring, and what level does the bug live at".

## Test Selection Rules

- Docs, governance, PR templates, issue templates, and markdown-only policy changes: run the Docs/Repo tier only.
- Pure C# logic in engine-free assemblies: run the targeted EditMode fixture first, then the Unity Full Gate before review.
- Boot scene, prefabs, input, UI, VR interaction, assets, bootstrapper, or rendering: run targeted EditMode plus the relevant Boot or interaction PlayMode filter; add the APK/Quest Gate only if Android or device behavior could change.
- Save/load, schema, worldgen, survival, networking, multiplayer, or authority changes: run targeted subsystem tests plus the relevant PlayMode or networking filter; run the Unity Full Gate before review.
- Release, signing, store, Quest comfort, Quest performance, device multiplayer, or headset-only behavior: run the Unity Full Gate plus the APK/Quest Gate.

Local Unity validation requires globally installed tools on the developer machine:

- Unity Hub installed globally, preferably with Homebrew, and Unity Editor `6000.7.0f1`.
- Android Build Support, Android SDK/NDK Tools, and OpenJDK installed through Unity Hub for that Editor version.
- A Unity Personal or higher license accepted in Unity Hub before running batchmode commands.
- `UNITY_EDITOR` set when the executable is not at `/Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity`.

Release-signed builds are intentionally not produced by local scripts. Use `.github/workflows/quest-alpha.yml` to build and upload release-signed APKs from `main` or a trusted manual ref so signing material stays centralized in GitHub Actions secrets.

Record the selected validation tier, exact commands, result summary, output APK path when applicable, promoted Meta build ID when applicable, intentionally deferred validation, and any residual risk in the pull request or linked issue. Local development APKs usually use `/tmp/blockiverse-vr-development.apk`; alpha channel release-signed APKs are uploaded by the alpha release workflow.

The hosted `Unity validation` job checks project files without running the Unity editor. Keep the local NUnit results and simulator evidence with the review. The two desktop sessions and the graphics control require a compatible local runtime.

## December walkthrough follow-up

Start with the [second walkthrough fixes and short review](walkthrough-second-review.md).

Use [the R01–R44 checks](walkthrough-44.md), [stairs and room clearance](walkthrough-stairs.md)
and [shadow controls](walkthrough-shadows.md) alongside the original Alpha 56 register.
For a cleared, authorized avatar review, compare open reach, palms down and chest
approach in each height mode, with and without an item. The local Android
`[ArmCheck]` record includes joint availability, flexion, separation, near-grip
flexion, segment change and wrist alignment flags. It does not store poses.
A flag is a diagnostic clue. Compare both hands against the rendered model.
Stop if uncomfortable. Do not repeat the known double-vision or smooth-turn triggers.
