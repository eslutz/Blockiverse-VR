"""Rebuild the original, rigged field actors and the accompanying paint atlases."""

import argparse

from studio import MODELS, Model

# Keep order, heights and appearance counts in sync with NpcCatalog.cs.
NAMED = {
    "nell_alder": (1.63, 1),
    "bram_holt": (1.88, 1),
    "iri_calder": (1.8, 1),
    "della_fen": (1.65, 4),
    "clara_vale": (1.7, 4),
    "kate_rowan": (1.8, 4),
    "mara_finch": (1.58, 1),
    "owen_brook": (1.72, 1),
    "tess_marsh": (1.69, 1),
    "ben_tanner": (1.78, 1),
}
WORKERS = {
    "caretaker": (1.68, 6),
    "artisan": (1.74, 6),
    "salvager": (1.72, 6),
    "lamptender": (1.7, 6),
    "porter": (1.76, 6),
    "baker": (1.68, 6),
    "pondkeeper": (1.69, 6),
    "netmender": (1.71, 6),
    "mason": (1.8, 6),
    "archivist": (1.65, 6),
}
FAUNA = {
    "tuftback": (1.08, 1),
    "siftfoot": (0.72, 1),
    "chimehorn": (1.64, 1),
    "mossback_hare": (0.52, 1),
    "ironcrest_ibex": (1.38, 1),
    "brambleback": (0.79, 1),
    "sunpelt": (0.56, 1),
    "frostpad": (0.74, 1),
    "gloam_snail": (0.41, 1),
    "sailbill": (0.82, 1),
    "ribbonfin": (0.29, 1),
    "glass_minnow": (0.19, 1),
    "siltback_terrapin": (0.53, 1),
    "saltfan_shrimp": (0.23, 1),
    "duskfin": (0.38, 1),
    "kelpback_ray": (0.49, 1),
    "windcrest": (0.52, 1),
    "reedwing": (0.18, 1),
    "quartzwing_moth": (0.22, 1),
    "lantern_swift": (0.36, 1),
    "snowkite": (0.58, 1),
    "veilpaw": (0.97, 1),
    "reedcaller": (1.09, 1),
    "dunewheel": (1.18, 1),
    "hollowbell": (1.68, 1),
    "vaultback": (1.95, 1),
    "shadehorn": (1.39, 1),
    "rootlurker": (0.8, 1),
    "slate_rattler": (0.54, 1),
    "siltmaw": (0.75, 1),
    "rime_prowler": (1.1, 1),
    "rift_skimmer": (0.62, 1),
    "saltclaw": (0.9, 1),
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
        elif name in ("reedcaller", "dunewheel", "hollowbell", "vaultback"):
            import night

            night.build(model)
        else:
            import habitats

            habitats.build(model)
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
