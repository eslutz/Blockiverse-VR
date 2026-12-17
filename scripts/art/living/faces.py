"""Build the offline face review exclusively from Unity camera captures."""

import json

from companion import OUTPUT, build
from review import NAMED, WORKERS, metadata, style
from village_hair import CUTS

# Keep review text separate from player data. The game uses the current
# baked face for all expressions and all three viewing distances.
RESIDENTS = {
    "nell_alder": (
        "14% narrower",
        "A shorter smile leaves more room at her cheeks. The corners still lift on both sides.",
    ),
    "bram_holt": (
        "",
        "His beard frames the lower lip. The upper edge of the smile sits beneath his mustache.",
    ),
    "iri_calder": (
        "10% narrower",
        "The shorter smile keeps the upward tilt and leaves space at the sides when he says EE.",
    ),
    "della_fen": (
        "",
        "Her open smile has a gentle curve. The plait falls away from her cheek.",
    ),
    "clara_vale": (
        "",
        "Her resting smile is closed, with soft corners and a subtle lift at the center.",
    ),
    "kate_rowan": (
        "",
        "Her short smile and raised left corner keep the familiar smirk.",
    ),
    "mara_finch": (
        "",
        "A broad, lopsided grin and rounder cheeks distinguish her from Della.",
    ),
    "owen_brook": ("", "His smile sits inside the sweep of his silver mustache."),
    "tess_marsh": (
        "Less tooth show",
        "The lower lip covers more of her teeth while the width and tilt of her smile stay the same.",
    ),
    "ben_tanner": (
        "10% narrower",
        "A shorter opening gives his long jaw more room around the corners of his grin.",
    ),
}

WORKER_NOTES = (
    "Loose curls frame the ears. Two brass pins secure the high twist.",
    "A short copper crop, freckles and a crooked grin soften the square chin.",
    "Chestnut waves frame fuller cheeks and a shorter, gently tapered chin.",
    "Teal ties finish the golden plaits. Shorter ends clear high collars.",
    "A dark fringe and angled bob frame one cheek and reveal the other ear.",
    "Short coils, level brows and a broad chin frame a warm, full-lipped smile.",
)
MOUTH_POSES = ("closed", "ee", "oo", "ah")
HAIR_POSES = ("side", "back")


def files(key, count):
    for i in range(count):
        poses = ["front", "turn"]
        if key in WORKERS:
            poses.extend(HAIR_POSES)
        elif not i:
            poses.extend(MOUTH_POSES)
        for pose in poses:
            yield f"{i}-{pose}.png"


def gallery():
    root = OUTPUT / "Faces"
    actors = []
    for key, details in metadata().items():
        if key not in NAMED and key not in WORKERS:
            continue
        named = key in NAMED
        count = (NAMED if named else WORKERS)[key][1]
        change, note = RESIDENTS[key] if named else ("", "")
        names = list(files(key, count))
        for name in names:
            path = root / key / name
            if not path.is_file():
                raise FileNotFoundError(path)
        reference = root / "Before" / key
        before = (not named or bool(change)) and all(
            (reference / n).is_file() for n in names
        )
        actors.append(
            {
                "key": key,
                "name": details["title"],
                "role": details["role"],
                "named": named,
                "styles": [style(key, i)[0] for i in range(count)],
                "before": before,
                "change": change,
                "notes": [note] if named else WORKER_NOTES,
            }
        )
    return actors


def main():
    data = {
        "actors": gallery(),
        "cuts": CUTS,
        "pdf": (OUTPUT / "Face-review.pdf").is_file(),
        "comparison": (OUTPUT / "Mouth-widths.mp4").is_file(),
        "turns": (OUTPUT / "Villager-turns.mp4").is_file(),
        "villagers3d": (OUTPUT / "Village-faces.html").is_file(),
    }
    chapters = OUTPUT / "Faces" / "chapters.json"
    if chapters.is_file() and (OUTPUT / "Resident-Lip-Sync.mp4").is_file():
        data["chapters"] = json.loads(chapters.read_text("utf-8"))
    build("faces", "Faces", data)


if __name__ == "__main__":
    main()
