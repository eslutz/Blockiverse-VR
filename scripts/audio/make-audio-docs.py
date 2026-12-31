#!/usr/bin/env python3
"""Render `docs/content/audio/audio-asset-manifest.md` from the build manifest.

    python3 scripts/audio/make-audio-docs.py

Generated rather than hand-maintained so the published provenance table cannot
drift from what the build actually produces. Ruleset Â§7 requires every committed
cue to have a row here naming its source and license; a cue without one fails
`validate-audio-assets.py`.
"""
import json
import os
import wave

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
MANIFEST = os.path.join(HERE, "audio-manifest.json")
AUDIO_DIR = os.path.join(ROOT, "Assets/Blockiverse/Audio")
OUT = os.path.join(ROOT, "docs/content/audio/audio-asset-manifest.md")

# Cues the generators own independently of the third-party build.
GENERATED_ROWS = [
    ("music_menu", "Title and pause menus", "Original â€” `scripts/audio/generate-audio.py`"),
    ("music_day", "Daytime music bed", "Original â€” `scripts/audio/generate-audio.py`"),
    ("music_night", "Nighttime music bed", "Original â€” `scripts/audio/generate-audio.py`"),
    ("music_cave", "Underground music bed", "Original â€” `scripts/audio/generate-audio.py`"),
    ("bandage", "A field bandage is applied", "Original â€” `scripts/audio/generate-audio.py`"),
    ("waterfall_loop", "Freshwater or brine cascading onto an exposed surface", "Original â€” spatial wash in `generate-cascades.py`"),
    ("emberfall_loop", "Falling Emberflow landing nearby", "Original â€” viscous bubbles and hiss in `generate-cascades.py`"),
    ("quench", "Freshwater cools nearby Emberflow", "Original â€” steam and bubbles in `environment_score.py`"),
    ("snow_wind_loop", "Snowfall and blizzards", "Original â€” gusts and ice grains in `environment_score.py`"),
    ("classic_block_break", "Block break, Classic Block Sounds enabled",
     "Original â€” `scripts/audio/generate-audio.py`"),
    ("classic_block_place", "Block place, Classic Block Sounds enabled",
     "Original â€” `scripts/audio/generate-audio.py`"),
]

# Human-readable grouping for the cue table.
GROUPS = [
    ("Block break and place", lambda c: c.startswith("block_")),
    ("Footsteps", lambda c: c.startswith("footstep_")),
    ("Tool contact", lambda c: c.startswith("tool_")),
    ("Interface, inventory, and crafting",
     lambda c: c.startswith(("ui_", "inventory_", "craft_")) or c in {"pickup_item"}),
    ("Multiplayer", lambda c: c.startswith("multiplayer_")),
    ("Containers", lambda c: c.startswith("container_")),
    ("Fire and light", lambda c: c in {"torch_ignite", "torch_loop", "campfire_loop", "emberflow_loop"}),
    ("Weather", lambda c: c.startswith(("rain_", "thunder_", "snow_"))),
    ("Ambience", lambda c: c.endswith("ambience_loop") or c == "wind_loop"),
    ("Player vitals", lambda c: c in {"player_hurt", "low_health", "player_death"}),
    ("Water and fluids", lambda c: c.startswith(("water_", "swim_", "submerged"))),
    ("Consumption and movement", lambda c: c in {"eat", "drink", "landing"}),
]


def clip_info(cue):
    path = os.path.join(AUDIO_DIR, f"{cue}.wav")
    if not os.path.exists(path):
        return "â€”", "â€”"
    with wave.open(path, "rb") as handle:
        seconds = handle.getnframes() / handle.getframerate()
        channels = "stereo" if handle.getnchannels() == 2 else "mono"
    return f"{seconds:.2f}s", channels


def main():
    from journal_mix import JOURNAL

    with open(MANIFEST, encoding="utf-8") as handle:
        manifest = json.load(handle)

    packs = manifest["packs"]
    licenses = manifest["licenses"]
    cues = {c["cue"]: c for c in manifest["cues"]}

    lines = [
        "# Audio Asset Manifest",
        "",
        (
            "**Generated file â€” do not edit by hand.** Regenerate with "
            "`python3 scripts/audio/make-audio-docs.py`."
        ),
        "",
        (
            "Every sound in Blockiverse VR, what triggers it, where it came from, and under what "
            "license. This is the provenance record required by "
            "[`voxel_audio_vfx_ruleset.md`](../rulesets/voxel_audio_vfx_ruleset.md) Â§7 â€” a committed "
            "cue with no row here fails `scripts/audio/validate-audio-assets.py`."
        ),
        "",
        (
            "Music, classic block cues, the bandage, the snow gusts, the quench hiss, falling liquids, Field Journal interactions and incidental village calls "
            "are project originals under the [repository license](../../LICENSE.md). "
            "Apart from the fire recordings below, other cues are edited from licensed third-party "
            "recordings by `scripts/audio/build-audio-assets.py`, driven by "
            "`scripts/audio/audio-manifest.json`. Raw source bundles are staged outside the "
            "repository and are never committed."
        ),
        "",
        "## Sources",
        "",
        "| Pack | License | Commercial use | Modification | Attribution |",
        "|---|---|---|---|---|",
    ]

    used_packs = {c["pack"] for c in cues.values() if "pack" in c}
    for pack_id in sorted(used_packs):
        pack = packs[pack_id]
        terms = licenses[pack["license"]]
        lines.append(
            f"| {pack['name']} | [{terms['name']}]({terms['url']}) | "
            f"{'Yes' if terms['commercial_use'] else 'No'} | "
            f"{'Yes' if terms['modification'] else 'No'} | "
            f"{'Required' if terms['attribution_required'] else 'Not required'} |"
        )
    lines += [
        "| Blockiverse VR (original) | All Rights Reserved | â€” | â€” | â€” |",
        "",
        "### License restrictions",
        "",
    ]
    for key in sorted(licenses):
        terms = licenses[key]
        lines.append(f"- **{terms['name']}** â€” {terms['restrictions']}")
    lines += [
        "",
        (
            "Terms were verified at each original provider rather than from search results or a "
            "mirror. Attribution is not required by any source used; this record exists for "
            "provenance."
        ),
        "",
        "## Original project audio",
        "",
        "| Cue | Trigger | Provenance | Length | Channels |",
        "|---|---|---|---|---|",
    ]
    for cue, trigger, provenance in GENERATED_ROWS:
        length, channels = clip_info(cue)
        lines.append(f"| `{cue}` | {trigger} | {provenance} | {length} | {channels} |")

    lines += [
        "",
        "## Fire recordings",
        "",
        "These finished edits use [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/) "
        "Freesound HQ MP3 previews. Preserve the shipped WAVs during pack and synthesis rebuilds. "
        "The manifest records SHA-256 digests for these edits. Logs combines three filtered, "
        "crossfaded recordings. Glowwick uses eight soft crackles over a faint flame. "
        "Each spark is an individual trimmed and faded transient.",
        "",
        "| Cue | Sources | Length | Channels |",
        "|---|---|---|---|",
    ]
    for cue, recording in manifest["fire_recordings"].items():
        length, channels = clip_info(cue)
        links = ", ".join(f"[{url.split('/')[-4]}]({url})" for url in recording["sources"])
        lines.append(f"| `{cue}` | {links} | {length} | {channels} |")

    lines += [
        "",
        "## Field Journal interactions",
        "",
        "These effects use original synthesized tones and noise, with no recorded samples.",
        "The proposed mix uses paper and wood (A) for routine actions, glass (B) for successful",
        "crafting and multiplayer entry or exit, and material-specific world effects.",
        "The labels refer to sound variants and are independent of the Light and Dark themes.",
        "Change the individual choices in `scripts/audio/journal_mix.py` to audition alternatives.",
        "The deterministic score is in `scripts/audio/journal_score.py`. Each contact",
        "family has three takes. Unity keeps their relative levels on import.",
        "",
        "| Cue | Trigger | Variant and score key | Length | Channels |",
        "|---|---|---|---|---|",
    ]
    for cue, (variant, key, trigger) in JOURNAL.items():
        length, channels = clip_info(cue)
        lines.append(f"| `{cue}` | {trigger} | `{variant}/{key}` | {length} | {channels} |")
    with open(os.path.join(AUDIO_DIR, "Resources", "VillageCalls.json"), encoding="utf-8") as handle:
        village = json.load(handle)
    with open(os.path.join(os.path.dirname(__file__), "village-calls-sources.json"), encoding="utf-8") as handle:
        credits = json.load(handle)

    lines += [
        "",
        "## Village voices and wildlife",
        "",
        "[CC0 recordings and original work](../../scripts/audio/village-calls-sources.json). "
        "See [cast, timing and audition](ambient-calls.md). "
        "All clips use mono 24 kHz PCM. The last digit is the take number.",
        "",
        "| File under `Resources/VillageCalls` | Trigger | Seconds | Source |",
        "|---|---|---:|---|",
    ]
    for row in village["rows"]:
        root = row["key"].rsplit("_", 1)[0]
        if root == "flap":
            role = "Bird wing stroke"
        elif root == "terrapin_huff":
            role = "Terrapin on land"
        elif root == "reedwing":
            role = "Reedwing flight"
        elif root in ("gloam_snail", "ribbonfin", "glass_minnow", "siltback_terrapin",
                      "saltfan_shrimp", "duskfin", "kelpback_ray"):
            role = root.replace("_", " ").title() + " · water movement"
        elif root[-1].isdigit():
            name, profile = root.rsplit("_", 1)
            role = f"Human {name}, voice {profile} (on hold)"
        else:
            role = root.replace("_", " ").title() + " activity"
        seconds = row["samples"] / village["rate"]
        source = credits[row["key"] + ".wav"]
        author = source["author"].replace("|", "&#124;")
        label = source["title"] if root.startswith("greet_") else author
        if source.get("performance"):
            role = root.title() + " · " + source["performance"]
        credit = f"[{label}]({source['url']}) · [{source['license']}]({source['license_url']})"
        for layer in source.get("layers", []):
            artist = layer["author"].replace("|", "&#124;")
            credit += f" + [{artist}]({layer['url']}) · [{layer['license']}]({layer['license_url']})"
        lines.append(f"| `{row['key']}.wav` | {role} | {seconds:.3f} | {credit} |")

    lines += ["", "## Licensed effects", ""]

    lines += [
        "Footsteps use four variations per surface. The offline mix in",
        "`scripts/audio/footstep_mastering.py` aligns heel contact, shapes material",
        "resonance, rolls the sole onto harder surfaces and levels each step. Two short water steps",
        "use an additional splash from the same take. Unity preserves the level of each step.",
        "",
        "The first pass in `scripts/audio/field_mastering.py` adds a filtered water bed",
        "with air bubbles, irregular gas pops over Emberflow and a short chewing layer.",
        "",
        "### Environmental mix",
        "",
        "`scripts/audio/environment_score.py` mixes the first-pass recordings with original",
        "synthesis. Each cue has a fixed seed. The tables give one row per recording",
        "in each cue. Length and channels describe the finished WAV. The manifest's",
        "`start` and `duration` describe the source edit before this last mix.",
        "",
        "- Ambience controls meadow birds, spaced night calls, cave air and the 28-second breeze.",
        "  Snow uses its own 26-second Weather loop. Both play at normal speed.",
        "- Light and heavy rain use different drop densities. Distant thunder layers",
        "  two storm recordings. Both thunder WAVs import as mono one-shots.",
        "- Small flames use the torch loop. The fire pit keeps the campfire recording.",
        "  Emberflow uses the same 22-second bubbling loop at shore and during immersion.",
        "- Water entry, scooping and landing each have their own attack. Swimming cycles",
        "  through three takes with the same sequence above and below the surface.",
        "- Leaf, soil, gravel and water each have four remixed footsteps. The glass and",
        "  ore breaks start sooner. Leaf and gravel placements include a contact layer.",
        "",
    ]
    assigned = set()
    for title, predicate in GROUPS:
        group = sorted(c for c in cues if predicate(c) and c not in assigned)
        if not group:
            continue
        assigned.update(group)
        lines += [
            f"### {title}",
            "",
            "| Cue | Source pack | Source file | License | Length | Channels |",
            "|---|---|---|---|---|---|",
        ]
        for cue in group:
            entry = cues[cue]
            length, channels = clip_info(cue)
            for name in entry.get("mix", [cue]):
                layer = cues[name]
                pack = packs[layer["pack"]]
                source_file = os.path.basename(layer["source"]).replace("__", " / ")
                terms = licenses[layer["license"]]
                label = f"`{cue}`" if cue == name else f"`{cue}` (layer from `{name}`)"
                lines.append(
                    f"| {label} | {pack['name']} | `{source_file}` | "
                    f"[{terms['name']}]({terms['url']}) | {length} | {channels} |"
                )
        lines.append("")

    leftover = sorted(set(cues) - assigned)
    if leftover:
        raise SystemExit(f"cues not covered by any documentation group: {leftover}")

    lines += [
        "## Rebuilding",
        "",
        "```sh",
        "# 1. Stage the source packs outside the repo (see the staging SOURCES.md)",
        "# 2. Regenerate the build manifest if the cue set changed",
        "python3 scripts/audio/make-audio-manifest.py",
        "# 3. Confirm every source resolves before writing anything",
        "python3 scripts/audio/build-audio-assets.py --check",
        "# 4. Build the cues with ffmpeg and NumPy. Use --masters DIR to start from",
        "#    first-pass WAVs after footstep and field mastering, before environmental mixing.",
        "python3 scripts/audio/build-audio-assets.py",
        "# 5. Regenerate music, bandage, snow, quench and classic cues. Snow and quench use NumPy.",
        "python3 scripts/audio/generate-audio.py",
        "# Falling liquid beds only. Use --check to compare against a fresh render.",
        "python3 scripts/audio/generate-cascades.py",
        "python3 scripts/audio/validate-generated-audio.py",
        "# 6. Field Journal synthesis only. Tested with NumPy 2.5.5 in an isolated environment.",
        "python3 scripts/audio/generate-journal.py",
        "python3 scripts/audio/generate-journal.py --check",
        "# 7. Village and wildlife synthesis only. Standard Python, no external inputs.",
        "python3 scripts/audio/ambient_calls.py --bake",
        "python3 scripts/audio/ambient_calls.py --check",
        "# 8. Validate all committed WAVs without NumPy and refresh the provenance table.",
        "python3 scripts/audio/validate-audio-assets.py",
        "python3 scripts/audio/make-audio-docs.py",
        "```",
        "",
    ]

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines))

    print(f"wrote {OUT}")
    print(f"  {len(cues) + len(manifest['fire_recordings'])} licensed effects + {len(GENERATED_ROWS)} original clips + {len(JOURNAL)} Journal sounds")


if __name__ == "__main__":
    main()
