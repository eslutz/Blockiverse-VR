# Meta Quest VRC Checklist (Working Copy)

> Virtual Reality Check (VRC) tracking for store submission. This is an internal working copy —
> always reconcile against the current official Meta VRC guidelines, which take precedence and
> change over time. Mark each item Pass / Fail / N/A with evidence (build, report, or capture).

## Functional

- [ ] App launches to an interactive state without crashing.
- [ ] New worlds and menus use canonical ruleset IDs and labels rather than temporary validation vocabulary.
- [ ] App recovers correctly from headset sleep / proximity-sensor undock.
- [ ] App handles controller disconnect/reconnect gracefully.
- [ ] App exits cleanly and does not hang on quit.
- [ ] For the Functional.2, .3, .9 and .10 review, exercise both hands on
      the wrist, menus, visits and dialogs. Check recovery from tracking
      loss and system overlays, accurate selection, readable prompts,
      saving on exit and absence of stranded controls. Record device results.
- [ ] No placeholder/debug-only UI is visible in the release build (e.g. the performance
      overlay is disabled by default in release).

## Performance

- [ ] Sustains the target frame rate (>= 72 FPS) on Quest 3 and Quest 3S.
      Evidence: `docs/testing/performance/report-YYYY-MM-DD.md`.
- [ ] No extended hitches during normal chunk rebuilds or world generation.
- [ ] Stable performance in a two-player LAN session.

## Comfort

- [ ] Comfort rating in the listing matches in-app behavior.
- [ ] Verify the first-run Teleport or Walk choice, default snap turn, optional
      smooth turning, both stick layouts, seated height reset and recentering.
- [ ] Check gentle swim descent, held swim sprint, assisted bank exit, flight,
      landing and shading. Verify air warnings and damage in automation.

## Tracking & input

- [ ] Uses standard Quest Touch controller bindings.
- [ ] Reach both wrist buttons, Menu and the one-handed stick fallback and every action from
      either selected controller. Check the same dot across gameplay and UI.
- [ ] Grip picks up and mines. Trigger uses and selects. Verify matching
      haptics, both-hand use and zero unintended edits through a panel.

## Audio

- [ ] Audio plays on supported output without clipping.
- [ ] All audio is licensed for commercial distribution. Music is original to the project;
      sound effects are built from third-party recordings under licenses that permit
      commercial use, modification, and inclusion in a shipped game with no attribution
      requirement. Every cue's source and license are recorded in
      `../audio/audio-asset-manifest.md`; `scripts/audio/validate-audio-assets.py` fails
      any committed cue without one.

## Content & legal

- [ ] Art, characters, and music are original. Sound effects use licensed third-party
      recordings — permitted, and recorded in `../audio/audio-asset-manifest.md`.
      No third-party IP is imitated or reproduced.
- [ ] Privacy policy published and linked (see `privacy-policy.md`).
- [ ] Data-use declarations match actual behavior (see `data-and-safety.md`).
- [ ] Age rating questionnaire (IARC) completed.

## Store presence

- [ ] Store listing copy finalized (see `store-listing.md`).
- [ ] Required artwork and screenshots uploaded.
- [ ] Support contact provided.

## Release Packaging

- [ ] Release-signed APK built from trusted `main` history and uploaded to Meta `alpha`
      using `.github/workflows/quest-alpha.yml` after Unity Personal, Android signing,
      and Meta alpha secrets are configured.
- [ ] Beta release promotes the tested Meta `alpha` build to Meta `beta` using
      `.github/workflows/quest-promote.yml`.
- [ ] RC release promotes the tested Meta `beta` build to Meta `rc` using
      `.github/workflows/quest-promote.yml`.
- [ ] Production release promotes the tested Meta `rc` build to Meta `store` using
      `.github/workflows/quest-promote.yml` only after Store submission/review approval.
