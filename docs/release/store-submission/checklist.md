# Store submission checklist

See the [private beta record](../../validation/release-acceptance.md) for the December 13
dashboard evidence and release sequence. A checked item records the draft
review. Recheck the signed build at release.

## Configured

- [x] [Blockiverse listing](store-listing.md) with Eric Slutz as developer
  and publisher, Early Access enabled, Quest 3 and 3S, Touch controllers,
  player modes, conservative comfort rating and reviewer notes.
- [x] [Store artwork](screenshots.md), five gameplay screenshots, both sizes
  of the layered tile and the Willow Quay 360° preview accepted in the draft.
- [x] Active User ID, User profile, User age group and Avatars grants.
- [x] Encrypted reporting form configured. Review reports in the dashboard.
- [x] Private Beta with link access off, latest version required and build
  notifications enabled. No members or current build.
- [x] Protect main, required Actions checks, protected deployments and
  environment reviewers for Beta, RC and Store.

## Before external beta

- [ ] Review [data disclosures](../privacy/data-and-safety.md), verify the December 14 privacy and support pages against the signed build, confirm support delivery and assign regular monitoring of reports.
- [ ] Review the candidate diff, assets, large files and Unity metadata.
  Repeat [CI](../../../.github/workflows/quest-ci.yml) and the
  [full test suites](../../validation/README.md) against a clean revision.
- [ ] Obtain authorization to integrate on main. A push there triggers the
  [release-signed Alpha upload](../../../.github/workflows/quest-alpha.yml).
  Confirm the new version code, signing identity, package, device list,
  permissions, security screens and build ID.
- [ ] Address the device checks below. With approval,
  [promote the tested build](../../../.github/workflows/quest-promote.yml)
  from Alpha to Beta. Confirm the same build ID before enrolling testers.
  Check the [private Beta notes](../release-notes/beta.md) against that build
  before sending. Use the [release template](../release-notes/template.md) for
  future updates.
- [ ] Keep [#317](../../planning/active/quest-social-sessions.md) off in the initial build.
  For a later invitation build, confirm Meta approval of the [submitted requests](../compliance/meta-access-review.md) and a reviewed destination. Validate both devices before enabling the picker.

## Quest 3 and 3S release checks

- [ ] #320 Complete a session using only the left controller, then only the right.
  Verify seated and standing reach, both wrists, Trigger use on both hands,
  Grip mining, Swing, one-controller mode, Talk, building, flight and tracking
  recovery. Check the signed build against the [paired walkthrough](../../validation/quest-walkthrough.md).
- [ ] #340 Capture CPU and GPU frame times with the Mirror Pane visible and hidden
  in solo and multiplayer. Check stereo framing and the signed-in full-body avatar.
- [ ] #291 Confirm eligible personalized hands, mirror, remote model, late join,
  reconnect, fallback and suspend or resume on the signed application.
- [ ] #338 Follow the hardware checklist, including comfort, audio, thermal,
  performance, save recovery and actual network discovery.
  Attach [performance evidence](../../validation) for the candidate.

## Before public Store review

- [ ] Obtain owner decisions on listing type, pricing, territories and timing.
  Revisit positive ownership denials before enabling paid access.
- [ ] Complete IARC and content review, advertising declaration, audience and
  data handling responses. Review [VRCs](../compliance/vrc-checklist.md) and the public URLs.
- [ ] Compare the signed application with all draft art, claims and controls.
  Replace inaccurate media. A trailer is optional.
- [ ] With separate authorization, promote the same tested artifact through RC
  and the Store environment gate. Verify the production draft build attachment
  and reviewer instructions. Submission and publication are separate decisions.
