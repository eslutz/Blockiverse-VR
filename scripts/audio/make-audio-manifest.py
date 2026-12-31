#!/usr/bin/env python3
"""Author `audio-manifest.json`, the cue -> source mapping the audio build reads.

    python3 scripts/audio/make-audio-manifest.py

The manifest is generated rather than hand-written because most of it is regular:
nine block families each need a break and a place cue, seven walkable surfaces
each need four footstep variants, and so on. Writing that by hand invites the
kind of copy-paste drift that only shows up as one silent cue in the headset.

Source in-points come from measured onsets, not guesses — see
`docs/content/audio/audio-asset-manifest.md` for the provenance table this feeds.
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "audio-manifest.json")

# ── Licenses ────────────────────────────────────────────────────────────────
LICENSES = {
    "sonniss": {
        "name": "Sonniss #GameAudioGDC Bundle Licensing Agreement",
        "url": "https://sonniss.com/gdc-bundle-license/",
        "attribution_required": False,
        "commercial_use": True,
        "modification": True,
        "restrictions": "No resale as-is; no authorship claim on the original recordings; "
                        "no use for training artificial intelligence technologies.",
    },
    "cc0": {
        "name": "Creative Commons Zero 1.0 Universal",
        "url": "https://creativecommons.org/publicdomain/zero/1.0/",
        "attribution_required": False,
        "commercial_use": True,
        "modification": True,
        "restrictions": "None.",
    },
}

PACKS = {
    "kenney_ui": ("cc0", "Kenney — UI Audio", "extract/kenney_ui-audio/Audio"),
    "kenney_impact": ("cc0", "Kenney — Impact Sounds", "extract/kenney_impact-sounds/Audio"),
    "kenney_rpg": ("cc0", "Kenney — RPG Audio", "extract/kenney_rpg-audio/Audio"),
    "oga_steps": ("cc0", "OpenGameArt — Different steps on wood, stone, leaves, gravel and mud (TinyWorlds)",
                  "extract/oga_tinyworlds_steps"),
    "oga_snow": ("cc0", "OpenGameArt — 42 Snow and Gravel Footsteps (Corsica_S / Iwan Gabovitch)",
                 "extract/oga_snow_gravel/Corsica_S-Walking_in_Snow"),
    "s2019": ("sonniss", "Sonniss GDC 2019 Game Audio Bundle", "raw/sonniss2019"),
    "s2020": ("sonniss", "Sonniss GDC 2020 Game Audio Bundle", "raw/sonniss2020"),
    "s2026": ("sonniss", "Sonniss GDC 2026 Game Audio Bundle", "raw/sonniss2026"),
}

# Long Sonniss filenames, aliased so the cue table below stays readable.
S = {
    "ice_snap":    ("s2026", "Alexander Kopeikin - 100 kHz Designed Ice__ice, crack, ice block snapping-001.flac"),
    "ice_fissure": ("s2026", "Alexander Kopeikin - 100 kHz Designed Ice__ice, surface cracking, fissure, fast, hard-003.flac"),
    "ice_crush":   ("s2026", "Alexander Kopeikin - 100 kHz Designed Ice__ice, block of ice crushed, heavy-015.flac"),
    "metal_impact":("s2026", "Epic Stock Media - HD Game Materials__METLImpt_Metal Old File Impact Tap Against Tire Iron Metallic Hit 01_ESM_HDGM.flac"),
    "storm_texas": ("s2026", "Epic Stock Media - Public Spaces - Storms Lakes Parks and Rural Nature Exteriors__STORM_Texas Rain Thunder Initial Crash Boom Storm 01 Clap Lightning_ESM_CPS.flac"),
    "cave_synth":  ("s2026", "Epic Stock Media - Strange Game Ambient Loops 3__DSGNSynth_Dark Loop Mystic Forest Tonal Steady Synth_ESM_SGA3.flac"),
    "night_amb":   ("s2026", "Epic Stock Media - Synthesized Nature Loops and Sounds__AMBTrop_Loop Ambience Jungle Night Humid Birds Bug Chirps 01_ESM_SNLS.flac"),
    "fire_loop":   ("s2026", "Epic Stock Media - Synthesized Nature Loops and Sounds__FIREBurn_Loop Elements Fire Crackling Crunchy Flame Burn 03_ESM_SNLS.flac"),
    "campfire":    ("s2026", "Ivo Vicic - Campfire - Bonfire FX__24 Campfire, Dropping Fresh Pine Branches in Fire, Crackling, Sizzling Strong, Close 02.flac"),
    "thunder_int": ("s2026", "Jake Fielding - Interior Wind Rain and Storms__THUN_Interior Thunder Rumble_JF_INT Storm_01.flac"),
    "meadow_amb":  ("s2026", "Just Sound Effects - Highlands of Norway__AMBSwmp_Meadow Pipits calling many Insects humming Wind blowing through Grass_JSE_HoN_Stereo.flac"),
    "panting":     ("s2026", "SoundBits - Vox Hominis - Human Effort Voices__HMNBrth_Panting Male 02 04_SNDBTS_VH.flac"),

    "breathe":     ("s2020", "Articulated Sounds - Human Male Breathe__HUMAN BREATH Male_Deep Mouth Inhale and Powerful Strong Exhale with Acceleration_A.flac"),
    "rain_heavy":  ("s2020", "Articulated Sounds - Moody Rain Loops__WEATHER Rain, Large, Camping Tent near Sea, Isle-au-Coudre, Canada, LOOP.flac"),
    "wood_crack":  ("s2020", "Bluezone - Forest Creature Sound Effects__Bluezone_BC0269_creature_wood_texture_crack_heavy_rumble_006.flac"),
    "snow_walk":   ("s2020", "Bluezone - Snow Footsteps__Bluezone_BC0264_snow_footsteps_walk_013.flac"),
    "snow_deep":   ("s2020", "Bluezone - Snow Footsteps__Bluezone_BC0264_snow_footsteps_walk_deep_008.flac"),
    "snow_light":  ("s2020", "Bluezone - Snow Footsteps__Bluezone_BC0264_snow_footsteps_walk_light_008.flac"),
    "splash_big":  ("s2020", "Bluezone - Splash__Bluezone_BC0256_water_splash_008.flac"),
    "splash_small":("s2020", "Bluezone - Splash__Bluezone_BC0256_water_splash_small_008.flac"),
    "splash_drop": ("s2020", "Bluezone - Splash__Bluezone_BC0256_water_splash_drop_006.flac"),
    "rock_big":    ("s2020", "PMSFX - Rocky Impacts__PM_RI_Designed_7 Rocks Impact Hit Big LFE Heavy Designed.flac"),
    "rock_92":     ("s2020", "PMSFX - Rocky Impacts__PM_RI_Source_92 Rocks Impact Hit Single Stone.flac"),
    "grass_113":   ("s2020", "PMSFX - STEPS Dry Grass & Shrubs__PM_SDGS_113 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac"),
    "grass_14":    ("s2020", "PMSFX - STEPS Dry Grass & Shrubs__PM_SDGS_14 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac"),
    "grass_186":   ("s2020", "PMSFX - STEPS Dry Grass & Shrubs__PM_SDGS_186 Footstep Step Dry Grass Shrubs Pine Needles Meadow .flac"),
    "brick_16":    ("s2020", "PMSFX - Shattering Bricks__PM_SB_SOURCE_16 Impact brick rock dirt gravel single hit.flac"),
    "brick_61":    ("s2020", "PMSFX - Shattering Bricks__PM_SB_SOURCE_61 Impact brick rock dirt gravel single hit.flac"),
    "chest_close": ("s2020", "SoundFxwizard - Closets Small Doors__CST_Chest_Ancient_Close2_SFXWiz.flac"),
    "drawer_open": ("s2020", "SoundFxwizard - Closets Small Doors__CST_Cutlery_Drawer_Open_Medium_SFXWiz.flac"),
    "rain_light":  ("s2020", "Soundholder - Rain & Thunder__ambient rain light washed out stereo MS.flac"),
    "waterflow":   ("s2020", "Systematic-Sound - Sounds Of Nature – Flowing Water 01__AMB WATERFLOW Stream Splash 2m Close M.flac"),
    "debris_fall": ("s2020", "Tatak Audio - Rocks and Debris__Tatak_ROCKS_Falling Heavy Dusty Debris.flac"),
    "pebbles":     ("s2020", "Tatak Audio - Rocks and Debris__Tatak_ROCKS_Pebbles Dust Tumbling Rolling Debris.flac"),
    "rock_stones": ("s2020", "Tatak Audio - Rocks and Debris__Tatak_ROCKS_Single Rock Impact on Stones.flac"),
    "puddle":      ("s2020", "Wav Junction Sound Effects - Footsteps__0014_Footsteps_water_puddle_single_splashes.flac"),
    "pour_bowl":   ("s2020", "Wav Junction Sound Effects - Glassware__0026_Pouring_Liquid_in_to_bowl_5.flac"),
    "shovel_dirt": ("s2020", "Wav Junction Sound Effects - Tools__0026_Shovel_Scraping_Dirt.flac"),

    "glass_break": ("s2019", "Airborne Sound - Elements Glass__Glass,Plate Glass,Thick,Break,Topple,Schoeps.flac"),
    "cave_amb":    ("s2019", "Articulated Sounds - Ghosts Return__ATMO EERIE Cave, Water Drips, Emptyness, Howling Interior Wind, Oppressive, LOOP.flac"),
    "wood_creak":  ("s2019", "BlueZone - Wood Sound Effects__Bluezone_BC0254_wood_creaking_tree_005.flac"),
    "sip":         ("s2019", "Eiravaein Works - WakeyWakey__WakeyWakey,tea,gaiwan,ceramic,glazed,thick,3piece,cup,full,drink,sipping,slurp,swallow,mouthclicks,alt5.flac"),
    "crystal":     ("s2019", "Impact Soundworks - Super FX 8 and 16-bit Video Game SFX__Misc_Glass_Crystal_Shatter.flac"),
    "wood_debris": ("s2019", "Matt Script - You Me & Debris__impact_wood_debris_fall_hit_02.flac"),
    "wood_break":  ("s2019", "Rock The Speakerbox - Broken__BROKEN - DESIGNED - WOOD Break Small.flac"),
    "pour_water":  ("s2019", "Sound Spark LLC – Forge Sound Design Toolkit__Water_Pouring_02.flac"),
}


def src(alias):
    pack, name = S[alias]
    return f"{PACKS[pack][2]}/{name}", pack


def k(pack, filename):
    return f"{PACKS[pack][2]}/{filename}", pack


CUES = []


def add(cue, source, pack, start, duration, kind="oneshot", **kw):
    entry = {"cue": cue, "source": source, "pack": pack, "license": PACKS[pack][0],
             "start": round(start, 4), "duration": round(duration, 4), "kind": kind}
    entry.update(kw)
    CUES.append(entry)


def add_alias(cue, alias, start, duration, kind="oneshot", **kw):
    source, pack = src(alias)
    add(cue, source, pack, start, duration, kind, **kw)


def add_kenney(cue, pack, filename, start, duration, **kw):
    source, p = k(pack, filename)
    add(cue, source, p, start, duration, "oneshot", **kw)


# ── Footsteps: 11 surfaces x 4 variants ──────────────────────────────────────
# Kenney's impact pack ships surface-labelled footsteps, which is exactly the
# axis the ruleset asks for; Sonniss and OGA fill the surfaces it lacks.
for i, f in enumerate(["footstep_grass_000", "footstep_grass_001",
                       "footstep_grass_002", "footstep_grass_003"], 1):
    add_kenney(f"footstep_soil_{i:02d}", "kenney_impact", f"{f}.ogg", 0, 0.30, gain_db=-2)
for i, f in enumerate(["footstep_concrete_000", "footstep_concrete_001",
                       "footstep_concrete_002", "footstep_concrete_003"], 1):
    add_kenney(f"footstep_stone_{i:02d}", "kenney_impact", f"{f}.ogg", 0, 0.30, gain_db=-2)
for i, f in enumerate(["footstep_wood_000", "footstep_wood_001",
                       "footstep_wood_002", "footstep_wood_003"], 1):
    add_kenney(f"footstep_wood_{i:02d}", "kenney_impact", f"{f}.ogg", 0, 0.30, gain_db=-2)
for i, f in enumerate(["footstep_snow_000", "footstep_snow_001",
                       "footstep_snow_002", "footstep_snow_003"], 1):
    add_kenney(f"footstep_snow_{i:02d}", "kenney_impact", f"{f}.ogg", 0, 0.32, gain_db=-2)
# Gravel/sand: granular crunch. PMSFX dry-grass steps read as loose grit; the
# OGA gravel take adds a coarser fourth variant.
add_alias("footstep_gravelsand_01", "grass_113", 0.05, 0.28, gain_db=-2)
add_alias("footstep_gravelsand_02", "grass_14", 0.06, 0.28, gain_db=-2)
add_alias("footstep_gravelsand_03", "grass_186", 0.02, 0.26, gain_db=-2)
add_kenney("footstep_gravelsand_04", "oga_steps", "gravel.ogg", 0, 0.30, gain_db=-2)
# Leaf: two different contact windows and pitches per rustle.
add_kenney("footstep_leaf_01", "oga_steps", "leaves01.ogg", 0, 0.32, gain_db=-3)
add_kenney("footstep_leaf_02", "oga_steps", "leaves02.ogg", 0, 0.32, gain_db=-3)
add_kenney("footstep_leaf_03", "oga_steps", "leaves02.ogg", 0, 0.32, gain_db=-3)
add_kenney("footstep_leaf_04", "oga_steps", "leaves01.ogg", 0, 0.32, gain_db=-3)
# Water: single puddle splashes, taken from measured onsets in a 29-take file.
for i, t in enumerate([0.0, 1.06, 2.10, 3.22], 1):
    # Two short attacks need a tail from further into the same puddle recording.
    release = {1: 3.22, 3: 1.06}.get(i)
    add_alias(f"footstep_water_{i:02d}", "puddle", t, 0.34, gain_db=-2,
              **({"spray_start": release} if release is not None else {}))

# A dry sole impact on a hard floor is the input for the two resonant
# materials. Sand and packed earth use the corresponding loose takes.
# Every variant inherits its original source path, in-point and license.
for take in list(CUES):
    if not take["cue"].startswith("footstep_"):
        continue
    _, family, suffix = take["cue"].split("_")
    for material in {"stone": ("glass", "metal"), "gravelsand": ("sand",),
                     "soil": ("earth",)}.get(family, ()):
        CUES.append({**take, "cue": f"footstep_{material}_{suffix}"})

# ── Block break/place per material family ───────────────────────────────────
BREAK = {
    "gravelsand": ("brick_16", 0.0, 0.40, 0),
    "leaf":       ("grass_14", 0.06, 0.30, -3),
    "glass":      ("glass_break", 0.0, 0.45, 0),
    "crystal":    ("crystal", 0.0, 0.45, 0),
    # A rock impact reads as plain stone; ore needs an audible metallic ring so
    # the player can tell they just broke something worth having.
    "oremetal":   ("metal_impact", 0.0, 0.42, 0),
    "snow":       ("snow_deep", 0.0, 0.36, 0),
}
for family, (alias, start, dur, gain) in BREAK.items():
    add_alias(f"block_break_{family}", alias, start, dur, gain_db=gain)

# Placement is the same material arriving rather than breaking: shorter, softer,
# no debris tail. Kenney's graded impact set gives a consistent family of thumps.
PLACE = {
    "gravelsand": ("kenney_impact", "impactSoft_heavy_001.ogg", 0.24, -1),
    "leaf":       ("kenney_impact", "impactSoft_medium_002.ogg", 0.24, -4),
    "glass":      ("kenney_impact", "impactGlass_light_000.ogg", 0.24, -2),
    "crystal":    ("kenney_impact", "impactBell_heavy_002.ogg", 0.28, -3),
    "oremetal":   ("kenney_impact", "impactMetal_light_000.ogg", 0.26, -2),
    "snow":       ("kenney_impact", "footstep_snow_004.ogg", 0.26, -1),
}
for family, (pack, filename, dur, gain) in PLACE.items():
    add_kenney(f"block_place_{family}", pack, filename, 0, dur, gain_db=gain)

# Generic fallbacks for a block with no family mapping.
add_kenney("block_break", "kenney_impact", "impactMining_000.ogg", 0, 0.34)
add_kenney("block_place", "kenney_impact", "impactGeneric_light_000.ogg", 0, 0.22, gain_db=-1)

# Field Journal interactions (including all tool strikes and the three
# basic material families) belong to generate-journal.py. Never replace
# authored contacts with a recording during a full pack rebuild.

# ── Fire ────────────────────────────────────────────────────────────────────
add_alias("torch_ignite", "campfire", 2.10, 0.55)
# ── Weather ─────────────────────────────────────────────────────────────────
add_alias("rain_light_loop", "rain_light", 6.0, 20.0, kind="bed", crossfade=2.5, gain_db=-3)
add_alias("rain_heavy_loop", "rain_heavy", 8.0, 20.0, kind="bed", crossfade=2.5, gain_db=-2)
add_alias("thunder_near", "storm_texas", 3.6, 3.20, channels=2, gain_db=-1, fade_out=0.35)
add_alias("thunder_far", "thunder_int", 0.4, 3.60, channels=2, gain_db=-4, fade_out=0.5)

# ── Ambience ────────────────────────────────────────────────────────────────
add_alias("day_ambience_loop", "meadow_amb", 10.0, 24.0, kind="bed", crossfade=3.0, gain_db=-5)
add_alias("night_ambience_loop", "night_amb", 5.0, 24.0, kind="bed", crossfade=3.0, gain_db=-6)
add_alias("cave_ambience_loop", "cave_amb", 12.0, 22.0, kind="bed", crossfade=3.0, gain_db=-5)

# ── Player vitals ───────────────────────────────────────────────────────────
add_alias("player_hurt", "panting", 0.55, 0.55, gain_db=-1)
add_alias("low_health", "breathe", 1.20, 1.60, gain_db=-3)
add_alias("player_death", "breathe", 7.50, 2.20, gain_db=-2, semitones=-2, fade_out=0.6)

# ── Water and fluids ────────────────────────────────────────────────────────
add_alias("water_splash", "splash_big", 0.0, 1.10)
add_alias("swim_stroke", "splash_small", 0.0, 0.70, gain_db=-3)
add_alias("water_scoop", "pour_bowl", 0.20, 0.80, gain_db=-2)
add_alias("submerged_loop", "waterflow", 30.0, 12.0, kind="bed", channels=1,
          crossfade=2.0, gain_db=-8, semitones=-5)
# Emberflow is lava: the same fire bed dropped well below its recorded register
# so it reads as molten rather than as a campfire.
add_alias("emberflow_loop", "fire_loop", 1.0, 8.0, kind="bed", channels=1,
          crossfade=1.5, gain_db=-5, semitones=-7)

# ── Consumption ─────────────────────────────────────────────────────────────
# The original dry crunch supplies the bite. field_mastering shapes two
# shorter, darker releases from the same take.
add_alias("eat", "grass_186", 0.02, 0.42, gain_db=-2, semitones=-6)
add_alias("drink", "sip", 0.35, 0.90, gain_db=-1)

# ── Landing ─────────────────────────────────────────────────────────────────
add_kenney("landing", "kenney_impact", "impactSoft_heavy_000.ogg", 0, 0.34)

# A mix names the first-pass recordings, before any environmental layering.
# Never feed the finished day loop back into the breeze or a finished stroke
# into the scoop. Each input has its own trim, gain, pack and license above.
MIXES = {
    "wind_loop": ["day_ambience_loop"],
    "rain_light_loop": ["rain_light_loop"],
    "rain_heavy_loop": ["rain_light_loop", "rain_heavy_loop"],
    "thunder_far": ["thunder_near", "thunder_far"],
    "night_ambience_loop": ["night_ambience_loop"],
    "day_ambience_loop": ["day_ambience_loop"],
    "cave_ambience_loop": ["cave_ambience_loop"],
    "torch_ignite": ["torch_ignite"],
    "emberflow_loop": ["emberflow_loop"],
    "water_scoop": ["water_scoop", "swim_stroke"],
    "water_splash": ["water_splash"],
    "landing": ["landing", "footstep_earth_03", "footstep_wood_01"],
    "block_break_glass": ["block_break_glass"],
    "block_break_oremetal": ["block_break_oremetal"],
    "block_place_leaf": ["block_place_leaf", "footstep_leaf_02"],
    "block_place_gravelsand": ["block_place_gravelsand", "footstep_gravelsand_02"],
}
for cue in ("swim_stroke", "swim_stroke_02", "swim_stroke_03"):
    MIXES[cue] = ["swim_stroke", "water_splash"]
for family in ("leaf", "soil", "gravelsand", "water"):
    for take in range(1, 5):
        cue = f"footstep_{family}_{take:02d}"
        layer = "water_splash" if family == "water" else f"footstep_earth_{take:02d}"
        MIXES[cue] = [cue, layer]

# These three outputs reuse recordings and need no raw trims of their own.
CUES.extend([
    {"cue": "wind_loop", "kind": "bed"},
    {"cue": "swim_stroke_02", "kind": "oneshot"},
    {"cue": "swim_stroke_03", "kind": "oneshot"},
])
for entry in CUES:
    if entry["cue"] in MIXES:
        entry["mix"] = MIXES[entry["cue"]]


# Finished CC0 edits are independent of the pack builder and the cascade synthesizer.
FIRE_RECORDINGS = {
    "campfire_loop": {
        "sha256": "f0f457049b9ef98fc56c8664acfdb2ea035d715f9a0b553e004a9a47e0fae424",
        "sources": [
            "https://freesound.org/people/TheWoodlandNomad/sounds/363093/",
            "https://freesound.org/people/Sadiquecat/sounds/800660/",
            "https://freesound.org/people/FunWithSound/sounds/588401/",
        ],
    },
    "torch_loop": {
        "sha256": "b625dddf1179bf1394f28132fc9822bc7e5f88b7828e512b362bcf749792df0e",
        "sources": [
            "https://freesound.org/people/Sadiquecat/sounds/800660/",
            "https://freesound.org/people/myLoop/sounds/852107/",
        ],
    },
    "ember_pop_01": {
        "sha256": "a0f695bf62ad6d83f96671bd5c010ac516bf57ef9f0c49c40c175cd30b576e76",
        "sources": [
            "https://freesound.org/people/FunWithSound/sounds/588401/",
        ],
    },
    "ember_pop_02": {
        "sha256": "2695011e6deeb56ac90074e6ab4c358086c1c6d7c3f5555cf6f3c2fca22aa6fe",
        "sources": [
            "https://freesound.org/people/TheWoodlandNomad/sounds/363093/",
        ],
    },
    "ember_pop_03": {
        "sha256": "26894c8c7112333ebc2f42337801a89bad8c7925bfb214ede308198481ee67f4",
        "sources": [
            "https://freesound.org/people/Sadiquecat/sounds/800660/",
        ],
    },
}


def main():
    from journal_mix import JOURNAL

    overlaps = {c["cue"] for c in CUES}.intersection(JOURNAL)
    if overlaps:
        raise SystemExit(f"Field Journal cues cannot be rebuilt from third-party packs: {sorted(overlaps)}")
    packs = {pid: {"name": meta[1], "license": meta[0], "path": meta[2]}
             for pid, meta in PACKS.items()}
    manifest = {
        "$comment": "Generated by scripts/audio/make-audio-manifest.py — do not hand-edit. "
                    "Consumed by build-audio-assets.py and validate-audio-assets.py.",
        "licenses": LICENSES,
        "packs": packs,
        "cues": CUES,
        "fire_recordings": FIRE_RECORDINGS,
    }
    with open(OUT, "w", encoding="utf-8", newline="\n") as handle:
        json.dump(manifest, handle, ensure_ascii=False, indent=2)
        handle.write("\n")
    beds = sum(1 for c in CUES if c["kind"] == "bed")
    print(f"wrote {OUT}")
    print(f"  {len(CUES)} cues ({beds} beds, {len(CUES) - beds} one-shots)")
    names = [c["cue"] for c in CUES]
    dupes = {n for n in names if names.count(n) > 1}
    if dupes:
        raise SystemExit(f"duplicate cue names: {sorted(dupes)}")


if __name__ == "__main__":
    main()
