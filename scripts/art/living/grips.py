"""Index detachable hand geometry without changing the approved .bvskin files."""
import json
from bake import NAMED, WORKERS, author, paint_atlas
from studio import SOURCE


def ranges(model):
    starts = [0]
    for part in model.parts:
        starts.append(starts[-1] + len(part[0]))
    result = [starts[-1]]
    for side in (1, -1):
        a, b = model.grips.get(side, (0, 0))
        result.extend((starts[a], starts[b]))
    return result


def build():
    actors = []
    for name, (_, count) in (NAMED | WORKERS).items():
        if name == "clara_vale":
            continue
        atlas = paint_atlas(name, False)
        for style in range(count):
            data = [ranges(author(name, style, lod, atlas)) for lod in range(3)]
            if any(data[0][1:]):
                actors.append(dict(id=f"{name}_{style}", spans=sum(data, [])))
    path = SOURCE / "Assets/Blockiverse/Scripts/Editor/FieldGrips.json"
    path.write_text('{"actors":[\n' + ",\n".join(map(json.dumps, actors)) + "\n]}\n",
                    encoding="utf-8", newline="\n")


if __name__ == "__main__":
    build()
