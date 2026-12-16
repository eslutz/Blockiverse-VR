"""Rebuild the original, rigged field actors and the accompanying paint atlases."""

import argparse

from studio import MODELS, Model

# Keep order, heights and appearance counts in sync with NpcCatalog.cs.
NAMED = {
    "nell_alder": (1.63, 1),
    "bram_holt": (1.88, 1),
    "iri_calder": (1.80, 1),
    "della_fen": (1.65, 4),
    "clara_vale": (1.70, 4),
    "kate_rowan": (1.80, 4),
}
WORKERS = {"caretaker": (1.68, 6), "artisan": (1.74, 6), "salvager": (1.72, 6)}
FAUNA = {
    "tuftback": (1.08, 1),
    "sailbill": (0.82, 1),
    "siftfoot": (0.72, 1),
    "chimehorn": (1.64, 1),
    "veilpaw": (0.97, 1),
    "reedcaller": (1.09, 1),
    "dunewheel": (1.18, 1),
    "hollowbell": (1.68, 1),
    "vaultback": (1.95, 1),
}
CATALOG = NAMED | WORKERS | FAUNA


def paint_atlas(name, draw):
    if name == "clara_vale":
        import clara_paint

        return clara_paint.make(draw)
    if name in ("tuftback", "veilpaw"):
        import pelt

        return pelt.make(name, draw)
    if name in FAUNA:
        import hide

        return hide.make(name, draw)
    import wardrobe

    return wardrobe.make(name, draw)


def author(name, style, lod, atlas):
    model = Model(name, CATALOG[name][0], lod, atlas)
    if name == "clara_vale":
        import clara

        clara.build(model, style)
    elif name in ("tuftback", "veilpaw"):
        import animals

        animals.build(model)
    elif name in FAUNA:
        if name in ("sailbill", "siftfoot", "chimehorn"):
            import wildlife

            wildlife.build(model)
        else:
            import night

            night.build(model)
    else:
        import people

        people.build(model, style)
    return model


def bake(name, paint=True):
    atlas = paint_atlas(name, paint)
    if paint:
        atlas.save()
    MODELS.mkdir(exist_ok=True, parents=True)
    for style in range(CATALOG[name][1]):
        data = bytearray()
        counts = []
        for lod in range(3):
            model = author(name, style, lod, atlas)
            _, triangles = model.finish()
            counts.append(triangles)
            data.extend(model.binary())
        assert counts[0] > counts[1] > counts[2] > 0
        path = MODELS / f"{name}_{style}.bvskin"
        path.write_bytes(data)
        print(path.name, counts, len(data), "bytes", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("model", choices=["all", *CATALOG], default=["all"], nargs="*")
    parser.add_argument("--mesh-only", action="store_true")
    args = parser.parse_args()
    for name in CATALOG:
        if "all" in args.model or name in args.model:
            bake(name, not args.mesh_only)
