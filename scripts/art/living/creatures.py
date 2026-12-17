"""Publish two reviewed Survival angles and the offline creature field book.

Pass the output of the optional BlockiverseCreatureStudy Unity fixture.
Both pages carry their own stills. Inspect keeps the original Unity PNGs.
"""

import argparse
import csv
import shutil
from pathlib import Path

from bake import FAUNA
from companion import CAST, FIELD, OUTPUT, build, data, decorate, load, picture
from PIL import Image
from review import metadata

# Camera indices in BlockiverseCreatureStudy.Photograph. These are selected
# for clear sight lines in the four reference worlds. The standing camera is
# the player eye position at the cave ledge.
ANGLES = {
    "tuftback": (0, 9),
    "siftfoot": (8, 3),
    "chimehorn": (0, 7),
    "mossback_hare": (0, 3),
    "ironcrest_ibex": (0, 10),
    "brambleback": (1, 9),
    "sunpelt": (9, 1),
    "frostpad": (0, 1),
    "gloam_snail": (10, 3),
    "sailbill": (0, 4),
    "ribbonfin": (3, 8),
    "glass_minnow": (0, 3),
    "siltback_terrapin": (0, 8),
    "saltfan_shrimp": (2, 4),
    "duskfin": (3, 8),
    "kelpback_ray": (0, 8),
    "windcrest": (0, 1),
    "reedwing": (1, 7),
    "quartzwing_moth": (0, 1),
    "lantern_swift": (0, 4),
    "snowkite": (4, 1),
    "veilpaw": (1, 8),
    "reedcaller": (1, 2),
    "dunewheel": (0, 1),
    "hollowbell": (1, 9),
    "vaultback": (7, 1),
    "shadehorn": (1, 10),
    "rootlurker": (0, 8),
    "slate_rattler": (0, "standing"),
    "siltmaw": (2, 0),
    "rime_prowler": (0, 4),
    "rift_skimmer": (1, 3),
    "saltclaw": (10, 2),
}


def observation(directory, key):
    path = directory / (key + ".tsv")
    fields = path.read_text("utf-8-sig").strip().split("\t")
    if len(fields) != 16 or fields[0] != key or fields[13] != key + "_0_lod0":
        raise ValueError(f"Wrong model or capture format in {path}")
    seed, tick = fields[1:3]
    with (directory / (seed + ".tsv")).open(encoding="utf-8-sig") as batch:
        for entry in csv.DictReader(batch, delimiter="\t"):
            if (
                entry["id"] == key
                and entry["seed"] == seed
                and entry["tick"] == tick
                and entry["phase"] == fields[3]
                and [entry[k] for k in ("x", "y", "z", "light")] == fields[4:8]
            ):
                break
        else:
            raise ValueError(f"Missing host encounter for {key}")
    return {
        "seed": int(seed),
        "at": list(map(int, fields[8:11])),
        "light": int(fields[11]),
        "spawnLight": int(fields[7]),
        "action": fields[12],
        "biome": fields[14],
    }


STUDIO = {"views": (2352, 536), "actions": (2224, 396), "lods": (2040, 500)}


def embedded_still(path, size):
    # A desktop preview may open only the HTML, with no access to its
    # siblings. Use the same WebP encoder as the journal at native width.
    with Image.open(path) as image:
        if image.format != "PNG" or image.size != size:
            raise ValueError(f"Expected a {size[0]} by {size[1]} Unity PNG in {path}")
        image.verify()
    return picture(path, size[0])


def publish(directory):
    registry = metadata()
    reference = {
        entry["actor"]: entry for entry in load(CAST / "reference.json")["entries"]
    }
    species = []
    copies = []
    for key in FAUNA:
        info = registry[key]
        row = reference[key]
        record = observation(directory, key)
        if info["group"] == "Night" and not 0 <= record["spawnLight"] <= 4:
            raise ValueError(f"{key} spawned outside darkness")
        shots = []
        thumbnail = None
        for angle, suffix in zip(ANGLES[key], ("-game.png", "-field.png"), strict=True):
            file = directory / f"{key}-{angle}.png"
            shots.append(embedded_still(file, (1600, 900)))
            if thumbnail is None:
                thumbnail = picture(file, 162)
            copies.append((file, OUTPUT / (key + suffix)))
        studio = {
            mode: embedded_still(OUTPUT / f"{key}-{mode}.png", size)
            for mode, size in STUDIO.items()
        }
        species.append(
            {
                "id": key,
                "name": info["title"],
                "category": row["category"],
                "height": info["height"],
                "habitat": info["role"],
                "note": info["info"],
                "intro": row["body"].split("\n\n")[0],
                "thumbnail": thumbnail,
                "sound": data((FIELD / (key + ".wav")).read_bytes(), "audio/wav"),
                "shots": shots,
                "studio": studio,
                **record,
            }
        )
    for source, destination in copies:
        shutil.copyfile(source, destination)
    payload = {"species": species, "faces": []}
    decorate(payload)
    # Keep a small file for mobile previews and a complete edition with
    # the original clips. Neither needs a local server to display media.
    build("creatures", "Creature-photos", payload)
    payload["films"] = {
        key: data((OUTPUT / f"{key}.mp4").read_bytes(), "video/mp4") for key in FAUNA
    }
    build("creatures", "Creatures", payload)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    publish(parser.parse_args().directory)
