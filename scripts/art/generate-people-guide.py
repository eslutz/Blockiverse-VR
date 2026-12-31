"""Typeset the printable field guide from the in-game data. Requires ReportLab."""

import json
import math
import sys
from itertools import combinations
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

OUT = ROOT / "docs/player-guides/living-settlements/People-of-Blockiverse.pdf"
GUIDE = json.loads((SOURCE / "guide.json").read_text(encoding="utf-8"))
PEOPLE = GUIDE["people"]
BONDS = GUIDE["links"]


def portrait(i, x, y, w):
    src = str(SOURCE / (PEOPLE[i]["id"] + ".png"))
    c.drawImage(src, x, H - y - 1.5 * w, width=w, height=1.5 * w, mask="auto")


def start(key, label, page, section="People"):
    c.bookmarkPage(key)
    c.addOutlineEntry(label, key)
    box(0, 0, W, H, PAPER)
    compass(45, 33, 12, BRASS)
    text("BLOCKIVERSE   /   SURVIVAL FIELD GUIDE", 65, 37, 10, BOLD, GREEN)
    text(
        f"{section.upper()}      •      {page:02d}   /   {TOTAL}",
        575,
        37,
        10,
        BOLD,
        BRASS,
        "right",
    )
    line(36, 53, 576, 53)
    line(36, 746, 576, 746)
    text("Back to the cast", 36, 767, 10, BOLD, GREEN)
    link("cast", 32, 750, 105, 24)
    text("Connections", 576, 767, 10, BOLD, GREEN, "right")
    link("ties-0", 420, 750, 162, 24)
    page_turns(page, TOTAL)


def cover():
    c.bookmarkPage("cast")
    c.addOutlineEntry("Meet the cast", "cast")
    box(0, 0, W, H, GREEN)
    box(16, 16, W - 32, H - 32, PAPER, 5)
    compass(306, 53, 21, BRASS)
    text(
        "B L O C K I V E R S E      /      S U R V I V A L    F I E L D    G U I D E",
        306,
        90,
        10,
        BOLD,
        BRASS,
        "middle",
    )
    text("People of Blockiverse", 306, 138, 43, TITLE, GREEN, "middle")
    text(
        "Campfires, old friends and the creatures that stir after dark",
        306,
        162,
        14,
        SERIF,
        INK,
        "middle",
    )
    cols = math.ceil(len(PEOPLE) / 2)
    for i, person in enumerate(PEOPLE):
        x = 44 + (i % cols + 0.5) * 524 / cols
        y = 185 + (i // cols) * 204
        color = "#" + person["color"]
        box(x - 43, y + 6, 86, 129, PALE, 39)
        portrait(i, x - 46, y, 92)
        line(x - 42, y + 138, x + 42, y + 138, color, 1.8)
        title_fit(person["name"], x, y + 157, 98, 14.8, TITLE, INK, "middle")
        title_fit(
            person["role"] + f"  ·  {i + 2:02d}",
            x,
            y + 173,
            94,
            10,
            BOLD,
            color,
            "middle",
        )
        link(person["id"], x - 49, y, 98, 178)
    line(51, 586, 561, 586)
    for i, (key, label) in enumerate(CHAPTERS):
        x = 54 + i % 2 * 264
        y = 616 + (i // 2) * 26
        text(f"{PAGES[key]:02d}", x, y, 11, BOLD, BRASS)
        text(label, x + 28, y, 14, TITLE, GREEN)
        link(key, x - 3, y - 16, 246, 24)
    text(
        "Choose a portrait or chapter. The stories include quest details and rewards.",
        306,
        736,
        11,
        BODY,
        DIM,
        "middle",
    )
    c.showPage()


def profile(i, person):
    start(person["id"], person["name"], i + 2)
    color = "#" + person["color"]
    box(36, 72, 214, 328, PALE, 98)
    portrait(i, 36, 74, 214)
    line(36, 400, 250, 400, color, 2.5)
    x, w = 270, 306
    title_fit(
        person["role"].upper() + "    /    " + person["location"].upper(),
        x,
        88,
        w,
        10,
        BOLD,
        color,
    )
    text(person["name"], x - 1, 129, 39, TITLE, INK)
    text(
        f"{person['gender']}     ·     {person['age']} years     ·     {person['height']} cm",
        x,
        150,
        12,
        BOLD,
        DIM,
    )
    y = block("“" + person["quote"] + "”", x, 180, w, 15, 18, SERIF, color)
    y = block(person["bio"], x, y + 9, w, 11.6, 14.5)
    y = block(person["look"], x, y + 6, w, 11, 13.5, BODY, DIM)
    assert y <= 405, (person["name"], y)
    text("WHAT MATTERS", 36, 423, 9, BOLD, color)
    y = block(person["wish"], 36, 441, 217, 12, 14, TITLE)
    assert y < 477
    text("WHEN TO VISIT", x, 414, 9, BOLD, color)
    size = 11
    while size > 9 and block(person["schedule"], x, 431, w, size, 13, measure_only=True) >= 477:
        size -= 0.25
    y = block(person["schedule"], x, 431, w, size, 13)
    assert y < 477, (person["id"], y)
    line(36, 474, 576, 474)
    text("How you can help", 36, 501, 19, TITLE, color)
    y = block(person["service"], 36, 520, 242, 11, 13.3)
    y = block(person["quest"], 36, y + 11, 242, 14, 16, TITLE, GREEN)
    y = block(person["objective"], 36, y + 2, 242, 11, 13.3)
    y = block("Reward  /  " + person["reward"], 36, y + 3, 242, 11, 13, BOLD, color)
    assert y <= 677, (person["id"], y)
    box(36, 679, 245, 55, PALE, 5)
    y = block(person["tip"], 47, 696, 223, 10.6, 12.5, BODY, INK)
    assert y <= 735
    line(297, 489, 297, 731)
    text("In good company", 313, 501, 19, TITLE, color)
    y = 522
    for j, bond in enumerate(BONDS):
        if i not in (bond["a"], bond["b"]):
            continue
        friend = PEOPLE[bond["a"] + bond["b"] - i]
        text(friend["name"].split()[0], 313, y, 11.2, BOLD, GREEN)
        link(friend["id"], 310, y - 12, 55, 18)
        title_fit(bond["title"], 374, y, 167, 11.6, SERIF, INK)
        number = PAGES["bond-" + str(j)]
        text(f"{number:02d}", 572, y, 10, BOLD, BRASS, "right")
        link("bond-" + str(j), 370, y - 12, 207, 18)
        y += 22
    text(
        "Choose a name for a profile or a title for the story.", 313, 724, 10, BODY, DIM
    )
    c.showPage()


def friendships():
    start("friends", "Friendship & promises", PAGES["friends"])
    text("Getting to know someone", 36, 105, 33, TITLE, GREEN)
    entry = next(r for r in NOTES if r["slug"] == "people/friendship")
    # Journal sections can have several paragraphs. Keep every paragraph
    # under its source heading and fit both columns at one readable size.
    markdown = (ROOT / "docs/player-guides/field-guide/relationships.md").read_text("utf-8")
    headings = [s[3:] for s in markdown.splitlines() if s.startswith("## ")]
    assert len(headings) == 6
    sections = {}
    for part in entry["body"].split("\n\n"):
        if part in headings:
            title = part
            sections[title] = []
        else:
            sections[title].append(part)
    assert list(sections) == headings and all(sections.values())
    line(306, 128, 306, 550)

    def column(x, titles, size, measure):
        y = 143
        for title in titles:
            if not measure:
                title_fit(title, x, y, 254, 16, TITLE, BRASS)
            y += 19
            for paragraph in sections[title]:
                y = block(paragraph, x, y, 253, size, size * 1.22, BODY, INK, measure_only=measure) + 4
            y += 12
        return y - 16

    for size in (11.3, 11, 10.6, 10.2, 9.8):
        if max(column(36, headings[:3], size, True), column(322, headings[3:], size, True)) < 562:
            break
    for col, x in enumerate((36, 322)):
        y = column(x, headings[col * 3 : col * 3 + 3], size, False)
        assert y < 562, y
    box(36, 568, 540, 162, GREEN, 7)
    for i, id in enumerate(("della_fen", "clara_vale")):
        idx = next(j for j, p in enumerate(PEOPLE) if p["id"] == id)
        portrait(idx, 43 + i * 79, 578, 100)
        link(id, 43 + i * 79, 578, 79, 148)
    text("A SHARED STORY    /    DELLA + CLARA", 238, 593, 9.5, BOLD, "#ffcc87")
    title_fit(GUIDE["joint"]["title"], 238, 621, 314, 24, TITLE, PAPER)
    end = block(GUIDE["joint"]["description"], 238, 644, 313, 11.8, 15, BODY, PAPER)
    assert end <= 729
    c.showPage()


def connections():
    for j, rows in enumerate(PAIRS):
        key = f"ties-{j}"
        start(key, f"Connections   /   {j + 1}", PAGES[key])
        text("Who knows whom?", 36, 101, 34, TITLE, GREEN)
        text("Select a name to return to that person’s story.", 37, 125, 12, BODY, DIM)
        for k, (idx, bond) in enumerate(rows):
            y = 144 + k * 65.6
            c.bookmarkPage("bond-" + str(idx))
            if k % 2 == 0:
                box(36, y, 540, 65.6, PALE, 3)
            for h, n in enumerate((bond["a"], bond["b"])):
                person = PEOPLE[n]
                x = 48 + 123 * h
                text(person["name"], x, y + 17, 11.6, BOLD, INK)
                link(person["id"], x - 2, y + 1, 105, 21)
            text("+", 154, y + 17, 12, TITLE, BRASS)
            title_fit(bond["title"], 563, y + 17, 263, 13.4, TITLE, GREEN, "right")
            end = block(bond["text"], 48, y + 34, 513, 11, 13.2, BODY, DIM)
            assert end <= y + 65.6, (idx, end - y)
        c.showPage()


def observation(key, chapter, label, entries):
    start(key, chapter, PAGES[key], label)
    text(chapter, 36, 100, 34, TITLE, GREEN)
    title_fit(LEADS[label], 36, 124, 536, 12.4, SERIF, DIM)
    height = 588 / len(entries)
    for i, r in enumerate(entries):
        y = 145 + i * height
        line(36, y, 576, y)
        w = 149
        c.drawImage(
            str(SOURCE.parent / "Bestiary" / (r["actor"] + ".png")),
            35,
            H - y - height / 2 - w / 2,
            width=w,
            height=w,
            mask="auto",
        )
        x = 200
        y += (height - 196) * 0.35
        title_fit(r["subtitle"].upper(), x, y + 24, 376, 9.7, BOLD, BRASS)
        text(r["title"], x, y + 49, 22, TITLE, GREEN)
        parts = r["body"].split("\n\n")
        # Keep the habitat, behavior and gameplay note. The shared light
        # rule appears at the top of each night-creature spread.
        desc = [
            p
            for p in parts
            if p not in ("Where to find it", "Behavior and attributes", "Field notes")
            and not p.startswith(("At light 0", "See also ", "Normal difficulty"))
        ]
        stats = next((p for p in parts if p.startswith("Normal difficulty")), "")
        desc = desc[:4] if len(desc) > 4 else desc
        bottom = block(" ".join(desc), x, y + 69, 374, 11.6, 14.4)
        if stats:
            text(stats, x, bottom + 5, 10.6, BOLD, BRASS)
            bottom += 14
        assert bottom < y + height - 2 - (height - 196) * 0.35, (
            key,
            r["actor"],
            bottom - y,
        )
    c.showPage()


NOTES = json.loads((SOURCE / "reference.json").read_text("utf-8"))["entries"]
LEADS = {
    "Villagers": "Follow the tools and the time of day to see what each neighbor is working on.",
    "Land animals": "Slow down near the edge of a herd. The way an animal moves can tell you what’s nearby.",
    "Water animals": "Look beneath the surface and along the bank. A change in salinity brings a different crowd.",
    "Flying animals": "Watch the sky before a storm, and look for a second wave of wings around dusk.",
    "Hostiles": "Light 0–4 allows hunting. At 5 attacks stop. At 6–15 creatures retreat or cower. Light never burns them.",
}
PAIRS = list(group(list(enumerate(BONDS)), 9))
PAGES = {"friends": len(PEOPLE) + 2}
CHAPTERS = [("friends", "Friendship & promises"), ("ties-0", "Connections")]
for i, rows in enumerate(PAIRS):
    page = PAGES["friends"] + i + 1
    PAGES[f"ties-{i}"] = page
    for j, _ in rows:
        PAGES[f"bond-{j}"] = page
OBS = []
for label in LEADS:
    items = [r for r in NOTES if r["category"] == label and r["actor"]]
    CHAPTERS.append((label + "0", label))
    for idx, rows in enumerate(group(items, 3)):
        page += 1
        key = label + str(idx)
        PAGES[key] = page
        OBS.append((key, label + f"   /   {idx + 1}", label, rows))
TOTAL = page + 1  # Final design preview


def render(path):
    global c
    if sorted((b["a"], b["b"]) for b in BONDS) != list(
        combinations(range(len(PEOPLE)), 2)
    ):
        raise ValueError("The guide must contain one link per pair of residents.")
    c = booklet(path, "People of Blockiverse")
    cover()
    for i, person in enumerate(PEOPLE):
        profile(i, person)
    friendships()
    connections()
    for entry in OBS:
        observation(*entry)
    start("village-water", "The village pool", TOTAL, "Preview")
    text("The village pool", 36, 98, 33, TITLE, GREEN)
    water_preview("voxel_living_settlements_ruleset.md")
    c.showPage()
    c.save()
    print(path)


if __name__ == "__main__":
    render(Path(sys.argv[1]) if len(sys.argv) > 1 else OUT)
