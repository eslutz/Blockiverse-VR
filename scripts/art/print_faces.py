"""Compact contact sheets from the unaltered Unity capture camera."""

import sys
from io import BytesIO
from pathlib import Path

import field_print as page
from PIL import Image
from reportlab.lib.utils import ImageReader

sys.path.insert(0, str(Path(__file__).resolve().with_name("living")))
from faces import OUTPUT, gallery

TOTAL = 13
L, R = 32, 580


def header(number, title, hint):
    page.box(0, 0, page.W, page.H, page.PAPER)
    page.c.bookmarkPage(f"turn{number}")
    page.c.addOutlineEntry(title, f"turn{number}")
    page.compass(41, 29, 10, page.BRASS)
    page.text("BLOCKIVERSE   /   UNITY MODEL REVIEW", 59, 33, 10, page.BOLD, page.GREEN)
    page.text(f"{number:02}   /   {TOTAL}", R, 33, 10, page.BOLD, page.DIM, "right")
    page.text(title, L, 66, 26, page.TITLE, page.GREEN)
    page.text(hint, L, 87, 11.5, page.BODY, page.DIM)
    page.line(L, 742, R, 742)
    for x, label, dest in [
        (32, "Residents", 1),
        (114, "Smiles", 3),
        (181, "Cuts", 5),
        (237, "Villagers", 7),
        (320, "Bakers", 12),
        (385, "Hats", 13),
        (458, "Previous", number - 1),
        (550, "Next", number + 1),
    ]:
        if 1 <= dest <= TOTAL:
            page.text(
                label,
                x,
                766,
                11,
                page.BOLD,
                page.BRASS if number == dest else page.GREEN,
            )
            page.link(f"turn{dest}", x - 2, 749, 53, 24)


def photo(a, x, y, w, pose="front", *, index=0, before=False, choice=False):
    base = OUTPUT / "Faces"
    if before:
        base = base / "Before"
    src = base / a["key"] / f"{index}-{pose}.png"
    h = w * 10 / 9
    if choice:
        page.box(x - 2, y - 2, w + 4, h + 4, page.BRASS)
    # Use JPEG streams in the PDF to keep the entire review small. Every
    # camera pixel stays in frame. The lossless PNGs remain in Faces/.
    jpeg = BytesIO()
    with Image.open(src) as im:
        if im.size != (756, 840) or im.mode != "RGB":
            raise ValueError(f"Unexpected capture at {src}")
        im.save(jpeg, "JPEG", quality=91, subsampling=0, optimize=True)
    jpeg.seek(0)
    page.c.drawImage(ImageReader(jpeg), x, page.H - y - h, w, h)


def middle(text, x, y, size=11, color=page.GREEN):
    page.text(text, x, y, size, page.BOLD, color, "middle")


def residents(number, actors):
    header(
        number,
        f"Resident faces   /   {number} of 2",
        "Current game models. Read down each column for the resting smile, a turn, then EE and OO.",
    )
    for i, a in enumerate(actors):
        x = 32 + i * 111
        middle(a["name"], x + 52, 115, 12)
        for j, pose in enumerate(("front", "turn", "ee", "oo")):
            photo(a, x, 126 + j * 121, 104, pose)
        verdict = a["change"] or "Original width"
        page.text(verdict, x, 632, 11, page.BOLD, page.BRASS)
        bottom = page.block(a["notes"][0], x, 648, 103, 9.6, 11.7)
        assert bottom < 750, a["key"]
        if a["change"]:
            dest = 3 if number == 1 else 4
            page.link(f"turn{dest}", x, 98, 104, 540)
    page.c.showPage()


def smiles(actors, number):
    header(
        number,
        "Smile changes   /   " + ("Nell and Iri" if number == 3 else "Ben and Tess"),
        "The gold frame marks the current game model. Read down for the resting smile, a turn, EE and OO.",
    )
    for i, a in enumerate(actors):
        x = 32 + 278 * i
        middle(a["name"] + "    /    " + a["change"], x + 134, 112, 12)
        if a["before"]:
            left, right = "Before", "Current"
        else:
            left, right = "Current", "Also in motion"
        for j, label in enumerate((left, right)):
            col = x + 138 * j
            middle(label, col + 65, 131, 11, page.BRASS if j else page.GREEN)
            poses = (
                ("front", "turn", "ee", "oo")
                if a["before"] or j == 0
                else ("closed", "ah", "oo", "ee")
            )
            for k, pose in enumerate(poses):
                photo(
                    a,
                    col,
                    140 + 149 * k,
                    128,
                    pose,
                    before=a["before"] and j == 0,
                    choice=j == 1,
                )
    page.c.showPage()


def cuts(a, number, title):
    # A historical capture is optional when rebuilding in a fresh checkout.
    columns = [("Before", "front", True)] if a["before"] else []
    columns.extend(
        [
            ("Current", "front", False),
            ("Turn", "turn", False),
            ("Profile", "side", False),
            ("Back", "back", False),
        ]
    )
    header(
        number,
        title,
        "Compare the eyes, lips and jaw on looks 2, 3 and 6. Follow each row to see the profile and hair.",
    )
    offset = 95 if a["before"] else 154
    for i, (name, _, _) in enumerate(columns):
        middle(
            name,
            offset + 43 + i * 98,
            111,
            11,
            page.BRASS if name == "Current" else page.GREEN,
        )
    for i in range(6):
        y = 122 + 102 * i
        page.text(f"Look {i + 1}", L, y + 48, 11, page.BOLD, page.GREEN)
        for j, (_, pose, before) in enumerate(columns):
            photo(
                a,
                offset + j * 98,
                y,
                86,
                pose,
                index=i,
                before=before,
                choice=pose == "front" and not before,
            )
    page.c.showPage()


def styles(actors):
    header(
        6,
        "Four hairstyles each",
        "The mouth stays the same. Compare how each hairstyle frames the smile.",
    )
    for j, a in enumerate(actors):
        y = 120 + j * 209
        page.text(a["name"], 32, y, 13, page.BOLD, page.BRASS)
        for i, label in enumerate(a["styles"]):
            x = 32 + 139 * i
            photo(a, x, y + 9, 130, index=i)
            middle(label, x + 65, y + 171)
    page.c.showPage()


def workers(a):
    header(
        7,
        "Six shared villager faces",
        "All ten professions share these six designs. Pages 12 and 13 show their fitted caps and straw hats.",
    )
    for i, note in enumerate(a["notes"]):
        x = 32 + 278 * (i % 2)
        y = 111 + 211 * (i // 2)
        for j, pose in enumerate(("front", "turn")):
            photo(a, x + j * 131, y, 124, pose, index=i)
        page.text(f"Look {i + 1}", x, y + 157, 11, page.BOLD, page.BRASS)
        page.block(note, x + 44, y + 157, 214, 10.3, 13.5)
    page.c.showPage()


def professions(actors, number, pose):
    view = "front" if pose == "front" else "three-quarter view"
    header(
        number,
        f"Village portraits   /   {view}",
        "Each row shows one profession. Select a portrait to see the same six faces from the other angle.",
    )
    for i in range(6):
        middle(f"Look {i + 1}", 75 + i * 92, 110)
    for j, a in enumerate(actors):
        y = 130 + j * 124
        page.text(a["name"], L, y, 11, page.BOLD, page.BRASS)
        for i in range(6):
            x = L + 92 * i
            photo(a, x, y + 6, 86, pose, index=i)
            page.link(
                f"turn{number + (2 if pose == 'front' else -2)}", x, y + 6, 86, 96
            )
    page.c.showPage()


def main():
    actors = gallery()
    named = [a for a in actors if a["named"]]
    jobs = [a for a in actors if not a["named"]]
    if len(named) != 10 or len(jobs) != 10 or any(len(a["styles"]) != 6 for a in jobs):
        raise ValueError("Update the book layout for the new cast.")
    c = page.booklet(
        OUTPUT / "Face-review.pdf", "Blockiverse · Faces and mouth studies"
    )
    residents(1, named[:5])
    residents(2, named[5:])
    people = {a["key"]: a for a in actors}
    smiles([people["nell_alder"], people["iri_calder"]], 3)
    smiles([people["ben_tanner"], people["tess_marsh"]], 4)
    cuts(people["artisan"], 5, "Faces and hairstyles")
    styles([a for a in named if len(a["styles"]) > 1])
    workers(next(a for a in jobs if a["key"] == "artisan"))
    for i, pose in enumerate(("front", "turn")):
        professions(jobs[:5], 8 + i * 2, pose)
        professions(jobs[5:], 9 + i * 2, pose)
    cuts(people["baker"], 12, "Bakers   /   gathered linen caps")
    cuts(people["caretaker"], 13, "Caretakers   /   straw hats")
    c.save()


if __name__ == "__main__":
    main()
