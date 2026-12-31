"""Build the offline Journal and playtest companion alongside the 3D reviewer.

The generator reads the shipped catalog and audio. No provider accounts, saves or
microphone access. Run from a working copy after scripts/field_guide.py.
"""

import argparse
import hashlib
import json
import shutil
import subprocess
import sys
from base64 import b64encode
from fractions import Fraction
from io import BytesIO
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
GAME = ROOT / "Assets/Blockiverse"
SHELF = GAME / "UI/Resources"
CAST = SHELF / "People"
FIELD = GAME / "Audio/Resources/FieldSounds"
OUTPUT = ROOT / "TestResults/Unity/CharacterPilot"


def load(path):
    return json.loads(path.read_text("utf-8-sig"))


def data(blob, kind):
    return "data:" + kind + ";base64," + b64encode(blob).decode("ascii")


def picture(path, width):
    with Image.open(path) as source:
        image = source.convert("RGBA")
        image.thumbnail((width, width * 2), Image.Resampling.LANCZOS)
        stream = BytesIO()
        image.save(stream, "WEBP", quality=91, method=5)
    return data(stream.getvalue(), "image/webp")


def recordings():
    # Read the existing script extractor, without running the optional provider CLI.
    sys.path.insert(0, str(ROOT / "scripts/npc_dialogue"))
    import author

    return author.dialogue(), author.OUTPUT


def decorate(payload):
    fonts = GAME / "UI/Fonts"
    families = {}
    for face, family, weight in [
        ("Barlow-Regular", "Body", 400),
        ("Barlow-SemiBold", "Body", 600),
        ("ZillaSlab-SemiBold", "Slab", 600),
    ]:
        family_name = face.split("-")[0]
        families[family_name] = (fonts / (family_name + " - OFL.txt")).read_text(
            "utf-8"
        )
        payload["faces"].append(
            [family, weight, data((fonts / (face + ".ttf")).read_bytes(), "font/ttf")]
        )
    payload["licenses"] = families


def journal():
    cast = load(CAST / "guide.json")
    entries = load(CAST / "reference.json")["entries"]
    actors = {r["actor"]: r for r in entries if r["actor"]}
    slugs = {e["slug"] for e in entries}
    assert len(entries) == len(slugs)
    for row in entries:
        missing = set(row["related"]) - slugs
        if missing:
            raise ValueError((row["slug"], missing))
    output = {
        "entries": entries,
        "cast": cast,
        "hasCreatures": (OUTPUT / "Creatures.html").is_file(),
        "art": {},
        "field": {},
        "voices": {},
        "faces": [],
    }
    decorate(output)
    lines, directory = recordings()
    for person in cast["people"]:
        key = person["id"]
        assert key in actors
        output["art"][key] = picture(CAST / (key + ".png"), 434)
        clips = []
        for scene in ("Quest", "Barter", "Gift", "Apology"):
            take = next(r for r in lines if r.resident == key and r.scene == scene)
            clips.append(
                [
                    scene,
                    take.text,
                    data((directory / take.file).read_bytes(), "audio/wav"),
                ]
            )
        output["voices"][key] = clips
    for row in entries:
        actor = row["actor"]
        icon = row["icon"]
        if actor and actor not in output["art"]:
            output["art"][actor] = picture(SHELF / "Bestiary" / (actor + ".png"), 446)
            assert (FIELD / (actor + ".wav")).is_file()
        if icon and icon not in output["art"]:
            output["art"][icon] = data(
                (GAME / "Art/Textures/Items" / (icon + ".png")).read_bytes(),
                "image/png",
            )
    for path in sorted(FIELD.glob("*.wav")):
        output["field"][path.stem] = data(path.read_bytes(), "audio/wav")
    return output


def build(template, name, content):
    src = (HERE / (template + ".html")).read_text("utf-8")
    assert src.count("/* GAME_DATA */") == 1
    encoded = json.dumps(content, ensure_ascii=False, separators=(",", ":")).replace(
        "<", r"\u003c"
    )
    doc = src.replace("/* GAME_DATA */", encoded)
    OUTPUT.mkdir(parents=True, exist_ok=True)
    file = OUTPUT / (name + ".html")
    file.write_text(doc, encoding="utf-8", newline="\n")
    print(file.name, file.stat().st_size, "bytes")


def recordings_for_playtests(world, library):
    world["actors"] = {e["actor"]: e["title"] for e in library["entries"] if e["actor"]}
    world["species"] = {
        e["icon"]: e["title"]
        for e in library["entries"]
        if e["category"] == "Underwater plants"
    }
    world["speech"] = {}
    world["calls"] = {}
    files = GAME / "Audio/Resources/Speech"
    cache = ROOT / ".tmp/character-pilot/cast/listening"
    for path in world["paths"]:
        for line in path["steps"]:
            stem = hashlib.sha256(line["caption"].encode()).hexdigest()[:24]
            line["take"] = line["id"] + "/" + stem
            if line["take"] in world["speech"]:
                continue
            clip = (files / (line["take"] + ".wav")).read_bytes()
            browser = cache / (hashlib.sha256(clip).hexdigest() + ".mp3")
            world["speech"][line["take"]] = (
                data(browser.read_bytes(), "audio/mpeg")
                if browser.exists()
                else data(clip, "audio/wav")
            )
    for case in world["encounters"]:
        key = case["id"]
        for suffix in ("", "_recoil"):
            world["calls"][key + suffix] = library["field"][key + suffix]
    if set(world["actors"]) != set(library["art"]).intersection(world["actors"]):
        raise ValueError("Missing character artwork")
    for plant in world["plants"]:
        if plant["id"] not in world["species"]:
            raise ValueError("Missing plant " + plant["id"])
    print(
        len(world["paths"]),
        "stories,",
        len(world["speech"]),
        "recordings,",
        len(world["encounters"]),
        "encounters,",
        len(world["plants"]),
        "plantings",
    )


def screening(encoder, key, portraits, pairs=None):
    """Use the actual chapter table so re-recording a line moves the seek buttons."""
    movie = OUTPUT / f"Blockiverse-{key}.mp4"
    base = [encoder, "-v", "error", "-nostdin", "-xerror"]
    meta = subprocess.check_output(
        [*base, "-i", movie, "-f", "ffmetadata", "-"]
    ).decode("utf-8")
    shots = []
    stop = 0
    for chapter in meta.split("[CHAPTER]")[1:]:
        row = dict(line.split("=", 1) for line in chapter.splitlines() if "=" in line)
        scale = Fraction(row["TIMEBASE"])
        position = int(row["START"]) * scale
        if position != stop:
            raise ValueError("Discontinuous chapter markers.")
        stop = int(row["END"]) * scale
        title = row["title"]
        if key == "voices":
            actor = portraits[title]
            icon = picture(OUTPUT / (actor["id"] + "-portrait.png"), 102)
            info = actor["role"]
        elif key == "stories":
            if title not in pairs:
                raise ValueError("Unknown connection chapter " + title)
            a, b = pairs[title]
            icon = picture(OUTPUT / (a + "-portrait.png"), 102)
            second = picture(OUTPUT / (b + "-portrait.png"), 102)
            title, info = title.split(" · ", 1)
        else:
            icon = frame(encoder, movie, position + 1, 168)
            info = ""
        shots.append(
            {"title": title, "at": float(position), "info": info, "thumbnail": icon}
        )
        if key == "stories":
            shots[-1]["other"] = second
    if key == "stories" and (
        len(shots) != len(pairs)
        or {s["title"] + " · " + s["info"] for s in shots} != set(pairs)
    ):
        raise ValueError("Expected one chapter per connection.")
    if not shots or (key == "voices" and {s["title"] for s in shots} != set(portraits)):
        raise ValueError("Missing chapters in " + movie.name)
    return {
        "file": movie.name,
        "chapters": shots,
        "cover": frame(encoder, movie, 1, 1200),
    }


def frame(encoder, movie, seconds, width):
    frame = subprocess.check_output(
        [
            encoder,
            "-nostdin",
            "-v",
            "error",
            "-xerror",
            "-ss",
            str(float(seconds)),
            "-i",
            movie,
            "-map",
            "0:v",
            "-frames:v",
            "1",
            "-vf",
            f"scale={width}:-2",
            "-f",
            "image2pipe",
            "-c:v",
            "mjpeg",
            "-q:v",
            "3",
            "-",
        ]
    )
    if not frame.startswith(b"\xff\xd8"):
        raise ValueError("Missing video preview for " + movie.name)
    return data(frame, "image/jpeg")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--scenarios", type=Path, help="Optional Unity playtest export")
    parser.add_argument(
        "--films",
        type=Path,
        help="FFmpeg path to build Review.html with the chaptered films",
    )
    opt = parser.parse_args()
    if opt.films and not opt.scenarios:
        parser.error("Provide --scenarios for the full site.")
    for guide in [
        "living-settlements/People-of-Blockiverse.pdf",
        "field-guide/Blockiverse-Field-Guide.pdf",
    ]:
        dest = OUTPUT / Path(guide).name
        dest.parent.mkdir(exist_ok=True, parents=True)
        shutil.copyfile(ROOT / "docs" / "player-guides" / guide, dest)
    library = journal()
    build("journal", "Journal", library)
    print(len(library["entries"]), "entries,", len(library["field"]), "field sounds")
    if opt.scenarios:
        world = load(opt.scenarios)
        walk = OUTPUT / "Blockiverse-walk.mp4"
        if walk.is_file():
            world["walk"] = walk.name
        world["faces"] = library["faces"]
        world["licenses"] = library["licenses"]
        world["art"] = library["art"]
        recordings_for_playtests(world, library)
        build("world", "World", world)
    if opt.films:
        portraits = {r["name"]: r for r in library["cast"]["people"]}
        dashboard = {key: library[key] for key in ("faces", "licenses")}
        for key in ("voices", "walk"):
            dashboard[key] = screening(opt.films.resolve(), key, portraits)
        if (
            (OUTPUT / "Blockiverse-stories.mp4").is_file()
            and (OUTPUT / "Voices.html").is_file()
            and b'"movie":"Blockiverse-stories.mp4"'
            in (OUTPUT / "Voices.html").read_bytes()
        ):
            people = library["cast"]["people"]
            pairs = {}
            for link in library["cast"]["links"]:
                a, b = people[link["a"]], people[link["b"]]
                names = " & ".join(actor["name"].split()[0] for actor in (a, b))
                pairs[names + " · " + link["title"]] = (a["id"], b["id"])
            dashboard["stories"] = screening(
                opt.films.resolve(), "stories", portraits, pairs
            )
        comparison = OUTPUT / "Range.html"
        dashboard["range"] = comparison.is_file()
        dashboard["match"] = (
            dashboard["range"] and b'"matches":[' in comparison.read_bytes()
        )
        dashboard["counts"] = {
            "people": len(portraits),
            "types": sum(bool(r["actor"]) for r in library["entries"]),
            "lines": len(recordings()[0]),
            "bonds": len(library["cast"]["links"]),
            "stories": len(world["paths"]),
            "pages": len(library["entries"]),
        }
        dashboard["hasCreatures"] = library["hasCreatures"]
        dashboard["hasFaces"] = (OUTPUT / "Faces.html").is_file()
        build("home", "Review", dashboard)


if __name__ == "__main__":
    main()
