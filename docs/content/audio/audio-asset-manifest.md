# Audio Asset Manifest

**Generated file â€” do not edit by hand.** Regenerate with `python3 scripts/audio/make-audio-docs.py`.

Every sound in Blockiverse VR, what triggers it, where it came from, and under what license. This is the provenance record required by [`voxel_audio_vfx_ruleset.md`](../../game-design/rulesets/voxel_audio_vfx_ruleset.md) Â§7 â€” a committed cue with no row here fails `scripts/audio/validate-audio-assets.py`.

Music, classic block cues, the bandage, the snow gusts, the quench hiss, falling liquids, Field Journal interactions and incidental village calls are project originals under the [repository license](../../../LICENSE.md). Apart from the fire recordings below, other cues are edited from licensed third-party recordings by `scripts/audio/build-audio-assets.py`, driven by `scripts/audio/audio-manifest.json`. Raw source bundles are staged outside the repository and are never committed.

## Sources

| Pack | License | Commercial use | Modification | Attribution |
|---|---|---|---|---|
| Kenney — Impact Sounds | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | Yes | Yes | Not required |
| OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds) | [Creative Commons Zero 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/) | Yes | Yes | Not required |
| Sonniss GDC 2019 Game Audio Bundle | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | Yes | Yes | Not required |
| Sonniss GDC 2020 Game Audio Bundle | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | Yes | Yes | Not required |
| Sonniss GDC 2026 Game Audio Bundle | [Sonniss #GameAudioGDC Bundle Licensing Agreement](https://sonniss.com/gdc-bundle-license/) | Yes | Yes | Not required |
| Blockiverse VR (original) | All Rights Reserved | â€” | â€” | â€” |

### License restrictions

- **Creative Commons Zero 1.0 Universal** â€” None.
- **Sonniss #GameAudioGDC Bundle Licensing Agreement** â€” No resale as-is; no authorship claim on the original recordings; no use for training artificial intelligence technologies.

Terms were verified at each original provider rather than from search results or a mirror. Attribution is not required by any source used; this record exists for provenance.

## Original project audio

| Cue | Trigger | Provenance | Length | Channels |
|---|---|---|---|---|
| `music_menu` | Title and pause menus | Original â€” `scripts/audio/generate-audio.py` | 36.00s | mono |
| `music_day` | Daytime music bed | Original â€” `scripts/audio/generate-audio.py` | 32.40s | mono |
| `music_night` | Nighttime music bed | Original â€” `scripts/audio/generate-audio.py` | 35.20s | mono |
| `music_cave` | Underground music bed | Original â€” `scripts/audio/generate-audio.py` | 35.00s | mono |
| `bandage` | A field bandage is applied | Original â€” `scripts/audio/generate-audio.py` | 0.68s | mono |
| `waterfall_loop` | Freshwater or brine cascading onto an exposed surface | Original â€” spatial wash in `generate-cascades.py` | 21.00s | mono |
| `emberfall_loop` | Falling Emberflow landing nearby | Original â€” viscous bubbles and hiss in `generate-cascades.py` | 19.00s | mono |
| `quench` | Freshwater cools nearby Emberflow | Original â€” steam and bubbles in `environment_score.py` | 0.91s | mono |
| `snow_wind_loop` | Snowfall and blizzards | Original â€” gusts and ice grains in `environment_score.py` | 26.00s | stereo |
| `classic_block_break` | Block break, Classic Block Sounds enabled | Original â€” `scripts/audio/generate-audio.py` | 0.28s | mono |
| `classic_block_place` | Block place, Classic Block Sounds enabled | Original â€” `scripts/audio/generate-audio.py` | 0.20s | mono |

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

[CC0 recordings and original work](../../../scripts/audio/village-calls-sources.json). See [cast, timing and audition](ambient-calls.md). All clips use mono 24 kHz PCM. The last digit is the take number.

| File under `Resources/VillageCalls` | Trigger | Seconds | Source |
|---|---|---:|---|
| `tuftback_0.wav` | Tuftback activity | 1.080 | [michaelperfect](https://freesound.org/people/michaelperfect/sounds/710296/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `tuftback_1.wav` | Tuftback activity | 1.330 | [michaelperfect](https://freesound.org/people/michaelperfect/sounds/710298/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `tuftback_2.wav` | Tuftback activity | 1.822 | [michaelperfect](https://freesound.org/people/michaelperfect/sounds/710300/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `tuftback_3.wav` | Tuftback activity | 1.914 | [michaelperfect](https://freesound.org/people/michaelperfect/sounds/710299/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `tuftback_4.wav` | Tuftback activity | 1.108 | [zachrau](https://freesound.org/people/zachrau/sounds/362283/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `chimehorn_0.wav` | Chimehorn activity | 1.340 | [manofham](https://freesound.org/people/manofham/sounds/700378/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `chimehorn_1.wav` | Chimehorn activity | 1.440 | [manofham](https://freesound.org/people/manofham/sounds/700379/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `chimehorn_2.wav` | Chimehorn activity | 1.480 | [manofham](https://freesound.org/people/manofham/sounds/700380/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `chimehorn_3.wav` | Chimehorn activity | 1.941 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233130/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `chimehorn_4.wav` | Chimehorn activity | 1.704 | [spurioustransients](https://freesound.org/people/spurioustransients/sounds/513565/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ironcrest_ibex_0.wav` | Ironcrest Ibex activity | 0.900 | [Kinoton](https://freesound.org/people/Kinoton/sounds/581240/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ironcrest_ibex_1.wav` | Ironcrest Ibex activity | 0.991 | [Kinoton](https://freesound.org/people/Kinoton/sounds/581240/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ironcrest_ibex_2.wav` | Ironcrest Ibex activity | 1.280 | [papimre](https://freesound.org/people/papimre/sounds/842964/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ironcrest_ibex_3.wav` | Ironcrest Ibex activity | 0.836 | [TheKingOfGeeks360](https://freesound.org/people/TheKingOfGeeks360/sounds/777755/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ironcrest_ibex_4.wav` | Ironcrest Ibex activity | 0.783 | [aisselles](https://freesound.org/people/aisselles/sounds/722658/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `brambleback_0.wav` | Brambleback activity | 0.865 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233171/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `brambleback_1.wav` | Brambleback activity | 1.080 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233172/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `brambleback_2.wav` | Brambleback activity | 0.890 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233173/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `brambleback_3.wav` | Brambleback activity | 0.780 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233169/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `brambleback_4.wav` | Brambleback activity | 0.919 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233170/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sunpelt_0.wav` | Sunpelt activity | 1.180 | [Bansemer](https://freesound.org/people/Bansemer/sounds/205929/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sunpelt_1.wav` | Sunpelt activity | 0.870 | [Bansemer](https://freesound.org/people/Bansemer/sounds/205929/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sunpelt_2.wav` | Sunpelt activity | 1.450 | [Bansemer](https://freesound.org/people/Bansemer/sounds/205929/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sunpelt_3.wav` | Sunpelt activity | 0.374 | [burgersmoke](https://freesound.org/people/burgersmoke/sounds/640992/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sunpelt_4.wav` | Sunpelt activity | 0.577 | [burgersmoke](https://freesound.org/people/burgersmoke/sounds/640990/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_0.wav` | Frostpad activity | 1.425 | [ilmari_freesound](https://freesound.org/people/ilmari_freesound/sounds/664629/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_1.wav` | Frostpad activity | 0.810 | [ilmari_freesound](https://freesound.org/people/ilmari_freesound/sounds/664636/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_2.wav` | Frostpad · bark | 0.438 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479642/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_3.wav` | Frostpad · howl | 1.881 | [Latranz](https://freesound.org/people/Latranz/sounds/518566/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_4.wav` | Frostpad · growl | 2.181 | [abhisheky948](https://freesound.org/people/abhisheky948/sounds/625500/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_5.wav` | Frostpad · howl | 1.411 | [Filmscore](https://freesound.org/people/Filmscore/sounds/340991/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `frostpad_6.wav` | Frostpad · howl | 2.744 | [abhisheky948](https://freesound.org/people/abhisheky948/sounds/625499/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sailbill_0.wav` | Sailbill activity | 0.276 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `sailbill_1.wav` | Sailbill activity | 0.506 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `sailbill_2.wav` | Sailbill activity | 0.736 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `sailbill_3.wav` | Sailbill activity | 0.202 | [OwennewO](https://freesound.org/people/OwennewO/sounds/719110/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sailbill_4.wav` | Sailbill activity | 0.311 | [Mikes-MultiMedia](https://freesound.org/people/Mikes-MultiMedia/sounds/418509/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `windcrest_0.wav` | Windcrest activity | 0.419 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `windcrest_1.wav` | Windcrest activity | 0.499 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `windcrest_2.wav` | Windcrest activity | 0.429 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `windcrest_3.wav` | Windcrest activity | 0.572 | [richwise](https://freesound.org/people/richwise/sounds/811988/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `windcrest_4.wav` | Windcrest activity | 0.725 | [mike_stranks](https://freesound.org/people/mike_stranks/sounds/344499/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedwing_0.wav` | Reedwing flight | 0.735 | [bajko](https://freesound.org/people/bajko/sounds/328398/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedwing_1.wav` | Reedwing flight | 0.895 | [bajko](https://freesound.org/people/bajko/sounds/328398/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedwing_2.wav` | Reedwing flight | 0.662 | [bajko](https://freesound.org/people/bajko/sounds/328398/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedwing_3.wav` | Reedwing flight | 0.780 | [fran_marenco](https://freesound.org/people/fran_marenco/sounds/852878/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedwing_4.wav` | Reedwing flight | 0.801 | [Mafon2](https://freesound.org/people/Mafon2/sounds/443047/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `lantern_swift_0.wav` | Lantern Swift activity | 0.419 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `lantern_swift_1.wav` | Lantern Swift activity | 0.499 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `lantern_swift_2.wav` | Lantern Swift activity | 0.429 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `lantern_swift_3.wav` | Lantern Swift activity | 0.325 | [keweldog](https://freesound.org/people/keweldog/sounds/181132/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `lantern_swift_4.wav` | Lantern Swift activity | 0.635 | [JPBILLINGSLEYJR](https://freesound.org/people/JPBILLINGSLEYJR/sounds/465889/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snowkite_0.wav` | Snowkite activity | 0.419 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `snowkite_1.wav` | Snowkite activity | 0.499 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `snowkite_2.wav` | Snowkite activity | 0.429 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `snowkite_3.wav` | Snowkite activity | 0.744 | [danieldouch](https://freesound.org/people/danieldouch/sounds/167302/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snowkite_4.wav` | Snowkite activity | 1.126 | [itinerantmonk108](https://freesound.org/people/itinerantmonk108/sounds/683955/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siftfoot_0.wav` | Siftfoot activity | 0.419 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `siftfoot_1.wav` | Siftfoot activity | 0.499 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `siftfoot_2.wav` | Siftfoot activity | 0.429 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `siftfoot_3.wav` | Siftfoot activity | 0.731 | [RICHERlandTV](https://freesound.org/people/RICHERlandTV/sounds/435748/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siftfoot_4.wav` | Siftfoot activity | 1.229 | [Breviceps](https://freesound.org/people/Breviceps/sounds/583077/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `mossback_hare_0.wav` | Mossback Hare activity | 0.419 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `mossback_hare_1.wav` | Mossback Hare activity | 0.499 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `mossback_hare_2.wav` | Mossback Hare activity | 0.429 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `mossback_hare_3.wav` | Mossback Hare activity | 1.040 | [kessir](https://freesound.org/people/kessir/sounds/372075/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `mossback_hare_4.wav` | Mossback Hare activity | 0.984 | [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430055/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `quartzwing_moth_0.wav` | Quartzwing Moth activity | 0.464 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `quartzwing_moth_1.wav` | Quartzwing Moth activity | 0.554 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `quartzwing_moth_2.wav` | Quartzwing Moth activity | 0.644 | [Blockiverse](../../../LICENSE.md) · [Original](../../../LICENSE.md) |
| `quartzwing_moth_3.wav` | Quartzwing Moth activity | 0.603 | [HYPERBLOODHELL](https://freesound.org/people/HYPERBLOODHELL/sounds/693457/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `quartzwing_moth_4.wav` | Quartzwing Moth activity | 0.666 | [kalhan](https://freesound.org/people/kalhan/sounds/482733/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `gloam_snail_0.wav` | Gloam Snail · water movement | 0.369 | [roisin.gleeson](https://freesound.org/people/roisin.gleeson/sounds/783807/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `gloam_snail_1.wav` | Gloam Snail · water movement | 0.365 | [roisin.gleeson](https://freesound.org/people/roisin.gleeson/sounds/783807/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `gloam_snail_2.wav` | Gloam Snail · water movement | 0.253 | [roisin.gleeson](https://freesound.org/people/roisin.gleeson/sounds/783807/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `gloam_snail_3.wav` | Gloam Snail · water movement | 0.413 | [giddster](https://freesound.org/people/giddster/sounds/805676/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `gloam_snail_4.wav` | Gloam Snail · water movement | 0.385 | [N-RAZM](https://freesound.org/people/N-RAZM/sounds/390391/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ribbonfin_0.wav` | Ribbonfin · water movement | 0.425 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ribbonfin_1.wav` | Ribbonfin · water movement | 0.421 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ribbonfin_2.wav` | Ribbonfin · water movement | 0.417 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ribbonfin_3.wav` | Ribbonfin · water movement | 0.447 | [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316598/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ribbonfin_4.wav` | Ribbonfin · water movement | 0.459 | [TRP](https://freesound.org/people/TRP/sounds/568819/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `glass_minnow_0.wav` | Glass Minnow · water movement | 0.290 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `glass_minnow_1.wav` | Glass Minnow · water movement | 0.287 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `glass_minnow_2.wav` | Glass Minnow · water movement | 0.285 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `glass_minnow_3.wav` | Glass Minnow · water movement | 0.300 | [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316594/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `glass_minnow_4.wav` | Glass Minnow · water movement | 0.278 | [JazzyBay](https://freesound.org/people/JazzyBay/sounds/435055/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltback_terrapin_0.wav` | Siltback Terrapin · water movement | 0.744 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltback_terrapin_1.wav` | Siltback Terrapin · water movement | 0.735 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltback_terrapin_2.wav` | Siltback Terrapin · water movement | 0.727 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltback_terrapin_3.wav` | Siltback Terrapin · water movement | 0.760 | [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316596/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltback_terrapin_4.wav` | Siltback Terrapin · water movement | 0.750 | [TRP](https://freesound.org/people/TRP/sounds/568819/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltfan_shrimp_0.wav` | Saltfan Shrimp · water movement | 0.274 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltfan_shrimp_1.wav` | Saltfan Shrimp · water movement | 0.271 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltfan_shrimp_2.wav` | Saltfan Shrimp · water movement | 0.269 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltfan_shrimp_3.wav` | Saltfan Shrimp · water movement | 0.270 | [giddster](https://freesound.org/people/giddster/sounds/805676/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltfan_shrimp_4.wav` | Saltfan Shrimp · water movement | 0.278 | [N-RAZM](https://freesound.org/people/N-RAZM/sounds/390391/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `duskfin_0.wav` | Duskfin · water movement | 0.536 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `duskfin_1.wav` | Duskfin · water movement | 0.530 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `duskfin_2.wav` | Duskfin · water movement | 0.525 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `duskfin_3.wav` | Duskfin · water movement | 0.533 | [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316590/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `duskfin_4.wav` | Duskfin · water movement | 0.547 | [TRP](https://freesound.org/people/TRP/sounds/568819/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `kelpback_ray_0.wav` | Kelpback Ray · water movement | 0.845 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `kelpback_ray_1.wav` | Kelpback Ray · water movement | 0.875 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `kelpback_ray_2.wav` | Kelpback Ray · water movement | 0.864 | [dawidwmika](https://freesound.org/people/dawidwmika/sounds/372518/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `kelpback_ray_3.wav` | Kelpback Ray · water movement | 0.820 | [TRP](https://freesound.org/people/TRP/sounds/568819/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `kelpback_ray_4.wav` | Kelpback Ray · water movement | 0.831 | [Danjocross](https://freesound.org/people/Danjocross/sounds/503208/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `flap_0.wav` | Bird wing stroke | 0.290 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479605/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `flap_1.wav` | Bird wing stroke | 0.297 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479605/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `flap_2.wav` | Bird wing stroke | 0.306 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479605/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `flap_3.wav` | Bird wing stroke | 0.339 | [zouzmusic](https://freesound.org/people/zouzmusic/sounds/414671/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `flap_4.wav` | Bird wing stroke | 0.368 | [IENBA](https://freesound.org/people/IENBA/sounds/832945/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `terrapin_huff_0.wav` | Terrapin on land | 0.306 | [15GPanskaCepelak_Adam](https://freesound.org/people/15GPanskaCepelak_Adam/sounds/461839/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `terrapin_huff_1.wav` | Terrapin on land | 0.257 | [giddster](https://freesound.org/people/giddster/sounds/336531/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `terrapin_huff_2.wav` | Terrapin on land | 0.338 | [Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/766729/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `veilpaw_0.wav` | Veilpaw activity | 1.116 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [dmnvz](https://freesound.org/people/dmnvz/sounds/397882/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `veilpaw_1.wav` | Veilpaw activity | 0.879 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [mhtaylor67](https://freesound.org/people/mhtaylor67/sounds/126037/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `veilpaw_2.wav` | Veilpaw activity | 1.248 | [Wrenasmir](https://freesound.org/people/Wrenasmir/sounds/455492/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `veilpaw_3.wav` | Veilpaw activity | 1.230 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [gadzooks](https://freesound.org/people/gadzooks/sounds/397655/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `veilpaw_4.wav` | Veilpaw activity | 1.429 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [15GPanskaCepelak_Adam](https://freesound.org/people/15GPanskaCepelak_Adam/sounds/461839/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedcaller_0.wav` | Reedcaller activity | 0.781 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479833/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Breviceps](https://freesound.org/people/Breviceps/sounds/583077/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedcaller_1.wav` | Reedcaller activity | 0.923 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479833/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [alexdecastro](https://freesound.org/people/alexdecastro/sounds/709431/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedcaller_2.wav` | Reedcaller activity | 1.015 | [Breviceps](https://freesound.org/people/Breviceps/sounds/583077/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479833/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedcaller_3.wav` | Reedcaller activity | 1.300 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479833/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479833/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316598/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `reedcaller_4.wav` | Reedcaller activity | 1.110 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479833/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430055/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `dunewheel_0.wav` | Dunewheel activity | 0.970 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263889/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528177/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/438684/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `dunewheel_1.wav` | Dunewheel activity | 1.082 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233184/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263888/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `dunewheel_2.wav` | Dunewheel activity | 1.191 | [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233186/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263884/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `dunewheel_3.wav` | Dunewheel activity | 1.093 | [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528178/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263889/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/438684/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `dunewheel_4.wav` | Dunewheel activity | 0.999 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233137/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263888/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hollowbell_0.wav` | Hollowbell activity | 1.859 | [craigsmith](https://freesound.org/people/craigsmith/sounds/438202/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [schots](https://freesound.org/people/schots/sounds/382736/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hollowbell_1.wav` | Hollowbell activity | 1.768 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479978/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [lwdickens](https://freesound.org/people/lwdickens/sounds/263489/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hollowbell_2.wav` | Hollowbell activity | 1.670 | [craigsmith](https://freesound.org/people/craigsmith/sounds/438202/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Latranz](https://freesound.org/people/Latranz/sounds/518566/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hollowbell_3.wav` | Hollowbell activity | 1.976 | [craigsmith](https://freesound.org/people/craigsmith/sounds/479978/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Latranz](https://freesound.org/people/Latranz/sounds/518566/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hollowbell_4.wav` | Hollowbell activity | 1.945 | [craigsmith](https://freesound.org/people/craigsmith/sounds/438202/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [IchBinChrist](https://freesound.org/people/IchBinChrist/sounds/407631/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `vaultback_0.wav` | Vaultback activity | 1.544 | [craigsmith](https://freesound.org/people/craigsmith/sounds/675737/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233173/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `vaultback_1.wav` | Vaultback activity | 1.714 | [craigsmith](https://freesound.org/people/craigsmith/sounds/438684/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [IchBinChrist](https://freesound.org/people/IchBinChrist/sounds/407631/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `vaultback_2.wav` | Vaultback activity | 1.200 | [craigsmith](https://freesound.org/people/craigsmith/sounds/675741/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [wwstudioswastaken](https://freesound.org/people/wwstudioswastaken/sounds/624342/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `vaultback_3.wav` | Vaultback activity | 1.835 | [craigsmith](https://freesound.org/people/craigsmith/sounds/675737/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479677/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `vaultback_4.wav` | Vaultback activity | 1.419 | [craigsmith](https://freesound.org/people/craigsmith/sounds/675741/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/438684/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233170/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `shadehorn_0.wav` | Shadehorn activity | 0.831 | [IchBinChrist](https://freesound.org/people/IchBinChrist/sounds/407631/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233137/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `shadehorn_1.wav` | Shadehorn activity | 1.046 | [ReadeOnly](https://freesound.org/people/ReadeOnly/sounds/186921/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [metaepitome](https://freesound.org/people/metaepitome/sounds/275388/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `shadehorn_2.wav` | Shadehorn activity | 1.662 | [lwdickens](https://freesound.org/people/lwdickens/sounds/263489/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479677/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `shadehorn_3.wav` | Shadehorn activity | 1.047 | [IchBinChrist](https://freesound.org/people/IchBinChrist/sounds/407631/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479792/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `shadehorn_4.wav` | Shadehorn activity | 1.370 | [TheKingOfGeeks360](https://freesound.org/people/TheKingOfGeeks360/sounds/825399/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [ReadeOnly](https://freesound.org/people/ReadeOnly/sounds/186921/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233137/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rootlurker_0.wav` | Rootlurker activity | 1.074 | [Kinoton](https://freesound.org/people/Kinoton/sounds/656033/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Breviceps](https://freesound.org/people/Breviceps/sounds/583077/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rootlurker_1.wav` | Rootlurker activity | 1.060 | [Kinoton](https://freesound.org/people/Kinoton/sounds/656033/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430055/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rootlurker_2.wav` | Rootlurker activity | 1.274 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528177/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [kessir](https://freesound.org/people/kessir/sounds/372075/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rootlurker_3.wav` | Rootlurker activity | 1.206 | [Kinoton](https://freesound.org/people/Kinoton/sounds/656033/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Breviceps](https://freesound.org/people/Breviceps/sounds/547393/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rootlurker_4.wav` | Rootlurker activity | 1.204 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Breviceps](https://freesound.org/people/Breviceps/sounds/583077/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Kinoton](https://freesound.org/people/Kinoton/sounds/656033/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `slate_rattler_0.wav` | Slate Rattler activity | 0.913 | [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528177/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263884/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `slate_rattler_1.wav` | Slate Rattler activity | 1.111 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263888/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528178/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `slate_rattler_2.wav` | Slate Rattler activity | 0.757 | [Wrenasmir](https://freesound.org/people/Wrenasmir/sounds/455495/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263884/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `slate_rattler_3.wav` | Slate Rattler activity | 0.927 | [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528177/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263888/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `slate_rattler_4.wav` | Slate Rattler activity | 1.165 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263884/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [fthgurdy](https://freesound.org/people/fthgurdy/sounds/528178/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltmaw_0.wav` | Siltmaw activity | 0.873 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233169/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [alexdecastro](https://freesound.org/people/alexdecastro/sounds/709431/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316596/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltmaw_1.wav` | Siltmaw activity | 0.942 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233184/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [N-RAZM](https://freesound.org/people/N-RAZM/sounds/390391/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltmaw_2.wav` | Siltmaw activity | 1.071 | [alexdecastro](https://freesound.org/people/alexdecastro/sounds/709431/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233172/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316590/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltmaw_3.wav` | Siltmaw activity | 0.909 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233186/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Breviceps](https://freesound.org/people/Breviceps/sounds/583077/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316594/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `siltmaw_4.wav` | Siltmaw activity | 1.138 | [alexdecastro](https://freesound.org/people/alexdecastro/sounds/709431/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/233184/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316598/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rime_prowler_0.wav` | Rime Prowler activity | 1.929 | [Wrenasmir](https://freesound.org/people/Wrenasmir/sounds/455495/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rime_prowler_1.wav` | Rime Prowler activity | 1.734 | [Kinoton](https://freesound.org/people/Kinoton/sounds/656619/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rime_prowler_2.wav` | Rime Prowler activity | 1.982 | [Wrenasmir](https://freesound.org/people/Wrenasmir/sounds/455495/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [tjandrasounds](https://freesound.org/people/tjandrasounds/sounds/201584/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [IchBinChrist](https://freesound.org/people/IchBinChrist/sounds/407631/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rime_prowler_3.wav` | Rime Prowler activity | 2.108 | [Kinoton](https://freesound.org/people/Kinoton/sounds/656619/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479633/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [Wrenasmir](https://freesound.org/people/Wrenasmir/sounds/455495/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rime_prowler_4.wav` | Rime Prowler activity | 1.906 | [Wrenasmir](https://freesound.org/people/Wrenasmir/sounds/455495/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [IchBinChrist](https://freesound.org/people/IchBinChrist/sounds/407631/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rift_skimmer_0.wav` | Rift Skimmer activity | 0.947 | [burgersmoke](https://freesound.org/people/burgersmoke/sounds/640992/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [RatBird](https://freesound.org/people/RatBird/sounds/570203/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rift_skimmer_1.wav` | Rift Skimmer activity | 0.882 | [RICHERlandTV](https://freesound.org/people/RICHERlandTV/sounds/435748/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [craigsmith](https://freesound.org/people/craigsmith/sounds/479605/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rift_skimmer_2.wav` | Rift Skimmer activity | 0.999 | [kessir](https://freesound.org/people/kessir/sounds/372075/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [zouzmusic](https://freesound.org/people/zouzmusic/sounds/414671/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rift_skimmer_3.wav` | Rift Skimmer activity | 0.948 | [Bansemer](https://freesound.org/people/Bansemer/sounds/205929/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [kalhan](https://freesound.org/people/kalhan/sounds/482733/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `rift_skimmer_4.wav` | Rift Skimmer activity | 1.060 | [burgersmoke](https://freesound.org/people/burgersmoke/sounds/640990/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [RatBird](https://freesound.org/people/RatBird/sounds/570203/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltclaw_0.wav` | Saltclaw activity | 0.935 | [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263888/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [alexdecastro](https://freesound.org/people/alexdecastro/sounds/709431/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltclaw_1.wav` | Saltclaw activity | 0.781 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [giddster](https://freesound.org/people/giddster/sounds/805676/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltclaw_2.wav` | Saltclaw activity | 0.974 | [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263889/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [alexdecastro](https://freesound.org/people/alexdecastro/sounds/709431/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltclaw_3.wav` | Saltclaw activity | 1.096 | [JarredGibb](https://freesound.org/people/JarredGibb/sounds/219042/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316598/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `saltclaw_4.wav` | Saltclaw activity | 0.885 | [BeeProductive](https://freesound.org/people/BeeProductive/sounds/430027/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [JarredGibb](https://freesound.org/people/JarredGibb/sounds/263888/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) + [EpicWizard](https://freesound.org/people/EpicWizard/sounds/316596/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_0_0.wav` | Human ponder, voice 0 (on hold) | 1.536 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_0_1.wav` | Human ponder, voice 0 (on hold) | 1.420 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469604/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_0_2.wav` | Human ponder, voice 0 (on hold) | 1.034 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469606/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_0_0.wav` | Human query, voice 0 (on hold) | 1.042 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469605/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_0_1.wav` | Human query, voice 0 (on hold) | 0.434 | [Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/812298/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_0_2.wav` | Human query, voice 0 (on hold) | 0.577 | [davdud101](https://freesound.org/people/davdud101/sounds/150505/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_0_0.wav` | Human sigh, voice 0 (on hold) | 0.825 | [IENBA](https://freesound.org/people/IENBA/sounds/850702/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_0_1.wav` | Human sigh, voice 0 (on hold) | 0.688 | [IENBA](https://freesound.org/people/IENBA/sounds/850702/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_0_2.wav` | Human sigh, voice 0 (on hold) | 1.246 | [IENBA](https://freesound.org/people/IENBA/sounds/850702/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_0_0.wav` | Human cough, voice 0 (on hold) | 1.870 | [ThabzMalik](https://freesound.org/people/ThabzMalik/sounds/767045/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_0_1.wav` | Human cough, voice 0 (on hold) | 0.876 | [aldenroth2](https://freesound.org/people/aldenroth2/sounds/272029/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_0_2.wav` | Human cough, voice 0 (on hold) | 1.085 | [qubodup](https://freesound.org/people/qubodup/sounds/743360/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_0_0.wav` | Human sneeze, voice 0 (on hold) | 0.880 | [necrossauro](https://freesound.org/people/necrossauro/sounds/777233/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_0_1.wav` | Human sneeze, voice 0 (on hold) | 1.000 | [necrossauro](https://freesound.org/people/necrossauro/sounds/777233/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_0_2.wav` | Human sneeze, voice 0 (on hold) | 1.070 | [necrossauro](https://freesound.org/people/necrossauro/sounds/777233/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_0_0.wav` | Human laugh, voice 0 (on hold) | 1.740 | [cchenail](https://freesound.org/people/cchenail/sounds/611480/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_0_1.wav` | Human laugh, voice 0 (on hold) | 1.610 | [cchenail](https://freesound.org/people/cchenail/sounds/611480/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_0_2.wav` | Human laugh, voice 0 (on hold) | 1.340 | [cchenail](https://freesound.org/people/cchenail/sounds/611480/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_0_0.wav` | Human giggle, voice 0 (on hold) | 1.190 | [se2001](https://freesound.org/people/se2001/sounds/463814/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_0_1.wav` | Human giggle, voice 0 (on hold) | 1.080 | [se2001](https://freesound.org/people/se2001/sounds/463814/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_0_2.wav` | Human giggle, voice 0 (on hold) | 1.220 | [se2001](https://freesound.org/people/se2001/sounds/463814/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `greet_0_0.wav` | Human greet, voice 0 (on hold) | 0.603 | [Kokoro 82M · am_michael · Hi!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_0_1.wav` | Human greet, voice 0 (on hold) | 0.585 | [Kokoro 82M · am_michael · Hey!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_0_2.wav` | Human greet, voice 0 (on hold) | 0.725 | [Kokoro 82M · am_michael · Hello!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `snore_0_0.wav` | Human snore, voice 0 (on hold) | 1.650 | [khenshom](https://freesound.org/people/khenshom/sounds/500803/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_0_1.wav` | Human snore, voice 0 (on hold) | 0.940 | [khenshom](https://freesound.org/people/khenshom/sounds/500803/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_0_2.wav` | Human snore, voice 0 (on hold) | 1.450 | [khenshom](https://freesound.org/people/khenshom/sounds/500803/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_0_0.wav` | Human hum, voice 0 (on hold) | 1.536 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_0_1.wav` | Human hum, voice 0 (on hold) | 1.539 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_0_2.wav` | Human hum, voice 0 (on hold) | 1.541 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_0_0.wav` | Human grunt, voice 0 (on hold) | 0.640 | [sketchygio](https://freesound.org/people/sketchygio/sounds/144907/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_0_1.wav` | Human grunt, voice 0 (on hold) | 0.640 | [sketchygio](https://freesound.org/people/sketchygio/sounds/144907/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_0_2.wav` | Human grunt, voice 0 (on hold) | 0.680 | [AbuNijmeh](https://freesound.org/people/AbuNijmeh/sounds/319104/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_1_0.wav` | Human ponder, voice 1 (on hold) | 0.445 | [kanyonwyvern](https://freesound.org/people/kanyonwyvern/sounds/727359/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_1_1.wav` | Human ponder, voice 1 (on hold) | 0.969 | [kanyonwyvern](https://freesound.org/people/kanyonwyvern/sounds/727359/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_1_2.wav` | Human ponder, voice 1 (on hold) | 0.405 | [kanyonwyvern](https://freesound.org/people/kanyonwyvern/sounds/727359/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_1_0.wav` | Human query, voice 1 (on hold) | 0.693 | [esperar](https://freesound.org/people/esperar/sounds/170768/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_1_1.wav` | Human query, voice 1 (on hold) | 0.716 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_1_2.wav` | Human query, voice 1 (on hold) | 0.811 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_1_0.wav` | Human sigh, voice 1 (on hold) | 1.020 | [monsterthing](https://freesound.org/people/monsterthing/sounds/663651/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_1_1.wav` | Human sigh, voice 1 (on hold) | 1.554 | [SpliceSound](https://freesound.org/people/SpliceSound/sounds/218311/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_1_2.wav` | Human sigh, voice 1 (on hold) | 1.265 | [SpliceSound](https://freesound.org/people/SpliceSound/sounds/218311/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_1_0.wav` | Human cough, voice 1 (on hold) | 0.836 | [Reitanna](https://freesound.org/people/Reitanna/sounds/343880/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_1_1.wav` | Human cough, voice 1 (on hold) | 1.463 | [Reitanna](https://freesound.org/people/Reitanna/sounds/343986/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_1_2.wav` | Human cough, voice 1 (on hold) | 1.600 | [Clurky](https://freesound.org/people/Clurky/sounds/426271/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_1_0.wav` | Human sneeze, voice 1 (on hold) | 1.050 | [JGrayArt](https://freesound.org/people/JGrayArt/sounds/156844/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_1_1.wav` | Human sneeze, voice 1 (on hold) | 1.100 | [JGrayArt](https://freesound.org/people/JGrayArt/sounds/156844/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_1_2.wav` | Human sneeze, voice 1 (on hold) | 1.090 | [JGrayArt](https://freesound.org/people/JGrayArt/sounds/156844/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_1_0.wav` | Human laugh, voice 1 (on hold) | 2.130 | [giordrix](https://freesound.org/people/giordrix/sounds/511171/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_1_1.wav` | Human laugh, voice 1 (on hold) | 2.450 | [giordrix](https://freesound.org/people/giordrix/sounds/511171/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_1_2.wav` | Human laugh, voice 1 (on hold) | 2.800 | [giordrix](https://freesound.org/people/giordrix/sounds/511171/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_1_0.wav` | Human giggle, voice 1 (on hold) | 0.871 | [Reitanna](https://freesound.org/people/Reitanna/sounds/235165/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_1_1.wav` | Human giggle, voice 1 (on hold) | 0.778 | [Reitanna](https://freesound.org/people/Reitanna/sounds/235166/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_1_2.wav` | Human giggle, voice 1 (on hold) | 0.627 | [Reitanna](https://freesound.org/people/Reitanna/sounds/235168/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `greet_1_0.wav` | Human greet, voice 1 (on hold) | 0.542 | [Kokoro 82M · af_heart · Hi!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_1_1.wav` | Human greet, voice 1 (on hold) | 0.504 | [Kokoro 82M · af_heart · Hey!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_1_2.wav` | Human greet, voice 1 (on hold) | 0.616 | [Kokoro 82M · af_heart · Hello!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `snore_1_0.wav` | Human snore, voice 1 (on hold) | 2.300 | [Filmscore](https://freesound.org/people/Filmscore/sounds/340995/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_1_1.wav` | Human snore, voice 1 (on hold) | 2.240 | [Filmscore](https://freesound.org/people/Filmscore/sounds/340995/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_1_2.wav` | Human snore, voice 1 (on hold) | 2.380 | [Filmscore](https://freesound.org/people/Filmscore/sounds/340995/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_1_0.wav` | Human hum, voice 1 (on hold) | 2.492 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_1_1.wav` | Human hum, voice 1 (on hold) | 2.488 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_1_2.wav` | Human hum, voice 1 (on hold) | 2.502 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_1_0.wav` | Human grunt, voice 1 (on hold) | 0.430 | [Reitanna](https://freesound.org/people/Reitanna/sounds/242622/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_1_1.wav` | Human grunt, voice 1 (on hold) | 0.406 | [Reitanna](https://freesound.org/people/Reitanna/sounds/242623/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_1_2.wav` | Human grunt, voice 1 (on hold) | 0.470 | [Reitanna](https://freesound.org/people/Reitanna/sounds/343870/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_2_0.wav` | Human ponder, voice 2 (on hold) | 1.143 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469606/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_2_1.wav` | Human ponder, voice 2 (on hold) | 1.708 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_2_2.wav` | Human ponder, voice 2 (on hold) | 1.583 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469604/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_2_0.wav` | Human query, voice 2 (on hold) | 0.635 | [davdud101](https://freesound.org/people/davdud101/sounds/150505/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_2_1.wav` | Human query, voice 2 (on hold) | 0.446 | [Sadiquecat](https://freesound.org/people/Sadiquecat/sounds/812296/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_2_2.wav` | Human query, voice 2 (on hold) | 0.613 | [ssierra1202](https://freesound.org/people/ssierra1202/sounds/391967/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_2_0.wav` | Human sigh, voice 2 (on hold) | 1.382 | [IENBA](https://freesound.org/people/IENBA/sounds/850702/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_2_1.wav` | Human sigh, voice 2 (on hold) | 0.957 | [ValentinPetiteau](https://freesound.org/people/ValentinPetiteau/sounds/569568/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_2_2.wav` | Human sigh, voice 2 (on hold) | 0.958 | [ValentinPetiteau](https://freesound.org/people/ValentinPetiteau/sounds/569568/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_2_0.wav` | Human cough, voice 2 (on hold) | 0.816 | [Kragnour](https://freesound.org/people/Kragnour/sounds/473867/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_2_1.wav` | Human cough, voice 2 (on hold) | 0.880 | [dastudiospr](https://freesound.org/people/dastudiospr/sounds/537150/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_2_2.wav` | Human cough, voice 2 (on hold) | 1.340 | [randbsoundbites](https://freesound.org/people/randbsoundbites/sounds/804884/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_2_0.wav` | Human sneeze, voice 2 (on hold) | 1.580 | [Manim8](https://freesound.org/people/Manim8/sounds/469122/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_2_1.wav` | Human sneeze, voice 2 (on hold) | 1.000 | [JGrayArt](https://freesound.org/people/JGrayArt/sounds/156843/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_2_2.wav` | Human sneeze, voice 2 (on hold) | 1.200 | [domrodrig](https://freesound.org/people/domrodrig/sounds/119102/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_2_0.wav` | Human laugh, voice 2 (on hold) | 1.630 | [arbernaut](https://freesound.org/people/arbernaut/sounds/450528/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_2_1.wav` | Human laugh, voice 2 (on hold) | 2.060 | [arbernaut](https://freesound.org/people/arbernaut/sounds/450528/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_2_2.wav` | Human laugh, voice 2 (on hold) | 2.130 | [arbernaut](https://freesound.org/people/arbernaut/sounds/450528/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_2_0.wav` | Human giggle, voice 2 (on hold) | 1.350 | [SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/643665/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_2_1.wav` | Human giggle, voice 2 (on hold) | 1.280 | [SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/643665/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_2_2.wav` | Human giggle, voice 2 (on hold) | 1.310 | [SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/643665/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `greet_2_0.wav` | Human greet, voice 2 (on hold) | 0.729 | [Kokoro 82M · bm_george · Hi!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_2_1.wav` | Human greet, voice 2 (on hold) | 0.706 | [Kokoro 82M · bm_george · Hey!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_2_2.wav` | Human greet, voice 2 (on hold) | 0.859 | [Kokoro 82M · bm_george · Hello!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `snore_2_0.wav` | Human snore, voice 2 (on hold) | 1.600 | [khenshom](https://freesound.org/people/khenshom/sounds/678573/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_2_1.wav` | Human snore, voice 2 (on hold) | 2.340 | [khenshom](https://freesound.org/people/khenshom/sounds/678573/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_2_2.wav` | Human snore, voice 2 (on hold) | 1.660 | [khenshom](https://freesound.org/people/khenshom/sounds/678573/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_2_0.wav` | Human hum, voice 2 (on hold) | 1.711 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_2_1.wav` | Human hum, voice 2 (on hold) | 1.719 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_2_2.wav` | Human hum, voice 2 (on hold) | 1.720 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_2_0.wav` | Human grunt, voice 2 (on hold) | 0.790 | [Halgrimm](https://freesound.org/people/Halgrimm/sounds/218895/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_2_1.wav` | Human grunt, voice 2 (on hold) | 0.810 | [Halgrimm](https://freesound.org/people/Halgrimm/sounds/218895/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_2_2.wav` | Human grunt, voice 2 (on hold) | 0.960 | [Halgrimm](https://freesound.org/people/Halgrimm/sounds/218895/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_3_0.wav` | Human ponder, voice 3 (on hold) | 0.428 | [kanyonwyvern](https://freesound.org/people/kanyonwyvern/sounds/727359/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_3_1.wav` | Human ponder, voice 3 (on hold) | 0.929 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_3_2.wav` | Human ponder, voice 3 (on hold) | 1.044 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_3_0.wav` | Human query, voice 3 (on hold) | 0.875 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_3_1.wav` | Human query, voice 3 (on hold) | 0.741 | [esperar](https://freesound.org/people/esperar/sounds/170768/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_3_2.wav` | Human query, voice 3 (on hold) | 0.771 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_3_0.wav` | Human sigh, voice 3 (on hold) | 1.365 | [SpliceSound](https://freesound.org/people/SpliceSound/sounds/218311/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_3_1.wav` | Human sigh, voice 3 (on hold) | 1.979 | [Drkvixn91](https://freesound.org/people/Drkvixn91/sounds/318084/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_3_2.wav` | Human sigh, voice 3 (on hold) | 1.954 | [SpliceSound](https://freesound.org/people/SpliceSound/sounds/218311/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_3_0.wav` | Human cough, voice 3 (on hold) | 1.260 | [khenshom](https://freesound.org/people/khenshom/sounds/511103/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_3_1.wav` | Human cough, voice 3 (on hold) | 1.810 | [bowlingballout](https://freesound.org/people/bowlingballout/sounds/87412/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_3_2.wav` | Human cough, voice 3 (on hold) | 2.360 | [moxobna](https://freesound.org/people/moxobna/sounds/63679/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_3_0.wav` | Human sneeze, voice 3 (on hold) | 1.340 | [Vanalosswen](https://freesound.org/people/Vanalosswen/sounds/580831/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_3_1.wav` | Human sneeze, voice 3 (on hold) | 0.690 | [macohibs](https://freesound.org/people/macohibs/sounds/539224/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_3_2.wav` | Human sneeze, voice 3 (on hold) | 0.570 | [khenshom](https://freesound.org/people/khenshom/sounds/511103/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_3_0.wav` | Human laugh, voice 3 (on hold) | 1.540 | [BlueSiren](https://freesound.org/people/BlueSiren/sounds/382998/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_3_1.wav` | Human laugh, voice 3 (on hold) | 1.460 | [BlueSiren](https://freesound.org/people/BlueSiren/sounds/382998/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_3_2.wav` | Human laugh, voice 3 (on hold) | 1.360 | [BlueSiren](https://freesound.org/people/BlueSiren/sounds/382998/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_3_0.wav` | Human giggle, voice 3 (on hold) | 1.200 | [BlueSiren](https://freesound.org/people/BlueSiren/sounds/382998/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_3_1.wav` | Human giggle, voice 3 (on hold) | 1.530 | [BlueSiren](https://freesound.org/people/BlueSiren/sounds/382998/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_3_2.wav` | Human giggle, voice 3 (on hold) | 0.980 | [BlueSiren](https://freesound.org/people/BlueSiren/sounds/382998/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `greet_3_0.wav` | Human greet, voice 3 (on hold) | 0.574 | [Kokoro 82M · bf_emma · Hi!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_3_1.wav` | Human greet, voice 3 (on hold) | 0.530 | [Kokoro 82M · bf_emma · Hey!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_3_2.wav` | Human greet, voice 3 (on hold) | 0.651 | [Kokoro 82M · bf_emma · Hello!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `snore_3_0.wav` | Human snore, voice 3 (on hold) | 1.360 | [IENBA](https://freesound.org/people/IENBA/sounds/861687/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_3_1.wav` | Human snore, voice 3 (on hold) | 1.410 | [IENBA](https://freesound.org/people/IENBA/sounds/861687/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_3_2.wav` | Human snore, voice 3 (on hold) | 2.770 | [IENBA](https://freesound.org/people/IENBA/sounds/861687/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_3_0.wav` | Human hum, voice 3 (on hold) | 2.704 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_3_1.wav` | Human hum, voice 3 (on hold) | 2.702 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_3_2.wav` | Human hum, voice 3 (on hold) | 2.719 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_3_0.wav` | Human grunt, voice 3 (on hold) | 0.500 | [martian](https://freesound.org/people/martian/sounds/218908/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_3_1.wav` | Human grunt, voice 3 (on hold) | 0.650 | [martian](https://freesound.org/people/martian/sounds/218908/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_3_2.wav` | Human grunt, voice 3 (on hold) | 0.540 | [martian](https://freesound.org/people/martian/sounds/218908/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_4_0.wav` | Human ponder, voice 4 (on hold) | 1.306 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469604/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_4_1.wav` | Human ponder, voice 4 (on hold) | 0.958 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469606/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_4_2.wav` | Human ponder, voice 4 (on hold) | 1.415 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_4_0.wav` | Human query, voice 4 (on hold) | 0.526 | [ssierra1202](https://freesound.org/people/ssierra1202/sounds/391967/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_4_1.wav` | Human query, voice 4 (on hold) | 0.454 | [jburunet](https://freesound.org/people/jburunet/sounds/460922/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_4_2.wav` | Human query, voice 4 (on hold) | 0.961 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469605/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_4_0.wav` | Human sigh, voice 4 (on hold) | 0.770 | [ValentinPetiteau](https://freesound.org/people/ValentinPetiteau/sounds/569568/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_4_1.wav` | Human sigh, voice 4 (on hold) | 1.549 | [IENBA](https://freesound.org/people/IENBA/sounds/850702/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_4_2.wav` | Human sigh, voice 4 (on hold) | 0.764 | [IENBA](https://freesound.org/people/IENBA/sounds/850702/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_4_0.wav` | Human cough, voice 4 (on hold) | 1.000 | [SoundDesignForYou](https://freesound.org/people/SoundDesignForYou/sounds/646651/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_4_1.wav` | Human cough, voice 4 (on hold) | 1.650 | [SoundDesignForYou](https://freesound.org/people/SoundDesignForYou/sounds/646652/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_4_2.wav` | Human cough, voice 4 (on hold) | 1.595 | [SoundDesignForYou](https://freesound.org/people/SoundDesignForYou/sounds/646656/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_4_0.wav` | Human sneeze, voice 4 (on hold) | 1.231 | [transitking](https://freesound.org/people/transitking/sounds/59324/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_4_1.wav` | Human sneeze, voice 4 (on hold) | 0.760 | [SomeGuy22](https://freesound.org/people/SomeGuy22/sounds/614101/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_4_2.wav` | Human sneeze, voice 4 (on hold) | 1.180 | [MadPanCake](https://freesound.org/people/MadPanCake/sounds/660766/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_4_0.wav` | Human laugh, voice 4 (on hold) | 2.790 | [JotrainG](https://freesound.org/people/JotrainG/sounds/720133/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_4_1.wav` | Human laugh, voice 4 (on hold) | 1.250 | [danielsilveira321](https://freesound.org/people/danielsilveira321/sounds/191898/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_4_2.wav` | Human laugh, voice 4 (on hold) | 1.270 | [danielsilveira321](https://freesound.org/people/danielsilveira321/sounds/191898/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_4_0.wav` | Human giggle, voice 4 (on hold) | 0.850 | [WalliumVA](https://freesound.org/people/WalliumVA/sounds/790713/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_4_1.wav` | Human giggle, voice 4 (on hold) | 1.400 | [WalliumVA](https://freesound.org/people/WalliumVA/sounds/790713/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_4_2.wav` | Human giggle, voice 4 (on hold) | 1.780 | [WalliumVA](https://freesound.org/people/WalliumVA/sounds/790713/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `greet_4_0.wav` | Human greet, voice 4 (on hold) | 0.471 | [Kokoro 82M · am_puck · Hi!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_4_1.wav` | Human greet, voice 4 (on hold) | 0.460 | [Kokoro 82M · am_puck · Hey!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_4_2.wav` | Human greet, voice 4 (on hold) | 0.530 | [Kokoro 82M · am_puck · Hello!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `snore_4_0.wav` | Human snore, voice 4 (on hold) | 2.480 | [stevielematt](https://freesound.org/people/stevielematt/sounds/760036/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_4_1.wav` | Human snore, voice 4 (on hold) | 2.220 | [stevielematt](https://freesound.org/people/stevielematt/sounds/760036/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_4_2.wav` | Human snore, voice 4 (on hold) | 1.930 | [stevielematt](https://freesound.org/people/stevielematt/sounds/760036/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_4_0.wav` | Human hum, voice 4 (on hold) | 1.421 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_4_1.wav` | Human hum, voice 4 (on hold) | 1.419 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_4_2.wav` | Human hum, voice 4 (on hold) | 1.420 | [bolkmar](https://freesound.org/people/bolkmar/sounds/469603/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_4_0.wav` | Human grunt, voice 4 (on hold) | 0.740 | [salemaudio](https://freesound.org/people/salemaudio/sounds/803168/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_4_1.wav` | Human grunt, voice 4 (on hold) | 0.790 | [salemaudio](https://freesound.org/people/salemaudio/sounds/803168/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_4_2.wav` | Human grunt, voice 4 (on hold) | 0.620 | [salemaudio](https://freesound.org/people/salemaudio/sounds/803168/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_5_0.wav` | Human ponder, voice 5 (on hold) | 0.892 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_5_1.wav` | Human ponder, voice 5 (on hold) | 0.847 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `ponder_5_2.wav` | Human ponder, voice 5 (on hold) | 0.415 | [kanyonwyvern](https://freesound.org/people/kanyonwyvern/sounds/727359/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_5_0.wav` | Human query, voice 5 (on hold) | 0.654 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_5_1.wav` | Human query, voice 5 (on hold) | 0.740 | [esperar](https://freesound.org/people/esperar/sounds/170767/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `query_5_2.wav` | Human query, voice 5 (on hold) | 0.638 | [esperar](https://freesound.org/people/esperar/sounds/170768/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_5_0.wav` | Human sigh, voice 5 (on hold) | 1.748 | [SpliceSound](https://freesound.org/people/SpliceSound/sounds/218311/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_5_1.wav` | Human sigh, voice 5 (on hold) | 1.012 | [monsterthing](https://freesound.org/people/monsterthing/sounds/663651/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sigh_5_2.wav` | Human sigh, voice 5 (on hold) | 0.815 | [monsterthing](https://freesound.org/people/monsterthing/sounds/663651/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_5_0.wav` | Human cough, voice 5 (on hold) | 0.836 | [DarkNightPrincess](https://freesound.org/people/DarkNightPrincess/sounds/625322/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_5_1.wav` | Human cough, voice 5 (on hold) | 1.115 | [OwlStorm](https://freesound.org/people/OwlStorm/sounds/151213/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `cough_5_2.wav` | Human cough, voice 5 (on hold) | 1.056 | [1980supra](https://freesound.org/people/1980supra/sounds/326096/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_5_0.wav` | Human sneeze, voice 5 (on hold) | 1.420 | [jes5ika](https://freesound.org/people/jes5ika/sounds/370761/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_5_1.wav` | Human sneeze, voice 5 (on hold) | 1.000 | [macohibs](https://freesound.org/people/macohibs/sounds/539224/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `sneeze_5_2.wav` | Human sneeze, voice 5 (on hold) | 1.630 | [celiaaurora7](https://freesound.org/people/celiaaurora7/sounds/640281/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_5_0.wav` | Human laugh, voice 5 (on hold) | 1.800 | [SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/669880/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_5_1.wav` | Human laugh, voice 5 (on hold) | 1.660 | [SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/669880/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `laugh_5_2.wav` | Human laugh, voice 5 (on hold) | 2.060 | [SnowFightStudios](https://freesound.org/people/SnowFightStudios/sounds/669880/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_5_0.wav` | Human giggle, voice 5 (on hold) | 2.480 | [susychristiansen](https://freesound.org/people/susychristiansen/sounds/535257/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_5_1.wav` | Human giggle, voice 5 (on hold) | 1.780 | [susychristiansen](https://freesound.org/people/susychristiansen/sounds/535257/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `giggle_5_2.wav` | Human giggle, voice 5 (on hold) | 1.750 | [susychristiansen](https://freesound.org/people/susychristiansen/sounds/535257/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `greet_5_0.wav` | Human greet, voice 5 (on hold) | 0.517 | [Kokoro 82M · af_bella · Hi!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_5_1.wav` | Human greet, voice 5 (on hold) | 0.479 | [Kokoro 82M · af_bella · Hey!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `greet_5_2.wav` | Human greet, voice 5 (on hold) | 0.586 | [Kokoro 82M · af_bella · Hello!](https://huggingface.co/hexgrad/Kokoro-82M) · [Original](../../../LICENSE.md) |
| `snore_5_0.wav` | Human snore, voice 5 (on hold) | 1.060 | [HogantheLogan](https://freesound.org/people/HogantheLogan/sounds/466792/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_5_1.wav` | Human snore, voice 5 (on hold) | 1.050 | [HogantheLogan](https://freesound.org/people/HogantheLogan/sounds/466792/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `snore_5_2.wav` | Human snore, voice 5 (on hold) | 1.240 | [HogantheLogan](https://freesound.org/people/HogantheLogan/sounds/466792/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_5_0.wav` | Human hum, voice 5 (on hold) | 2.249 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_5_1.wav` | Human hum, voice 5 (on hold) | 2.247 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `hum_5_2.wav` | Human hum, voice 5 (on hold) | 2.259 | [owstu](https://freesound.org/people/owstu/sounds/508812/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_5_0.wav` | Human grunt, voice 5 (on hold) | 0.329 | [Keskaowl](https://freesound.org/people/Keskaowl/sounds/507730/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_5_1.wav` | Human grunt, voice 5 (on hold) | 0.540 | [caoimhe_s1](https://freesound.org/people/caoimhe_s1/sounds/268908/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |
| `grunt_5_2.wav` | Human grunt, voice 5 (on hold) | 0.540 | [martian](https://freesound.org/people/martian/sounds/218908/) · [CC0-1.0](https://creativecommons.org/publicdomain/zero/1.0/) |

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
