"""Index detachable hand geometry without changing the approved .bvskin files."""
import json
import re
from bake import NAMED, WORKERS, author, paint_atlas
from studio import SOURCE


def ranges(model):
    starts = [0]
    for part in model.parts:
        starts.append(starts[-1] + len(part[0]))
    result = [starts[-1]]
    for side in (1, -1):
        a, b = getattr(model, "grips", {}).get(side, (0, 0))
        result.extend((starts[a], starts[b]))
    return result


def nightwear(model):
    """Source vertex runs for the head, shoulder garment, neck and hair."""
    starts = [0]
    for part in model.parts:
        starts.append(starts[-1] + len(part[0]))
    marks = [*model.groups.items(), ("end", len(model.parts))]
    runs = []
    for (label, first), (_, end) in zip(marks, marks[1:]):
        group = re.sub(r"[0-9]+$", "", label)
        if group in ("hair", "coiffure", "twists"):
            tag = 2
        elif group in ("face", "eye", "ears", "studs", "cuffs", "bar", "earrings"):
            tag = 1
        elif group in ("neck", "collar and neck", "tunic", "sleeve", "bodice"):
            tag = 3
        else:
            continue
        if first == end:
            continue
        if runs and runs[-1] == tag and runs[-2] == starts[first]:
            runs[-2] = starts[end]
        else:
            runs.extend((starts[first], starts[end], tag))
    return [len(runs), *runs]


def build():
    actors = []
    for name, (_, count) in (NAMED | WORKERS).items():
        atlas = paint_atlas(name, False)
        for style in range(count):
            models = [author(name, style, lod, atlas) for lod in range(3)]
            actors.append(dict(id=f"{name}_{style}", spans=sum(map(ranges, models), []),
                               night=sum(map(nightwear, models), [])))
    path = SOURCE / "Assets/Blockiverse/Scripts/Editor/FieldGrips.json"
    path.write_text('{"actors":[\n' + ",\n".join(map(json.dumps, actors)) + "\n]}\n",
                    encoding="utf-8", newline="\n")


if __name__ == "__main__":
    build()
