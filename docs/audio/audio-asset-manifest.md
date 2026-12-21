# Audio Asset Manifest

**Generated file — do not edit by hand.** Regenerate with `python3 scripts/audio/make-audio-docs.py`.

Every sound in Blockiverse VR, what triggers it, where it came from, and under what license. This is the provenance record required by [`voxel_audio_vfx_ruleset.md`](../rulesets/voxel_audio_vfx_ruleset.md) §7 — a committed cue with no row here fails `scripts/audio/validate-audio-assets.py`.

Music, classic block cues, the bandage, the snow gusts, the quench hiss, falling liquids and the Field Journal interactions are project originals under the [repository license](../../LICENSE.md). Apart from the fire recordings below, other cues are edited from licensed third-party recordings by `scripts/audio/build-audio-assets.py`, driven by `scripts/audio/audio-manifest.json`. Raw source bundles are staged outside the repository and are never committed.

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
# 7. Validate all committed WAVs without NumPy and refresh the provenance table.
python3 scripts/audio/validate-audio-assets.py
python3 scripts/audio/make-audio-docs.py
```
