"""Write an offline, interactive viewer and portable rigged GLBs from the
same LOD0 data Unity imports. The headset build does not include this viewer.
"""

import argparse
import json
import re
import struct
from base64 import b64decode, b64encode
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

import clara
import clara_paint
import numpy as np
import poses
from bake import CATALOG, NAMED, WORKERS, author
from coiffure import STYLES
from studio import BONES, MODELS, OUT, PARENTS, SOURCE

REVIEW = SOURCE / "TestResults/Unity/CharacterPilot"
HERE = Path(__file__).resolve().parent
VERTEX = np.dtype(
    [
        ("p", "<f4", 3),
        ("n", "<i2", 3),
        ("uv", "<u2", 2),
        ("paint", "u1", 4),
        ("joints", "u1", 2),
        ("mix", "<u2"),
    ]
)


def unpack(data):
    magic, n, tri, k = struct.unpack_from("<4sIII", data)
    assert magic == b"BVS1" and k == len(BONES)
    pivots = np.frombuffer(data, "<f4", k * 3, 16).reshape(-1, 3).copy()
    vertices = np.frombuffer(data, VERTEX, n, 16 + 12 * k).copy()
    indices = (
        np.frombuffer(data, "<u2", 3 * tri, 16 + 12 * k + 30 * n)
        .reshape(-1, 3)[:, ::-1]
        .copy()
    )
    # Convert handedness, leaving the UV origin at the bottom until export.
    pivots[:, 0] *= -1
    vertices["p"][:, 0] *= -1
    vertices["n"][:, 0] *= -1
    return vertices, indices, pivots


def portable(name, data, texture, fuller, fps=0, clips=None):
    v, tri, pivots = data
    doc = {
        "asset": {"version": "2.0", "generator": "Blockiverse field studio"},
        "buffers": [],
        "accessors": [],
        "bufferViews": [],
        "nodes": [],
        "scene": 0,
        "scenes": [{"nodes": [0, 1]}],
    }
    raw = bytearray()

    def store(payload):
        raw.extend(b"\0" * (-len(raw) % 4))
        doc["bufferViews"].append(
            {"buffer": 0, "byteOffset": len(raw), "byteLength": len(payload)}
        )
        raw.extend(payload)
        return len(doc["bufferViews"]) - 1

    def attr(a, kind, component=5126, bounds=False):
        a = np.asarray(a, {5126: "<f4", 5123: "<u2", 5121: "u1"}[component])
        item = {
            "bufferView": store(a.tobytes()),
            "componentType": component,
            "count": len(a),
            "type": kind,
        }
        if bounds:
            item.update(min=a.min(0).tolist(), max=a.max(0).tolist())
        doc["accessors"].append(item)
        return len(doc["accessors"]) - 1

    uv = v["uv"] / 65535
    uv[:, 1] = 1 - uv[:, 1]
    pigment = v["paint"][:, :3] / 255
    linear = np.where(
        pigment < 0.04045, pigment / 12.92, ((pigment + 0.055) / 1.055) ** 2.4
    )
    j = np.zeros((len(v), 4), np.uint8)
    j[:, :2] = v["joints"]
    w = np.zeros_like(j, dtype="f")
    w[:, 1] = v["mix"] / 65535
    w[:, 0] = 1 - w[:, 1]
    j[w == 0] = 0
    normals = v["n"].astype(float) / 32767
    normals /= np.linalg.norm(normals, axis=1, keepdims=True)
    attrs = {
        "POSITION": attr(v["p"], "VEC3", bounds=True),
        "NORMAL": attr(normals, "VEC3"),
        "TEXCOORD_0": attr(uv, "VEC2"),
        "COLOR_0": attr(linear, "VEC3"),
        "JOINTS_0": attr(j, "VEC4", 5121),
        "WEIGHTS_0": attr(w, "VEC4"),
    }
    primitive = {
        "attributes": attrs,
        "indices": attr(tri.ravel(), "SCALAR", 5123),
        "material": 0,
    }
    mesh = {"name": name, "primitives": [primitive]}
    if fuller is not None:
        # Keep the shipped shape at rest. In an external viewer or DCC the
        # two blend shapes reproduce the ends of the inspection slider.
        larger = fuller[0]
        delta = larger["p"] - v["p"]
        dn = (larger["n"].astype(float) - v["n"]) / 32767
        primitive["targets"] = []
        for direction in (1, 1 - 200 / clara.FIT):
            end = normals + dn * direction
            end /= np.linalg.norm(end, axis=1, keepdims=True)
            primitive["targets"].append(
                {
                    "POSITION": attr(direction * delta, "VEC3", bounds=True),
                    "NORMAL": attr(end - normals, "VEC3"),
                }
            )
        mesh.update(
            weights=[0.0, 0.0], extras={"targetNames": ["Fuller fit", "Smaller fit"]}
        )
    doc["meshes"] = [mesh]
    doc["nodes"].append({"name": name, "mesh": 0, "skin": 0})
    for i, (bone, parent) in enumerate(zip(BONES, PARENTS)):
        node = {
            "name": bone,
            "translation": (pivots[i] - (pivots[parent] if i else 0)).tolist(),
        }
        children = [k + 1 for k, b in enumerate(PARENTS) if b == i]
        if children:
            node["children"] = children
        doc["nodes"].append(node)
    bind = np.repeat(np.eye(4)[None], len(BONES), axis=0)
    bind[:, 3, :3] = -pivots
    doc["skins"] = [
        {
            "name": "Rig",
            "joints": list(range(1, len(BONES) + 1)),
            "skeleton": 1,
            "inverseBindMatrices": attr(bind, "MAT4"),
        }
    ]
    poses.animate(doc, attr, fps, clips)
    doc["images"] = [{"bufferView": store(texture), "mimeType": "image/png"}]
    doc["textures"] = [{"source": 0, "sampler": 0}]
    doc["samplers"] = [
        {"wrapS": 33071, "wrapT": 33071, "minFilter": 9987, "magFilter": 9729}
    ]
    doc["materials"] = [
        {
            "name": "Field paint",
            "pbrMetallicRoughness": {
                "baseColorTexture": {"index": 0},
                "roughnessFactor": 0.79,
                "metallicFactor": 0,
            },
        }
    ]
    raw.extend(b"\0" * (-len(raw) % 4))
    doc["buffers"] = [{"byteLength": len(raw)}]
    meta = json.dumps(doc, separators=(",", ":")).encode()
    meta += b" " * (-len(meta) % 4)
    contents = (
        struct.pack(
            "<4sIIII", b"glTF", 2, 28 + len(meta) + len(raw), len(meta), 0x4E4F534A
        )
        + meta
        + struct.pack("<II", len(raw), 0x004E4942)
        + raw
    )
    (REVIEW / (name + ".glb")).write_bytes(contents)


def enc(data):
    return b64encode(data).decode("ascii")


def pack(data, fuller=None):
    v, indices, _ = data
    # 44-byte WebGL vertex buffer. The comparison only changes the fitted
    # sections. At the Unity setting the geometry exactly equals the game asset.
    fmt = np.dtype(
        [
            ("p", "<f4", 3),
            ("n", "<i2", 3),
            ("uv", "<u2", 2),
            ("paint", "u1", 4),
            ("deltaN", "<i2", 3),
            ("deltaP", "<f4", 3),
        ]
    )
    packed = np.zeros(len(v), dtype=fmt)
    for key in ["p", "n", "uv", "paint"]:
        packed[key] = v[key]
    if fuller is not None:
        larger, tris, _ = fuller
        assert len(larger) == len(v) and np.array_equal(tris, indices)
        packed["deltaP"] = larger["p"] - v["p"]
        packed["deltaN"] = np.rint((larger["n"].astype(float) - v["n"]) * 0.5)
    assert fmt.itemsize == 44
    return {
        "vertices": enc(packed.tobytes()),
        "indices": enc(indices.tobytes()),
        "triangles": len(indices),
    }


def reference(path, atlas):
    """Import geometry only from a prior offline inspection of this atlas."""
    html = path.read_text(encoding="utf-8")
    assets, _ = json.JSONDecoder().raw_decode(html.partition("const assets=")[2])
    earlier = assets["clara_vale"]
    if "atlas" not in earlier:

        def packet(key):
            value = html.partition(f'id="data-{key}">')[2].partition("</script>")[0]
            return json.loads(value)

        earlier["atlas"] = packet("clara_vale")
        earlier["styles"] = [
            packet(f"clara_vale_{i}") for i in range(len(earlier["styles"]))
        ]
    if earlier["atlas"] != atlas or len(earlier["styles"]) != CATALOG["clara_vale"][1]:
        raise ValueError("The reference must use the same atlas and hairstyles.")
    # The original viewer used a fixed midpoint. Later pages record their
    # own Unity fit. Preserve the earlier silhouette at the selected number.
    fit = int(earlier.get("fit", 100))
    if not 0 < fit < 200:
        raise ValueError("Invalid comparison midpoint")
    result = {"fit": fit, "styles": []}
    for source in earlier["styles"]:
        vertices = b64decode(source["vertices"], validate=True)
        indices = b64decode(source["indices"], validate=True)
        if (
            not vertices
            or len(vertices) % 44
            or not indices
            or len(indices) % 6
            or np.frombuffer(indices, "<u2").max() >= len(vertices) // 44
        ):
            raise ValueError("Invalid comparison mesh")
        result["styles"].append(
            {
                "vertices": enc(vertices),
                "indices": enc(indices),
                "triangles": len(indices) // 6,
            }
        )
    return result


def metadata():
    actors = SOURCE / "Assets/Blockiverse"
    journal = json.loads(
        (actors / "UI/Resources/People/guide.json").read_text(encoding="utf-8")
    )
    people = {p["id"]: p for p in journal["people"]}
    defs = (actors / "Scripts/Npc/NpcCatalog.cs").read_text(encoding="utf-8")
    result = {}
    for family, key, title, height, habitat, field in re.findall(
        r'new\(NpcKind\.\w+, NpcFamily\.(\w+), "([a-z_]+)", "([^"]+)", ([\d.]+)f, "([^"]+)", "([^"]+)"',
        defs,
    ):
        if key not in CATALOG:
            continue
        h, _n = CATALOG[key]
        if float(height) != h:
            raise ValueError(f"Height mismatch for {key}")
        group = (
            "Workers"
            if key in WORKERS
            else "Wildlife"
            if family in ("Land", "Water", "Air")
            else "Night"
        )
        role, info = habitat, field
        if key in people:
            p = people[key]
            group = "Residents"
            role = f"{p['role']} · {p['age']}"
            info = p["location"]
        result[key] = {
            "title": title,
            "group": group,
            "role": role,
            "info": info,
            "height": h,
            "styles": [],
        }
    if list(result) != list(CATALOG):
        raise ValueError("Check the model list against NpcCatalog.")
    return result


def style(key, i):
    if key == "clara_vale":
        return ("C · Half-up", "D · Chignon", "E · Ponytail", "F · Braids")[i], "CDEF"[
            i
        ]
    if key in STYLES:
        symbol = STYLES[key][i]
        return {
            "braid": "Side braid",
            "pony": "Ponytail",
            "chignon": "Low chignon",
            "crown": "Braided updo",
        }[symbol], symbol
    if key in WORKERS:
        return f"Look {i + 1}", str(i + 1)
    return "Default", ""


def animated(data, larger, fps, clips):
    packet = pack(data, larger)
    v, _, pivots = data
    if clips:
        skin = np.column_stack((v["joints"], v["mix"] & 255, v["mix"] >> 8)).astype(
            "u1"
        )
        packet.update(
            skin=enc(skin.tobytes()),
            fps=fps,
            clips={
                action: enc(poses.matrices(frames, pivots).tobytes())
                for action, frames in clips.items()
            },
        )
    return packet


INN_COMPARISONS = {
    "mara_finch": "della_fen",
    "della_fen": "mara_finch",
    "owen_brook": "bram_holt",
    "bram_holt": "owen_brook",
}

EXTRAS = (
    "Review.html",
    "Creatures.html",
    "Creature-photos.html",
    "Copper-Kettle.png",
    "Copper-Kettle-faces.png",
    "Look-03.png",
    "Look-03-in-game.png",
    "Village-men.png",
    "Village-faces.html",
    "Voices.html",
    "Range.html",
    "Dialogue.html",
    "Blockiverse-voices.wav",
    "Blockiverse-voices.mp4",
    "Blockiverse-stories.mp4",
    "Blockiverse-walk.mp4",
    "World.html",
    "Journal.html",
    "People-of-Blockiverse.pdf",
    "Blockiverse-Field-Guide.pdf",
)


def archive(page, assets):
    # Only include this build's links. Exclude experiments, saves and raw frames.
    target = REVIEW / "Blockiverse-3D.zip"
    with ZipFile(target, "w", compression=ZIP_DEFLATED, compresslevel=5) as bundle:
        bundle.write(page, page.name)
        bundle.write(REVIEW / "Lineup.html", "Lineup.html")
        linked = {
            "Range.html": "Voices.html",
            "Blockiverse-voices.mp4": "Dialogue.html",
            "Blockiverse-stories.mp4": "Voices.html",
            "Blockiverse-walk.mp4": "World.html",
        }
        for extra in EXTRAS:
            file = REVIEW / extra
            if not file.is_file():
                continue
            if extra in linked:
                viewer = REVIEW / linked[extra]
                if not viewer.is_file() or extra not in viewer.read_text(
                    encoding="utf-8"
                ):
                    continue
            bundle.write(file, extra)
        if (REVIEW / "Faces.html").is_file():
            bundle.write(REVIEW / "Faces.html", "Faces.html")
            face_page = (REVIEW / "Faces.html").read_bytes()
            for version in ("", "Before"):
                for key in [*NAMED, *WORKERS]:
                    for image in sorted(
                        (REVIEW / "Faces" / version / key).glob("*.png")
                    ):
                        if re.fullmatch(
                            r"[0-5]-(front|turn|side|back|ee|oo|ah|closed)\.png",
                            image.name,
                        ):
                            bundle.write(image, image.relative_to(REVIEW))
            if b'"turns":true' in face_page:
                bundle.write(REVIEW / "Villager-turns.mp4", "Villager-turns.mp4")
            if b'"pdf":true' in face_page:
                bundle.write(REVIEW / "Face-review.pdf", "Face-review.pdf")
            if b'"comparison":true' in face_page:
                bundle.write(REVIEW / "Mouth-widths.mp4", "Mouth-widths.mp4")
            if b'"chapters":[' in face_page:
                bundle.write(REVIEW / "Resident-Lip-Sync.mp4", "Resident-Lip-Sync.mp4")
        for item in assets.values():
            files = [entry["file"] for entry in item["styles"]]
            files.extend(item["links"].values())
            for file in files:
                bundle.write(REVIEW / file, file)
        bundle.writestr(
            "Start here.txt",
            "Extract all files. Open Review.html for the full site if included.\r\n"
            "Open Creatures.html for Survival photos, motion and field sounds.\r\n"
            "Open Creature-photos.html for all the images and calls in a smaller file.\r\n"
            "Open Faces.html to compare smiles and work hats. Select a face, then Inspect in 3D to turn that model.\r\n"
            "Open Lineup.html in a WebGL 2 browser to start with the cast.\r\n"
            "Select a resident to focus or compare any pair at matching scale. "
            "Open Inspect.html for individual models, workers, wildlife and night creatures.\r\n"
            "Select a group and a character. Drag to orbit, scroll to zoom, and right-drag to pan. "
            "Select an action to replay poses captured from Unity when those files are available.\r\n"
            "Open Dialogue.html for Unity performances and Voices.html to compare all recordings.\r\n"
            "Choose a connection in Voices.html to hear both sides or watch the matching chapter when included.\r\n"
            "Open Range.html to compare emotions and hear the cast read fresh test lines.\r\n"
            "Journal.html links to the game profiles, recordings, materials, recipes and print guides.\r\n"
            "Use World.html for the Unity walkthrough and recorded gameplay scenarios. These examples cannot change a save.\r\n"
            f"Clara's fit {clara.FIT} matches the game. Fit 0 is the fuller end and 200 the smaller end.\r\n"
            "The rigged GLBs contain the high-detail meshes. The default style is the bare file name. "
            "The other looks have a suffix. WebGL and GLB lighting may differ from the Unity captures.\r\n",
        )
    print(target, target.stat().st_size, "bytes")


def template(name):
    source = (HERE / name).read_text(encoding="utf-8")
    rig = (HERE / "rig.js").read_text(encoding="utf-8")
    return source.replace("/*RIG*/", rig).split("<!--PACKETS-->")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--archive",
        action="store_true",
        help="Bundle the viewer and linked files for offline review.",
    )
    parser.add_argument(
        "--compare",
        type=Path,
        metavar="INSPECT_HTML",
        help="Include earlier Clara models at the same slider setting.",
    )
    args = parser.parse_args()
    REVIEW.mkdir(exist_ok=True, parents=True)
    result = metadata()
    page = REVIEW / "Inspect.html"
    lineup = REVIEW / "Lineup.html"
    head, body = template("review.html")
    line_head, line_body = template("lineup.html")
    # A separate data block per style keeps the initial JS parse and GPU
    # memory bounded. Both pages use the exact same LOD0 and pose packets.
    with (
        page.with_suffix(".tmp").open("w", encoding="utf-8", newline="\n") as writer,
        lineup.with_suffix(".tmp").open("w", encoding="utf-8", newline="\n") as cast,
    ):

        def embed(key, value, *, resident=False):
            payload = json.dumps(value, separators=(",", ":"))
            packet = (
                f'<script type="application/json" id="data-{key}">{payload}</script>\n'
            )
            writer.write(packet)
            if resident:
                cast.write(packet)

        writer.write(head)
        cast.write(line_head)
        for name, item in result.items():
            texture = (OUT / (name + ".png")).read_bytes()
            embed(name, enc(texture), resident=name in NAMED)
            if name == "clara_vale":
                item["fit"] = clara.FIT
                if args.compare:
                    earlier = reference(args.compare, enc(texture))
                    item["earlier"] = {"fit": earlier["fit"]}
                    for i, packet in enumerate(earlier["styles"]):
                        embed(f"earlier_{i}", packet)
            for i in range(CATALOG[name][1]):
                token = f"{name}_{i}"
                data = unpack((MODELS / (token + ".bvskin")).read_bytes())
                larger = None
                if name == "clara_vale":
                    current = clara.FIT
                    try:
                        clara.FIT = 0
                        model = author(name, i, 0, clara_paint.make(False))
                        model.finish(False)
                        larger = unpack(model.binary())
                    finally:
                        clara.FIT = current
                path = REVIEW / "Poses" / (token + ".bvpose")
                fps, clips = poses.read(path) if path.is_file() else (0, {})
                embed(token, animated(data, larger, fps, clips), resident=name in NAMED)
                label, suffix = style(name, i)
                filename = name if not i else name + "_" + suffix
                portable(filename, data, texture, larger, fps, clips)
                item["styles"].append({"label": label, "file": filename + ".glb"})
            files = {
                "In game": "-game.png",
                "Second angle": "-field.png",
                "Motion": ".mp4",
                "Views": "-views.png",
                "Fit": "-fit.png",
                "Pack": "-pack.png",
                "Pack in game": "-back.png",
                "Portrait": "-portrait.png",
                "Hair": "-hair.png",
                "Actions": "-actions.png",
                "Styles": "-styles.png",
                "Detail levels": "-lods.png",
            }
            item["links"] = {
                label: name + ext
                for label, ext in files.items()
                if (REVIEW / (name + ext)).is_file()
            }
            item["review"] = {
                label: file + "#" + name
                for label, file in (
                    ("Voices", "Voices.html"),
                    ("Auditions", "Dialogue.html"),
                    ("Journal", "Journal.html"),
                    ("Playtest", "World.html"),
                )
                if (name in NAMED or label == "Journal") and (REVIEW / file).is_file()
            }
            if (
                item["group"] in ("Wildlife", "Night")
                and (REVIEW / "Creatures.html").is_file()
            ):
                item["review"]["Fieldbook"] = "Creatures.html#" + name
            if name in INN_COMPARISONS:
                peer = INN_COMPARISONS[name]
                label = "Compare with " + peer.split("_")[0].title()
                item["review"][label] = f"Lineup.html#{name},{peer}"
                for label, filename in (
                    ("Heights", "Copper-Kettle.png"),
                    ("Faces", "Copper-Kettle-faces.png"),
                ):
                    if (REVIEW / filename).is_file():
                        item["review"][label] = filename
            if name == "kate_rowan":
                for label, shot in {
                    "Piercings": "Kate-piercings.png",
                    "Bar": "Kate-bar.png",
                    "Clasp": "Kate-baldric.png",
                    "Tunic": "Kate-tunic.png",
                    "Tattoo": "Kate-serpent.png",
                }.items():
                    if (REVIEW / shot).is_file():
                        item["links"][label] = shot
        writer.write(
            body.replace("/*EMBED*/null", json.dumps(result, separators=(",", ":")))
        )
        residents = {key: result[key] for key in NAMED}
        cast.write(
            line_body.replace(
                "/*EMBED*/null", json.dumps(residents, separators=(",", ":"))
            )
        )
    for path in [page, lineup]:
        path.with_suffix(".tmp").replace(path)
        print(path, path.stat().st_size, "bytes")
    if args.archive:
        archive(page, result)


if __name__ == "__main__":
    main()
