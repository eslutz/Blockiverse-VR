"""Stage and screen an offline, two-sided reading of the permanent cast stories."""

import argparse
import hashlib
import json
import tempfile
import wave
from pathlib import Path

import author
import preview
import screening as art
from conversation import BOOK

FILM = "Blockiverse-stories.mp4"
WORK = preview.WORK / "stories"
RECEIPT = WORK / "chapters.json"

# The opening five chapters introduce every resident once. Keep the rest
# alphabetical so a viewer can move to a favorite pair by chapter title.
OPENING = (
    ("nell_alder", "ben_tanner"),
    ("iri_calder", "kate_rowan"),
    ("bram_holt", "owen_brook"),
    ("tess_marsh", "mara_finch"),
    ("della_fen", "clara_vale"),
)


def connections(readings):
    clips = {(r.resident, r.text): r.file for r in readings}
    pairs = []
    for link in BOOK["links"]:
        a, b = (BOOK["people"][link[key]] for key in ("a", "b"))
        names = " & ".join(p["name"].split()[0] for p in (a, b))
        pairs.append(
            {
                "id": f"bond-{a['id']}-{b['id']}",
                "label": names + " · " + link["title"],
                "description": link["text"],
                "files": [clips[a["id"], link["fromA"]], clips[b["id"], link["fromB"]]],
            }
        )
    return sorted(pairs, key=lambda p: p["label"])


def readings_for_film(readings):
    library = {r.file: r for r in readings}
    ordered = {frozenset(group): index for index, group in enumerate(OPENING)}

    def order(pair):
        return ordered.get(
            frozenset(library[f].resident for f in pair["files"]), len(OPENING)
        )

    for pair in sorted(connections(readings), key=order):
        a, b = (library[path] for path in pair["files"])
        for r, other in ((a, b), (b, a)):
            raw = (author.OUTPUT / r.file).read_bytes()
            digest = hashlib.sha256(raw).hexdigest()
            # FieldArtReview accepts only letters and underscores. Bind frame
            # directories to the actual take, including its direction.
            signature = hashlib.sha256(
                (digest + str(r.direction)).encode()
            ).hexdigest()[:16]
            tag = signature.translate(str.maketrans("0123456789", "ghijklmnop"))
            yield {
                "key": "story_" + r.resident + "_" + tag,
                "kind": r.actor["name"].split()[0],
                "text": r.text,
                "file": r.file,
                "hash": digest,
                "actor": r.actor["name"],
                "role": r.actor["role"],
                "tone": r.tone,
                "partner": other.actor["name"],
                "label": pair["label"],
                "id": pair["id"],
                "title": pair["label"].split(" · ", 1)[1],
            }


def staged(items, stage, prepare):
    script = stage / "takes.json"
    if prepare:
        stage.mkdir(parents=True, exist_ok=True)
    elif (
        not script.is_file() or json.loads(script.read_text("utf-8"))["takes"] != items
    ):
        raise ValueError("Restage and capture the current pair performances.")
    for take in items:
        path = stage / (take["key"] + ".pcm")
        with wave.open(str(author.OUTPUT / take["file"]), "rb") as wav:
            if wav.getparams()[:3] != (1, 2, art.RATE):
                raise ValueError("Expected 24 kHz mono PCM16.")
            data = wav.readframes(wav.getnframes())
        if prepare:
            path.write_bytes(data)
        elif path.read_bytes() != data:
            raise ValueError("Stale envelope for " + take["actor"])
    if prepare:
        script.write_text(
            json.dumps({"takes": items}, ensure_ascii=False, indent=2) + "\n",
            encoding="utf-8",
        )


def join(items, stage, audio):
    spans = []
    with wave.open(str(audio), "wb") as out:
        out.setparams((1, 2, art.RATE, 0, "NONE", "not compressed"))
        for i, t in enumerate(items):
            if i:
                gap = 10 if i % 2 else 23
                out.writeframes(bytes(2 * art.PER_FRAME * gap))
            data = (stage / (t["key"] + ".pcm")).read_bytes()
            start = out.tell()
            out.writeframes(data)
            spans.append((start, out.tell()))
            t["frames"] = (len(data) // 2 + art.PER_FRAME - 1) // art.PER_FRAME + 9
        out.writeframes(bytes(2 * art.PER_FRAME * 9))
        spans[-1] = (spans[-1][0], out.tell())
    return spans


def layout(items, samples):
    cuts = art.shot_boundaries(items, samples)
    if len(items) % 2:
        raise ValueError("Cast stories need both perspectives.")
    overlay = [art.HEADER]
    credits = [";FFMETADATA1\n", "title=Blockiverse · Both sides\n"]
    semi = r"\fnBarlow SemiBold\b600"
    serif = r"\fnZilla Slab SemiBold\b600"
    for i in range(0, len(items), 2):
        a, b = items[i : i + 2]
        if (
            a["id"] != b["id"]
            or a["actor"] != b["partner"]
            or a["partner"] != b["actor"]
        ):
            raise ValueError("Mismatched cast perspectives.")
        start, middle, end = cuts[i : i + 3]
        credits.append(
            f"[CHAPTER]\nTIMEBASE=1/{art.FPS}\nSTART={start}\nEND={end}\ntitle={a['label']}\n"
        )
        intro = r"\fad(175,185)"
        overlay.extend(
            (
                art.event(
                    start,
                    end,
                    75,
                    72,
                    art.GOLD,
                    r"\p1",
                    "m 18 0 l 35 11 18 21 1 11 m 0 16 l 15 25 15 43 0 34 m 21 25 l 36 16 36 34 21 43",
                ),
                art.label(
                    start, end, 132, 76, art.GOLD, 32, "BLOCKIVERSE", semi + r"\fsp4"
                ),
                art.label(
                    start, end, 79, 206, art.FOAM, 29, "BOTH SIDES", semi + r"\fsp4"
                ),
                art.label(
                    start,
                    end,
                    76,
                    251,
                    art.CREAM,
                    min(76, 1190 // len(a["title"])),
                    a["title"],
                    serif + intro,
                ),
                art.box(start, end, 80, 403, art.DUSK, 583, 2),
                art.label(
                    start,
                    end,
                    79,
                    760,
                    art.MUTED,
                    27,
                    "Synthetic voices   /   Unity capture",
                ),
                art.label(
                    start,
                    end,
                    566,
                    760,
                    art.CREAM,
                    27,
                    f"{i // 2 + 1:02}   /   {len(items) // 2:02}",
                    semi,
                ),
                art.box(start, end, 80, 815, art.DUSK, 583, 4),
                art.box(
                    start, end, 80, 815, art.GOLD, round((i + 2) * 583 / len(items)), 4
                ),
            )
        )
        for side, (take, left, right) in enumerate(
            ((a, start, middle), (b, middle, end))
        ):
            for pos, source in enumerate((a, b)):
                x = 80 + 300 * pos
                selected = side == pos
                overlay.append(
                    art.label(
                        left,
                        right,
                        x,
                        346,
                        art.GOLD if selected else art.MUTED,
                        38,
                        source["actor"],
                        semi if selected else "",
                    )
                )
                if selected:
                    overlay.append(art.box(left, right, x, 401, art.GOLD, 274, 6))
            overlay.extend(art.caption(left, right, {**take, "title": take["role"]}))
        if i:
            overlay.append(
                art.box(
                    start - 9, start + 9, 746, 0, art.INK, 854, 900, r"\fad(280,280)"
                )
            )
    return "".join(overlay), "".join(credits), cuts


def chapters(items, spans):
    cuts = art.shot_boundaries(items, spans)
    return {
        t["id"]: [round(cuts[i] / art.FPS, 3), round(cuts[i + 2] / art.FPS, 3)]
        for i, t in enumerate(items)
        if i % 2 == 0
    }


def attach_film(pairs, tracks):
    film = preview.REVIEW / FILM
    if not RECEIPT.is_file() or not film.is_file():
        return
    receipt = json.loads(RECEIPT.read_text("utf-8"))
    paths = {f for pair in pairs for f in pair["files"]}
    digests = {t["file"]: t["hash"] for t in tracks if t["file"] in paths}
    if (
        set(digests) != paths
        or digests != receipt["recordings"]
        or {p["id"]: p["label"] for p in pairs} != receipt["labels"]
        or hashlib.sha256(film.read_bytes()).hexdigest() != receipt["sha256"]
    ):
        raise ValueError("Rebuild the chaptered story film before linking it.")
    for pair in pairs:
        pair["times"] = receipt["times"][pair["id"]]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--project", type=Path, default=author.ROOT)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--prepare", action="store_true")
    mode.add_argument("--ffmpeg", type=Path)
    args = parser.parse_args()
    stage = args.project.resolve() / "TestResults/Unity/CharacterPilot/Readings"
    items = list(readings_for_film(author.dialogue()))
    staged(items, stage, args.prepare)
    if args.prepare:
        print(f"Prepared {len(items)} Unity performances in {stage}")
        return
    preview.REVIEW.mkdir(parents=True, exist_ok=True)
    WORK.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=preview.REVIEW) as temp:
        audio = Path(temp) / "stories.wav"
        spans = join(items, stage, audio)
        art.film(
            args.ffmpeg.resolve(),
            stage,
            audio,
            items,
            spans,
            author.ROOT / "Assets/Blockiverse/UI/Fonts",
            design=layout,
        )
        movie = audio.with_suffix(".mp4")
        receipt = {
            "times": chapters(items, spans),
            "labels": {t["id"]: t["label"] for t in items},
            "recordings": {t["file"]: t["hash"] for t in items},
            "sha256": hashlib.sha256(movie.read_bytes()).hexdigest(),
        }
        movie.replace(preview.REVIEW / FILM)
        RECEIPT.write_text(
            json.dumps(receipt, indent=2, ensure_ascii=False) + "\n", encoding="utf-8"
        )


if __name__ == "__main__":
    main()
