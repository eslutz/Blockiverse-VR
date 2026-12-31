"""Print the farming, mining and crafting companion to People of Blockiverse.

Run after scripts/field_guide.py. Requires ReportLab and the checked-in fonts.
"""

import json
import sys
from pathlib import Path

from field_print import (
    water_preview,
    BODY,
    BOLD,
    BRASS,
    DIM,
    GREEN,
    INK,
    PALE,
    PAPER,
    ROOT,
    SERIF,
    SOURCE,
    TITLE,
    H,
    W,
    block,
    booklet,
    box,
    compass,
    group,
    line,
    link,
    page_turns,
    text,
    title_fit,
)
from reportlab.pdfbase import pdfmetrics

OUTPUT = ROOT / "docs/player-guides/field-guide/Blockiverse-Field-Guide.pdf"
ICONS = ROOT / "Assets/Blockiverse/Art/Textures/Items"
ENTRIES = json.loads((SOURCE / "reference.json").read_text("utf-8"))["entries"]
# Use two long-form profiles per page for crops and water gardens.
CHAPTERS = {
    "Crops": 2,
    "Planting stock": 3,
    "Wild plants": 3,
    "Wood and fiber": 3,
    "Underwater plants": 2,
    "Terrain and fluids": 3,
    "Mining": 3,
    "Raw materials": 3,
    "Local materials": 3,
    "Harvests and ingredients": 4,
    "Crafting materials": 3,
}
STATIONS = [
    "Handcraft",
    "Build Table",
    "Campfire or lit Fireplace",
    "Prep Board",
    "Clay Kiln",
    "Bellows Forge",
]
NOTES = {"mineral-deposits/how-to-mine", "underwater-vegetation/starting"}


def canonical(s):
    return s.replace("’", "'").casefold()


def paginate():
    book = []
    index = {}
    destinations = {}
    chapters = []
    for title in [*CHAPTERS, *STATIONS]:
        recipes = title in STATIONS
        rows = [
            e
            for e in ENTRIES
            if (
                e["category"] == "Recipes" and e["subtitle"] == title
                if recipes
                else e["category"] == title
            )
        ]
        assert rows, title
        chapters.append((title, len(book) + 2))
        notes = [e for e in rows if e["slug"] in NOTES]
        entries = sorted(
            [e for e in rows if e["slug"] not in NOTES],
            key=lambda r: canonical(r["title"]),
        )
        pages = []
        if notes:
            pages.append(notes)
        pages.extend(group(entries, CHAPTERS.get(title, 6)))
        for n, items in enumerate(pages):
            page = len(book) + 2
            book.append((title, n + 1, len(pages), items))
            for item in items:
                slug = item["slug"]
                assert slug not in destinations
                destinations[slug] = page
                index.setdefault(canonical(item["title"]), []).append(item)
    expected = {e["slug"] for e in ENTRIES if e["category"] in {*CHAPTERS, "Recipes"}}
    if expected != destinations.keys():
        raise ValueError(expected.symmetric_difference(destinations))
    return book, chapters, destinations, index


BOOK, CONTENTS, DEST, INDEX = paginate()
INDEX_PAGES = list(group(sorted(INDEX), 66))
TOTAL = len(BOOK) + 1 + len(INDEX_PAGES) + 1  # Final design preview


def icon(key, x, y, w):
    if key:
        c.drawImage(
            str(ICONS / (key + ".png")), x, H - y - w, width=w, height=w, mask="auto"
        )
    else:
        compass(x + w / 2, y + w / 2, w * 0.3, BRASS)


def cover():
    c.bookmarkPage("contents")
    c.addOutlineEntry("Contents", "contents")
    box(0, 0, W, H, GREEN)
    box(16, 16, W - 32, H - 32, PAPER, 6)
    compass(306, 50, 16, BRASS)
    text(
        "B L O C K I V E R S E    /    S U R V I V A L",
        306,
        88,
        11,
        BOLD,
        BRASS,
        "middle",
    )
    text("Field Guide", 306, 148, 62, TITLE, GREEN, "middle")
    text(
        "From the first handful of grain to a fully equipped forge",
        306,
        180,
        15,
        SERIF,
        INK,
        "middle",
    )
    for i, key in enumerate(
        (
            "grain_bundle",
            "flint_spade",
            "goldcap_squash",
            "brook_ribbon",
            "lantern_post",
            "clay_kiln",
            "ironroot_bar",
            "bellows_forge",
        )
    ):
        icon(key, 50 + 65 * i, 203, 55)
    line(48, 286, 564, 286)
    for j, (heading, sections) in enumerate(
        (
            ("Gather and grow", CONTENTS[: len(CHAPTERS)]),
            ("Make by station", CONTENTS[len(CHAPTERS) :]),
        )
    ):
        x = 50 + 269 * j
        text(heading, x, 332, 22, TITLE, GREEN)
        for i, (title, page) in enumerate(sections):
            y = 369 + i * 27
            text(f"{page:02}", x, y, 11, BOLD, BRASS)
            text(title, x + 28, y, 13, BOLD, INK)
            link(f"p{page}", x - 3, y - 16, 240, 23)
    p = len(BOOK) + 2
    box(319, 537, 245, 104, PALE, 6)
    text(f"Index    /    {p:02}", 335, 565, 19, TITLE, GREEN)
    block(
        "Find an item by name. Amber page numbers take you to recipes. Green numbers lead to field notes.",
        335,
        587,
        207,
        11.8,
        15,
    )
    link(f"p{p}", 319, 537, 245, 104)
    line(48, 674, 564, 674)
    text(
        "Choose a chapter or follow an ingredient to its source.",
        306,
        706,
        14,
        SERIF,
        GREEN,
        "middle",
    )
    text(
        "See People of Blockiverse for residents, trades, wildlife and night creatures.",
        306,
        733,
        10.8,
        BODY,
        DIM,
        "middle",
    )
    c.showPage()


def page_header(page, title, number, count, section):
    key = f"p{page}"
    c.bookmarkPage(key)
    if number == 1:
        c.addOutlineEntry(title, key)
    box(0, 0, W, H, PAPER)
    compass(44, 33, 12, BRASS)
    text("BLOCKIVERSE   /   SURVIVAL FIELD GUIDE", 65, 37, 10, BOLD, GREEN)
    text(
        f"{section}      •      {page:02}   /   {TOTAL}",
        576,
        37,
        10,
        BOLD,
        BRASS,
        "right",
    )
    line(36, 53, 576, 53)
    text(title, 36, 98, 33, TITLE, GREEN)
    if count > 1:
        text(f"{number}   /   {count}", 576, 98, 15, SERIF, DIM, "right")
    line(36, 746, 576, 746)
    text("Contents", 36, 768, 11, BOLD, GREEN)
    link("contents", 29, 750, 110, 25)
    text("A–Z index", 576, 768, 11, BOLD, GREEN, "right")
    link(f"p{len(BOOK) + 2}", 458, 750, 126, 25)
    page_turns(page, TOTAL)


def jump(slug, x, y, w, h):
    if slug not in DEST:
        raise KeyError(slug)
    link(f"p{DEST[slug]}", x, y, w, h)


def source(ingredient):
    choices = INDEX[canonical(ingredient)]
    # A recipe gives precise quantities. Field notes lead back to natural sources.
    return next((r for r in choices if r["category"] == "Recipes"), choices[0])


def recipe(e, x, y):
    slug = e["slug"]
    box(x, y, 262, 199, PALE, 5)
    icon(e["icon"], x + 7, y + 8, 43)
    title_fit(e["title"], x + 55, y + 26, 199, 18)
    note, makes, inputs, *other = e["body"].split("\n\nUsed to make")[0].split("\n\n")
    assert makes.startswith("Makes ") and inputs.startswith("Ingredients\n"), slug
    title_fit(makes, x + 55, y + 43, 197, 10.8, BOLD, BRASS)
    rows = inputs.splitlines()[1:]
    assert len(rows) <= 4, slug
    # Reserve the stack links and any station requirement before fitting the
    # note. Long names and narrow glyphs make character counts unreliable.
    last_baseline = 164 if other else 182
    for size, leading in ((11.2, 13), (10.5, 12), (9.6, 11)):
        end = block(note, x + 12, y + 62, 238, size, leading, BODY, measure_only=True)
        divider = max(103, end - y - 2)
        if divider + 19 + 18 * (len(rows) - 1) <= last_baseline:
            break
    else:
        raise ValueError(f"Recipe card does not fit {slug}")
    block(note, x + 12, y + 62, 238, size, leading, BODY)
    line(x + 13, y + divider, x + 249, y + divider)
    for j, row in enumerate(rows):
        ingredient, quantity = row.rsplit(" ×", 1)
        rec = source(ingredient)
        target = rec["slug"]
        dy = y + divider + 19 + j * 18
        color = BRASS if rec["category"] == "Recipes" else GREEN
        title_fit(ingredient, x + 13, dy, 171, 11.6, BOLD, INK)
        text("×" + quantity, x + 209, dy, 11.6, BOLD, GREEN, "right")
        text(f"{DEST[target]:02}", x + 249, dy, 10.6, BOLD, color, "right")
        jump(target, x + 8, dy - 13, 245, 17)
    if other:
        assert len(rows) < 4 and len(other) == 1
        title_fit(other[0], x + 12, y + 182, 237, 11, BOLD, BRASS)


def items(rows):
    ht = 626 / len(rows)
    for j, e in enumerate(rows):
        y = 113 + ht * j
        line(36, y, 576, y)
        icon(e["icon"], 38, y + 16, 62)
        body = e["body"].split("\n\nUsed to make")[0]
        body = body.split("\n\nRecipe ·")[0]
        parts = body.split("\n\n")
        x = 114
        title_fit(e["title"], x, y + 27, 456, 21)
        if e["category"] == "Underwater plants":
            title_fit(e["subtitle"].upper(), x, y + 45, 450, 10.2, BOLD, BRASS)
            start = y + 64
        else:
            start = y + 47
        paras = []
        heading = ""
        for p in parts:
            if p in (
                "Uses",
                "Uses and field notes",
                "Harvest data",
                "Growing conditions",
            ):
                continue
            if p in (
                "Where to find it",
                "How to collect or grow it",
                "How to grow and harvest it",
                "How to make it",
            ):
                heading = "Find" if p.startswith("Where") else "Method"
                continue
            if p.startswith("See also "):
                continue
            paras.append((heading, p))
            heading = ""
        # Keep the measured parts together and the habitat and use notes distinct.
        recipe = next(
            (v for v in INDEX[canonical(e["title"])] if v["category"] == "Recipes"),
            None,
        )
        links = ([recipe["slug"]] if recipe else []) + [
            k
            for k in e["related"]
            if k in DEST and k != e["slug"] and (not recipe or k != recipe["slug"])
        ]
        size = 11.6 if ht >= 190 else 11
        for trial in range(6):
            pos = start
            lines = []
            for label, p in paras:
                line_text = ""
                shift = 45 if label else 0
                for word in p.split():
                    new = (line_text + " " + word).strip()
                    if pdfmetrics.stringWidth(new, BODY, size) > 461 - shift:
                        assert line_text
                        lines.append((pos, label, shift, line_text))
                        label = ""
                        pos += size * 1.19
                        line_text = word
                    else:
                        line_text = new
                lines.append((pos, label, shift, line_text))
                pos += size * 1.19 + 2
            if pos <= y + ht - 12:
                break
            size -= 0.35
        else:
            raise ValueError((e["slug"], pos - y, ht))
        for dy, label, shift, content in lines:
            if label:
                text(label.upper(), x, dy, 9, BOLD, BRASS)
            text(content, x + shift, dy, size)
        # The margin gives a field-note cross-reference or the recipe page.
        if links:
            for k, (label, names) in enumerate(
                [
                    ("Recipe", [r for r in links if r.startswith("crafting/")]),
                    ("Gather", [r for r in links if not r.startswith("crafting/")]),
                ]
            ):
                if not names:
                    continue
                target = names[0]
                dy = y + 96 + 27 * k
                text(
                    f"{label}  {DEST[target]:02}",
                    68,
                    dy,
                    9.8,
                    BOLD,
                    BRASS if k == 0 else GREEN,
                    "middle",
                )
                jump(target, 36, dy - 15, 64, 21)


def overview(e):
    parts = e["body"].split("\n\n")
    if e["category"] == "Mining":
        block(parts[0], 36, 126, 518, 12, 15)
        deposits = parts[1 : parts.index("Surface materials")]
        for i, data in enumerate(deposits):
            detail, tool = data.split("\n")
            title, depth = detail.split("  ·  ")
            item = source(title)
            y = 165 + i * 29
            if i % 2 == 0:
                box(36, y, 540, 29, PALE, 3)
            icon(item["icon"], 40, y + 1, 27)
            text(title, 77, y + 18, 12, BOLD, GREEN)
            text(depth, 258, y + 18, 11.8, BOLD, BRASS)
            text(tool, 370, y + 18, 11.5, BODY)
            text(f"{DEST[item['slug']]:02}", 564, y + 18, 10, BOLD, GREEN, "right")
            jump(item["slug"], 36, y, 540, 29)
        y = 167 + len(deposits) * 29 + 27
        for p in parts[len(deposits) + 1 :]:
            if p in ["Surface materials", "Digging tools"]:
                text(p, 36, y, 18, TITLE, GREEN)
                y += 26
            else:
                y = block(p, 36, y, 534, 11.8, 14.5) + 7
        assert y < 752, y
        return
    text(e["title"], 36, 140, 21, TITLE, GREEN)
    y = block(" ".join(parts), 36, 168, 532, 12.8, 16) + 14
    for slug in e["related"]:
        item = next(r for r in ENTRIES if r["slug"] == slug)
        box(36, y, 540, 94, PALE, 5)
        icon(item["icon"], 49, y + 14, 64)
        text(item["title"], 130, y + 34, 18, TITLE, GREEN)
        end = block(item["body"].split("\n\n")[0], 130, y + 55, 388, 11.6, 14)
        assert end <= y + 92
        text(f"{DEST[slug]:02}", 558, y + 34, 12, BOLD, BRASS, "right")
        jump(slug, 36, y, 540, 94)
        y += 108
    assert y < 747, y
    text(
        "Start with a shallow bed in good light. Check it again after two minutes.",
        36,
        726,
        13,
        SERIF,
        GREEN,
    )


def index_page(names):
    text(
        "Green numbers lead to field notes. Amber numbers open the recipe.",
        36,
        122,
        11,
        BODY,
        DIM,
    )
    for i, name in enumerate(names):
        x = 36 + 278 * (i // 33)
        y = 151 + (i % 33) * 17.9
        if i % 2 == 0:
            box(x, y - 13, 262, 17.9, PALE, 2)
        title_fit(INDEX[name][0]["title"], x + 6, y, 197, 11.6, BODY, INK)
        for e in INDEX[name]:
            craft = e["category"] == "Recipes"
            dx = x + (247 if craft else 218)
            text(
                f"{DEST[e['slug']]:02}",
                dx,
                y,
                10.7,
                BOLD,
                BRASS if craft else GREEN,
                "middle",
            )
            jump(e["slug"], dx - 13, y - 13, 26, 17.9)


def render(path):
    global c
    c = booklet(path, "Blockiverse Field Guide")
    cover()
    for page, (title, num, count, rows) in enumerate(BOOK, start=2):
        page_header(
            page, title, num, count, "RECIPES" if title in STATIONS else "FIELD NOTES"
        )
        if rows[0]["slug"] in NOTES:
            overview(rows[0])
        elif title in STATIONS:
            for j, e in enumerate(rows):
                recipe(e, 36 + j % 2 * 278, 117 + j // 2 * 208)
        else:
            items(rows)
        c.showPage()
    for i, names in enumerate(INDEX_PAGES):
        page_header(
            len(BOOK) + 2 + i, "A–Z index", i + 1, len(INDEX_PAGES), "QUICK REFERENCE"
        )
        index_page(names)
        c.showPage()
    page_header(TOTAL, "Water in motion", 1, 1, "PREVIEW")
    water_preview("voxel_survival_ruleset.md")
    c.showPage()
    c.save()
    print(f"{len(DEST)} entries and {TOTAL} pages in {path}")


if __name__ == "__main__":
    render(Path(sys.argv[1]) if len(sys.argv) > 1 else OUTPUT)
