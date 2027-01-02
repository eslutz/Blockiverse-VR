# CLAUDE.md

This file is the single source of truth for agent instructions in this repository.
`AGENTS.md` intentionally points here.

Canonical game design lives in [docs/game-design/rulesets/](docs/game-design/rulesets) and the roadmap in
[docs/planning/roadmap.md](docs/planning/roadmap.md).
The [architecture plan](docs/architecture/architecture-plan.md) and [addenda](docs/architecture/addenda)
own product-wide direction. Keep standalone, cross-cutting engineering decisions in
[ADRs](docs/architecture/decisions), numbered sequentially from 001. Update repository
references when renumbering. Feature-level decisions belong in their owning rulesets.
The testing contract is
[docs/validation/README.md](docs/validation/README.md).

Current project handoff state lives in [MEMORIES.md](MEMORIES.md).

## Agent Workflow Policy

- The project owner is Eric Slutz; the GitHub username for assignment and review is `eslutz`.
- Eric must provide final approval for complex, high-risk, product-facing, or PR-backed work before merge.
- Eric is currently the only human on the project. Do not configure required approving reviews or required CODEOWNERS review unless another human reviewer is added; otherwise Eric cannot approve his own PR.
- Keep `main` protected with a repository ruleset requiring status checks, linear history, conversation resolution, and force-push protection.
- Use trunk-based development. Do not create a long-lived `develop` branch or long-lived release branches.
- Use short-lived `feature/*`, `fix/*`, `chore/*`, `spike/*`, and `hotfix/*` branches.
- Prefer pull requests into `main` after CI passes. Direct pushes to `main` should be rare and explicit.
- Link pull requests to an issue when active issue tracking exists. Otherwise link the relevant execution-plan section, ruleset, or ADR.
- Use GitHub issues and the `Blockiverse VR Roadmap` project only for active workflow state: bugs, blockers, review work, multi-PR initiatives, and durable follow-ups. The roadmap and rulesets remain the canonical product sources.
- When work begins on an existing issue, assign it to `eslutz` unless Eric explicitly says otherwise.
- Keep PR descriptions useful: scope, linked issue or source doc, validation commands, manual validation, risk notes, and known follow-ups.
- Do not merge a PR, close a PR-backed issue, or move it to Done until Eric has approved the work or explicitly asked for completion.
- Before adding or changing GitHub Actions, packages, SDKs, CLIs, Unity packages, build images, or other third-party dependencies, verify the current stable version from official upstream sources. Prefer latest stable majors unless the repo has a documented compatibility constraint.
- Maintain the newest supported stable Unity editor, packages, SDKs and build dependencies as the development target. Treat recorded editor versions and lockfiles as reproducible snapshots. Advance them with local scripts and CI when newer stable versions ship. Validate upgrades in an isolated checkout with EditMode, PlayMode and the Android smoke build. Document any temporary hold with its concrete incompatibility and the condition for retrying the upgrade.
- Update documentation when behavior, workflow, architecture, project policy, release process, store submission, or user-visible scope changes.

### Memory And Handoff Policy

- Read [MEMORIES.md](MEMORIES.md) before substantial work. Treat it as the current handoff for decisions, validation status, local tooling state, dirty-worktree constraints, and deferred external gates.
- Keep [MEMORIES.md](MEMORIES.md) concise. Update it when project state, architecture decisions, validation status, package/tooling setup, release gates, or source/generated artifact rules materially change.
- Do not turn [MEMORIES.md](MEMORIES.md) into a changelog. Remove stale paths, obsolete blockers, and superseded decisions when refreshing it.
- Keep long-form testing instructions in [docs/validation/README.md](docs/validation/README.md), not in the memory file.

### Release Policy

- Production releases are cut from `main`.
- Release versioning follows [ADR 001](docs/architecture/decisions/001-release-versioning.md), with `ProjectSettings/BlockiverseVersion.txt` as the SemVer base version source.
- Pull requests use `.github/workflows/quest-ci.yml` for validation only. PR workflows must not receive Meta credentials or publish to Meta release channels.
- Meta channel CD is split across:
  - `.github/workflows/quest-alpha.yml`, which builds a release-signed Quest APK from `main` pushes or manual trusted refs and uploads it to Meta `alpha`;
  - `.github/workflows/quest-promote.yml`, which manually promotes a selected tested Meta build ID through `alpha -> beta`, `beta -> rc`, or `rc -> store` without rebuilding.
- Promotion to `beta`, `rc`, and `store` must preserve the exact tested Meta build artifact. Store promotion requires the `meta-store` environment approval gate.

### Project Guardrails

- Treat Meta Quest 3 and Meta Quest 3S as the primary target platforms.
- Initial multiplayer uses Meta Quest party chat for voice. Do not add in-app voice chat unless the rulesets and roadmap explicitly change.
- Use original names and original assets; do not copy protected third-party identity.
- Gameplay code, UI labels, registries, save data, and tests should use canonical IDs from the rulesets. Legacy IDs must be handled through explicit migration code or marked as historical validation artifacts.
- Never commit secrets, keystores, signing credentials, API keys, `.env` files, Unity `Library`, `Temp`, `Logs`, local generated folders, device logs, screenshots, recordings, Perfetto traces, APKs, or other generated validation artifacts unless a tracked artifact is explicitly required.
- Keystores and production signing material stay outside the repo and in GitHub Actions secrets.
- Current licensing state is source-available / All Rights Reserved, with one carve-out: the compiled dedicated server binary and container image are distributable under the grant in `LICENSE.md` and the terms in `SERVER-EULA.md`. Source is never covered by that grant. Keep `LICENSE.md`, `NOTICE.md`, `SERVER-EULA.md`, and related docs aligned with that posture.

### Platform capability policy

Keep Quest 3 and 3S as the primary performance and validation targets. Follow the
[architecture plan's capability policy](docs/architecture/architecture-plan.md#2-how-to-choose-an-sdk)
when choosing providers. Preserve the existing XRI path as a portable fallback.
Keep platform dependencies behind narrow adapters so gameplay and UI can accept
other providers and input modalities.

Reuse the active interaction ray for targeting and visual feedback. Keep pointer
appearance independent of interaction reach and teleportation.

### Tooling Policy

- Prefer reproducible command-line tooling over GUI-only actions when command output is useful validation evidence.

#### Unity Agent Skills

"Unity Skills" used to mean two unrelated things here, which cost time. The unofficial one
(`com.besty.unity-skills`, an Editor package on `http://localhost:8090`) was **dropped on 2026-08-24** in favour of
Unity's official library; it was never installed on this machine and nothing in the project used it. If you meet a
reference to it in older notes or commits, that is what it was.

1. **Unity Agent Skills** â€” Unity's official agent-skill library, `https://github.com/Unity-Technologies/skills`. Markdown instructions an agent reads; nothing runs in the Editor. **Installed globally for Claude Code on 2026-08-24** (21 skills in `~/.claude/skills/`, alongside unrelated Azure ones). Install/refresh with `npx skills@latest add Unity-Technologies/skills -g -s '*' -a claude-code -y` and `npx skills@latest update -g -y`. Nothing is committed and no Unity package is touched. Relevant here: `validate-urp-render-graph-renderer-feature`, `urp-postprocessing`, `unity-cli`, `unity-package-management`, `ui-uitk`/`ui-ugui`, `optimize-audio`, `optimize-text-mesh-pro`, `shader-graph-create-custom-node`, `setup-multiplayer-services`. Ignore the monetization ones (`implement-in-app-purchases`, `levelplay-unity-integration`) â€” this project ships neither. **`setup-vivox-voice-chat` is contraindicated**: the guardrails above mandate Meta Quest party chat and forbid in-app voice unless the rulesets change. `physics-3d-collision` exists upstream but fails to install (malformed YAML in its `SKILL.md`), so the repo's 22 yield 21.

#### Unity Is Deprecating The In-Editor MCP Server

Announced by Unity 2026-08 (marketing link, not the reference docs): **the MCP server in the AI Assistant package is being replaced by the Unity CLI and its `unity mcp` mode.** Support continues "at least until the end of 2026"; no formal sunset date has been published, and `https://docs.unity.com/en-us/unity-cli/unity-cli-reference` does not yet mention the deprecation at all â€” so treat the timeline as an announcement, not a documented commitment.

What this does and does not mean for Blockiverse, because it is easy to over-read:

- **`com.unity.ai.assistant` was removed from `Packages/manifest.json` on 2026-08-24** (Eric's call). It was a direct entry at depth 0 that nothing depended on and no project code referenced â€” the only mentions of it were comments explaining define churn. Its MCP server was never one of this project's editor bridges, so removing it changed no workflow.
- The bridges actually in use â€” the Meta XR SDK editor MCPBridge on `48736` and (optionally) MCP for Unity â€” are **third-party and unaffected**. Unity deprecating its own first-party server says nothing about CoplayDev's.
- `unity mcp` is the official forward path, but **it needs the Unity Pipeline package**, which was added on 2026-10-22 for CLI tools at Eric's request. Use `unity command` directly; do not configure `unity mcp`. Earlier notes about Pipeline being absent are historical.

The earlier `1.0.0-beta.5` CLI baseline on macOS is historical.

- Updated 2026-12-12. Use Unity CLI tools for editor control, builds, tests, and diagnostics. Do not use or configure the local Unity MCP bridge (Coplay). Windows uses Unity CLI `1.3.0` at `%LOCALAPPDATA%/Unity/bin/unity.exe` and the authorized local-only `com.unity.pipeline@1.1.0` for live commands. Use `unity pipeline editors` for discovery, then target this checkout explicitly with `--project-path`. Meta XR Operator remains the runtime XR inspection channel.
- Use Meta XR Operator (experimental, Meta XR Core SDK 205+) for runtime in-VR validation: session/frame/composition-layer inspection, composited eye captures, and pose control of the app running in Play mode with the Meta XR Simulator. Activate once via `Meta > Meta XR Operator > Activate`, activate the simulator per editor session, and connect only through the registered `meta-xr-operator` MCP proxy â€” never probe `localhost:8720/sse` directly during startup (it has crashed the editor). Full runbook: `docs/validation/automated-testing.md`.
- Use the Unity Agent Skills above for Unity-specific guidance (URP renderer-feature validation, UI Toolkit/uGUI, package management, audio and TMP optimisation, Shader Graph custom nodes). They are instructions an agent reads, not a server â€” nothing to start, no port, nothing committed.
- Skills run with full agent permissions and are third-party content, so read a skill's `SKILL.md` before acting on it. They advise; they never override this file, the rulesets, or the guardrails above. Where a skill conflicts with a project guardrail, the guardrail wins â€” `setup-vivox-voice-chat` is the standing example.
- Before using MCP for Unity, inspect the active instance and project root through MCP resources. If multiple Unity Editors are open, route to this project before mutating scenes, assets, scripts, packages, or tests.
- Tool split: MCP for Unity drives the live Editor; Unity Agent Skills supply written guidance. They do different jobs and neither is a substitute for committed scripts or test evidence.
- Never commit package manifest or lockfile changes for local dev tooling unless Eric explicitly requests a dependency update. (A package-cache `package.json.meta` GUID conflict used to appear when the unofficial Unity Skills package and MCP for Unity were both installed; dropping that package removes the conflict.)
- Several worktrees or agent sessions can run Unity at the same time; the licence is not exclusive across project paths (measured â€” see "Sharing the Unity License" below). Announce a long run as a courtesy, never kill another worktree's run, and get agreement before the destructive licensing recovery, which takes the licence from every worktree at once.
- A batchmode run can dirty files you never touched. Diff the whole tree afterwards, not just the paths you expected to change, and revert anything outside your scope rather than letting it ride along in a generated-artifact diff. Two effects are known and neither is yours to commit: package-managed defines moving between build targets in `ProjectSettings.asset` (documented in [MEMORIES.md](MEMORIES.md)), and `Assets/UniversalRenderPipelineGlobalSettings.asset` losing the 13 entries of `m_RuntimeSettings.m_List`. **Neither effect requires PlayMode** â€” both have been observed on EditMode-only runs (measured 2026-08-23; see below), so an EditMode gate is not a safe reason to skip the diff. **The URP one is intermittent, and not seeing it proves nothing.** It has fired on three worktrees and stayed clean across many more runs on three others, including a worktree that had never touched the asset and a second run on a worktree where it had just fired. Check every time regardless â€” a clean tree is the common case, not evidence that this is fixed. **That URP deletion must never be committed**, and it is the highest-consequence of the three rather than the most obscure. Those 13 entries are the runtime resource pointers URP carries into a player build; resolving them against the asset's own `references:` type map gives `UniversalRenderPipelineRuntimeXRResources` (XR runtime resources), `VrsRenderPipelineRuntimeResources` (variable rate shading, which this project pins for foveated rendering), and `ShaderStrippingSetting` (shader stripping â€” the mechanism behind the "renders in the editor, black on device" trap [MEMORIES.md](MEMORIES.md) already warns about), among ten others. The risk is not that the file is dirty; it is that a silent commit is a device-only rendering regression, editor-clean and very hard to diagnose after the fact. No one has yet built a player from an emptied list to confirm breakage â€” the established part is what the entries are, which is enough.

Revert it unconditionally rather than reasoning case by case: the committed asset legitimately carries all 13 (last written deliberately in `29cb1190`), and no project code touches that asset at all â€” `grep -rn --include='*.cs' -E "UniversalRenderPipelineGlobalSettings|RenderPipelineGraphicsSettings" Assets/Blockiverse` is empty, so nothing in this repo can be the author. It is **not** the same mechanism as the define churn: mtimes across a full gate put the URP write mid-EditMode, well before any PlayMode target switch. The trigger is still not established, but the cheap experiment this section used to call for has now been run, and it removed one hypothesis and weakened another.

**Measured 2026-08-23** â€” a third worktree, `scripts/unity/run-tests.sh --platform EditMode` only, no PlayMode at any point in the session:

- The **URP deletion fired**, then did **not** re-fire on a later warm-`Library` run of the same filter. So it does not need PlayMode, and cold-vs-warm `Library` / asset reimport remains the live hypothesis â€” the runs that fired were doing a large import, the clean one was not. One trial: suggestive, not settled.
- The **define churn also fired on that EditMode-only run** (`Standalone` gained `APP_UI_EDITOR_ONLY`, lost `SENTIS_ANALYTICS_ENABLED`). This falsified the then-current explanation that a PlayMode build-target switch is what rewrites it.

  **RESOLVED 2026-08-24 â€” and the mechanism was never actually unknown.** This file claimed it was; a comment in `BlockiverseProjectBootstrapper.cs` (just above `BlockiverseScriptingDefineSymbols`) had described it the whole time: **Sentis (`com.unity.ai.inference`) manages `SENTIS_ANALYTICS_ENABLED` from the machine's EditorAnalytics opt-in, and App UI (`com.unity.dt.app-ui`) manages `APP_UI_EDITOR_ONLY` from its settings asset. Both add and remove their define on whichever build target is active**, so the Android and Standalone lists drift apart depending on what was active when the editor last ran â€” which is why an EditMode-only run rewrites them and why no PlayMode explanation was ever needed. `ApplyScriptingDefineSymbols` preserves whatever is already there, so the bootstrapper never fights them. Worth noting how this went wrong: two sessions reasoned about the trigger from run-mode correlations without grepping the repo for the define names, and the answer was a comment away.

  **December 2026 follow-up.** The project removed `com.unity.ai.inference`, `com.unity.dt.app-ui` and `com.unity.ai.assistant` on 2026-08-24. Neither the current package graph nor the gameplay code uses those old defines. Keep only the project-owned defines in both lists unless an installed package needs additional symbols. Preserve any settings managed by active package hooks.

The honest summary: check the whole tree after **every** run, EditMode included; a clean tree on one run predicts nothing about the next. It is easy to commit by accident because a bootstrapper rerun legitimately rewrites URP assets, so the deletion can look like part of a regeneration diff.
- Use the committed local scripts as the repeatable Unity validation source of truth. `scripts/unity/run-tests.sh` remains the required EditMode and PlayMode validation command.
- Unity CLI (`unity`) is available as local developer tooling. Run `unity pipeline editors` and `unity editors running` before any batchmode command to confirm no Unity Editor already has the project open â€” a second instance fails to launch. `unity test` and `unity build` may be used for targeted runs and CI-style builds, but the committed scripts above remain the acceptance gate. Do not install the Unity Pipeline package (`unity pipeline install`, which edits `Packages/manifest.json`) without explicit approval; treat it like MCP for Unity â€” local-only, never committed.
- Use the globally installed Horizon Debug Bridge CLI, `hzdb`, for Meta Quest device work instead of enabling the hzdb MCP server in the base Codex config.
- Verify Quest-device tooling before device work with `hzdb --version` and `hzdb device list`.
- Use `adb` directly only when `hzdb` does not expose the needed operation or when comparing behavior against lower-level Android tooling; document why the fallback was needed.
- Use GitHub CLI for best-effort GitHub Project updates and cleanup because connector tools may not expose all project mutations.

### Batchmode Aborts With "another Unity instance is running"

**Check this before reaching for the licensing recovery below.** It presents as a stuck-Unity
problem, the licensing recovery does not fix it, and that recovery is destructive to every other
worktree â€” so running it here costs someone else's build for nothing.

```txt
Aborting batchmode due to fatal error:
It looks like another Unity instance is running with this project open.
Multiple Unity instances cannot open the same project.
```

Measured 2026-08-23: **no Unity editor had the project open.** The holder of
`Temp/UnityLockfile` was `adb` (`adb -L tcp:5037 fork-server server`), which had inherited the
open file descriptor from the Unity process that spawned it for Android platform support and then
outlived its parent. The lock persists as long as that adb lives.

Distinguishing symptoms: the run exits quickly, writes **no** NUnit results file, and licensing
succeeds normally in the log â€” nothing like the `505` / protocol-version failures below.

```sh
# Who actually holds it? Usually adb, not Unity.
lsof Temp/UnityLockfile

# Confirm no editor genuinely has the project open (name-anchored; cannot match your own shell)
for p in $(pgrep -x Unity); do ps -p "$p" -o command=; done

# Fix: drop the stale lockfile. Temp/ is gitignored and regenerated, and a fresh inode makes the
# orphaned adb fd irrelevant.
rm -f Temp/UnityLockfile
```

Prefer deleting the lockfile over killing adb: adb is a **shared per-user daemon**, so another
worktree's session may be relying on it. Killing it also works and it respawns on demand, but it
is the more invasive option and the same "never disturb another run's tooling" rule applies.

### Unity Licensing Recovery

> **Destructive to other worktrees.** The Unity licensing client is per-user, not
> per-project â€” one `Unity.Licensing.Client --namedPipe Unity-LicenseClient-<user>`
> serves every editor on the machine. Killing it takes the license away from any
> Unity run in *any* worktree, not just the stuck one. Run the pre-flight check
> below first, and if another worktree's run is live, coordinate with it instead of
> killing anything.

**Pre-flight â€” is anything else using Unity right now?**

```sh
ps -eo command= | grep "^/Applications/Unity/Hub/Editor/.*MacOS/Unity "
```

Read this by **grouping on `-projectPath`, not by counting lines**. One run
routinely shows two or three: the editor itself launches import workers from the
same binary (`-adb2 ... -name AssetImportWorkerHW0`), and those match too. That is
wanted â€” a busy worker still means a run is in progress there â€” but three lines sharing
a `-projectPath` is one run, not three. To attribute a line whose path is ambiguous,
`lsof -d cwd -p <pid>` gives the owning working directory.

Note what this pre-flight is and is not for. Another worktree's live run does **not**
block yours â€” start it. This check exists because the recovery below kills the shared
per-user licensing client, which would take the licence out from under that run too.

Proceed with **the recovery** only when the projects listed are just this one (or there
are none); otherwise coordinate with the other run's owner first. This constraint is on
the recovery, not on starting an ordinary run. Do not use `pgrep -f`/`pkill -f` with a
bare `Unity` pattern for this check â€” see "Matching Unity Processes Safely" below.

If Unity batchmode logs `ResponseCode: 505`, `Unsupported protocol version '1.18.1'`,
or waits on `LicenseClient-ericslutz-6000.5`, and the pre-flight shows no other
project's run, reset the local Unity/Hub process state.

**Select processes by PID, never by `pkill -f <pattern>`.** An agent submits these
blocks through a command wrapper, so the invoking shell's own argument list contains
whatever pattern you write â€” `pkill -f 'Unity.Licensing.Client|â€¦'` can therefore match
and kill the very shell running the recovery, before the verification or the retry
happens. Deriving PIDs from an install-path-anchored `ps` cannot match a shell.

```sh
# 1. Stuck editors, by PID. Confirm every hit is this project (see pre-flight) first.
ps -eo pid=,command= | grep "/Applications/Unity/Hub/Editor/.*MacOS/Unity "

# 2. Terminate them and WAIT. An editor left alive keeps the project lock, and the
#    retry below then fails to launch even though the licensing reset succeeded.
#    SIGTERM first so Unity releases the lock cleanly; escalate only if it will not go.
kill <editor-pids>
while ps -eo command= | grep -q "^/Applications/Unity/Hub/Editor/.*MacOS/Unity "; do sleep 2; done

# 3. Hub, then the licensing client â€” again by PID.
osascript -e 'tell application "Unity Hub" to quit'
ps -eo pid=,command= | grep "/Applications/Unity/.*Unity.Licensing.Client" | awk '{print $1}' | xargs -r kill

# 4. Verify: this must print nothing before retrying.
ps -eo command= | grep "^/Applications/Unity"

# 5. Retry.
scripts/unity/run-tests.sh
```

Step 4 anchors on `^/Applications/Unity`, so it catches editors, the licensing client,
the package-manager server and shader compilers while matching no shell or `grep` of
its own. Do not leave stuck Unity batchmode processes running.

### Sharing the Unity License

**There is no licence token, and you do not need anyone's permission to run Unity in
your own worktree. Just run it.** Announce a long run as a courtesy so others know the
machine is loaded; do not wait for a reply.

This reverses earlier guidance in this file, so here is the measurement rather than an
assertion. On 2026-08-22, two batchmode editors ran concurrently on different project
paths, both fully licensed:

```txt
pid=97104 elapsed=05:27 EDITOR worktrees/emitter-shadow-edges-fb81e3   (Android APK build)
pid=99355 elapsed=01:25 EDITOR worktrees/blockiverse-self-hosted-server-734ac2
```

The second editor's log shows `Successfully connected to LicensingClient` and
`Successfully resolved entitlement details` while the first was mid-build â€” no `505`,
no `Unsupported protocol version`, no wait. Reproduce it the same way before believing
any future claim of exclusivity: start a run while another worktree's is live and read
the `[Licensing::` lines.

Three things ARE real, and they are the only reasons to coordinate:

1. **Two editors cannot open the same project path.** The second fails to launch. This
   is a genuine lock, but it is per-project, so it constrains *your own* worktree â€” a
   stale editor of your own is the usual cause â€” not anyone else's.
2. **Concurrent runs are heavy** (editor, import workers, shader compilers, ILPP) and
   will slow each other down. That is a reason to mention a long run, and a reason to
   avoid stacking four of them. It is not a reason to block.
3. **The licensing *client* is a single per-user process** (`Unity-LicenseClient-<user>`).
   A shared service is not an exclusive lock â€” runs coexist through it fine â€” but it
   does mean the recovery above is destructive to every worktree at once. **That is the
   one action requiring agreement before you take it.**

**Never kill another worktree's run.** This is the rule that actually protects people,
and it is now the whole of the etiquette. A poller once destroyed an in-flight APK
build here by claiming a momentary gap. If a run genuinely must be stopped, ask its
owner; if the owner's session is gone and a stale editor is blocking *its own* project
path, only that project's next user needs to clear it.

If you want to know who is running what â€” before the recovery, or to explain why the
machine is slow â€” `ps` answers it directly and is the authority for *who holds what
right now*. Use the anchored forms below rather than `pgrep -f`. You no longer need to
infer permission from it, which was the source of every past failure here: absence of
a process could never distinguish *free* from *between two of someone else's runs*, and
sessions kept trying to make that inference carry weight it could not bear.

Historical note, kept because the reasoning recurs and the failure mode is general:
this section previously specified a named hand-off queue, a "never poll for a gap"
rule, and a 10-minute silent-holder takeover. All of it existed to ration an exclusive
resource that turned out not to be exclusive. Two separate sessions independently
asserted the exclusivity and then retracted it, and the queue survived both retractions.

**Why it survived is the part worth keeping.** Nothing could contradict it. Every
session that respected the queue observed exactly what the queue predicted â€” waited,
got the licence, ran fine â€” so compliance was mistaken for confirmation. A rule that is
never violated produces no evidence about whether it is true, and an unviolated protocol
and a green test suite are the same epistemic object: absence of contradiction, read as
proof.

The way out is the same in both cases â€” **measure the constraint itself, not compliance
with it.** Break the thing deliberately and check that the alarm sounds. Here that meant
starting a second editor on another project path and reading the `[Licensing::` lines
instead of politely waiting one more time. It is the same move as gutting an
implementation to prove its tests can actually fail.

So: before you write a rule that serialises work, or trust a suite that has never gone
red, go and falsify it once.

### Matching Unity Processes Safely

Process checks around Unity have broken three separate agent sessions on this
machine, always the same way: a `-f` pattern matches the *observer* as well as the
observed.

- `pgrep -afil 'Unity|Licensing|UnityPackageManager'` matched **31 processes** on a
  machine running exactly 2 editors. `PATH` contains `~/.unity/bin`, so every shell
  this repo's tooling spawns matches on its environment alone, as do unrelated MCP
  servers and the checking command itself. Its documented acceptance ("should return
  no processes") is therefore unsatisfiable and reads as a stuck process that is not
  there.
- `pgrep -f "MacOS/Unity -batchmode"` matches the shell running it, because that
  literal is in its own command line. A guard built on it reports a Unity run that
  does not exist.
- `pkill -f` with a broad pattern kills other worktrees' runs. This has destroyed an
  in-flight build. It can also kill **the shell running the recovery**: an agent submits
  a block through a command wrapper, so the invoking shell's argument list contains the
  pattern being searched for. This survived in the recovery block above through several
  revisions of this very section â€” the fix is to select by PID from an anchored `ps`.
- A **wait loop** built on a self-matching pattern (`while pgrep -f "...Unity..."; do
  sleep; done`) is the worst of the family, because it fails differently: it is not a
  one-shot false positive but a mutual deadlock that *grows*. Each waiter's own
  command line satisfies the condition it is waiting on, so every additional waiter
  makes the wait strictly harder for all the others. Thirty such loops once ended up
  deadlocked against each other here. It presents as "the run is slow" rather than as
  an error, so it is found by wondering why so many background tasks are alive, not
  by reading a failure.

Two safe forms. Match on the process *name*, which no shell command line can satisfy:

```sh
# Is anything running? (editors and their import workers; workers exit with their editor)
pgrep -x Unity

# How many runs? Workers share the binary, so the name alone cannot tell them apart â€”
# read the command line to drop them.
for p in $(pgrep -x Unity); do
  ps -p "$p" -o command= | grep -q -- "-adb2\|AssetImportWorker\|-srvPort" || echo "editor $p"
done
```

Or anchor on the install path, which additionally shows you *whose* run it is:

```sh
ps -eo command= | grep "^/Applications/Unity/Hub/Editor/.*MacOS/Unity "
```

Read that by grouping on `-projectPath`, not by counting lines â€” one run shows two or
three. Three things break naive grouping, and this repo trips all of them:

- **The checkout path contains a space** (`.../Code/Side Projects/...`), so the obvious
  `sed -E 's/.*(-projectPath [^ ]*).*/\1/'` truncates at `Side` and silently groups
  unrelated worktrees together. Take everything after the flag up to the next one:
  `sed -E 's/.*-projectPath (.*)$/\1/; s/ -[a-zA-Z].*$//'`.
- **A relative `-projectPath .`** â€” this repo's own bootstrapper invocation â€” shows as
  `.` and is missed by any grouping on directory names.
- **Import workers** identify their parent with `-parentPid`, not by repeating the
  project.

`lsof -a -p <pid> -d cwd -Fn` resolves all three: it gives the real working directory
regardless of how the argument was written.

Kill by PID after identifying the specific process, not by pattern.

## Commands

Use the editor recorded in `ProjectSettings/ProjectVersion.txt` (Apple Silicon path is the default; override with `UNITY_EDITOR`).

```sh
# Required validation â€” runs EditMode then PlayMode, NUnit XML to TestResults/Unity/
scripts/unity/run-tests.sh

# Single test / one platform â€” the script takes --platform, --filter, --results-name,
# and --results-dir. Use it rather than invoking Unity directly: it passes -nographics
# only for EditMode, because a PlayMode run without a graphics device segfaults inside
# EnterPlayMode with a native stack that reads like a code bug. (Set
# UNITY_PLAYMODE_NOGRAPHICS=1 to opt in deliberately.)
scripts/unity/run-tests.sh --platform EditMode \
  --filter "Blockiverse.Tests.EditMode.SomeClass.SomeTest" --results-name Single

# THE FULL GATE (no args) IS THE LAST STEP, NOT THE ITERATION LOOP. It takes 15-30 minutes and
# scales with machine load from other concurrent sessions/worktrees. Iterate with --filter (above)
# on every write/test/verify/revert cycle; run the full gate once, at the end, before commit or PR.
# Full workflow, including the batched mutation-testing pattern that replaces "one full gate per
# mutation" with "one filtered run for all mutations + one final full gate":
# docs/validation/README.md, "Iterating: Filtered Runs, Not Full Gates" and "Mutation-Verify Loop".

# Builds (entry points in Assets/Blockiverse/Scripts/Editor/BlockiverseBuildSmoke.cs)
scripts/unity/build-development-apk.sh            # dev APK; runs the bootstrapper first
# Release-signed APKs are built by .github/workflows/quest-alpha.yml only.

# Linux dedicated server (generates the server scene, then builds it)
scripts/unity/build-linux-server.sh
# Needs the linux-server editor module. The build refuses to run without an explicit version:
# a server advertises it in the approval payload and clients on another version are refused.

# After any gate that touches assembly definitions: assert the test assemblies were DISCOVERED.
# A mis-resolved asmdef reference drops a whole assembly silently and the run still reports green.
scripts/unity/check-test-suites.py

# Generated original assets (never hand-author; regenerate instead)
python3 scripts/art/generate-art-assets.py        # block/item/UI/VFX textures + the ENHANCED atlas only
# Recompose all four texture-set atlases from their committed per-set Source/ PNGs. Needed
# after any atlas geometry change (ATLAS_ROWS / tile size / padding); no LFS baseline, no ffmpeg.
python3 scripts/art/prepare-block-texture-sets.py --atlas-only
# Wild and garden plant models. Needs only the standard library. --pack keeps hand-edited OBJ files.
python3 scripts/art/flora/build.py
python3 scripts/art/flora/build.py --check       # packed file matches the OBJ files
python3 scripts/audio/generate-audio.py          # music, Classic, bandage, snow and quench (NumPy)
python3 scripts/audio/generate-journal.py        # original interaction cues, requires NumPy
python3 scripts/audio/generate-journal.py --check # compare a fresh render with shipped WAVs

# Only the licensed effects need the external source library.
python3 scripts/audio/make-audio-manifest.py
python3 scripts/audio/build-audio-assets.py --check
python3 scripts/audio/build-audio-assets.py    # ffmpeg and NumPy, or --masters DIR for pre-mix WAVs
python3 scripts/audio/validate-audio-assets.py
python3 scripts/audio/validate-generated-audio.py
python3 scripts/audio/make-audio-docs.py
```

The [audio manifest](docs/content/audio/audio-asset-manifest.md) names the owner of
each clip. Use `scripts/audio/journal_mix.py` to change individual interaction
variants, including original contact and block sounds. Keep existing Unity
GUIDs and the approved levels. The ruleset covers cue timing. To compare the
earlier synthesized set, use `generate-audio.py --dump-legacy <dir>` outside
`Assets/`. The validators require only the standard library.

`.github/workflows/quest-ci.yml` validates pull requests with repository checks and static Unity project validation without building an APK. `.github/workflows/quest-alpha.yml` builds the release-signed APK that goes to Meta `alpha`. `.github/workflows/quest-promote.yml` promotes already-uploaded Meta build IDs to `beta`, `rc`, and eventually `store` without rebuilding.

## Architecture

VR voxel sandbox for Meta Quest 3/3S. Unity 6.7 LTS, URP 17.7, OpenXR 1.19 + Meta XR SDK 210 (Core embedded for Netcode 3 compatibility, see docs/validation/automated-testing.md), XRI 3.7, Netcode for GameObjects 3.3.0. LAN host-authoritative co-op. No scene switching: `Assets/Blockiverse/Scenes/Boot.unity` is the whole game.

### Dedicated server

A headless Linux server build ships alongside the Quest client; see
[ADR 003](docs/architecture/decisions/003-self-hosted-dedicated-server.md) and [docs/engineering/server/](docs/engineering/server).
`NetworkSessionMode.Server` is authoritative with no local player. Two rules that are easy to
break and expensive to debug:

- Presentation assemblies are kept out of the server with `excludePlatforms`, **never** with
  `defineConstraints: ["!UNITY_SERVER"]` â€” that define is set for Editor scripts too, which stops
  `Blockiverse.Editor` compiling and makes `-executeMethod` unrunnable, including the build itself.
- `Blockiverse.MetaAvatars` ships in the server build despite being useless to it: its components
  are on the shared network player prefab and one is a `NetworkBehaviour`, so excluding it would
  change the spawn contract between server and client.

### Assembly layering (Assets/Blockiverse/Scripts/)

Bottom â†’ top; an assembly may only reference those below it:

- **Core** (logging facade `BlockiverseLog`, canonical paths/constants in `BlockiverseProject`) â€” references nothing
- **Voxel** â€” the data model: `VoxelWorld` (flat `BlockId[]`, `BlockChanged` event, changed-block delta set), `BlockRegistry`, `BlockMutationAuthority` (the single validation gate for world edits), `ChunkDeltaLog`, `DeterministicHash`
- **Survival.Health** (vitals/hazards; note its rootNamespace is `Blockiverse.Survival`) and **WorldGen** (terrain presets, seed-pure `SurvivalBiomeResolver`, structures/vegetation, Markov `WeatherService`, `WorldConstants`: ChunkSize 16, WorldMaxY 127, SeaLevel 64, 20 ticks/s, 24000-tick day)
- **Survival** â€” items/inventory/crafting/stations/harvest/farming; `ItemRegistry`, `ContainerInventoryStore`
- **Persistence** (`WorldSaveService` â€” see save format below)
- **Networking** â€” the LAN session over NetworkManager/UnityTransport **and the host-authoritative gameplay channels**: `MultiplayerChunkAuthoritySync` (block mutations + late-join world distribution), `MultiplayerSurvivalSync` (the entire survival economy command channel), `WorldTimeClock`. It references Voxel, WorldGen, Survival, and Persistence â€” this is **not** a bottom-layer transport shim, and gameplay types are legitimately visible to it.
- **WorldRuntime** â€” world ownership, editing, and lighting: `CreativeWorldManager` (central world owner for both modes; `Awake()` generates a default world), `VoxelSkyLightMap`, `VoxelLightSampler`, `VoxelEmitterIndex`, `WorldEditService`, environment/lightning solvers
- **MetaPlatform** (age category, entitlement/feature policy) â†’ **MetaAvatars** (Meta Avatars streaming over Netcode at 15 Hz)
- **Gameplay** â€” the presentation/integration hub: rendering and meshing (`VoxelWorldRenderer`, `ChunkMeshBuilder`, `BlockVisualAtlas`), plus the glue that binds the layers below into a playable world
- **Server** â€” headless dedicated-server entry points (Core, Networking, Persistence, Survival, Voxel, WorldGen, WorldRuntime)
- **VR** (XR rig, input, comfort) and **UI** (menu router/panels + `BlockiverseWorldSessionController`) are **siblings** above Gameplay â€” neither references the other. **UI.Toolkit** depends only on Core. **Editor** (the bootstrapper; editor-only) sits above everything.

To re-derive this graph rather than trusting the prose, read the `references` arrays of
`Assets/Blockiverse/Scripts/**/Blockiverse.*.asmdef` â€” they are the authority.

EditMode tests live per-area under `Assets/Blockiverse/Tests/EditMode/`, PlayMode (incl. real Netcode host/client sessions) under `Tests/PlayMode/`.

### Texture packs

Players can supply their own block textures. `Blockiverse.Core` owns the vocabulary
(`BlockiverseTextureSelection`: a token is a built-in set id or `pack:<id>`), the library that
scans `persistentDataPath/TexturePacks`, and the per-device preference; `Blockiverse.Gameplay`
owns the compositor that builds an atlas over a shipped one. Format spec:
[docs/game-design/rulesets/voxel_texture_pack_format.md](docs/game-design/rulesets/voxel_texture_pack_format.md); rationale:
[ADR 006](docs/architecture/decisions/006-user-supplied-texture-packs.md).

Two rules are load-bearing and easy to undo by accident:

- **A texture selection is never networked, and pack files are never transmitted.** Each peer
  resolves locally. A client cannot use a token for a pack it lacks, and the obvious "fix" â€”
  sending the pack too â€” would make the app redistribute someone's art. `TexturePackIsNeverNetworkedEditModeTests`
  guards this structurally, including a file-set check that fails if a new file under `Networking/`
  starts mentioning texture selection.
- **Persist the REQUESTED token, render the EFFECTIVE one.** A save naming an uninstalled pack must
  round-trip that token verbatim. Collapsing the two makes the next autosave overwrite the player's
  choice with the fallback, permanently.

### Cross-cutting invariants

- **No `InternalsVisibleTo` anywhere.** `internal` members are invisible across assemblies â€” cross-assembly APIs must be `public`. This has shipped compile breaks before; the asmdef boundary, not the namespace, is what matters (Survival.Health shares the `Blockiverse.Survival` namespace but not the assembly).
- **Engine-free simulation core.** Voxel, Survival, Survival.Health, and WorldGen have no `UnityEngine` dependency. This is what allows world generation on background threads (`Task.Run` in late-join sync) and plain NUnit EditMode tests. Do not introduce `UnityEngine` into these assemblies.
- **Host authority.** The host owns chunk generation, mutation validation/commit (`ChunkAuthorityBoundary` flags), delta broadcast, late-join sync, all survival economy resolution (inventories, crafting, stations, drop rolls, shared crate), and multiplayer saves. Clients only send requests and mirror snapshots. Exception: each peer simulates its own vitals locally.
- **The world simulation is the other exception, and it is easy to get wrong.** `CreativeWorldManager.OnWorldTick` runs leaf decay, sapling growth, wild regrowth, crop growth and fluid flow on **every peer**, ungated â€” environment mutations are deliberately never broadcast (nothing in `Networking/` subscribes to `BlockChanged`; `BroadcastDelta` fires only from the two player-mutation paths). It works because those sims are pure functions of `(seed, clock, world)`, so each peer independently computes the same answer. The container-loot path a hundred lines up in the same file *does* gate on `CanCommitMutations`, which makes the ungated tick look deliberate in the wrong direction.

  **Frontier columns are the exception to the exception** ([ADR 007](docs/architecture/decisions/007-streamed-worlds.md)). Beyond the generated core, peers load different columns at different times, so lockstep cannot hold there. The host alone simulates frontier columns and broadcasts every change in them (`MultiplayerChunkAuthoritySync.BroadcastFrontierChange`), and clients set `VoxelWorld.SimulatesFrontier` off. Sims must ask `world.Simulates(position)`, not `world.Contains(position)`, before acting on a tracked position, and `world.SimSees(from, to)` before reading or writing a neighbour: the seam between the core and the frontier is a wall for every simulation, because peers load different frontier columns and the host broadcasts only frontier changes. Use `world.Contains` to read blocks, and `world.Bounds.WithinLimit` to validate a coordinate from a save or the wire. `world.Bounds.Contains` means "inside the core" and is almost never the right check now.

  **Adding a sim input that is not derivable from `(seed, clock, world)` â€” anything from player history â€” breaks lockstep silently.** It must be replicated, and there are **three** client apply paths that all need it: `TryApplyChunkDelta`, the late-join snapshot loop, and `HandleMutationResultMessage`. All three route through `VoxelWorld.SetBlock`, which **clears** per-block state at the position it writes, so state must be restored *after* it. Gating the sim to the host instead does not work: the host's own sim removals are not broadcast either, so clients would keep blocks the host destroyed. This is not hypothetical â€” a host-only `BlockState.Persistent` bit shipped exactly this desync and was caught by adversarial review, not by the suite, which has no host/client divergence test.
- **Determinism.** Everything seed-derived goes through `DeterministicHash.Hash/UnitRoll` (distinct salts per system) or the seed-pure biome resolver; simulation advances only on `WorldTimeClock` ticks; weather RNG state and tick counts travel in sync snapshots so late-joiners stay in lockstep. Wall-clock randomness is allowed only where host-authoritative (harvest drop rolls). Never put live sim state on background threads â€” only pure generation.
- **Canonical string IDs** (from the rulesets, e.g. `meadow_turf`) are the persistence and wire vocabulary; saves store canonical strings and registry hashes. Int `BlockId` values are in-memory only. New code, UI labels, and saves must use canonical IDs.
- **Scenes and prefabs are generated, not hand-edited.** `BlockiverseProjectBootstrapper.Run()` (menu: Blockiverse â†’ Bootstrap Unity Quest Project, 4K lines, idempotent) produces the Boot scene, XR rig prefab, network prefabs, player settings, materials, and input actions. To change scene/prefab wiring, change the bootstrapper and rerun it.

### Quest runtime engineering

- No recurring managed allocations in `Update`, `LateUpdate`, `FixedUpdate`, XR input polling, ray interaction, menu routing, chunk meshing, or network tick paths. Reuse collections, pre-size buffers, and keep temporary data owned by the system that performs the work.
- Avoid LINQ, closure captures, string interpolation, boxing, `foreach` over allocation-prone enumerables, and repeated `GetComponent`/`Find` calls in hot paths. Cache references during bootstrap, `Awake`, `Start`, or explicit configure methods.
- Logging in hot paths must be sampled, state-change based, or gated behind diagnostics flags such as `BlockiverseTrace`; do not format high-volume log strings every frame.
- Prefer small pure-C# methods for voxel, inventory, save, rules, and networking logic so EditMode tests can exercise behavior without headset hardware.

- Unity object access stays on the main thread. Background work may prepare pure data only; it must marshal results back to the main thread before touching Unity APIs.
- Every coroutine, `Task`, or async load that can outlive its owner must have an owner-tied cancellation or release path in `OnDisable`/`OnDestroy`. No fire-and-forget gameplay async.
- Do not block gameplay with task `.Result` or `.Wait()` before completion, `Thread.Sleep`, synchronous scene loads, or Addressables `WaitForCompletion()`. Loading flows must surface progress through the startup/loading presenter or an explicit in-world loading state; reading a task result is acceptable only after an explicit completion gate.

Keep presentation responders decoupled from gameplay edits. Use events such as `BlockMutationApplied` for audio, haptics, and VFX.

### Deterministic input wiring

- The Unity Input System catalog is generated deterministically by the bootstrapper: map, action, and binding IDs derive from stable project-owned names, never Unity-generated random IDs. New input actions are added to the bootstrapper catalog, not hand-added in the editor.
- One generated `InputActionReference` asset per project-owned action lives under `Assets/Blockiverse/Settings/InputActionReferences/`. Generated scenes and prefabs reference those asset-owned references for XRI pose drivers, ray interactors, UI input modules, and locomotion readers — never scene-local `InputActionReference` objects or serialized inline `InputAction` instances. (Unity rewrites inline input serialization during import/build/batchmode, producing large phantom diffs.)
- Runtime repair code may create transient fallback references only when repairing live objects; persisted generated assets always use tracked generated references. EditMode tests guard deterministic IDs, reference-asset coverage, and the absence of scene-local references in generated scenes.

### XRI locomotion and gravity

Engine-level traps from the swim work (gameplay rules live in the [survival ruleset](docs/game-design/rulesets/voxel_survival_ruleset.md) §5.6). Each one failed silently before it was pinned by a test; do not relearn them.

- Suppressing gravity needs `TryLockGravity(GravityOverride.ForcedOff)` **and** `gravityProvider.gravityControllers.Add(this)`. The controller list auto-populates exactly once from components already present, so a provider added later is never consulted; `gravityPaused` alone is ignored while no forced lock is held. Every path that stops the suppression must release the lock — leaving the water, locomotion suppression, creative flight, world teardown, `OnDisable` — or the player hangs in mid-air on dry land.
- `TryStartLocomotionImmediately()` returns false once the provider is already Moving. Gating motion on its return value queues motion on the entry frame only, which reads as the player drifting a few millimetres and stopping.
- Mode-gated inputs must be read as **actions**, not through their providers: `jumpProvider` is disabled in Teleport mode, so code reading the provider instead of the jump action can strand a Teleport-mode player (able to descend underwater but not ascend).
- Fluid queries are engine-free voxel reads (`FluidSubmersion`, `FluidLedge`), never physics casts: casts contend with the throttled collider recook queue and disagree with the GPU wave, which is presentation-only. A null world reads as dry and releases every lock — the title screen and world swaps are real states.

### Runtime flow

Boot scene carries the XR rig (with all world-space menus and both controllers' input), a world root (`CreativeWorldManager` + renderer + interaction), and the full network/survival stack â€” so single-player survival and LAN host/join work without scene loads. `BlockiverseMenuController` only routes screens and emits `ActionRequested(actionId)` (constants in `MenuActions`); `BlockiverseWorldSessionController` implements the session verbs (new world from seed text, save/load/continue). Menu flows are specified in `docs/game-design/rulesets/voxel_survival_menus.md`.

### Save format

`<name>.vxlworld/` directory (schema v2): `manifest.json` (pretty-printed, registry hashes), `dimensions/main/` (dimension, environment, containers, `regions/r.<rx>.<rz>.vxlr`), `players/local_player.json`. Regions store **only changed blocks** (delta vs. terrain regenerated from seed) as 16-block sections with string palettes. All writes are atomic (`.tmp` â†’ move/replace; regions dir swap keeps a `.bak` recovery window). Regions also carry an optional per-block `BlockStates` array. Any save whose `schemaVersion` is not the current one fails fast â€” no migrations pre-release. **The approved Alpha 56 fresh-world reset raised `CurrentSchemaVersion` from 1 to 2. Keep it at 2 for subsequent alpha changes. Recreate stale development worlds without migrating them.** See [docs/game-design/rulesets/voxel_save_versioning_schema.md](docs/game-design/rulesets/voxel_save_versioning_schema.md) Â§2.0. Single-player saves live under `Application.persistentDataPath/Saves`; the multiplayer host world is `multiplayer-world.vxlworld`.

## Documentation currency

Two companion projects must stay current alongside this repo:

- **Wiki** (`../Blockiverse-VR.wiki`) â€” the primary source for all user-facing documentation (gameplay mechanics, controls, crafting/survival rules, save format, multiplayer setup, store descriptions, release notes, known issues). The wiki is what players and store reviewers read; it must reflect the shipped state of the game, not aspirational plans.
- **Website** (`../Blockiverse-VR.website`) â€” the public-facing project site; keep store metadata, feature lists, screenshots, and versioning consistent with what is actually in the game.

**When to update:** any change that affects a user-observable behaviour, a publicly documented feature, or a store-submitted artefact warrants a corresponding wiki and/or website update in the same PR or immediately following commit. This includes (but is not limited to):

- New or changed gameplay mechanics, survival rules, crafting recipes, or block/item behaviour
- Save-format version bumps or migration behaviour changes
- Multiplayer session flow changes (hosting, joining, disconnect handling)
- VR comfort, control binding, or locomotion changes
- New store-ready features, screenshots, or release notes
- Changes to the privacy policy or data-use declarations

Changes that are purely internal (refactors, test additions, CI fixes, performance work with no observable behaviour change) do not require wiki or website updates, but use judgement â€” if a performance fix removes a known limitation that appears in the known-issues page, update it.
