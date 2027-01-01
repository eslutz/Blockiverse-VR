# Branching And Release Model

Blockiverse VR uses trunk-based development.

- `main` is protected and always releasable.
- `main` protection is managed with a repository ruleset, not classic branch protection.
- Work happens in short-lived `feature/*`, `fix/*`, `chore/*`, `spike/*`, and `hotfix/*` branches only.
- Production releases are created from builds that originated from trusted `main` history and were intentionally promoted through the Meta release channels.
- There is no long-lived `develop` branch.
- There are no long-lived release branches.
- GitHub should automatically delete head branches after pull requests merge.

For the [Alpha 56 candidate](../game-design/player-capabilities.md) use one integration
PR, the complete licensed validation receipt and final review before merge.
A push to main triggers the signed Alpha automatically. Verify its commit,
version code, signing identity, APK hash and upload receipt before installing
that artifact. Do not dispatch another upload for the same change. Keep
physical Quest checks and the private pilot refresh after the verified
release. The separate pilot uses the exact released main commit and retains
its application ID and signer.

Release channels use SemVer-derived Android `versionName` values.
`ProjectSettings/BlockiverseVersion.txt` is the SemVer base version source; see
[ADR 0005](../architecture/decisions/0005-release-versioning.md).

| Workflow | Trigger | Purpose | Meta credentials |
|---|---|---|---|
| `quest-ci.yml` | Pull requests and manual dispatch | Check repository conventions and Unity project inputs | No |
| `quest-alpha.yml` | Pushes to `main` and manual trusted dispatch | Build a release-signed Quest APK and upload it to Meta `alpha` | Yes, `meta-alpha` |
| `quest-promote.yml` | Manual dispatch only | Promote a selected Meta build ID through `alpha -> beta`, `beta -> rc`, or `rc -> store` | Yes, destination environment |
| `server-release.yml` | `server-v*` tags and manual trusted dispatch | Build the Linux dedicated server, publish the archive to a GitHub Release, and push the container image to `ghcr.io` | No |
| [`steam-private.yml`](../../.github/workflows/steam-private.yml) | Manual dispatch on protected `main` | Validate a Windows client ZIP or upload it unassigned for private Steam testing | No |

Use the [private Steam checklist and runbook](steam-private.md) for the Windows
client. Steam branch assignment is manual. The offline checks need no Steam account.

`server-release.yml` is a separate distribution lane for self-hosted servers. It must not
publish to Meta or receive Meta secrets, it needs `packages: write` permission for `ghcr.io`,
and it must build the server exactly once — the release archive and the container image are cut
from the same build artifact so the two can never drift. See
[ADR 0007](../architecture/decisions/0007-self-hosted-dedicated-server.md); the compiled server is distributed under
the grant in [LICENSE.md](../../LICENSE.md) and [SERVER-EULA.md](../../SERVER-EULA.md).

`quest-ci.yml` must not publish to Meta or receive Meta secrets. `quest-alpha.yml`
is the only workflow that builds and uploads a new Meta channel APK. It uses
Unity Personal activation through GameCI and release signs with the stable
Android package name and release keystore. `quest-promote.yml` must not rebuild:
it moves the explicitly provided Meta build ID to the next channel.

Meta channel progression is:

```text
alpha -> beta
beta -> rc
rc -> store
```

All four Meta environments require protected branches. Launch the workflows
on protected `main`. The Alpha workflow verifies that the selected revision
belongs to the triggering commit's history before it uses any signing material.
Alpha publishes automatically on a push to main. Beta, RC and Store each
require an environment approval from the owner. This is separate from PR review.

Alpha uses workflow-level GitHub Actions concurrency with
`cancel-in-progress: false` so a newer Alpha build/upload run cannot overtake a
running Alpha build/upload run. GitHub Actions keeps at most one pending run for
a concurrency group; that is an intentional simplification tradeoff.

The `main` ruleset must require the GitHub Actions checks `Repository checks`
and `Unity validation`, require
branches to be up to date before merge, require linear history, require
conversation resolution, and block force pushes and branch deletion. Do not
require approving reviews or CODEOWNERS review while Eric is the only human
maintainer.

Pull requests should link a GitHub issue when active issue tracking exists.
Otherwise, link the relevant execution-plan section or ruleset; GitHub issues
and projects are workflow aids, not the canonical roadmap.
