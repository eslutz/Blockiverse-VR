# Artwork and game captures

The [English (US) Store draft](https://developers.meta.com/vr/manage/applications/1176905668835795/submissions/1176905695502459/metadata/assets/)
showed Assets complete on December 13, 2026. The files are private draft
materials. Review them against the actual signed candidate before submission.
The [art log](../../content/art/prompt-log.md) records their origin.

## Game images

Each image is a 2560 × 1440 RGB PNG rendered from the player’s eye position in
Unity. The captured view excludes editor overlays, debug text and test controls.
The worlds use in-game blocks and lighting. Camera framing, seeds, builds,
time and weather are controlled. These are desktop renders. Keep performance
and display quality claims out of the caption.

| Order | Image | What to compare in the candidate |
| --- | --- | --- |
| 1 | Willow Quay | A staged Creative settlement viewed across the water. Verify roofs, shoreline and loaded terrain. |
| 2 | Build Table | Survival at a crafting station. Compare the actual recipe, item images and styling. |
| 3 | Meadow Flight | Creative flight above the landscape. Verify terrain and visibility. |
| 4 | Tundra Dive | Swimming below the surface. Compare underwater color, fog and bubbles. |
| 5 | Foxglove Camp | A staged Creative camp. Verify fire, lighting and surrounding materials. |

The optional 360° preview uses a Unity cubemap captured in Willow Quay.
The saved equirectangular source is a 7680 × 3840 JPEG. Check the horizon,
seams, poles and nearby terrain when rotating the preview.

## Identity and covers

| File role | Pixels | Source |
| --- | --- | --- |
| Hero | 3000 × 900 | Illustrated valley |
| Landscape | 2560 × 1440 | Illustrated valley and Blockiverse wordmark |
| Portrait | 1008 × 1440 | Vertical composition of the same setting |
| Square | 1440 × 1440 | Square cover |
| Logo | 2172 × 724 | Transparent wordmark |
| Icon | 512 × 512 | Illustrated capital B |
| Layered tiles | 180 × 180 and 512 × 512 | Separate background and transparent foreground rendered from the [launcher art](../../../Assets/Blockiverse/Art/Sprites/Branding). Check both sizes after saving. |

The artwork illustrates the game. Keep it separate from gameplay evidence.
The private review contains source hashes, the upload images, tile composites
and an offline panorama viewer. The uncut review videos include test setup.

## Gameplay trailer

The private draft retained **Blockiverse-Trailer.mp4** and its landscape
cover after a reload. The video runs 32.4 seconds at 1920 × 1080, 30 fps,
with H.264 picture and 48 kHz stereo AAC. The 24-bit RGB cover is 2560 × 1440.
Check these against the [asset guidelines](https://developers.meta.com/vr/resources/asset-guidelines/)
when replacing the files.

The first 28.8 seconds use 12 normal-speed cuts from two desktop XR Simulator
runs. They show Willow Quay, harvesting, holding, crafting, construction,
flight, swimming and camp at night. The camera uses the player’s left-eye
position and a fixed widescreen field of view. Menu and gameplay sounds
come from the game listener, mixed with the game’s daytime theme. The final
3.6 seconds show the landscape artwork. The private review includes a shot
list, file hash and decode checks. Compare the gameplay with the signed
build before reuse.

For the interaction update, reject any shot that presents the retired HUD,
grip chords or old conversation panel as current. Capture an unobstructed
world view, a readable wrist menu, a visit and a controller hit on an
ordinary signed build. Keep the private pilot, permission prompts, player
identifiers and debug displays out of public media. Recheck the final
screens at headset scale.

## Release comparison

- Check the [name, devices, controls and comfort rating](store-listing.md).
- Verify the five views against a signed release and replace any material
  mismatch. Check safe areas, aspect ratios, small-icon legibility and both
  tile layers with the current dashboard previews.
- Keep development controls, editor chrome, performance counters, credentials
  and accounts out of all Store images. Obtain permission for any participant.
- Retain the approved master files, version, upload record and capture notes.
  File acceptance alone does not constitute a published listing.
