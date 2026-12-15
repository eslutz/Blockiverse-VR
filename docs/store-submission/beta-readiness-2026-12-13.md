# Blockiverse private beta readiness

Reviewed December 13, 2026, with a December 14 access update. The private
Beta channel is configured and empty.
The next distribution step is a **new signed Alpha from a reviewed revision**.
The November Alpha predates this work. The local development APK is for
inspection only. Meta has activated Deep Linking and Invites. The co-op
destination remains a draft. No build was uploaded, testers invited or
store listing published.

## What is ready

| Area | State verified in the developer accounts |
| --- | --- |
| [GitHub rules](https://github.com/eslutz/Blockiverse-VR/settings/rules/16809454) | Protect main is active with zero bypass actors. Linear history, a pull request, resolved reviews, up-to-date `Repository checks` and `Unity validation` from GitHub Actions are required. The rule blocks deletion and force pushes. It requires zero approving reviews. |
| [Deployment environments](https://github.com/eslutz/Blockiverse-VR/settings/environments) | All four Meta environments require protected branches. Only main was protected at inspection. Beta, RC and Store require reviewer `eslutz`, with self-approval allowed. Alpha runs automatically on main. |
| [Code scanning](https://github.com/eslutz/Blockiverse-VR/security/code-scanning) | GitHub default CodeQL is configured weekly for Actions, C# and Python. GitHub returned zero open code scanning, Dependabot or secret-scanning alerts. The scan does not cover all local changes. |
| [Application](https://developers.meta.com/vr/manage/applications/1176905668835795/) | Blockiverse, app ID `1176905668835795`, package `dev.ericslutz.blockiversevr`. The organization is verified. The Store listing has not been released. |
| [Access](https://developers.meta.com/vr/manage/applications/1176905668835795/requirements/) | User ID, User profile, User age group and Avatars active. Keep Mixed Ages, entitlement and live eligibility checks. A portal grant cannot establish rendering on a particular account. |
| [Existing Alpha](https://developers.meta.com/vr/manage/applications/1176905668835795/builds/1517545628105129/) | November 30, `0.1.0-alpha.run39.1.3dc2c50`, version code 218249533. It declared additional devices and microphone permission. Keep it out of this beta. |
| [Private Beta](https://developers.meta.com/vr/manage/applications/1176905668835795/release-channels/1412799647250468/settings/) | Email invitations only, 200-user limit, URL access disabled. Require latest build and notify enrolled testers of each new build are on. Zero members. RC and Production were also empty. |
| [User reporting](https://developers.meta.com/vr/manage/applications/1176905668835795/platform-services/user-reporting/) | Encrypted platform form enabled for seven categories. Developer access is restricted. Monitor the reporting inbox. Email notification for Beta builds is a separate feature. |
| [English (US) Store draft](https://developers.meta.com/vr/manage/applications/1176905668835795/submissions/1176905695502459/metadata/) | Meta marks Name, Categorization, Specs, Details and Assets complete. Blockiverse, Eric Slutz, Early Access, Quest 3 and 3S, Touch, sitting and standing, Intense. [Copy and settings](store-listing.md) · [art, captures and trailer](screenshots.md). |

## What the first testers can use

The [private Beta notes](beta-release-notes.md) include short channel copy
and a first session guide. They have not been sent to testers.

Use Touch controllers to play Survival or Creative. Glide is the initial
locomotion mode. Teleport and comfort options are in Settings. Survival offers
swing mining and a timed Trigger alternative. The Light and Dark journal
themes are independent of time of day.

One nearby guest can join a player-hosted world by discovery or direct address.
The host owns the save. All peers and dedicated servers need matching game
versions, registries and **protocol 6**. Voice is external Quest party chat.
If a personalized model is unavailable, the local player can see their
hands. A peer with a fresh pose appears as a tracked block character.

Keep `BLOCKIVERSE_QUEST_INVITES` off. The [owner review](meta-access-review.md)
contains the request wording for Deep Linking and Invites and the proposed
`blockiverse_coop` destination. Meta showed both features as **Active** on
December 14. The destination remains unsubmitted. The feature is independent of
[release channel invitations](https://developers.meta.com/vr/resources/publish-release-channels-add-users/).
Onboarding testers does not require enabling the optional platform picker.

## Evidence from this checkout

| Area | What was checked |
| --- | --- |
| Gameplay | Eight desktop sessions passed 602 checks with 236 UI inputs. Recorded Boot, new worlds, both modes, journal themes and focus, gathering, holding, dropping, pickup, crafting, tool use and wear, storage, damage, healing, death, respawn, building, flight, comfort settings and Continue. Checked the position on disk against the paused and resumed player. The [two-world rerun](../testing/quest-modernization.md#crafting-across-worlds) verified the crafting message fix. Controlled damage and authored fixtures are marked in the review. |
| Swing and sound | A second Boot recording follows four direct hand contacts to a Branchwood Log, the switch to Trigger, another harvest, a six-plank craft and round-trip storage. All 38 checks passed. All 66 interaction events in this recording matched audio in the game listener and the exported MP4. The [score](../audio/audio-asset-manifest.md) covers 31 new cues, 18 heard in this session. |
| Grove | The [local art and gameplay review](../testing/grove-art-review.md) adds a first-person Boot recording with scripted controller poses. The player places the last Glowwick and Lumen Lamp using grip and trigger. The desktop checks also cover stacked snow, flare expiry after a late join, fluid height and drainage, and restoring saved pack preferences. Include this work in a tested revision before relying on the results for Beta. |
| Environment | [Desktop scenarios](../testing/quest-modernization.md) cover surface and step timing, weather, transitions, water, heat, cold, day and night, overlapping audio and teardown. Retain Quest audio and comfort checks. |
| Multiplayer | Two separate Boot profiles joined through loopback. The first replay found that the guest could load under the wrong game mode. Protocol 6 now carries the authoritative world mode. The [two-editor replay](../testing/quest-modernization.md#two-boot-instances) checks both joins, pose and fallback, late edits, two guest swings for one harvest, drop, recovery, placement, shutdown and reopening the saved world. Swing tests check per-hand tracking, clearance, cadence, duplicates, tool integrity and one commit. A [shared building run](../testing/quest-modernization.md#co-op-building-and-avatar-handoff) replaced the visible capsule with one tracked character and verified four new blocks after reopening. |
| Avatar control | A native generic model produced first-person and mirror pixels on Windows. Hiding and restoring the model was checked. The clean Vulkan build checks both avatar shaders and packed variants. Personalized account rendering remains open under [#291](https://github.com/eslutz/Blockiverse-VR/issues/291). |
| Unity and Android | All 2,138 EditMode and 244 PlayMode tests passed with zero skips. The title check covers an access failure, save-error precedence and continued local play. The [Android profile](../testing/quest-modernization.md#android-diagnostic-collection) now disables Unity diagnostics before the build. The clean ARM64 Vulkan APK passed local signature and archive checks. Inspection found the two intended network permissions, Quest 3 and 3S, all 21 required URP resources, 53 bundles and no editor markers in 165 player files. The local development code 209332236 is below the existing Alpha. |
| Release controls | The [test guide](../testing/README.md) and [Quest validation record](../testing/quest-modernization.md) describe how to repeat the checks. Keep generated evidence private. No test represents a signed, distributed Quest build. |

## Remaining sequence

1. **Reconcile the public disclosures.** Recheck the December 14 publication of the
   [privacy and support changes](privacy-policy.md) separately. Verify the
   support mailbox and who monitors encrypted reports. Review the
   [data map](data-and-safety.md). Keep the optional invitation path disabled
   until [#317](https://github.com/eslutz/Blockiverse-VR/issues/317) passes.
2. **Review and integrate the candidate.** Include Unity metadata, packages,
   new assets and large-file objects. Exclude local settings, build credentials
   and test output. The CI check flags the Pipeline package and desktop XR
   Operator registration in player inputs. Use a clean checkout of the actual revision to rerun
   [Quest CI](../../.github/workflows/quest-ci.yml) and the
   [full Unity suites](../../scripts/unity/run-tests.sh). Retain the commit,
   test XML and build logs. A merge to main starts
   [Quest Alpha](../../.github/workflows/quest-alpha.yml). Obtain release
   authorization before merging.
3. **Inspect the signed upload.** Verify that the existing signing key works
   and the version code exceeds every previous upload. Check the release
   manifest and processed device list, ARM64, package identity, permissions,
   catalog and held-item bundles, certificate fingerprint, SHA-256 and Meta
   security results. Record the new Meta build ID. Secret names and local
   development signing do not prove production signing.
4. **Keep physical checks on the release checklist.** The [release checks](checklist.md)
   include [#338](https://github.com/eslutz/Blockiverse-VR/issues/338),
   controller reach and comfort, signed-in avatars, performance and audio.
   They were outside this pass. Separate machines are needed to establish
   real LAN discovery and behavior under network loss.
5. **Promote the tested build with approval.** Use
   [Quest Promote](../../.github/workflows/quest-promote.yml) on main,
   select Alpha to Beta, and supply the **new Meta build ID**. Confirm Beta
   resolves to that same artifact and the invite controls are available.
   Send invitations only to the approved list and verify enrollment and
   update behavior. Keep the last tested build ID for rollback.
   [Meta release channels](https://developers.meta.com/vr/resources/publish-release-channels/)

## Public Store work

Keep Early Access on for the first submission. Pricing, listing type, launch
timing and final territories remain owner decisions. Complete the IARC
questionnaire or attach a valid certificate, review advertising and
data declarations, attach the reviewed binary and confirm the applicable
[Quest requirements](https://developers.meta.com/horizon/resources/publish-quest-req/).
If selling access, resolve the treatment of confirmed entitlement denial
separately from temporary service loss. Submission and publication require
separate approvals. Private testing does not require publishing a Store page.
