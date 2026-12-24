"""Shared letter-size page design for the two printable game guides."""

import math
from pathlib import Path

from reportlab import rl_config
from reportlab.lib.colors import HexColor
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen.canvas import Canvas

ROOT = Path(__file__).resolve().parents[2]
UI = ROOT / "Assets/Blockiverse/UI"
SOURCE = UI / "Resources/People"
PAPER, INK, GREEN, BRASS, DIM, PALE, RULE = (
    "#fffaed",
    "#193637",
    "#124947",
    "#a25622",
    "#465e59",
    "#f2e9d3",
    "#d2bea0",
)
W, H = 612, 792
BODY, BOLD, TITLE, SERIF = "Body", "Bold", "Title", "Slab"


def text(s, x, y, size=11, font=BODY, color=INK, align="left"):
    c.setFillColor(HexColor(color))
    c.setFont(font, size)
    draw = {
        "left": c.drawString,
        "middle": c.drawCentredString,
        "right": c.drawRightString,
    }
    draw[align](x, H - y, s)


def block(s, x, y, w, size=11, leading=14, font=BODY, color=INK, *, measure_only=False):
    line = ""
    for word in s.split():
        new = (line + " " + word).strip()
        if pdfmetrics.stringWidth(new, font, size) > w:
            assert line, word
            if not measure_only:
                text(line, x, y, size, font, color)
            line, y = word, y + leading
        else:
            line = new
    if line and not measure_only:
        text(line, x, y, size, font, color)
    return y + leading


def line(x, y, u, v, color=RULE, width=0.8):
    c.setStrokeColor(HexColor(color))
    c.setLineWidth(width)
    c.line(x, H - y, u, H - v)


def box(x, y, w, h, color, radius=0):
    c.setFillColor(HexColor(color))
    c.roundRect(x, H - y - h, w, h, radius, fill=1, stroke=0)


def compass(x, y, r, color):
    c.setStrokeColor(HexColor(color))
    c.setFillColor(HexColor(color))
    c.setLineWidth(0.8)
    c.circle(x, H - y, r * 0.72, stroke=1, fill=0)
    for i in range(8):
        a = math.pi * i / 4
        u, v = math.sin(a), math.cos(a)
        p = c.beginPath()
        p.moveTo(x, H - y)
        k = r * (0.62 if i % 2 else 1)
        p.lineTo(x + k * u, H - y + k * v)
        p.lineTo(x + 0.19 * r * v, H - y - 0.19 * r * u)
        p.close()
        c.drawPath(p, fill=1, stroke=0)


def link(key, x, y, w, h):
    c.linkRect("", key, (x, H - y - h, x + w, H - y), relative=0, thickness=0)


def group(entries, count):
    pages = math.ceil(len(entries) / count)
    for i in range(pages):
        yield entries[
            round(i * len(entries) / pages) : round((i + 1) * len(entries) / pages)
        ]


def title_fit(s, x, y, width, pt=12, font=TITLE, color=GREEN, align="left"):
    size = min(pt, pt * width / pdfmetrics.stringWidth(s, font, pt))
    assert size >= 8, (s, size)
    text(s, x, y, size, font, color, align)


def booklet(path, title):
    global c
    for name, font in [
        (BODY, "Barlow-Regular"),
        (BOLD, "Barlow-SemiBold"),
        (SERIF, "ZillaSlab-Regular"),
        (TITLE, "ZillaSlab-SemiBold"),
    ]:
        pdfmetrics.registerFont(TTFont(name, str(UI / "Fonts" / (font + ".ttf"))))
    path.parent.mkdir(exist_ok=True, parents=True)
    # Binary Flate streams keep the full-resolution portraits printable
    # without the additional overhead of ASCII85 encoding.
    rl_config.useA85 = 0
    c = Canvas(str(path), pagesize=(W, H), pageCompression=1, invariant=1)
    c.setTitle(title)
    c.setAuthor("Blockiverse VR")
    return c


def page_turns(page, total):
    """Support PDF readers that don't expose bookmarks or a page scrubber."""
    c.bookmarkPage(f"turn{page}")
    compass(306, 763, 9, BRASS)
    if page > 2:
        text("Previous", 275, 767, 10, BOLD, DIM, "right")
        link(f"turn{page - 1}", 205, 751, 78, 24)
    if page < total:
        text("Next", 337, 767, 10, BOLD, DIM)
        link(f"turn{page + 1}", 329, 751, 66, 24)
