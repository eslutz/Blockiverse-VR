"""Typeset the printable field guide from the in-game data. Requires ReportLab."""
from itertools import combinations
from pathlib import Path
import json
import math
import sys

from reportlab import rl_config
from reportlab.lib.colors import HexColor
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen.canvas import Canvas

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / "Assets/Blockiverse/UI"
SOURCE = UI / "Resources/People"
OUT = ROOT / "docs/living-settlements/People-of-Blockiverse.pdf"
GUIDE = json.loads((SOURCE / "guide.json").read_text(encoding="utf-8"))
PEOPLE = GUIDE["people"]
BONDS = GUIDE["links"]
PAPER, INK, GREEN, BRASS, DIM, PALE, RULE = (
    "#fffaed", "#193637", "#124947", "#a25622", "#465e59", "#f2e9d3", "#d2bea0"
)
W, H = 612, 792
BODY, BOLD, TITLE, SERIF = "Body", "Bold", "Title", "Slab"


def text(s, x, y, size=11, font=BODY, color=INK, align="left"):
    c.setFillColor(HexColor(color))
    c.setFont(font, size)
    draw = {"left": c.drawString, "middle": c.drawCentredString, "right": c.drawRightString}
    draw[align](x, H - y, s)


def block(s, x, y, w, size=11, leading=14, font=BODY, color=INK):
    line = ""
    for word in s.split():
        new = (line + " " + word).strip()
        if pdfmetrics.stringWidth(new, font, size) > w:
            assert line, word
            text(line, x, y, size, font, color)
            line, y = word, y + leading
        else:
            line = new
    if line:
        text(line, x, y, size, font, color)
    return y + leading


def line(x, y, u, v, color=RULE, width=.8):
    c.setStrokeColor(HexColor(color))
    c.setLineWidth(width)
    c.line(x, H-y, u, H-v)


def box(x, y, w, h, color, radius=0):
    c.setFillColor(HexColor(color))
    c.roundRect(x, H-y-h, w, h, radius, fill=1, stroke=0)


def compass(x, y, r, color):
    c.setStrokeColor(HexColor(color))
    c.setFillColor(HexColor(color))
    c.setLineWidth(.8)
    c.circle(x, H-y, r*.72, stroke=1, fill=0)
    for i in range(8):
        a = math.pi*i/4
        u, v = math.sin(a), math.cos(a)
        p = c.beginPath()
        p.moveTo(x, H-y)
        k = r * (.62 if i % 2 else 1)
        p.lineTo(x+k*u, H-y+k*v)
        p.lineTo(x+.19*r*v, H-y-.19*r*u)
        p.close()
        c.drawPath(p, fill=1, stroke=0)


def portrait(i, x, y, w):
    src = str(SOURCE / (PEOPLE[i]["id"] + ".png"))
    c.drawImage(src, x, H-y-1.5*w, width=w, height=1.5*w, mask="auto")


def link(key, x, y, w, h):
    c.linkRect("", key, (x, H-y-h, x+w, H-y), relative=0, thickness=0)


def start(key, label, page):
    c.bookmarkPage(key)
    c.addOutlineEntry(label, key)
    box(0, 0, W, H, PAPER)
    compass(45, 33, 12, BRASS)
    text("BLOCKIVERSE   /   SURVIVAL FIELD GUIDE", 65, 37, 10, BOLD, GREEN)
    section = "PEOPLE" if page <= 8 else "SETTLEMENTS" if page == 9 else "WILDLIFE" if page == 10 else "AFTER DARK"
    text(f"{section}      •      {page:02d}   /   12", 575, 37, 10, BOLD, BRASS, "right")
    line(36, 53, 576, 53)
    line(36, 746, 576, 746)
    text("Back to the cast", 36, 767, 10, BOLD, GREEN)
    link("cast", 32, 750, 105, 24)
    text("Connections  +  shared story", 576, 767, 10, BOLD, GREEN, "right")
    link("friends", 420, 750, 162, 24)
    compass(306, 762, 9, BRASS)


def cover():
    c.bookmarkPage("cast")
    c.addOutlineEntry("Meet the cast", "cast")
    box(0, 0, W, H, GREEN)
    box(16, 16, W-32, H-32, PAPER, 5)
    compass(306, 50, 22, BRASS)
    text("B L O C K I V E R S E     /     S U R V I V A L    F I E L D    G U I D E", 306, 94, 10, BOLD, BRASS, "middle")
    text("People of Blockiverse", 306, 144, 46, TITLE, GREEN, "middle")
    text("Six neighbors, seven stories and a few good reasons to stay out past dusk.", 306, 169, 13, SERIF, INK, "middle")
    for i, person in enumerate(PEOPLE):
        x = 138 + (i % 3)*168
        y = 192 + (i // 3)*246
        color = "#" + person["color"]
        box(x-71, y+8, 142, 164, PALE, 71)
        portrait(i, x-60, y, 120)
        line(x-68, y+177, x+68, y+177, color, 1.7)
        text(person["name"], x, y+200, 18, TITLE, INK, "middle")
        text(person["role"] + "   /   0" + str(i+2), x, y+218, 10.5, BOLD, color, "middle")
        link(person["id"], x-76, y, 152, 225)
    line(52, 679, 560, 679)
    for i, (key, label) in enumerate([("friends", "Connections"), ("work", "Daily life"),
                                       ("animals", "Animals"), ("night", "Night"), ("caves", "Caves")]):
        x = 98 + 104*i
        text(f"{i + 8:02d}   {label}", x, 706, 12, TITLE, GREEN, "middle")
        link(key, x-48, 686, 96, 29)
    text("Choose a portrait or chapter. The pages include quest details and rewards.", 306, 739, 10.5, BODY, DIM, "middle")
    c.showPage()


def profile(i, person):
    start(person["id"], person["name"], i+2)
    color = "#" + person["color"]
    box(36, 72, 214, 328, PALE, 98)
    portrait(i, 36, 74, 214)
    line(36, 400, 250, 400, color, 2.5)
    x, w = 270, 306
    text(person["role"].upper() + "    /    " + person["location"].upper(), x, 88, 10, BOLD, color)
    text(person["name"], x-1, 129, 39, TITLE, INK)
    text(f'{person["gender"]}     ·     {person["age"]} years     ·     {person["height"]} cm',
         x, 150, 12, BOLD, DIM)
    y = block("“" + person["quote"] + "”", x, 180, w, 15, 18, SERIF, color)
    y = block(person["bio"], x, y+9, w, 11.6, 14.5)
    y = block(person["look"], x, y+6, w, 11, 13.5, BODY, DIM)
    assert y <= 405, (person["name"], y)
    text("WHAT MATTERS", 36, 423, 9, BOLD, color)
    y = block(person["wish"], 36, 441, 217, 12, 14, TITLE)
    assert y < 477
    text("WHEN TO VISIT", x, 414, 9, BOLD, color)
    y = block(person["schedule"], x, 431, w, 11, 13)
    assert y < 477
    line(36, 474, 576, 474)
    text("How you can help", 36, 501, 19, TITLE, color)
    y = block(person["service"], 36, 520, 242, 11, 13.3)
    y = block(person["quest"], 36, y+11, 242, 14, 16, TITLE, GREEN)
    y = block(person["objective"], 36, y+2, 242, 11, 13.3)
    y = block("Reward  /  " + person["reward"], 36, y+3, 242, 11, 13, BOLD, color)
    assert y <= 677, (person["id"], y)
    box(36, 679, 245, 55, PALE, 5)
    y = block(person["tip"], 47, 696, 223, 10.6, 12.5, BODY, INK)
    assert y <= 735
    line(297, 489, 297, 731)
    text("In good company", 313, 501, 19, TITLE, color)
    y = 522
    for bond in BONDS:
        if i not in (bond["a"], bond["b"]):
            continue
        friend = PEOPLE[bond["a"] + bond["b"] - i]
        text(friend["name"].split()[0] + "   /   " + bond["title"], 313, y, 11, BOLD, GREEN)
        link(friend["id"], 310, y-11, 262, 15)
        y = block(bond["text"], 313, y+13, 263, 10.5, 12)
        y += 8
    assert y <= 751, (person["id"], y)
    c.showPage()


def connections():
    start("friends", "Connections and a shared story", 8)
    text("Who knows whom?", 36, 100, 36, TITLE, GREEN)
    text("Follow a name back to their page for the story behind the connection.", 36, 126, 12, BODY, DIM)
    for i, bond in enumerate(BONDS):
        y = 146 + i*25
        if i % 2 == 0:
            box(36, y, 540, 25, PALE, 2)
        for j, key in enumerate(("a", "b")):
            person = PEOPLE[bond[key]]
            x = 48 + j*137
            text(person["name"], x, y+17, 12, BOLD, INK)
            link(person["id"], x-4, y, 118, 24)
        text("+", 156, y+17, 12, TITLE, BRASS)
        text(bond["title"], 348, y+17, 12, SERIF, GREEN)
    line(36, 541, 576, 541)
    box(36, 559, 540, 169, GREEN, 7)
    portrait(3, 44, 570, 102)
    portrait(4, 117, 570, 102)
    text("A SHARED STORY    /    DELLA + CLARA", 238, 590, 10, BOLD, "#ffcc87")
    text(GUIDE["joint"]["title"], 238, 621, 24, TITLE, PAPER)
    y = block(GUIDE["joint"]["description"], 238, 645, 311, 11.8, 15, BODY, PAPER)
    assert y <= 726
    c.showPage()


def observation(key, title, page, intro, entries, note, tip):
    start(key, title, page)
    text(title, 36, 103, 35, TITLE, GREEN)
    y = block(intro, 36, 128, 540, 12.2, 15, BODY, DIM)
    assert y <= 159
    height = 480 / len(entries)
    for i, (asset, name, spot, description) in enumerate(entries):
        y = 166 + height*i
        line(36, y, 576, y)
        w = min(169, height - 6)
        c.drawImage(str(SOURCE.parent / "Bestiary" / (asset + ".png")), 110-w/2,
                    H-y-height/2-w/2, width=w, height=w, mask="auto")
        x = 200
        text(spot.upper(), x, y+height*.19, 9.5, BOLD, BRASS)
        text(name, x, y+height*.19+23, 21, TITLE, GREEN)
        end = block(description, x, y+height*.19+43, 375, 11.8, 14.5)
        assert end <= y+height+3, (asset, end-y)
    box(36, 654, 540, 78, GREEN, 5)
    text(note, 52, 678, 16, TITLE, "#ffcc87")
    end = block(tip, 52, 696, 500, 11.6, 13.4, BODY, PAPER)
    assert end < 737
    c.showPage()


def field_notes():
    observation("work", "A working day", 9,
                "Watch the roads at first light. The people carrying baskets, tools and packs have work of their own. They won’t stop for a conversation or offer you a trade.", [
        ("caretaker", "Caretakers", "Mossroot Village",
         "A pale brim moving through the grain gives them away. Follow the baskets to the village gardens. You’ll often find Della tending the animals nearby. As evening fades, the caretakers head back to the houses."),
        ("artisan", "Artisans", "Glassway Market",
         "Look for the long leather aprons around the workbenches and trading stalls. If you need gear mended, find Bram. For glasswork, look for Clara’s illuminated pendant on the east side of the market."),
        ("salvager", "Salvagers", "Kiln survey camp",
         "The expedition packs belong to Iri’s crew. Look by the brick piers at the ruined kiln. When Kate asks you to check on them, place lights at the three gold diamonds and walk close to a crew member after dark.")
    ], "Finding your way", "Open People & Wildlife and select Tasks. Choose an active story to see its destination. The middle coordinate tells you how high or low to look.")
    observation("animals", "Tracks and calls", 10,
                "Approach gently and point at a tuftback or sailbill to care for it. Offer food on two different days to make a friend. Wild siftfeet and chimehorns are best watched from a distance.", [
        ("tuftback", "Tuftback", "Meadows and Pinewild",
         "Bring grain to Della’s pair in Mossroot. A fed adult gives you three reed fibers a day. Trade two fibers with Della for another grain bundle."),
        ("sailbill", "Sailbill", "Wetlands and freshwater banks",
         "Look for a bright crest among the reeds. Feed a berry cluster. Collect one reed cutting a day from a fed adult."),
        ("siftfoot", "Siftfoot", "Drybrush and dunes",
         "The long ears stop twitching when it finds a seam. Watch where it faces as it scratches. Look within two blocks of the spot and up to four blocks below."),
        ("chimehorn", "Chimehorn", "Highlands and tundra",
         "When you hear ringing after dusk, check which way the antlers turn. A nearby creature is on the move. Bring out a light and look for cover.")
    ], "Make room for a family", "Feed two adults of one species, set their homes close together and choose Pair. Leave one of the world’s eight animal places free. The young arrive at dawn and grow up in two days.")
    observation("night", "The road after dark", 11,
                "Hostile creatures emerge at night or in deep shadow. Their first move gives you time to react. Carry a lit glowwick or place a lamp where you can reach it.", [
        ("veilpaw", "Veilpaw", "Meadows and Pinewild",
         "Watch the ears. When they fold, a pounce is coming. Move away from the spot where you were standing or bring a light between you. A daylight road is a good place to catch your breath."),
        ("reedcaller", "Reedcaller", "Wetlands and ruins",
         "Its frill opens before it calls. Others nearby will investigate the place where it spotted you. Move away from the call, then light your way back to the path."),
        ("dunewheel", "Dunewheel", "Drybrush and dunes",
         "The shell tightens just before it rolls. Move sideways and let it pass. It can cover five blocks in a straight run, but a bright pool of light will stop it short.")
    ], "Give them an exit", "Bright light makes these creatures recoil and run for shade. It never burns them. A trapped creature may crouch in place. In darkness, it needs two seconds to recover before it can hunt again.")
    observation("caves", "Under the kiln", 12,
                "Follow Iri’s directions to the stairwell east of the hearth. The lower rooms can stay dark at noon. Bring a second light and check the route back before you descend.", [
        ("hollowbell", "Hollowbell", "Natural caves",
         "Listen for a hollow note. This creature notices movement and mining. Stop and wait if it hasn’t found you yet. When the bell opens, move more than four blocks away or light the space around you."),
        ("vaultback", "Vaultback", "Buried chambers",
         "The mineral plates rise before it lunges. It guards a small patch of ground around its chamber. Move back up the stairs to escape its reach. Check the next landing for a clear way out before you go back.")
    ], "Crossing water", "Submerging a glowwick puts it out. Lift it clear of the water to relight it. A lumen lamp keeps shining below the surface. An opaque wall can cut off either light, so brighten both sides of a turn.")


def render(path):
    global c
    if len(PEOPLE) != 6 or sorted((b["a"], b["b"]) for b in BONDS) != list(combinations(range(6), 2)):
        raise ValueError("The guide must contain all fifteen unique relationships.")
    for name, font in [(BODY, "Barlow-Regular"), (BOLD, "Barlow-SemiBold"),
                       (SERIF, "ZillaSlab-Regular"), (TITLE, "ZillaSlab-SemiBold")]:
        pdfmetrics.registerFont(TTFont(name, str(UI / "Fonts" / (font + ".ttf"))))
    path.parent.mkdir(exist_ok=True, parents=True)
    # Binary Flate streams keep the six full-resolution portraits printable
    # without the additional overhead of ASCII85 encoding.
    rl_config.useA85 = 0
    c = Canvas(str(path), pagesize=(W, H), pageCompression=1, invariant=1)
    c.setTitle("People of Blockiverse")
    c.setAuthor("Blockiverse VR")
    cover()
    for i, person in enumerate(PEOPLE):
        profile(i, person)
    connections()
    field_notes()
    c.save()
    print(path)


if __name__ == "__main__":
    render(Path(sys.argv[1]) if len(sys.argv) > 1 else OUT)
