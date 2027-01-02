# Private Windows delivery on Steam

**Start here** — Use [offline checks](#offline-checks) while waiting for Valve.
Do not repeat registration or payment. Keep the partner's onboarding status
and documents private. Leave Steam login, preview, upload and assignment until
approval. Use the local SteamCMD route for the first controlled delivery.

**Windows dependency** — The source commit must include
`scripts/unity/build-windows-client.py`, `scripts/unity/stage-native-client.py`
and `BlockiverseBuildSmoke.BuildWindowsClient` in the Editor assembly. Build
the Windows x64 Mono client from that clean commit with a fresh staging project.
The input is the packager's player ZIP with `BuildInfo.txt` at its root. Its
first four fields must be source revision, working tree inputs modified
(`no`), staged inputs SHA-256 and executable (`Blockiverse.exe`). Never feed
Steam an installer, an installer archive or a ZIP of a retained development tree.
Builds made with modified inputs qualify for offline inspection only.

**Boundary** — One Blockiverse App ID. One Windows x64 client depot for now.
SteamPipe uploads an **unassigned** build. An operator checks the manifest and
assigns it to password-protected `alpha`, `beta` or `rc` in Steamworks.
Neither template contains `SetLive`. Never select default, publish a store page,
release the game, enable public signups or change Meta channels in this procedure.

## One-time owner checklist

- [ ] Confirm [Steam Direct registration](https://partner.steamgames.com/doc/gettingstarted/onboarding)
  and identity document submission privately.
- [ ] Verify the existing [USD 100 Steam Direct fee](https://partner.steamgames.com/doc/gettingstarted/appfee)
  receipt for Blockiverse. One app credit covers all platforms and branches.
- [ ] Await Valve's decision. Resolve outstanding identity, agreement, tax or
  banking requests in Steamworks. After approval the paying account checks
  for an existing app and activates the existing credit if still unused.
  Record the assigned App ID privately. No extra credit per OS or branch.
- [ ] In **Edit Steamworks Settings → Installation → General Installation**, set
  a stable install folder such as `Blockiverse`. Add a Windows 64-bit launch option
  for `Blockiverse.exe` relative to the install root, with no arguments. Check the
  path against the staged files.
- [ ] In **SteamPipe → Depots**, inspect the existing depot before adding one.
  Set the Windows client depot to Windows and the matching architecture, all
  languages unless content requires otherwise. Record its actual depot ID.
  Never derive one ID from another. Review the pending changes on **Publish**,
  then publish only these Steamworks installation and depot settings. Stop if
  unrelated changes are pending. This configuration step does not release the game.
- [ ] Open the app's associated packages and select **Developer Comp**. Check
  **Depots Included → Add/Remove Depots**. Confirm the app and Windows depot
  are granted to the intended developer testers. Verify the build account has
  the needed access too. See [Valve's upload setup](https://partner.steamgames.com/doc/sdk/uploading).
- [ ] In **SteamPipe → Builds → Create new app branch**, create `alpha`, `beta`
  and `rc` (release candidate). Set a **different password at creation** for
  each. Verify protection before any assignment. Keep passwords in the team
  password manager and share only the selected code with authorized testers.
  Never put codes in a VDF, build description, issue, workflow input or log.
- [ ] A branch password unlocks a branch for a licensed user. It grants no
  license by itself. Start with Developer Comp accounts. Additional testers
  require a separately approved [testing entitlement](https://partner.steamgames.com/doc/store/testing).
  [Steam Playtest](https://partner.steamgames.com/doc/features/playtest) has its
  own App ID and is outside this single-app plan.

### Build account and Steam Guard

Create a dedicated non-admin Steam account. Grant only **Edit App Metadata**
and **Publish App Changes To Steam** for Blockiverse. Keep Steam Guard enabled.
Do not use the owner's personal client login. Follow [Valve's CI instructions](https://partner.steamgames.com/doc/sdk/uploading)
with the current Steamworks SDK's `tools\ContentBuilder\builder` in a private,
access-controlled directory outside the repository, runner workspace and depot.

1. Set the local `STEAM_BUILDER` environment variable to that absolute builder
   directory. Run `steamcmd.exe` there once to bootstrap it and quit.
2. In an interactive private console start SteamCMD there, type `login` followed
   by the build account name, then respond to the password and Steam Guard prompts.
   Check `info` for the connected user and type `quit`. Verify a second login
   using the account name alone. Never put passwords or codes on the command line.
3. Treat `config\config.vdf` as a bearer secret. Preserve the updated file
   between runs, including after a successful login. Restrict the whole builder
   directory to the runner identity and administrators. Never commit it, cache
   it in Actions, upload it as an artifact or print its contents. The automation
   uses this saved login and has no password or one-time code fallback.
4. On expiration, stop uploads and repeat interactive authorization. On suspected
   exposure, revoke the session, rotate affected secrets, replace the runner
   and reauthorize. A private branch password is separate from Steam Guard.

## Offline checks

Use Python 3.11+ from the repository root. No SDK, network, IDs or credentials
are needed for the tests. The optional second command accepts an existing
packager ZIP and a **new** destination. Use a fresh directory for each attempt.

```powershell
python -B scripts/steam/test_steampipe.py
python -B scripts/steam/steampipe.py Builds/WindowsDevelopment.zip .tmp/steam-check
```

Plain staging is inspection only, even if IDs exist. It hashes the ZIP,
unpacks the player to `content/`, and writes a sorted file manifest beside it
as `payload.sha256`. Each line contains the file SHA-256 and relative path.
The SHA-256 of that manifest identifies the exact install tree, including
`SteamBuild.txt`. Repeat with a new path and the same ZIP and branch to compare
the hashes. No Python staging command authenticates or starts SteamCMD.
Discard a failed staging directory, never reuse it.

## Prepare and test a candidate

1. For local testing leave both Steam ID variables unset. Once approved, set
   `STEAM_APP_ID` and `STEAM_WINDOWS_DEPOT_ID` from the published configuration
   for preview. Cross-check the depot OS and ownership manually. With both
   IDs set, `--candidate` also renders a preview VDF. A partial pair fails.
2. Select a trusted clean `main` revision with Git LFS populated and the
   Windows packager present. Follow [local validation](../validation/README.md)
   including `scripts/unity/run-tests.sh` for EditMode and PlayMode. Check for
   Unity-generated changes before building. Use the pinned Unity editor with
   Windows Mono support. Use fresh paths for the ZIP, player and preview.
   Leave out `--native-project` so the packager stages a fresh project.

   ```powershell
   $ErrorActionPreference = 'Stop'
   $revision = git rev-parse HEAD
   if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the source revision' }
   python -B scripts/unity/build-windows-client.py Builds/WindowsDevelopment/Blockiverse.exe
   if ($LASTEXITCODE -ne 0) { throw 'Windows build failed' }
   $zip = (Resolve-Path Builds/WindowsDevelopment.zip).Path
   $digest = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
   python -B scripts/steam/steampipe.py $zip .tmp/steam-preview --candidate --branch alpha --sha256 $digest
   if ($LASTEXITCODE -ne 0) { throw 'Candidate staging failed' }
   $payload = (Get-FileHash .tmp/steam-preview/payload.sha256 -Algorithm SHA256).Hash.ToLowerInvariant()
   ```

3. Review the generated `content` tree. Only this directory maps to the
   install root. The packager excludes Unity's do-not-ship folders. Staging
   also drops PDBs, replaces the path-bearing `BuildInfo.txt` with
   `SteamBuild.txt`, and strips host IP entries from `boot.config`. The
   receipt records the base version, intended branch at build time, commit,
   input fingerprint and **source ZIP** digest. It does not report the current
   Steam branch or Valve BuildID. Verify the clean commit and review the
   contents for secrets. Verify who supplied the ZIP independently of the checksum.
4. Only after the candidate checks pass, run **the staged player** in a
   disposable Windows user profile or test VM. Use new worlds. The development
   smoke route creates a slot in the active profile, so a different working
   directory alone is insufficient. Use a focused window. Run one mode at
   a time, checking the separate log for a successful save and reopen.

   ```powershell
   $exe = (Resolve-Path .tmp/steam-preview/content/Blockiverse.exe).Path
   foreach ($mode in 'creative','survival') {
       $log = Join-Path $PWD ".tmp/steam-preview/$mode.log"
       $player = Start-Process -FilePath $exe -WorkingDirectory (Split-Path $exe) -Wait -PassThru -ArgumentList "-blockiverseDesktopSmoke $mode -logFile `"$log`""
       if ($player.ExitCode -ne 0) { throw "Player failed in $mode" }
   }
   python -B scripts/steam/verify_install.py .tmp/steam-preview/content --payload-sha256 $payload
   ```

   Check controls, save and reopen in both modes. Record both hashes, the
   commit, input fingerprint and results. Stop if the staged tree changed.
   Keep this development build with diagnostics restricted to trusted testers.

## First Windows upload via SteamCMD

Perform these steps only after private upload approval. Use the authorized
builder. Set `STEAM_BUILD_ACCOUNT` locally to the build account name.
If the candidate was tested without IDs, restage it under a new path with both
IDs, `--candidate --sha256 $digest --payload-sha256 $payload`. Adjust the
preview path below. Confirm `Preview "1"` and the single Windows depot.
From the same PowerShell session, run the SteamPipe preview first. This step
contacts Steam for authentication. Valve's preview creates logs and a manifest
without uploading the depot.

```powershell
$cmd = Join-Path $env:STEAM_BUILDER steamcmd.exe
$preview = (Resolve-Path .tmp/steam-preview/app_build.vdf).Path
& $cmd +login $env:STEAM_BUILD_ACCOUNT +run_app_build $preview +quit
if ($LASTEXITCODE -ne 0) { throw 'SteamPipe preview failed' }
```

Check `.tmp/steam-preview/output` and the file mapping. Stop on any prompt,
unexpected depot or extra files. For an approved upload, generate new VDFs
from the same reviewed ZIP.

```powershell
python -B scripts/steam/steampipe.py $zip .tmp/steam-upload --branch alpha --sha256 $digest --payload-sha256 $payload --prepare-upload $revision
if ($LASTEXITCODE -ne 0) { throw 'Upload staging failed' }
git diff --no-index --quiet -- .tmp/steam-preview/content .tmp/steam-upload/content
if ($LASTEXITCODE -ne 0) { throw 'Staged trees differ' }
```

Check `Preview "0"`, the single Windows depot and the absence of `SetLive`.
Only after review, run the upload from the project root.

```powershell
$upload = (Resolve-Path .tmp/steam-upload/app_build.vdf).Path
& $cmd +login $env:STEAM_BUILD_ACCOUNT +run_app_build $upload +quit
```

Record the Steam BuildID and Windows manifest ID in **Builds**. If SteamCMD
times out or reports an ambiguous result, check Builds before retrying.
Keep raw logs private. Choose either this upload or Actions for a given ZIP.

## Manual GitHub Actions alternative

[Steam private Windows](../../.github/workflows/steam-private.yml) runs only by
manual dispatch on protected `main`. The default **dry-run** with an empty
digest runs offline contract tests on GitHub's runner. No environment, ZIP,
Steam account or Windows machine is needed for that check.

For candidate runs, provision the following separately. This repository is
public and personally owned. A runner label cannot isolate it from arbitrary
PR jobs. Never register a machine with private data or a saved login. Use
the local SteamCMD procedure if disposable isolation is unavailable.

- Create a `steam-private` GitHub environment restricted to protected `main`.
  Require operator review before releasing secrets. Set environment variables
  `STEAM_APP_ID` and `STEAM_WINDOWS_DEPOT_ID` from the portal, and the environment
  secret `STEAM_BUILD_ACCOUNT` to the dedicated username. Store no Steam
  password, login token, Guard code, branch passwords or Meta credentials there.
- Use a fresh isolated Windows x64 VM with PowerShell 7, Git and Python 3.11+,
  no private network access, host shares or prior runner state. Register a
  [one-job runner](https://docs.github.com/en/actions/reference/runners/self-hosted-runners#ephemeral-runners-for-autoscaling)
  with `--ephemeral` and the `blockiverse-steam-ephemeral` label. Confirm
  registration is ephemeral. Destroy the VM after one job, including failure
  or interruption. Do not reuse a development machine or a persistent runner.
- Use a short runner work path. For example, place the work directory at
  `C:\sp\_work`. Some Unity asset paths already use 144 characters.
  Staging rejects a full path of 260 or more UTF-16 code units so SteamCMD
  won't silently miss a file. Use a short local preview path too.
- Preconfigure only absolute paths for `STEAM_BUILDER` and `STEAM_WINDOWS_INBOX`
  outside the workspace. Keep their private contents detached. During the
  ten-minute wait, independently verify in GitHub Actions that **this exact VM**
  is running the reviewed `steam-private.yml` candidate job on the intended
  protected main SHA. If another job claimed it, discard the VM immediately.
  Never rely on a console message alone. For upload only, attach the private
  authorized builder first. Transfer the reviewed ZIP last to the inbox as
  `<lowercase SHA-256>.zip` by atomic rename or mounting a prepared volume.
  The job never runs the player or rebuilds it. Preserve the refreshed builder
  login securely and detach the private volumes before discarding the VM.
- Run **dry-run** with `zip_sha256`, `payload_sha256` and `alpha` to check
  the reviewed ZIP directly. This reuses the original packager artifact
  without extracting and re-zipping it for transfer. It makes no Steam call.
  For **upload**, require both digests and approve the commit, app and Windows
  depot. Both modes check the receipt against the checked-out revision and
  require the committed packager. A moving main requires
  a fresh candidate. The job uses temporary staging, omits SteamCMD output
  from Actions and serializes uploads. Inspect the runner after interruption
  for leftover files. Confirm the BuildID in Steamworks independently.

## Assign, install, upgrade and roll back

1. In **SteamPipe → Builds**, find the recorded BuildID and compare depot
   manifests against the destination's current build. Save the previous
   BuildID and manifests for rollback. Confirm the target is password-protected
   `alpha`. Choose **Set build live for branch → alpha → Preview Change**.
   Stop if default or any other depot would change or disappear. Only then
   choose **Set Build Live Now** for alpha. Verify the resulting branch row.
2. For **A**, use a clean Windows test machine or empty Steam installation
   folder. With an entitled tester account, open **Steam Library → Blockiverse →
   Properties → Game Versions & Betas**. Enter the private access code, unlock
   and select `alpha`, then install. Confirm
   the [branch indicator](https://partner.steamgames.com/doc/store/application/branches),
   installed BuildID (Properties → Updates or the local app manifest),
   `SteamBuild.txt` and executable location. Verify the files as below.
   Start via **Play** and repeat
   the staged smoke tests. For missing content check license, package depots,
   OS filters, published launch settings and branch assignment.
3. Prepare and preview a second distinct clean build **B**. Back up isolated
   test saves. Stay opted into alpha,
   exit the game, assign the new reviewed build and let Steam update in place.
   Confirm B's BuildID, receipt and files, launch and reopen a compatible save.
4. To roll back, preview the previous known-good BuildID on the **same private
   branch**, checking every manifest again, then assign it. Confirm Steam
   returns to A's BuildID, manifest and exact files. Launch A again.
   A binary rollback does not restore saves. Use backups or fresh worlds.
   For the first build there is no predecessor. Stop testing if it fails.
   Never use default as a fallback.

For **each** leg record the date, tester, commit, source ZIP digest, reviewed
payload digest, Steam BuildID, Windows manifest ID, launch and save results.
Before launching, open **Properties → Installed Files → Browse**. Set
`$installed` to the displayed install directory and `$payload` to the
original reviewed hash for A, B or A respectively, from outside that directory.

```powershell
python -B scripts/steam/verify_install.py $installed --payload-sha256 $payload
if ($LASTEXITCODE -ne 0) { throw 'Investigate missing, changed or extra install files' }
```

Do not mark private delivery verified until **clean install A → in-place
update B → rollback A** all pass. Leave any further assignment, including a
return to B or promotion of a tested BuildID to beta or rc, for explicit review.

When native Linux/SteamOS (including Steam Deck) and macOS clients are ready,
give each its own OS-filtered depot and launch option under this same app,
publish the configuration and add the depots to Developer Comp. A dedicated
server is not a Linux player. Keep this workflow Windows-only. Before any
multi-OS assignment or rollback, explicitly retain the other platforms'
approved manifest IDs. If the preview cannot preserve them, stop and prepare
a combined build with those exact manifests under separate review.
