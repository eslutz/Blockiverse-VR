# Audio Asset Manifest

**Generated file — do not edit by hand.** Regenerate with `python3 scripts/audio/make-audio-docs.py`.

Every sound in Blockiverse VR, what triggers it, where it came from, and under what license. This is the provenance record required by [`voxel_audio_vfx_ruleset.md`](../rulesets/voxel_audio_vfx_ruleset.md) §7 — a committed cue with no row here fails `scripts/audio/validate-audio-assets.py`.

Music, classic block cues, the bandage, the snow gusts, the quench hiss, falling liquids, Field Journal interactions and incidental village calls are project originals under the [repository license](../../LICENSE.md). Apart from the fire recordings below, other cues are edited from licensed third-party recordings by `scripts/audio/build-audio-assets.py`, driven by `scripts/audio/audio-manifest.json`. Raw source bundles are staged outside the repository and are never committed.

## Sources

| Pack | License | Commercial use | Modification | Attribution |
|---|---|---|---|---|
| Kenney — Impact Sounds | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | Yes | Yes | Not required |
| OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | Yes | Yes | Not required |
| Sonniss GDC 2019 Game Audio Bundle | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | Yes | Yes | Not required |
| Sonniss GDC 2020 Game Audio Bundle | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | Yes | Yes | Not required |
| Sonniss GDC 2026 Game Audio Bundle | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | Yes | Yes | Not required |
| Blockiverse VR (original) | All Rights Reserved | — | — | — |

### License restrictions

- **Creative Commons Zero 1.0 Universal** — None.
- **Sonniss #GameAudioGDC Bundle Licensing Agreement** — No resale as-is; no authorship claim on the original recordings; no use for training artificial intelligence technologies.

Terms were verified at each original provider rather than from search results or a mirror. Attribution is not required by any source used; this record exists for provenance.

## Original project audio

| Cue | Trigger | Provenance | Length | Channels |
|---|---|---|---|---|
| `music_menu` | Title and pause menus | Original — `scripts/audio/generate-audio.py` | 36.00s | mono |
| `music_day` | Daytime music bed | Original — `scripts/audio/generate-audio.py` | 32.40s | mono |
| `music_night` | Nighttime music bed | Original — `scripts/audio/generate-audio.py` | 35.20s | mono |
| `music_cave` | Underground music bed | Original — `scripts/audio/generate-audio.py` | 35.00s | mono |
| `bandage` | A field bandage is applied | Original — `scripts/audio/generate-audio.py` | 0.68s | mono |
| `waterfall_loop` | Freshwater or brine cascading onto an exposed surface | Original — spatial wash in `generate-cascades.py` | 21.00s | mono |
| `emberfall_loop` | Falling Emberflow landing nearby | Original — viscous bubbles and hiss in `generate-cascades.py` | 19.00s | mono |
| `quench` | Freshwater cools nearby Emberflow | Original — steam and bubbles in `environment_score.py` | 0.91s | mono |
| `snow_wind_loop` | Snowfall and blizzards | Original — gusts and ice grains in `environment_score.py` | 26.00s | stereo |
| `classic_block_break` | Block break, Classic Block Sounds enabled | Original — `scripts/audio/generate-audio.py` | 0.28s | mono |
| `classic_block_place` | Block place, Classic Block Sounds enabled | Original — `scripts/audio/generate-audio.py` | 0.20s | mono |

## Fire recordings

These finished edits use [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) Freesound HQ MP3 previews. Preserve the shipped WAVs during pack and synthesis rebuilds. The manifest records SHA-256 digests for these edits. Logs combines three filtered, crossfaded recordings. Glowwick uses eight soft crackles over a faint flame. Each spark is an individual trimmed and faded transient.

| Cue | Sources | Length | Channels |
|---|---|---|---|
| `campfire_loop` | [TheWoodlandNomad](https://freesound.org/people/TheWoodlandNomad/sounds/363093/), [Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/800660/), [FunWithSound](https://freesound.org/people/FunWithSound/sounds/588401/) | 28.00s | stereo |
| `torch_loop` | [Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/800660/), [myLoop](https://freesound.org/people/myLoop/sounds/852107/) | 18.00s | mono |
| `ember_pop_01` | [FunWithSound](https://freesound.org/people/FunWithSound/sounds/588401/) | 0.22s | mono |
| `ember_pop_02` | [TheWoodlandNomad](https://freesound.org/people/TheWoodlandNomad/sounds/363093/) | 0.28s | mono |
| `ember_pop_03` | [Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/800660/) | 0.26s | mono |

## Field Journal interactions

These effects use original synthesized tones and noise, with no recorded samples.
The proposed mix uses paper and wood (A) for routine actions, glass (B) for successful
crafting and multiplayer entry or exit, and material-specific world effects.
The labels refer to sound variants and are independent of the Light and Dark themes.
Change the individual choices in `scripts/audio/journal_mix.py` to audition alternatives.
The deterministic score is in `scripts/audio/journal_score.py`. Each contact
family has three takes. Unity keeps their relative levels on import.

| Cue | Trigger | Variant and score key | Length | Channels |
|---|---|---|---|---|
| `ui_select` | Navigate menus or choose a recipe | `A/ui_select` | 0.09s | mono |
| `ui_confirm` | Confirm a choice | `A/ui_confirm` | 0.18s | mono |
| `ui_cancel` | Back out of a dialog or menu | `A/ui_cancel` | 0.14s | mono |
| `ui_setting` | Change a control or preference | `A/setting` | 0.10s | mono |
| `ui_page` | Change tab, category or page | `A/page` | 0.14s | mono |
| `inventory_open` | Open inventory or Creative catalog | `A/inventory_open` | 0.23s | mono |
| `inventory_close` | Stow inventory or Creative catalog | `A/inventory_close` | 0.18s | mono |
| `ui_slot` | Select a stack, block or hotbar slot | `A/slot` | 0.08s | mono |
| `ui_swap` | Move, exchange, transfer or drop a stack | `A/swap` | 0.14s | mono |
| `ui_pin` | Pin or replace a recipe | `A/pin` | 0.14s | mono |
| `ui_unpin` | Remove a recipe pin | `A/unpin` | 0.13s | mono |
| `listen_start` | A held press starts recording | `A/listen_start` | 0.15s | mono |
| `listen_stop` | Recording has stopped | `A/listen_stop` | 0.15s | mono |
| `wrist_open` | Set down the wrist menu | `A/wrist` | 0.16s | mono |
| `vital_half` | Health, food, water or stamina falls to half | `A/half` | 0.29s | mono |
| `vital_quarter` | Health, food, water or stamina falls to a quarter | `A/quarter` | 0.41s | mono |
| `craft_success` | Craft or repair succeeded | `B/craft_success` | 0.29s | mono |
| `craft_fail` | Craft or repair failed | `A/craft_fail` | 0.20s | mono |
| `multiplayer_join` | A player joined | `B/multiplayer_join` | 0.26s | mono |
| `multiplayer_leave` | A player left | `B/multiplayer_leave` | 0.26s | mono |
| `pickup_item` | Collect a loose stack | `World/pickup_item` | 0.16s | mono |
| `tool_wrong` | Action blocked or inventory full | `World/tool_wrong` | 0.18s | mono |
| `container_open` | Open storage | `World/container_open` | 0.35s | mono |
| `container_close` | Close storage | `World/container_close` | 0.26s | mono |
| `block_break_wood` | Break wood | `World/block_break_wood` | 0.33s | mono |
| `block_place_wood` | Place wood | `World/block_place_wood` | 0.20s | mono |
| `block_break_stone` | Break stone | `World/block_break_stone` | 0.35s | mono |
| `block_place_stone` | Place stone | `World/block_place_stone` | 0.22s | mono |
| `block_break_soil` | Break soil | `World/block_break_soil` | 0.30s | mono |
| `block_place_soil` | Place soil | `World/block_place_soil` | 0.18s | mono |
| `tool_hit_soft_01` | Tool contact with soft material, take 1 | `World/tool_hit_soft_01` | 0.14s | mono |
| `tool_hit_soft_02` | Tool contact with soft material, take 2 | `World/tool_hit_soft_02` | 0.14s | mono |
| `tool_hit_soft_03` | Tool contact with soft material, take 3 | `World/tool_hit_soft_03` | 0.14s | mono |
| `tool_hit_stone_01` | Tool contact with stone material, take 1 | `World/tool_hit_stone_01` | 0.17s | mono |
| `tool_hit_stone_02` | Tool contact with stone material, take 2 | `World/tool_hit_stone_02` | 0.17s | mono |
| `tool_hit_stone_03` | Tool contact with stone material, take 3 | `World/tool_hit_stone_03` | 0.17s | mono |

## Village voices and wildlife

Original, under the [repository license](../../LICENSE.md). See [cast, timing and audition](ambient-calls.md). All clips use mono 24 kHz PCM. The last digit is the take number.

| File under `Resources/VillageCalls` | Trigger | Seconds | Source |
|---|---|---:|---|
| `breath_0.wav` | Resting land animal | 1.604 | `ambient_calls.py` |
| `breath_1.wav` | Resting land animal | 1.649 | `ambient_calls.py` |
| `breath_2.wav` | Resting land animal | 1.694 | `ambient_calls.py` |
| `tuftback_0.wav` | Tuftback activity | 0.765 | `ambient_calls.py` |
| `tuftback_1.wav` | Tuftback activity | 0.649 | `ambient_calls.py` |
| `tuftback_2.wav` | Tuftback activity | 0.525 | `ambient_calls.py` |
| `chimehorn_0.wav` | Chimehorn activity | 0.726 | `ambient_calls.py` |
| `chimehorn_1.wav` | Chimehorn activity | 0.626 | `ambient_calls.py` |
| `chimehorn_2.wav` | Chimehorn activity | 0.496 | `ambient_calls.py` |
| `ironcrest_ibex_0.wav` | Ironcrest Ibex activity | 0.726 | `ambient_calls.py` |
| `ironcrest_ibex_1.wav` | Ironcrest Ibex activity | 0.626 | `ambient_calls.py` |
| `ironcrest_ibex_2.wav` | Ironcrest Ibex activity | 0.496 | `ambient_calls.py` |
| `brambleback_0.wav` | Brambleback activity | 0.726 | `ambient_calls.py` |
| `brambleback_1.wav` | Brambleback activity | 0.626 | `ambient_calls.py` |
| `brambleback_2.wav` | Brambleback activity | 0.496 | `ambient_calls.py` |
| `sunpelt_0.wav` | Sunpelt activity | 0.726 | `ambient_calls.py` |
| `sunpelt_1.wav` | Sunpelt activity | 0.626 | `ambient_calls.py` |
| `sunpelt_2.wav` | Sunpelt activity | 0.496 | `ambient_calls.py` |
| `frostpad_0.wav` | Frostpad activity | 1.356 | `ambient_calls.py` |
| `frostpad_1.wav` | Frostpad activity | 0.566 | `ambient_calls.py` |
| `frostpad_2.wav` | Frostpad activity | 0.496 | `ambient_calls.py` |
| `sailbill_0.wav` | Sailbill activity | 0.276 | `ambient_calls.py` |
| `sailbill_1.wav` | Sailbill activity | 0.506 | `ambient_calls.py` |
| `sailbill_2.wav` | Sailbill activity | 0.736 | `ambient_calls.py` |
| `windcrest_0.wav` | Windcrest activity | 0.419 | `ambient_calls.py` |
| `windcrest_1.wav` | Windcrest activity | 0.499 | `ambient_calls.py` |
| `windcrest_2.wav` | Windcrest activity | 0.429 | `ambient_calls.py` |
| `reedwing_0.wav` | Reedwing activity | 0.419 | `ambient_calls.py` |
| `reedwing_1.wav` | Reedwing activity | 0.499 | `ambient_calls.py` |
| `reedwing_2.wav` | Reedwing activity | 0.429 | `ambient_calls.py` |
| `lantern_swift_0.wav` | Lantern Swift activity | 0.419 | `ambient_calls.py` |
| `lantern_swift_1.wav` | Lantern Swift activity | 0.499 | `ambient_calls.py` |
| `lantern_swift_2.wav` | Lantern Swift activity | 0.429 | `ambient_calls.py` |
| `snowkite_0.wav` | Snowkite activity | 0.419 | `ambient_calls.py` |
| `snowkite_1.wav` | Snowkite activity | 0.499 | `ambient_calls.py` |
| `snowkite_2.wav` | Snowkite activity | 0.429 | `ambient_calls.py` |
| `siftfoot_0.wav` | Siftfoot activity | 0.419 | `ambient_calls.py` |
| `siftfoot_1.wav` | Siftfoot activity | 0.499 | `ambient_calls.py` |
| `siftfoot_2.wav` | Siftfoot activity | 0.429 | `ambient_calls.py` |
| `mossback_hare_0.wav` | Mossback Hare activity | 0.419 | `ambient_calls.py` |
| `mossback_hare_1.wav` | Mossback Hare activity | 0.499 | `ambient_calls.py` |
| `mossback_hare_2.wav` | Mossback Hare activity | 0.429 | `ambient_calls.py` |
| `quartzwing_moth_0.wav` | Quartzwing Moth activity | 0.464 | `ambient_calls.py` |
| `quartzwing_moth_1.wav` | Quartzwing Moth activity | 0.554 | `ambient_calls.py` |
| `quartzwing_moth_2.wav` | Quartzwing Moth activity | 0.644 | `ambient_calls.py` |
| `gloam_snail_0.wav` | Gloam Snail activity | 0.394 | `ambient_calls.py` |
| `gloam_snail_1.wav` | Gloam Snail activity | 0.479 | `ambient_calls.py` |
| `gloam_snail_2.wav` | Gloam Snail activity | 0.564 | `ambient_calls.py` |
| `ribbonfin_0.wav` | Ribbonfin activity | 0.394 | `ambient_calls.py` |
| `ribbonfin_1.wav` | Ribbonfin activity | 0.479 | `ambient_calls.py` |
| `ribbonfin_2.wav` | Ribbonfin activity | 0.564 | `ambient_calls.py` |
| `glass_minnow_0.wav` | Glass Minnow activity | 0.394 | `ambient_calls.py` |
| `glass_minnow_1.wav` | Glass Minnow activity | 0.479 | `ambient_calls.py` |
| `glass_minnow_2.wav` | Glass Minnow activity | 0.564 | `ambient_calls.py` |
| `siltback_terrapin_0.wav` | Siltback Terrapin activity | 0.394 | `ambient_calls.py` |
| `siltback_terrapin_1.wav` | Siltback Terrapin activity | 0.479 | `ambient_calls.py` |
| `siltback_terrapin_2.wav` | Siltback Terrapin activity | 0.564 | `ambient_calls.py` |
| `saltfan_shrimp_0.wav` | Saltfan Shrimp activity | 0.394 | `ambient_calls.py` |
| `saltfan_shrimp_1.wav` | Saltfan Shrimp activity | 0.479 | `ambient_calls.py` |
| `saltfan_shrimp_2.wav` | Saltfan Shrimp activity | 0.564 | `ambient_calls.py` |
| `duskfin_0.wav` | Duskfin activity | 0.394 | `ambient_calls.py` |
| `duskfin_1.wav` | Duskfin activity | 0.479 | `ambient_calls.py` |
| `duskfin_2.wav` | Duskfin activity | 0.564 | `ambient_calls.py` |
| `kelpback_ray_0.wav` | Kelpback Ray activity | 0.394 | `ambient_calls.py` |
| `kelpback_ray_1.wav` | Kelpback Ray activity | 0.479 | `ambient_calls.py` |
| `kelpback_ray_2.wav` | Kelpback Ray activity | 0.564 | `ambient_calls.py` |
| `ponder_0_0.wav` | Human ponder, voice 0 | 0.574 | `ambient_calls.py` |
| `ponder_0_1.wav` | Human ponder, voice 0 | 0.678 | `ambient_calls.py` |
| `ponder_0_2.wav` | Human ponder, voice 0 | 0.782 | `ambient_calls.py` |
| `query_0_0.wav` | Human query, voice 0 | 0.401 | `ambient_calls.py` |
| `query_0_1.wav` | Human query, voice 0 | 0.473 | `ambient_calls.py` |
| `query_0_2.wav` | Human query, voice 0 | 0.546 | `ambient_calls.py` |
| `sigh_0_0.wav` | Human sigh, voice 0 | 1.009 | `ambient_calls.py` |
| `sigh_0_1.wav` | Human sigh, voice 0 | 1.009 | `ambient_calls.py` |
| `sigh_0_2.wav` | Human sigh, voice 0 | 1.009 | `ambient_calls.py` |
| `cough_0_0.wav` | Human cough, voice 0 | 0.371 | `ambient_calls.py` |
| `cough_0_1.wav` | Human cough, voice 0 | 0.735 | `ambient_calls.py` |
| `cough_0_2.wav` | Human cough, voice 0 | 0.371 | `ambient_calls.py` |
| `sneeze_0_0.wav` | Human sneeze, voice 0 | 0.972 | `ambient_calls.py` |
| `sneeze_0_1.wav` | Human sneeze, voice 0 | 0.972 | `ambient_calls.py` |
| `sneeze_0_2.wav` | Human sneeze, voice 0 | 0.972 | `ambient_calls.py` |
| `laugh_0_0.wav` | Human laugh, voice 0 | 0.790 | `ambient_calls.py` |
| `laugh_0_1.wav` | Human laugh, voice 0 | 1.019 | `ambient_calls.py` |
| `laugh_0_2.wav` | Human laugh, voice 0 | 1.249 | `ambient_calls.py` |
| `giggle_0_0.wav` | Human giggle, voice 0 | 0.590 | `ambient_calls.py` |
| `giggle_0_1.wav` | Human giggle, voice 0 | 0.747 | `ambient_calls.py` |
| `giggle_0_2.wav` | Human giggle, voice 0 | 0.904 | `ambient_calls.py` |
| `greet_0_0.wav` | Human greet, voice 0 | 0.585 | `ambient_calls.py` |
| `greet_0_1.wav` | Human greet, voice 0 | 0.643 | `ambient_calls.py` |
| `greet_0_2.wav` | Human greet, voice 0 | 0.765 | `ambient_calls.py` |
| `snore_0_0.wav` | Human snore, voice 0 | 1.851 | `ambient_calls.py` |
| `snore_0_1.wav` | Human snore, voice 0 | 1.851 | `ambient_calls.py` |
| `snore_0_2.wav` | Human snore, voice 0 | 1.851 | `ambient_calls.py` |
| `hum_0_0.wav` | Human hum, voice 0 | 2.059 | `ambient_calls.py` |
| `hum_0_1.wav` | Human hum, voice 0 | 1.721 | `ambient_calls.py` |
| `hum_0_2.wav` | Human hum, voice 0 | 2.397 | `ambient_calls.py` |
| `grunt_0_0.wav` | Human grunt, voice 0 | 0.335 | `ambient_calls.py` |
| `grunt_0_1.wav` | Human grunt, voice 0 | 0.392 | `ambient_calls.py` |
| `grunt_0_2.wav` | Human grunt, voice 0 | 0.449 | `ambient_calls.py` |
| `ponder_1_0.wav` | Human ponder, voice 1 | 0.556 | `ambient_calls.py` |
| `ponder_1_1.wav` | Human ponder, voice 1 | 0.656 | `ambient_calls.py` |
| `ponder_1_2.wav` | Human ponder, voice 1 | 0.756 | `ambient_calls.py` |
| `query_1_0.wav` | Human query, voice 1 | 0.389 | `ambient_calls.py` |
| `query_1_1.wav` | Human query, voice 1 | 0.459 | `ambient_calls.py` |
| `query_1_2.wav` | Human query, voice 1 | 0.529 | `ambient_calls.py` |
| `sigh_1_0.wav` | Human sigh, voice 1 | 0.974 | `ambient_calls.py` |
| `sigh_1_1.wav` | Human sigh, voice 1 | 0.974 | `ambient_calls.py` |
| `sigh_1_2.wav` | Human sigh, voice 1 | 0.974 | `ambient_calls.py` |
| `cough_1_0.wav` | Human cough, voice 1 | 0.361 | `ambient_calls.py` |
| `cough_1_1.wav` | Human cough, voice 1 | 0.711 | `ambient_calls.py` |
| `cough_1_2.wav` | Human cough, voice 1 | 0.361 | `ambient_calls.py` |
| `sneeze_1_0.wav` | Human sneeze, voice 1 | 0.938 | `ambient_calls.py` |
| `sneeze_1_1.wav` | Human sneeze, voice 1 | 0.938 | `ambient_calls.py` |
| `sneeze_1_2.wav` | Human sneeze, voice 1 | 0.938 | `ambient_calls.py` |
| `laugh_1_0.wav` | Human laugh, voice 1 | 0.763 | `ambient_calls.py` |
| `laugh_1_1.wav` | Human laugh, voice 1 | 0.984 | `ambient_calls.py` |
| `laugh_1_2.wav` | Human laugh, voice 1 | 1.205 | `ambient_calls.py` |
| `giggle_1_0.wav` | Human giggle, voice 1 | 0.571 | `ambient_calls.py` |
| `giggle_1_1.wav` | Human giggle, voice 1 | 0.722 | `ambient_calls.py` |
| `giggle_1_2.wav` | Human giggle, voice 1 | 0.873 | `ambient_calls.py` |
| `greet_1_0.wav` | Human greet, voice 1 | 0.566 | `ambient_calls.py` |
| `greet_1_1.wav` | Human greet, voice 1 | 0.622 | `ambient_calls.py` |
| `greet_1_2.wav` | Human greet, voice 1 | 0.739 | `ambient_calls.py` |
| `snore_1_0.wav` | Human snore, voice 1 | 1.784 | `ambient_calls.py` |
| `snore_1_1.wav` | Human snore, voice 1 | 1.784 | `ambient_calls.py` |
| `snore_1_2.wav` | Human snore, voice 1 | 1.784 | `ambient_calls.py` |
| `hum_1_0.wav` | Human hum, voice 1 | 1.984 | `ambient_calls.py` |
| `hum_1_1.wav` | Human hum, voice 1 | 1.659 | `ambient_calls.py` |
| `hum_1_2.wav` | Human hum, voice 1 | 2.309 | `ambient_calls.py` |
| `grunt_1_0.wav` | Human grunt, voice 1 | 0.326 | `ambient_calls.py` |
| `grunt_1_1.wav` | Human grunt, voice 1 | 0.381 | `ambient_calls.py` |
| `grunt_1_2.wav` | Human grunt, voice 1 | 0.436 | `ambient_calls.py` |
| `ponder_2_0.wav` | Human ponder, voice 2 | 0.633 | `ambient_calls.py` |
| `ponder_2_1.wav` | Human ponder, voice 2 | 0.750 | `ambient_calls.py` |
| `ponder_2_2.wav` | Human ponder, voice 2 | 0.867 | `ambient_calls.py` |
| `query_2_0.wav` | Human query, voice 2 | 0.438 | `ambient_calls.py` |
| `query_2_1.wav` | Human query, voice 2 | 0.519 | `ambient_calls.py` |
| `query_2_2.wav` | Human query, voice 2 | 0.601 | `ambient_calls.py` |
| `sigh_2_0.wav` | Human sigh, voice 2 | 1.122 | `ambient_calls.py` |
| `sigh_2_1.wav` | Human sigh, voice 2 | 1.122 | `ambient_calls.py` |
| `sigh_2_2.wav` | Human sigh, voice 2 | 1.122 | `ambient_calls.py` |
| `cough_2_0.wav` | Human cough, voice 2 | 0.405 | `ambient_calls.py` |
| `cough_2_1.wav` | Human cough, voice 2 | 0.814 | `ambient_calls.py` |
| `cough_2_2.wav` | Human cough, voice 2 | 0.405 | `ambient_calls.py` |
| `sneeze_2_0.wav` | Human sneeze, voice 2 | 1.080 | `ambient_calls.py` |
| `sneeze_2_1.wav` | Human sneeze, voice 2 | 1.080 | `ambient_calls.py` |
| `sneeze_2_2.wav` | Human sneeze, voice 2 | 1.080 | `ambient_calls.py` |
| `laugh_2_0.wav` | Human laugh, voice 2 | 0.875 | `ambient_calls.py` |
| `laugh_2_1.wav` | Human laugh, voice 2 | 1.134 | `ambient_calls.py` |
| `laugh_2_2.wav` | Human laugh, voice 2 | 1.392 | `ambient_calls.py` |
| `giggle_2_0.wav` | Human giggle, voice 2 | 0.651 | `ambient_calls.py` |
| `giggle_2_1.wav` | Human giggle, voice 2 | 0.827 | `ambient_calls.py` |
| `giggle_2_2.wav` | Human giggle, voice 2 | 1.004 | `ambient_calls.py` |
| `greet_2_0.wav` | Human greet, voice 2 | 0.645 | `ambient_calls.py` |
| `greet_2_1.wav` | Human greet, voice 2 | 0.710 | `ambient_calls.py` |
| `greet_2_2.wav` | Human greet, voice 2 | 0.847 | `ambient_calls.py` |
| `snore_2_0.wav` | Human snore, voice 2 | 2.070 | `ambient_calls.py` |
| `snore_2_1.wav` | Human snore, voice 2 | 2.070 | `ambient_calls.py` |
| `snore_2_2.wav` | Human snore, voice 2 | 2.070 | `ambient_calls.py` |
| `hum_2_0.wav` | Human hum, voice 2 | 2.304 | `ambient_calls.py` |
| `hum_2_1.wav` | Human hum, voice 2 | 1.924 | `ambient_calls.py` |
| `hum_2_2.wav` | Human hum, voice 2 | 2.684 | `ambient_calls.py` |
| `grunt_2_0.wav` | Human grunt, voice 2 | 0.364 | `ambient_calls.py` |
| `grunt_2_1.wav` | Human grunt, voice 2 | 0.428 | `ambient_calls.py` |
| `grunt_2_2.wav` | Human grunt, voice 2 | 0.493 | `ambient_calls.py` |
| `ponder_3_0.wav` | Human ponder, voice 3 | 0.615 | `ambient_calls.py` |
| `ponder_3_1.wav` | Human ponder, voice 3 | 0.728 | `ambient_calls.py` |
| `ponder_3_2.wav` | Human ponder, voice 3 | 0.841 | `ambient_calls.py` |
| `query_3_0.wav` | Human query, voice 3 | 0.426 | `ambient_calls.py` |
| `query_3_1.wav` | Human query, voice 3 | 0.505 | `ambient_calls.py` |
| `query_3_2.wav` | Human query, voice 3 | 0.584 | `ambient_calls.py` |
| `sigh_3_0.wav` | Human sigh, voice 3 | 1.087 | `ambient_calls.py` |
| `sigh_3_1.wav` | Human sigh, voice 3 | 1.087 | `ambient_calls.py` |
| `sigh_3_2.wav` | Human sigh, voice 3 | 1.087 | `ambient_calls.py` |
| `cough_3_0.wav` | Human cough, voice 3 | 0.395 | `ambient_calls.py` |
| `cough_3_1.wav` | Human cough, voice 3 | 0.790 | `ambient_calls.py` |
| `cough_3_2.wav` | Human cough, voice 3 | 0.395 | `ambient_calls.py` |
| `sneeze_3_0.wav` | Human sneeze, voice 3 | 1.047 | `ambient_calls.py` |
| `sneeze_3_1.wav` | Human sneeze, voice 3 | 1.047 | `ambient_calls.py` |
| `sneeze_3_2.wav` | Human sneeze, voice 3 | 1.047 | `ambient_calls.py` |
| `laugh_3_0.wav` | Human laugh, voice 3 | 0.849 | `ambient_calls.py` |
| `laugh_3_1.wav` | Human laugh, voice 3 | 1.099 | `ambient_calls.py` |
| `laugh_3_2.wav` | Human laugh, voice 3 | 1.348 | `ambient_calls.py` |
| `giggle_3_0.wav` | Human giggle, voice 3 | 0.632 | `ambient_calls.py` |
| `giggle_3_1.wav` | Human giggle, voice 3 | 0.802 | `ambient_calls.py` |
| `giggle_3_2.wav` | Human giggle, voice 3 | 0.973 | `ambient_calls.py` |
| `greet_3_0.wav` | Human greet, voice 3 | 0.626 | `ambient_calls.py` |
| `greet_3_1.wav` | Human greet, voice 3 | 0.690 | `ambient_calls.py` |
| `greet_3_2.wav` | Human greet, voice 3 | 0.822 | `ambient_calls.py` |
| `snore_3_0.wav` | Human snore, voice 3 | 2.003 | `ambient_calls.py` |
| `snore_3_1.wav` | Human snore, voice 3 | 2.003 | `ambient_calls.py` |
| `snore_3_2.wav` | Human snore, voice 3 | 2.003 | `ambient_calls.py` |
| `hum_3_0.wav` | Human hum, voice 3 | 2.229 | `ambient_calls.py` |
| `hum_3_1.wav` | Human hum, voice 3 | 1.861 | `ambient_calls.py` |
| `hum_3_2.wav` | Human hum, voice 3 | 2.596 | `ambient_calls.py` |
| `grunt_3_0.wav` | Human grunt, voice 3 | 0.355 | `ambient_calls.py` |
| `grunt_3_1.wav` | Human grunt, voice 3 | 0.417 | `ambient_calls.py` |
| `grunt_3_2.wav` | Human grunt, voice 3 | 0.479 | `ambient_calls.py` |
| `ponder_4_0.wav` | Human ponder, voice 4 | 0.520 | `ambient_calls.py` |
| `ponder_4_1.wav` | Human ponder, voice 4 | 0.612 | `ambient_calls.py` |
| `ponder_4_2.wav` | Human ponder, voice 4 | 0.704 | `ambient_calls.py` |
| `query_4_0.wav` | Human query, voice 4 | 0.366 | `ambient_calls.py` |
| `query_4_1.wav` | Human query, voice 4 | 0.431 | `ambient_calls.py` |
| `query_4_2.wav` | Human query, voice 4 | 0.495 | `ambient_calls.py` |
| `sigh_4_0.wav` | Human sigh, voice 4 | 0.905 | `ambient_calls.py` |
| `sigh_4_1.wav` | Human sigh, voice 4 | 0.905 | `ambient_calls.py` |
| `sigh_4_2.wav` | Human sigh, voice 4 | 0.905 | `ambient_calls.py` |
| `cough_4_0.wav` | Human cough, voice 4 | 0.341 | `ambient_calls.py` |
| `cough_4_1.wav` | Human cough, voice 4 | 0.663 | `ambient_calls.py` |
| `cough_4_2.wav` | Human cough, voice 4 | 0.341 | `ambient_calls.py` |
| `sneeze_4_0.wav` | Human sneeze, voice 4 | 0.871 | `ambient_calls.py` |
| `sneeze_4_1.wav` | Human sneeze, voice 4 | 0.871 | `ambient_calls.py` |
| `sneeze_4_2.wav` | Human sneeze, voice 4 | 0.871 | `ambient_calls.py` |
| `laugh_4_0.wav` | Human laugh, voice 4 | 0.710 | `ambient_calls.py` |
| `laugh_4_1.wav` | Human laugh, voice 4 | 0.914 | `ambient_calls.py` |
| `laugh_4_2.wav` | Human laugh, voice 4 | 1.117 | `ambient_calls.py` |
| `giggle_4_0.wav` | Human giggle, voice 4 | 0.534 | `ambient_calls.py` |
| `giggle_4_1.wav` | Human giggle, voice 4 | 0.673 | `ambient_calls.py` |
| `giggle_4_2.wav` | Human giggle, voice 4 | 0.812 | `ambient_calls.py` |
| `greet_4_0.wav` | Human greet, voice 4 | 0.529 | `ambient_calls.py` |
| `greet_4_1.wav` | Human greet, voice 4 | 0.581 | `ambient_calls.py` |
| `greet_4_2.wav` | Human greet, voice 4 | 0.688 | `ambient_calls.py` |
| `snore_4_0.wav` | Human snore, voice 4 | 1.650 | `ambient_calls.py` |
| `snore_4_1.wav` | Human snore, voice 4 | 1.650 | `ambient_calls.py` |
| `snore_4_2.wav` | Human snore, voice 4 | 1.650 | `ambient_calls.py` |
| `hum_4_0.wav` | Human hum, voice 4 | 1.834 | `ambient_calls.py` |
| `hum_4_1.wav` | Human hum, voice 4 | 1.535 | `ambient_calls.py` |
| `hum_4_2.wav` | Human hum, voice 4 | 2.133 | `ambient_calls.py` |
| `grunt_4_0.wav` | Human grunt, voice 4 | 0.308 | `ambient_calls.py` |
| `grunt_4_1.wav` | Human grunt, voice 4 | 0.359 | `ambient_calls.py` |
| `grunt_4_2.wav` | Human grunt, voice 4 | 0.410 | `ambient_calls.py` |
| `ponder_5_0.wav` | Human ponder, voice 5 | 0.529 | `ambient_calls.py` |
| `ponder_5_1.wav` | Human ponder, voice 5 | 0.623 | `ambient_calls.py` |
| `ponder_5_2.wav` | Human ponder, voice 5 | 0.717 | `ambient_calls.py` |
| `query_5_0.wav` | Human query, voice 5 | 0.372 | `ambient_calls.py` |
| `query_5_1.wav` | Human query, voice 5 | 0.438 | `ambient_calls.py` |
| `query_5_2.wav` | Human query, voice 5 | 0.504 | `ambient_calls.py` |
| `sigh_5_0.wav` | Human sigh, voice 5 | 0.922 | `ambient_calls.py` |
| `sigh_5_1.wav` | Human sigh, voice 5 | 0.922 | `ambient_calls.py` |
| `sigh_5_2.wav` | Human sigh, voice 5 | 0.922 | `ambient_calls.py` |
| `cough_5_0.wav` | Human cough, voice 5 | 0.346 | `ambient_calls.py` |
| `cough_5_1.wav` | Human cough, voice 5 | 0.675 | `ambient_calls.py` |
| `cough_5_2.wav` | Human cough, voice 5 | 0.346 | `ambient_calls.py` |
| `sneeze_5_0.wav` | Human sneeze, voice 5 | 0.888 | `ambient_calls.py` |
| `sneeze_5_1.wav` | Human sneeze, voice 5 | 0.888 | `ambient_calls.py` |
| `sneeze_5_2.wav` | Human sneeze, voice 5 | 0.888 | `ambient_calls.py` |
| `laugh_5_0.wav` | Human laugh, voice 5 | 0.724 | `ambient_calls.py` |
| `laugh_5_1.wav` | Human laugh, voice 5 | 0.931 | `ambient_calls.py` |
| `laugh_5_2.wav` | Human laugh, voice 5 | 1.139 | `ambient_calls.py` |
| `giggle_5_0.wav` | Human giggle, voice 5 | 0.543 | `ambient_calls.py` |
| `giggle_5_1.wav` | Human giggle, voice 5 | 0.685 | `ambient_calls.py` |
| `giggle_5_2.wav` | Human giggle, voice 5 | 0.827 | `ambient_calls.py` |
| `greet_5_0.wav` | Human greet, voice 5 | 0.538 | `ambient_calls.py` |
| `greet_5_1.wav` | Human greet, voice 5 | 0.591 | `ambient_calls.py` |
| `greet_5_2.wav` | Human greet, voice 5 | 0.701 | `ambient_calls.py` |
| `snore_5_0.wav` | Human snore, voice 5 | 1.683 | `ambient_calls.py` |
| `snore_5_1.wav` | Human snore, voice 5 | 1.683 | `ambient_calls.py` |
| `snore_5_2.wav` | Human snore, voice 5 | 1.683 | `ambient_calls.py` |
| `hum_5_0.wav` | Human hum, voice 5 | 1.871 | `ambient_calls.py` |
| `hum_5_1.wav` | Human hum, voice 5 | 1.566 | `ambient_calls.py` |
| `hum_5_2.wav` | Human hum, voice 5 | 2.177 | `ambient_calls.py` |
| `grunt_5_0.wav` | Human grunt, voice 5 | 0.313 | `ambient_calls.py` |
| `grunt_5_1.wav` | Human grunt, voice 5 | 0.365 | `ambient_calls.py` |
| `grunt_5_2.wav` | Human grunt, voice 5 | 0.416 | `ambient_calls.py` |

## Licensed effects

Footsteps use four variations per surface. The offline mix in
`scripts/audio/footstep_mastering.py` aligns heel contact, shapes material
resonance, rolls the sole onto harder surfaces and levels each step. Two short water steps
use an additional splash from the same take. Unity preserves the level of each step.

The first pass in `scripts/audio/field_mastering.py` adds a filtered water bed
with air bubbles, irregular gas pops over Emberflow and a short chewing layer.

### Environmental mix

`scripts/audio/environment_score.py` mixes the first-pass recordings with original
synthesis. Each cue has a fixed seed. The tables give one row per recording
in each cue. Length and channels describe the finished WAV. The manifest's
`start` and `duration` describe the source edit before this last mix.

- Ambience controls meadow birds, spaced night calls, cave air and the 28-second breeze.
  Snow uses its own 26-second Weather loop. Both play at normal speed.
- Light and heavy rain use different drop densities. Distant thunder layers
  two storm recordings. Both thunder WAVs import as mono one-shots.
- Small flames use the torch loop. The fire pit keeps the campfire recording.
  Emberflow uses the same 22-second bubbling loop at shore and during immersion.
- Water entry, scooping and landing each have their own attack. Swimming cycles
  through three takes with the same sequence above and below the surface.
- Leaf, soil, gravel and water each have four remixed footsteps. The glass and
  ore breaks start sooner. Leaf and gravel placements include a contact layer.

### Block break and place

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `block_break` | Kenney — Impact Sounds | `impactMining_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.34s | mono |
| `block_break_crystal` | Sonniss GDC 2019 Game Audio Bundle | `Impact Soundworks - Super FX 8 and 16-bit Video Game SFX / Misc_Glass_Crystal_Shatter.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.45s | mono |
| `block_break_glass` | Sonniss GDC 2019 Game Audio Bundle | `Airborne Sound - Elements Glass / Glass,Plate Glass,Thick,Break,Topple,Schoeps.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.39s | mono |
| `block_break_gravelsand` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - Shattering Bricks / PM_SB_SOURCE_16 Impact brick rock dirt gravel single hit.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.40s | mono |
| `block_break_leaf` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_14 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.30s | mono |
| `block_break_oremetal` | Sonniss GDC 2026 Game Audio Bundle | `Epic Stock Media - HD Game Materials / METLImpt_Metal Old File Impact Tap Against Tire Iron Metallic Hit 01_ESM_HDGM.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.30s | mono |
| `block_break_snow` | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Snow Footsteps / Bluezone_BC0264_snow_footsteps_walk_deep_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.36s | mono |
| `block_place` | Kenney — Impact Sounds | `impactGeneric_light_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.16s | mono |
| `block_place_crystal` | Kenney — Impact Sounds | `impactBell_heavy_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.28s | mono |
| `block_place_glass` | Kenney — Impact Sounds | `impactGlass_light_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.23s | mono |
| `block_place_gravelsand` | Kenney — Impact Sounds | `impactSoft_heavy_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.21s | mono |
| `block_place_gravelsand` (layer from `footstep_gravelsand_02`) | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_14 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.21s | mono |
| `block_place_leaf` | Kenney — Impact Sounds | `impactSoft_medium_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.21s | mono |
| `block_place_leaf` (layer from `footstep_leaf_02`) | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `leaves02.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.21s | mono |
| `block_place_oremetal` | Kenney — Impact Sounds | `impactMetal_light_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.26s | mono |
| `block_place_snow` | Kenney — Impact Sounds | `footstep_snow_004.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.26s | mono |

### Footsteps

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `footstep_earth_01` | Kenney — Impact Sounds | `footstep_grass_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_earth_02` | Kenney — Impact Sounds | `footstep_grass_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_earth_03` | Kenney — Impact Sounds | `footstep_grass_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_earth_04` | Kenney — Impact Sounds | `footstep_grass_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_glass_01` | Kenney — Impact Sounds | `footstep_concrete_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.10s | mono |
| `footstep_glass_02` | Kenney — Impact Sounds | `footstep_concrete_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.10s | mono |
| `footstep_glass_03` | Kenney — Impact Sounds | `footstep_concrete_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.11s | mono |
| `footstep_glass_04` | Kenney — Impact Sounds | `footstep_concrete_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.11s | mono |
| `footstep_gravelsand_01` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_113 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.28s | mono |
| `footstep_gravelsand_01` (layer from `footstep_earth_01`) | Kenney — Impact Sounds | `footstep_grass_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.28s | mono |
| `footstep_gravelsand_02` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_14 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.28s | mono |
| `footstep_gravelsand_02` (layer from `footstep_earth_02`) | Kenney — Impact Sounds | `footstep_grass_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.28s | mono |
| `footstep_gravelsand_03` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_186 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.26s | mono |
| `footstep_gravelsand_03` (layer from `footstep_earth_03`) | Kenney — Impact Sounds | `footstep_grass_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.26s | mono |
| `footstep_gravelsand_04` | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `gravel.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_gravelsand_04` (layer from `footstep_earth_04`) | Kenney — Impact Sounds | `footstep_grass_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_leaf_01` | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `leaves01.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_01` (layer from `footstep_earth_01`) | Kenney — Impact Sounds | `footstep_grass_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_02` | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `leaves02.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_02` (layer from `footstep_earth_02`) | Kenney — Impact Sounds | `footstep_grass_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_03` | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `leaves02.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_03` (layer from `footstep_earth_03`) | Kenney — Impact Sounds | `footstep_grass_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_04` | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `leaves01.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_leaf_04` (layer from `footstep_earth_04`) | Kenney — Impact Sounds | `footstep_grass_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_metal_01` | Kenney — Impact Sounds | `footstep_concrete_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.10s | mono |
| `footstep_metal_02` | Kenney — Impact Sounds | `footstep_concrete_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.10s | mono |
| `footstep_metal_03` | Kenney — Impact Sounds | `footstep_concrete_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.11s | mono |
| `footstep_metal_04` | Kenney — Impact Sounds | `footstep_concrete_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.11s | mono |
| `footstep_sand_01` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_113 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.28s | mono |
| `footstep_sand_02` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_14 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.28s | mono |
| `footstep_sand_03` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_186 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.26s | mono |
| `footstep_sand_04` | OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | `gravel.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_snow_01` | Kenney — Impact Sounds | `footstep_snow_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_snow_02` | Kenney — Impact Sounds | `footstep_snow_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_snow_03` | Kenney — Impact Sounds | `footstep_snow_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_snow_04` | Kenney — Impact Sounds | `footstep_snow_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.32s | mono |
| `footstep_soil_01` | Kenney — Impact Sounds | `footstep_grass_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_01` (layer from `footstep_earth_01`) | Kenney — Impact Sounds | `footstep_grass_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_02` | Kenney — Impact Sounds | `footstep_grass_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_02` (layer from `footstep_earth_02`) | Kenney — Impact Sounds | `footstep_grass_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_03` | Kenney — Impact Sounds | `footstep_grass_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_03` (layer from `footstep_earth_03`) | Kenney — Impact Sounds | `footstep_grass_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_04` | Kenney — Impact Sounds | `footstep_grass_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_soil_04` (layer from `footstep_earth_04`) | Kenney — Impact Sounds | `footstep_grass_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.30s | mono |
| `footstep_stone_01` | Kenney — Impact Sounds | `footstep_concrete_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.10s | mono |
| `footstep_stone_02` | Kenney — Impact Sounds | `footstep_concrete_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.10s | mono |
| `footstep_stone_03` | Kenney — Impact Sounds | `footstep_concrete_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.11s | mono |
| `footstep_stone_04` | Kenney — Impact Sounds | `footstep_concrete_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.11s | mono |
| `footstep_water_01` | Sonniss GDC 2020 Game Audio Bundle | `Wav Junction Sound Effects - Footsteps / 0014_Footsteps_water_puddle_single_splashes.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_01` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_02` | Sonniss GDC 2020 Game Audio Bundle | `Wav Junction Sound Effects - Footsteps / 0014_Footsteps_water_puddle_single_splashes.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_02` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_03` | Sonniss GDC 2020 Game Audio Bundle | `Wav Junction Sound Effects - Footsteps / 0014_Footsteps_water_puddle_single_splashes.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_03` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_04` | Sonniss GDC 2020 Game Audio Bundle | `Wav Junction Sound Effects - Footsteps / 0014_Footsteps_water_puddle_single_splashes.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_water_04` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.34s | mono |
| `footstep_wood_01` | Kenney — Impact Sounds | `footstep_wood_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.27s | mono |
| `footstep_wood_02` | Kenney — Impact Sounds | `footstep_wood_001.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.25s | mono |
| `footstep_wood_03` | Kenney — Impact Sounds | `footstep_wood_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.25s | mono |
| `footstep_wood_04` | Kenney — Impact Sounds | `footstep_wood_003.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.25s | mono |

### Fire and light

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `emberflow_loop` | Sonniss GDC 2026 Game Audio Bundle | `Epic Stock Media - Synthesized Nature Loops and Sounds / FIREBurn_Loop Elements Fire Crackling Crunchy Flame Burn 03_ESM_SNLS.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 22.00s | mono |
| `torch_ignite` | Sonniss GDC 2026 Game Audio Bundle | `Ivo Vicic - Campfire - Bonfire FX / 24 Campfire, Dropping Fresh Pine Branches in Fire, Crackling, Sizzling Strong, Close 02.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.53s | mono |

### Weather

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `rain_heavy_loop` (layer from `rain_light_loop`) | Sonniss GDC 2020 Game Audio Bundle | `Soundholder - Rain & Thunder / ambient rain light washed out stereo MS.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 28.00s | stereo |
| `rain_heavy_loop` | Sonniss GDC 2020 Game Audio Bundle | `Articulated Sounds - Moody Rain Loops / WEATHER Rain, Large, Camping Tent near Sea, Isle-au-Coudre, Canada, LOOP.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 28.00s | stereo |
| `rain_light_loop` | Sonniss GDC 2020 Game Audio Bundle | `Soundholder - Rain & Thunder / ambient rain light washed out stereo MS.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 24.00s | stereo |
| `thunder_far` (layer from `thunder_near`) | Sonniss GDC 2026 Game Audio Bundle | `Epic Stock Media - Public Spaces - Storms Lakes Parks and Rural Nature Exteriors / STORM_Texas Rain Thunder Initial Crash Boom Storm 01 Clap Lightning_ESM_CPS.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 3.90s | stereo |
| `thunder_far` | Sonniss GDC 2026 Game Audio Bundle | `Jake Fielding - Interior Wind Rain and Storms / THUN_Interior Thunder Rumble_JF_INT Storm_01.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 3.90s | stereo |
| `thunder_near` | Sonniss GDC 2026 Game Audio Bundle | `Epic Stock Media - Public Spaces - Storms Lakes Parks and Rural Nature Exteriors / STORM_Texas Rain Thunder Initial Crash Boom Storm 01 Clap Lightning_ESM_CPS.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 3.20s | stereo |

### Ambience

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `cave_ambience_loop` | Sonniss GDC 2019 Game Audio Bundle | `Articulated Sounds - Ghosts Return / ATMO EERIE Cave, Water Drips, Emptyness, Howling Interior Wind, Oppressive, LOOP.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 22.00s | stereo |
| `day_ambience_loop` | Sonniss GDC 2026 Game Audio Bundle | `Just Sound Effects - Highlands of Norway / AMBSwmp_Meadow Pipits calling many Insects humming Wind blowing through Grass_JSE_HoN_Stereo.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 26.00s | stereo |
| `night_ambience_loop` | Sonniss GDC 2026 Game Audio Bundle | `Epic Stock Media - Synthesized Nature Loops and Sounds / AMBTrop_Loop Ambience Jungle Night Humid Birds Bug Chirps 01_ESM_SNLS.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 32.00s | stereo |
| `wind_loop` (layer from `day_ambience_loop`) | Sonniss GDC 2026 Game Audio Bundle | `Just Sound Effects - Highlands of Norway / AMBSwmp_Meadow Pipits calling many Insects humming Wind blowing through Grass_JSE_HoN_Stereo.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 28.00s | stereo |

### Player vitals

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `low_health` | Sonniss GDC 2020 Game Audio Bundle | `Articulated Sounds - Human Male Breathe / HUMAN BREATH Male_Deep Mouth Inhale and Powerful Strong Exhale with Acceleration_A.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 1.60s | mono |
| `player_death` | Sonniss GDC 2020 Game Audio Bundle | `Articulated Sounds - Human Male Breathe / HUMAN BREATH Male_Deep Mouth Inhale and Powerful Strong Exhale with Acceleration_A.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 2.20s | mono |
| `player_hurt` | Sonniss GDC 2026 Game Audio Bundle | `SoundBits - Vox Hominis - Human Effort Voices / HMNBrth_Panting Male 02 04_SNDBTS_VH.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.55s | mono |

### Water and fluids

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `submerged_loop` | Sonniss GDC 2020 Game Audio Bundle | `Systematic-Sound - Sounds Of Nature – Flowing Water 01 / AMB WATERFLOW Stream Splash 2m Close M.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 12.01s | mono |
| `swim_stroke` | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_small_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.70s | mono |
| `swim_stroke` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.70s | mono |
| `swim_stroke_02` (layer from `swim_stroke`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_small_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.76s | mono |
| `swim_stroke_02` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.76s | mono |
| `swim_stroke_03` (layer from `swim_stroke`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_small_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.72s | mono |
| `swim_stroke_03` (layer from `water_splash`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.72s | mono |
| `water_scoop` | Sonniss GDC 2020 Game Audio Bundle | `Wav Junction Sound Effects - Glassware / 0026_Pouring_Liquid_in_to_bowl_5.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.72s | mono |
| `water_scoop` (layer from `swim_stroke`) | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_small_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.72s | mono |
| `water_splash` | Sonniss GDC 2020 Game Audio Bundle | `Bluezone - Splash / Bluezone_BC0256_water_splash_008.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 1.10s | mono |

### Consumption and movement

| Cue | Source pack | Source file | License | Length | Channels |
|---|---|---|---|---|---|
| `drink` | Sonniss GDC 2019 Game Audio Bundle | `Eiravaein Works - WakeyWakey / WakeyWakey,tea,gaiwan,ceramic,glazed,thick,3piece,cup,full,drink,sipping,slurp,swallow,mouthclicks,alt5.flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.90s | mono |
| `eat` | Sonniss GDC 2020 Game Audio Bundle | `PMSFX - STEPS Dry Grass & Shrubs / PM_SDGS_186 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac` | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | 0.63s | mono |
| `landing` | Kenney — Impact Sounds | `impactSoft_heavy_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.34s | mono |
| `landing` (layer from `footstep_earth_03`) | Kenney — Impact Sounds | `footstep_grass_002.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.34s | mono |
| `landing` (layer from `footstep_wood_01`) | Kenney — Impact Sounds | `footstep_wood_000.ogg` | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | 0.34s | mono |

## Rebuilding

```sh
# 1. Stage the source packs outside the repo (see the staging SOURCES.md)
# 2. Regenerate the build manifest if the cue set changed
python3 scripts/audio/make-audio-manifest.py
# 3. Confirm every source resolves before writing anything
python3 scripts/audio/build-audio-assets.py --check
# 4. Build the cues with ffmpeg and NumPy. Use --masters DIR to start from
#    first-pass WAVs after footstep and field mastering, before environmental mixing.
python3 scripts/audio/build-audio-assets.py
# 5. Regenerate music, bandage, snow, quench and classic cues. Snow and quench use NumPy.
python3 scripts/audio/generate-audio.py
# Falling liquid beds only. Use --check to compare against a fresh render.
python3 scripts/audio/generate-cascades.py
python3 scripts/audio/validate-generated-audio.py
# 6. Field Journal synthesis only. Tested with NumPy 2.5.5 in an isolated environment.
python3 scripts/audio/generate-journal.py
python3 scripts/audio/generate-journal.py --check
# 7. Village and wildlife synthesis only. Standard Python, no external inputs.
python3 scripts/audio/ambient_calls.py --bake
python3 scripts/audio/ambient_calls.py --check
# 8. Validate all committed WAVs without NumPy and refresh the provenance table.
python3 scripts/audio/validate-audio-assets.py
python3 scripts/audio/make-audio-docs.py
```
