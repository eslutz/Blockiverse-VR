"""Cross-check both printed guides against the game records. Requires pypdf."""

import json
from pathlib import Path

from pypdf import PdfReader

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "Assets/Blockiverse/UI/Resources/People"


def word(s):
    return "".join(c for c in s.lower() if c.isalnum())


def check(path):
    book = PdfReader(path)
    assert book.outline
    pages = {page.indirect_reference.idnum: i for i, page in enumerate(book.pages)}
    links = []
    for p in book.pages:
        targets = []
        for item in p["/Annots"]:
            a = item.get_object()
            assert a["/Subtype"] == "/Link"
            x0, y0, x1, y1 = a["/Rect"]
            assert 0 <= x0 < x1 <= 612 and 0 <= y0 < y1 <= 792
            targets.append(pages[a["/Dest"][0].idnum])
        links.append(targets)
    reached = {0}
    for i in range(len(pages)):
        reached.update(k for j in list(reached) for k in links[j])
        if len(reached) == len(pages):
            break
    assert len(reached) == len(pages), path
    print(
        path.name,
        len(pages),
        "pages,",
        sum(map(len, links)),
        "links,",
        len(reached),
        "reachable by link",
    )
    return [word(p.extract_text()) for p in book.pages], links


def main():
    guide = json.loads((SOURCE / "guide.json").read_text("utf-8"))
    records = json.loads((SOURCE / "reference.json").read_text("utf-8"))["entries"]
    pages, links = check(ROOT / "docs/player-guides/living-settlements/People-of-Blockiverse.pdf")
    for i, p in enumerate(guide["people"]):
        assert i + 1 in links[0]
        for field in ["name", "quest", "bio", "service", "objective", "reward"]:
            assert word(p[field]) in pages[i + 1], (field, p["name"])
        assert set(range(1, len(guide["people"]) + 1)) - {i + 1} <= set(links[i + 1])
    for b in guide["links"]:
        j = next(i for i, t in enumerate(pages) if word(b["text"]) in t)
        for person in [b["a"] + 1, b["b"] + 1]:
            assert j in links[person] and person in links[j], (person, j)
    for e in records:
        if e["actor"]:
            assert any(word(e["title"]) in t for t in pages), e["title"]
    pages, links = check(ROOT / "docs/player-guides/field-guide/Blockiverse-Field-Guide.pdf")
    for e in records:
        if e["actor"] or e["category"] in ["People", "Hostiles"]:
            continue
        assert any(word(e["title"]) in t for t in pages), e["slug"]
        if e["category"] != "Recipes":
            continue
        note, makes, inputs, *other = (
            e["body"].split("\n\nUsed to make")[0].split("\n\n")
        )
        j = next(i for i, t in enumerate(pages) if word(makes) in t)
        for text in [note, e["subtitle"], *other, *inputs.splitlines()[1:]]:
            assert word(text) in pages[j], (e["slug"], text)
        for line in inputs.splitlines()[1:]:
            assert any(word(line.split(" ×")[0]) in pages[q] for q in links[j]), (
                e["slug"],
                line,
            )
    print(len(records), "game records checked")


if __name__ == "__main__":
    main()
