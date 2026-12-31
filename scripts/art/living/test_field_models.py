"""Checks for the actual .bvskin files, independent of the review renderer."""

import hashlib
import json
import unittest
from itertools import pairwise
from unittest.mock import patch

import clara
import clara_head
import clara_paint
import numpy as np
from bake import CATALOG, NAMED, WORKERS, author, paint_atlas
from review import unpack
from studio import BONES, MODELS, OUT, SOURCE, Model
from tailoring import Pattern


def mannequin(level=0):
    return Model("clara_vale", CATALOG["clara_vale"][0], level, clara_paint.make(False))


def clearance(edge):
    # Evaluate the front skin surface at the same x and height as the trim.
    # The side seams and back follow a different profile.
    x, y, z = edge[(abs(edge[:, 0]) < 10) & (edge[:, 2] > 8)].T
    radius = clara.form(np.pi / 2, y)[:, 0]
    return z - clara.form(np.arcsin(x / radius), y)[:, 2]


def profile(model, part):
    points, *_, triangles, _ = model.parts[part]
    tri = triangles - sum(len(p[0]) for p in model.parts[:part])
    edges = points[np.concatenate([tri[:, [0, 1]], tri[:, [1, 2]], tri[:, [2, 0]]])]

    edges = np.where(
        (edges[:, 1, 1] < edges[:, 0, 1])[:, None, None], edges[:, ::-1], edges
    )

    def slice_at(height):
        mask = (edges[:, 0, 1] <= height) & (edges[:, 1, 1] > height)
        a, b = edges[mask].transpose(1, 0, 2)
        t = (height - a[:, 1]) / (b[:, 1] - a[:, 1])
        p = a + t[:, None] * (b - a)
        p = p[p[:, 2] > 0]
        return p[np.argsort(p[:, 0])][:, ::2].T

    return slice_at


def crossings(m, part, a, b):
    """Sorted fractional distances where a segment crosses a mesh."""
    p, *_, tri, _ = m.parts[part]
    offset = sum(len(q[0]) for q in m.parts[:part])
    p0, p1, p2 = p[tri - offset].transpose(1, 0, 2)
    e1, e2 = p1 - p0, p2 - p0
    d = b - a
    h = np.cross(d, e2)
    det = np.sum(e1 * h, axis=1)
    nz = abs(det) > 1e-10
    s = a - p0[nz]
    q = np.cross(s, e1[nz])
    u = np.sum(s * h[nz], axis=1) / det[nz]
    v = q @ d / det[nz]
    t = np.sum(e2[nz] * q, axis=1) / det[nz]
    return np.sort(t[(0 < u) & (0 < v) & (u + v < 1) & (0 < t) & (t < 1)])


class FieldModels(unittest.TestCase):
    def test_veilpaw_mouth_opens_between_the_fangs_at_each_lod(self):
        for lod in range(3):
            m = author("veilpaw", 0, lod, paint_atlas("veilpaw", False))
            part = next(i for name, i in m.groups.items() if name.startswith("mouth"))
            points, _, _, _, bones, weight, _, _ = m.parts[part]
            self.assertTrue((bones[:, 0] == BONES.index("Head")).all())
            self.assertTrue((bones[:, 1] == BONES.index("Jaw")).all())
            rim = points.reshape(5, -1, 3)
            center = rim.shape[1] // 2
            self.assertLess(np.ptp(rim[:, center, 1]), 0.3)
            self.assertTrue((weight.reshape(5, -1)[:, [0, -1]] == 0).all())
            pivot = m.pivots[BONES.index("Jaw")]
            y, z = (points - pivot)[:, 1:].T
            a = np.radians(24)
            opened = y + weight * ((np.cos(a) - 1) * y - np.sin(a) * z)
            self.assertGreater(np.ptp(opened.reshape(5, -1)[:, center]), 7)

    def test_grazing_nape_is_closed_at_every_lod(self):
        for lod in range(3):
            m = author("tuftback", 0, lod, paint_atlas("tuftback", False))
            p, _, _, _, joints, w, tri, _ = m.parts[m.groups["body0"]]
            weight = np.where(joints[:, 1] == BONES.index("Head"), w, 0)
            self.assertTrue(np.any((weight > 0) & (weight < 1)))
            first, last = m.seams[0]
            self.assertEqual(weight[last[-1]], 1)
            # Weld the UV cut. Every directed edge must have an inverse,
            # including the entire ring exposed by the grazing pose.
            index = np.arange(len(p))
            index[last] = first
            faces = index[tri]
            edges = np.stack((faces, np.roll(faces, 1, axis=1)), axis=-1).reshape(-1, 2)
            unique, counts = np.unique(np.sort(edges, axis=1), axis=0, return_counts=True)
            self.assertTrue((counts == 2).all())
            self.assertEqual(len(np.unique(edges, axis=0)), 2 * len(unique))
            for angle in (0, 36, 76):
                s, c = np.sin(np.radians(angle)), np.cos(np.radians(angle))
                pivot = m.pivots[BONES.index("Head")]
                head = (p - pivot) @ np.array([[1, 0, 0], [0, c, s], [0, -s, c]])
                head += pivot + np.array([0, -2.8, 7.9]) * (angle / 76)
                posed = p + weight[:, None] * (head - p)
                np.testing.assert_allclose(posed[first], posed[last], atol=1e-6)
                a, b, d = posed[tri].transpose(1, 0, 2)
                self.assertTrue((np.linalg.norm(np.cross(b - a, d - a), axis=1) > 1e-7).all())

    def test_recorded_smiles_match_the_approved_rest_sculpts(self):
        # Compare with an unadjusted face, before the shared export transform.
        # This includes the narrow enamel strip as well as the painted mouth.
        import portrait

        def head(name, level, atlas):
            m = Model(name, NAMED[name][0], level, atlas)
            portrait.build(m, 0, name != "nell_alder")
            return np.vstack([part[0] for part in m.parts])

        for name, width in (
            ("nell_alder", 0.86),
            ("iri_calder", 0.90),
            ("ben_tanner", 0.90),
        ):
            atlas = paint_atlas(name, False)
            for level in range(3):
                with self.subTest(name=name, level=level):
                    current = head(name, level, atlas)
                    with patch.dict(portrait.SMILE_REDUCTION, clear=True):
                        before = head(name, level, atlas)
                    x, y, z = before.T
                    center = (z > 4) & (abs(x) < 3.94) & (abs(y - 147.97) < 1.24)
                    outer = (z < 4) | (abs(x) > 6.90) | (abs(y - 147.97) > 2.97)
                    self.assertGreater(center.sum(), 12)
                    np.testing.assert_allclose(current[center, 0], x[center] * width)
                    np.testing.assert_array_equal(current[outer], before[outer])
                    np.testing.assert_array_equal(current[:, 1:], before[:, 1:])
        for level in range(3):
            m = Model(
                "tess_marsh",
                NAMED["tess_marsh"][0],
                level,
                paint_atlas("tess_marsh", False),
            )
            portrait.smile_line(m, 0.51, "c45642")
            p = m.parts[0][0]
            self.assertAlmostEqual(np.ptp(p[:, 0]), 6.88)
            # The exposed band is about a third shallower. Corner locations
            # are independent of how much of the teeth shows.
            mid = p[np.abs(p[:, 0]) <= np.min(abs(p[:, 0])) + 1e-6]
            self.assertTrue(0.39 < np.ptp(mid[:, 1]) < 0.43)

    def test_worker_portrait_uvs_and_eyelid_silhouettes(self):
        import portrait
        import visage
        from wardrobe import VILLAGE_MEN

        angles = np.linspace(-np.pi, np.pi, 97)
        np.testing.assert_allclose(
            visage.portrait_angle(visage.portrait_u(angles)), angles, atol=1e-10
        )
        self.assertEqual(set(VILLAGE_MEN), {1, 2, 5})
        self.assertEqual(set(portrait.WORKMEN), set(VILLAGE_MEN))
        atlas = paint_atlas("artisan", False)
        self.assertEqual(atlas.size, 1024)
        self.assertEqual(len({atlas.bounds[key] for key in VILLAGE_MEN.values()}), 3)
        for style in range(WORKERS["artisan"][1]):
            male = style in VILLAGE_MEN
            x, y, w, h = atlas.bounds[VILLAGE_MEN.get(style, "complexion")]
            for level in range(3):
                with self.subTest(style=style, level=level):
                    m = Model("artisan", 1.74, level, atlas)
                    portrait.build(m, style, male)
                    # Check the entire head including the simplified distant face.
                    pixels = m.parts[0][1] * atlas.size
                    self.assertTrue((pixels[:, 0] > x + atlas.pad).all())
                    self.assertTrue((pixels[:, 0] < x + w - atlas.pad).all())
                    self.assertTrue(
                        (pixels[:, 1] > atlas.size - y - h + atlas.pad).all()
                    )
                    self.assertTrue((pixels[:, 1] < atlas.size - y - atlas.pad).all())
                    if male and level != 2:
                        # The upper lid stops at the canthus, without the
                        # extended wing. Both brows sit clear of the eye.
                        _, left, right, ears = m.groups.values()
                        for eye, end in [(left, right), (right, ears)]:
                            dome, uv = m.parts[eye][:2]
                            # Stay inside the padded eye rectangle at both
                            # corners, away from the hair and cloth colors.
                            ex, ey, ew, eh = atlas.bounds["hazel"]
                            pixels = uv * atlas.size
                            pixels[:, 1] = atlas.size - pixels[:, 1]
                            self.assertTrue(
                                (pixels > np.array([ex, ey]) + atlas.pad).all()
                            )
                            self.assertTrue(
                                (
                                    pixels < np.array([ex + ew, ey + eh]) - atlas.pad
                                ).all()
                            )
                            rim, brow = (part[0] for part in m.parts[end - 2 : end])
                            self.assertLessEqual(
                                np.max(abs(rim[:, 0])), np.max(abs(dome[:, 0])) + 0.06
                            )
                            self.assertGreater(
                                brow[:, 1].min() - dome[:, 1].max(), 0.25
                            )

    def test_chestnut_waves_frame_a_shorter_tapered_jaw_at_every_distance(self):
        import portrait

        atlas = paint_atlas("artisan", False)
        for level in range(3):
            with self.subTest(level=level):
                chins, taper = {}, {}
                for style in (1, 2, 5):
                    m = Model("artisan", 1.74, level, atlas)
                    portrait.build(m, style, True)
                    chins[style] = m.parts[0][0][:, 1].min()
                    section = profile(m, 0)
                    # Compare chin and cheek width in the same control cage.
                    taper[style] = np.ptp(section(145)[0]) / np.ptp(section(152)[0])
                self.assertGreater(chins[2], max(chins[1], chins[5]))
                self.assertLess(taper[2], taper[1])
                self.assertLess(taper[1], taper[5])

    def test_worker_face_paint_matches_the_baked_atlases(self):
        # A mesh-only rebuild can leave the old cloth in the new face slots.
        # All trades use the same neutral portraits, tinted by vertex color.
        from PIL import Image
        from wardrobe import VILLAGE_MEN

        atlas = paint_atlas("artisan", True)
        mouths = set()
        for key in VILLAGE_MEN.values():
            x, y, w, h = atlas.bounds[key]
            # Only compare the mouth area so freckles alone do not pass.
            lips = atlas.image.crop(
                (x + w // 3, y + h * 7 // 10, x + 2 * w // 3, y + h * 9 // 10)
            )
            mouths.add(lips.tobytes())
        self.assertEqual(len(mouths), 3)
        for job in WORKERS:
            with self.subTest(job=job), Image.open(OUT / f"{job}.png") as baked:
                for key in ("complexion", *VILLAGE_MEN.values()):
                    x, y, w, h = atlas.bounds[key]
                    rect = (x, y, x + w, y + h)
                    np.testing.assert_allclose(
                        np.asarray(baked.crop(rect), dtype=float),
                        np.asarray(atlas.image.crop(rect), dtype=float),
                        atol=1,
                    )

    def test_clean_shaven_villagers_have_distinct_hair_at_each_distance(self):
        import portrait
        import village_hair
        from studio import HAIR, MATTE

        atlas = paint_atlas("artisan", False)
        for level in range(3):
            signatures = set()
            for i in range(WORKERS["artisan"][1]):
                with self.subTest(level=level, style=i):
                    m = Model("artisan", 1.74, level, atlas)
                    portrait.build(m, i, i in (1, 2, 5))
                    self.assertFalse(any(np.any(part[3] == HAIR) for part in m.parts))
                    # A far-detail stand-in must not put a new moustache over
                    # the mouth even when it uses the plain material.
                    if level == 2:
                        self.assertEqual(len(m.parts), 3)
                    start = len(m.parts)
                    village_hair.build(m, i)
                    hair = m.parts[start:]
                    cloud = np.vstack([part[0] for part in hair if part[3][0] == HAIR])
                    signatures.add(
                        hashlib.sha256(np.round(cloud, 2).tobytes()).digest()
                    )
                    self.assertTrue(
                        all(np.all(part[4] == BONES.index("Head")) for part in hair)
                    )
                    # The plait ties are the only fabric on the uncovered styles.
                    for points, _, _, material, *_ in hair:
                        if material[0] == MATTE:
                            self.assertLess(points[:, 1].max(), 152)

                    # Each point above the fringe must have a hair surface
                    # in front of it, including the back of the cropped cut.
                    # Offset the origin slightly to avoid coincident mesh seams.
                    origin = np.array([0.047, 155.012, -1.031])
                    scalp = m.parts[0][0]
                    x, y, z = scalp.T
                    angle = np.arctan2(abs(x), z + 1)
                    line = np.where(
                        angle > 1.63, 158, np.where(angle > 1.11, 160, 164.3)
                    )
                    for vertex in scalp[y >= line]:
                        beyond = vertex + vertex - origin
                        self.assertTrue(
                            any(
                                crossings(m, j, vertex, beyond).size
                                for j in range(start, len(m.parts))
                                if m.parts[j][3][0] == HAIR
                            ),
                            str(vertex),
                        )
            self.assertEqual(len(signatures), 6)

    def test_hair_clears_the_rolled_scarves(self):
        # The high collars on these two trades rise far above regular
        # work shirts. Leave room at rest for the head to dip and turn.
        for name in ("caretaker", "salvager"):
            atlas = paint_atlas(name, False)
            for style in range(WORKERS[name][1]):
                for level in range(3):
                    with self.subTest(name=name, style=style, level=level):
                        m = author(name, style, level, atlas)
                        hair = next(
                            i for k, i in m.groups.items() if k.startswith("hair")
                        )
                        body = next(
                            i for k, i in m.groups.items() if k.startswith("breeches")
                        )
                        scarf = next(
                            i for k, i in m.groups.items() if k.startswith("scarf")
                        )
                        tip = min(p[0][:, 1].min() for p in m.parts[hair:body])
                        collar = m.parts[scarf][0][:, 1].max()
                        self.assertGreater(tip - collar, 0.5)

    def test_baker_hair_clears_the_folded_band_even_between_vertices(self):
        import village_hair

        atlas = paint_atlas("baker", False)
        for level in range(3):
            for style in range(WORKERS["baker"][1]):
                with self.subTest(level=level, style=style):
                    m = Model("baker", 1.68, level, atlas)
                    village_hair.build(m, style)
                    brim = next(
                        i for k, i in m.groups.items() if k.startswith("baker cap")
                    )
                    self.assertTrue(
                        all(np.all(row[4] == BONES.index("Head")) for row in m.parts)
                    )
                    cap = m.parts[brim][0]
                    floor = cap[:, 1].min()
                    # The second ring is the outside edge of the underside.
                    # Work in the cap's own normalized elliptical coordinates.
                    n = np.count_nonzero(cap[:, 1] == floor) // 2
                    rim = cap[n : 2 * n]
                    center = (rim[0] + rim[(n - 1) // 2]) / 2
                    x_radius = np.max(abs(rim[:, 0]))
                    z_radius = np.max(abs(rim[:, 2] - center[2]))
                    # Check the entire clipped polygon. Edges can cross the
                    # lower band even when both endpoints look fine.
                    p = np.vstack([part[0] for part in m.parts[:brim]])
                    triangles = np.vstack([part[6] for part in m.parts[:brim]])
                    a, b = (
                        p[triangles.ravel()],
                        p[np.roll(triangles, 1, axis=1).ravel()],
                    )
                    cross = (a[:, 1] >= floor) != (b[:, 1] >= floor)
                    a, b = a[cross], b[cross]
                    cut = (
                        a + (b - a) * ((floor - a[:, 1]) / (b[:, 1] - a[:, 1]))[:, None]
                    )
                    self.assertGreater(len(cut), 0)
                    inside = np.vstack((cut, p[p[:, 1] >= floor]))
                    self.assertLess(inside[:, 1].max(), 162.25)
                    r = np.hypot(
                        inside[:, 0] / x_radius, (inside[:, 2] - center[2]) / z_radius
                    )
                    self.assertLess(r.max(), np.cos(np.pi / (n - 1)))

    def test_bar_pierces_both_folds_and_leaves_the_centre_clear(self):
        name = "kate_rowan"
        atlas = paint_atlas(name, False)
        for lod in (0, 1):
            with self.subTest(lod=lod):
                m = author(name, 0, lod, atlas)
                groups = [label.rstrip("0123456789") for label in m.groups]
                self.assertEqual(groups.count("studs"), 2)
                self.assertEqual(groups.count("cuffs"), 1)
                self.assertEqual(groups.count("bar"), 1)
                ear = list(m.groups.values())[groups.index("ears")]
                bar = list(m.groups.values())[groups.index("bar")]
                for i in (ear, bar, bar + 1, bar + 2):
                    self.assertTrue(np.all(m.parts[i][4] == BONES.index("Head")))
                # Each lengthwise edge enters and exits twice. Neither
                # ball tip should disappear and the central span is visible.
                starts, ends = m.parts[bar][0].reshape(2, -1, 3)
                for a, b in zip(starts, ends):
                    hits = crossings(m, ear, a, b)
                    self.assertEqual(len(hits), 4)
                    self.assertGreater(hits[0], 0.08)
                    self.assertLess(hits[3], 0.92)
                    self.assertLess(hits[1], 0.4)
                    self.assertGreater(hits[2], 0.6)

    def test_kate_strap_stays_over_the_tunic_at_the_clasp(self):
        name = "kate_rowan"
        atlas = paint_atlas(name, False)
        for lod in range(3):
            with self.subTest(lod=lod):
                m = author(name, 0, lod, atlas)
                fit = Pattern(m, 0)
                start = next(
                    i for k, i in m.groups.items() if k.startswith("shoulder strap")
                )
                # Test the leather face, lining and (when visible) both cords.
                for part in m.parts[start : start + (4 if m.detail else 2)]:
                    p, _, _, _, joints, weights, *_ = part
                    high = p[:, 1] > 122
                    x, y, z = p[high].T
                    angle = np.arcsin(x / fit.radii(y)[0])
                    self.assertGreater((fit.edge(angle) - y).min(), 0.45)
                    self.assertGreater((z - fit.front(x, y, 0)[:, 2]).min(), 0.12)
                    self.assertTrue(np.all(joints[high, 1] == BONES.index("Back")))
                    self.assertTrue(np.all(weights[high] == 1))

    def test_shaped_torso_and_facing_under_a_separate_garment(self):
        for name in ("kate_rowan", "della_fen", "nell_alder", "mara_finch"):
            kate = name == "kate_rowan"
            atlas = paint_atlas(name, False)
            for lod in range(3):
                with self.subTest(name=name, lod=lod):
                    m = author(name, 0, lod, atlas)
                    parts = {k.rstrip("0123456789"): i for k, i in m.groups.items()}
                    skin = profile(m, parts["neck"])
                    tunic = profile(m, parts["tunic"])
                    # The skin has two contours. The outer layer spans them in one
                    # shallow arc, with a small allowance for the coarser triangles.
                    x, z = skin(126.9 if kate else 127.7)
                    for side in (-1, 1):
                        peak = np.max(z[(x * side > 2) & (x * side < 9)])
                        self.assertGreater(peak - np.interp(0, x, z), 1.5)
                        self.assertGreater(peak, np.interp(side * 12, x, z))
                    for y in (116, 118, 120, 121.1):
                        x, z = tunic(y)
                        span = np.interp(np.linspace(-5, 5, 41), x, z)
                        self.assertLess(
                            np.ptp(span), (0.4, 0.55, 0.75)[lod], msg=f"row {y}"
                        )
                        self.assertGreater(span.min(), max(np.interp([-12, 12], x, z)))

                    # The facing starts at the cut edge of the garment and
                    # ends behind the skin, even between the far mesh's vertices.
                    seam = Pattern(m, 0).neck_angles()
                    edge = m.parts[parts["tunic"]][0][-len(seam) :]
                    facing = m.parts[parts["collar facing"]][0].reshape(2, -1, 3)
                    np.testing.assert_allclose(facing[0], edge)
                    cut = abs(seam) <= (0.45 if kate else 0.54)
                    v = edge[cut]
                    tip = len(v) // 2
                    np.testing.assert_allclose(
                        v[tip, :2], [0, 122.96 if kate else 125.1]
                    )
                    if kate:
                        np.testing.assert_allclose(
                            v[[0, -1], :2], [[-8.96, 132.61], [8.96, 132.61]], atol=0.01
                        )
                    self.assertTrue((np.diff(v[: tip + 1, 1]) < 0).all())
                    self.assertTrue((np.diff(v[tip:, 1]) > 0).all())
                    if not kate:
                        self.assertLess(m.parts[parts["neck"]][0][:, 1].min(), 121)
                    inner = facing[1, cut]
                    for t in np.linspace(0, 1, 9):
                        for x, y, z in inner[:-1] + t * np.diff(inner, axis=0):
                            self.assertLess(z, np.interp(x, *skin(y)))
                    # No skin showing through the panels beside the opening.
                    for y in np.arange(119.9, 133.1, 0.1):
                        x, z = skin(y)
                        u, v = tunic(y)
                        gap = v - np.interp(u, x, z)
                        self.assertGreater(gap[abs(u) < 13].min(), 0, msg=f"row {y}")

    def test_mara_blouse_and_apron_remain_separate_at_the_belt(self):
        name = "mara_finch"
        for lod in range(3):
            with self.subTest(lod=lod):
                m = author(name, 0, lod, paint_atlas(name, False))
                parts = {k.rstrip("0123456789"): i for k, i in m.groups.items()}
                # The scoop rises gently at the middle. A V would climb
                # about two centimetres in the same span.
                fit = Pattern(m, 0)
                self.assertLess(fit.edge(0.1) - fit.edge(0), 0.5)
                self.assertGreater(fit.edge(0.42) - fit.edge(0), 4)
                belt = profile(m, parts["belt"])
                apron = profile(m, parts["apron"])
                # Check both meshes' breakpoints across the full overlap.
                # Different angular spacing can expose a corner of a fold
                # even when every vertex sampled on the belt looks fine.
                for height in np.linspace(95.52, 96.95, 24):
                    x, z = belt(height)
                    u, v = apron(height)
                    self.assertLess(x.min(), u.min())
                    self.assertGreater(x.max(), u.max())
                    samples = np.r_[u, x[(x > u.min()) & (x < u.max())]]
                    clearance = np.interp(samples, x, z) - np.interp(samples, u, v)
                    self.assertGreater(clearance.min(), 0.16, msg=f"row {height}")

                # Pulling the apron too far inward can reveal the jacket or
                # its piping below the buckle, especially in the far mesh.
                for offset in (0, 2):
                    coat = profile(m, parts["coat"] + offset)
                    # Start above both hems, where the fabrics overlap.
                    for height in np.linspace(80, 96.95, 40):
                        u, v = apron(height)
                        x, z = coat(height)
                        inside = (x > u.min()) & (x < u.max())
                        clearance = np.interp(x[inside], u, v) - z[inside]
                        self.assertGreater(clearance.min(), 0.2, msg=f"row {height}")

    def test_inn_silhouettes_and_outfit_fit_at_all_distances(self):
        for name, neighbour in (
            ("mara_finch", "della_fen"),
            ("owen_brook", "bram_holt"),
        ):
            self.assertLess(NAMED[name][0], NAMED[neighbour][0])
            for lod in range(3):
                with self.subTest(name=name, lod=lod):
                    m = author(name, 0, lod, paint_atlas(name, False))
                    parts = {k.rstrip("0123456789"): i for k, i in m.groups.items()}
                    face = m.parts[parts["face"]][0]
                    locks = m.parts[parts["hair"] : parts["breeches"]]
                    hair = np.vstack([p[0] for p in locks])
                    if lod == 0:
                        # The Unity importer samples these rows to animate the lips.
                        self.assertEqual(len(face), 46 * 63)
                    if name == "mara_finch":
                        self.assertIn("headscarf", parts)
                        self.assertGreater(np.ptp(hair[:, 0]), 32)
                        for side in (-1, 1):
                            ends = hair[hair[:, 0] * side > 6, 1]
                            self.assertTrue(132 < ends.min() < 140)
                    else:
                        # The crown and chin stay bare. Both wings of the
                        # moustache stay anchored to the head as the jaw opens.
                        self.assertLess(hair[:, 1].max(), face[:, 1].max() - 4)
                        whiskers = m.parts[parts["moustache"] : parts["hair"]]
                        points = np.vstack([p[0] for p in whiskers])
                        self.assertGreater(points[:, 1].min(), 147)
                        self.assertGreater(np.ptp(points[:, 0]), 16)
                        for p in whiskers:
                            self.assertTrue(np.all(p[4] == BONES.index("Head")))
                        belt = profile(m, parts["belt"])
                        frame = m.parts[parts["belt"] + 1][0]
                        for x, y, z in frame:
                            self.assertGreater(z, np.interp(x, *belt(y)))

                    # Compare the actual shipped vertices and joints with the
                    # authoring rig. Generated binaries can otherwise fall stale.
                    m.finish(bake=False)
                    data = (MODELS / f"{name}_0.bvskin").read_bytes()
                    for _ in range(lod + 1):
                        vertices, indices, pivots = unpack(data)
                        data = data[
                            16 + pivots.nbytes + vertices.nbytes + indices.nbytes :
                        ]
                    np.testing.assert_allclose(vertices["p"], m.data[0], atol=1e-6)
                    np.testing.assert_allclose(pivots, m.pivots, atol=1e-6)
                    np.testing.assert_array_equal(indices, m.data[-1])

    def test_inn_props_rest_on_the_palm_without_fingers_through_metal(self):
        up = np.array([0, 6, 0])
        for name in ("mara_finch", "owen_brook"):
            for lod in range(3):
                with self.subTest(name=name, lod=lod):
                    m = author(name, 0, lod, paint_atlas(name, False))
                    parts = {k.rstrip("0123456789"): i for k, i in m.groups.items()}
                    wrist = m.pivots[BONES.index("LeftWrist")]
                    base = parts["implements"]
                    hand = (
                        np.vstack([p[0] for p in m.parts[parts["grip"] : base]]) - wrist
                    )
                    contact = False
                    # Cast upward through the turned foot and rim at the
                    # hand's vertices. Contact must stop below the top face.
                    for x, y, z in hand[(hand[:, 2] > -1.5) & (hand[:, 1] > 0)]:
                        start = wrist + [x, 0, z]
                        heights = crossings(m, base, start, start + up) * up[1]
                        if len(heights) >= 2:
                            self.assertLess(y, heights[-1] - 0.1)
                            contact |= y >= heights[0]
                    self.assertTrue(contact)

    def test_guard_cape_drapes_behind_belt_and_legs(self):
        atlas = paint_atlas("kate_rowan", False)
        for lod in range(3):
            m = author("kate_rowan", 0, lod, atlas)
            start = next(i for name, i in m.groups.items() if name.startswith("mantle"))
            end = next(i for i in m.groups.values() if i > start)
            cloth = np.concatenate([part[0] for part in m.parts[start:end]])
            middle = cloth[np.abs(cloth[:, 0]) < 16]
            # Leave clearance behind the belt, then bring the hem back
            # towards her lower legs rather than projecting into empty air.
            belt = middle[(middle[:, 1] > 80) & (middle[:, 1] < 90)]
            hem = middle[middle[:, 1] < 50]
            self.assertLess(belt[:, 2].max(), -13.8)
            self.assertGreater(hem[:, 2].min(), -19)
            self.assertLess(hem[:, 2].max(), -7)

    def test_survey_pack_and_cape_clearance(self):
        def panel(model, start):
            end = next(i for i in model.groups.values() if i > start)
            parts = model.parts[start:end]
            return [np.concatenate([p[k] for p in parts]) for k in (0, 4, 5)]

        def depth(p):
            return p[:, 2] - 0.06 * (p[:, 1] - 117)

        name = "iri_calder"
        atlas = paint_atlas(name, False)
        back = BONES.index("Back")
        for lod in range(3):
            with self.subTest(lod=lod):
                m = author(name, 0, lod, atlas)
                groups = {k.rstrip("0123456789"): i for k, i in m.groups.items()}

                # In local centimetres, undo the common pack tilt and measure
                # the clearance of the cape between the two outside pockets.
                pack, joints, weights = panel(m, groups["surveyor pack"])
                self.assertTrue(np.all(joints[:, 0] == back))
                self.assertTrue(np.all(weights == 0))
                cape, joints, weights = panel(m, groups["mantle"])
                under = (np.abs(cape[:, 0]) <= 16) & (cape[:, 1] >= pack[:, 1].min())
                self.assertTrue(np.all(joints[under, 0] == back))
                self.assertTrue(np.all(weights[under] == 0))
                self.assertGreater(weights[~under].max(), 0.9)

                gap = depth(cape[under]).min() - depth(pack).max()
                self.assertGreater(gap, 0.2)
                self.assertLess(gap, 1.0)
                # Tabs attach at both ends. A detached pack would also pass
                # a test checking only that the two surfaces do not intersect.
                _, joints, weights = panel(m, groups["pack harness"])
                self.assertTrue(np.all(joints[:, 0] == back))
                self.assertTrue(np.all(weights == 0))
                n = Pattern(m, 0).q(9, 6, 5)
                for i in (0, 2):  # Tab, stud, tab, stud.
                    p = m.parts[groups["pack harness"] + i][0]
                    path = p.reshape(-1, n + 1, 3)[:, :n].mean(axis=1)
                    for target in ("surveyor pack", "mantle"):
                        hits = sum(
                            len(crossings(m, groups[target], a, b))
                            for a, b in pairwise(path)
                        )
                        self.assertEqual(hits, 1, msg=target)

    def test_salvager_harness_connects_to_pack_and_shirt(self):
        atlas = paint_atlas("salvager", False)
        for style in (0, 2):
            for lod in range(3):
                m = author("salvager", style, lod, atlas)
                groups = {k.rstrip("0123456789"): i for k, i in m.groups.items()}
                n = Pattern(m, style).q(8, 6, 4)
                for i in (0, 1):
                    p = m.parts[groups["pack harness"] + i][0]
                    path = p.reshape(-1, n + 1, 3)[:, :n].mean(axis=1)
                    for target in ("surveyor pack", "tunic"):
                        hits = sum(
                            len(crossings(m, groups[target], a, b))
                            for a, b in pairwise(path)
                        )
                        self.assertEqual(hits, 1, msg=target)

    def test_neckline_does_not_shape_the_skin(self):
        # A change in dress cut used to stamp a second V into the skin.
        with patch.object(
            clara, "upper", side_effect=AssertionError("dress dependency")
        ):
            base = mannequin()
            clara.skin(base)
        self.assertLess(base.parts[0][0][:, 1].min(), clara.upper(0.0))

    def test_the_facing_closes_the_gap_at_the_v(self):
        for size in [0, clara.FIT, 200]:
            for lod in range(3):
                with (
                    self.subTest(size=size, lod=lod),
                    patch.object(clara, "FIT", size),
                ):
                    m = mannequin(lod)
                    clara.dress(m)
                    # The first three sections are the outer panel, the rolled
                    # trim, and the turned-in lining. Check both shared edges.
                    columns = int(m.seams[0][1][0]) + 1
                    panel, trim, lining = [part[0] for part in m.parts[:3]]
                    np.testing.assert_allclose(panel[-columns:], trim[:columns])
                    np.testing.assert_allclose(trim[-columns:], lining[:columns])
                    self.assertGreater(clearance(trim[:columns]).min(), 0)
                    self.assertLess(clearance(lining[-columns:]).max(), 0)

    def test_the_half_up_style_stays_on_the_shoulder_as_the_fit_changes(self):
        def waves(size):
            m = mannequin()
            m.bone = "Head"
            clara_head.half_up(m, clara.REFERENCE_FIT - size)
            positions = np.concatenate([p[0] for p in m.parts])
            joints = np.concatenate([p[4] for p in m.parts])
            blend = np.concatenate([p[5] for p in m.parts])
            return positions, joints, blend

        rest, joints, blend = waves(clara.FIT)
        x, y, z = rest.T
        # Contact at the left clavicle. This region used to float several
        # centimetres above the shoulder, pivoting away from it on a head turn.
        contact = (8 < x) & (x < 15) & (134 < y) & (y < 136) & (0 < z) & (z < 4)
        self.assertTrue(contact.any())
        self.assertTrue(np.all(joints[contact, 1] == BONES.index("Back")))
        self.assertTrue(np.all(blend[contact] == 1))
        for size in [0, 200]:
            other, _, _ = waves(size)
            np.testing.assert_allclose(rest[contact], other[contact], atol=0.015)
            self.assertGreater(np.abs(rest[:, 2] - other[:, 2]).max(), 1)

    def test_fit_changes_only_the_supported_volume(self):
        # Preserve the projection chosen in the earlier viewer, while
        # leaving a thinner chest under the pendant and at the armhole.
        self.assertEqual(clara.FIT, 145)
        a, y = np.meshgrid(np.linspace(0, np.pi, 101), np.arange(96, 138, 0.5))
        chest = clara.form(a, y)
        self.assertAlmostEqual(chest[..., 2].max(), 18.20, delta=0.1)
        self.assertLess(clara.form(0, 128)[2], 9.2)
        self.assertLess(clara.form(1.15, 128)[2], 4.0)
        x, rib = clara.torso(a, y)
        self.assertGreater((chest[..., 2] - rib).max(), 9.8)
        for size in (0, 200):
            with patch.object(clara, "FIT", size):
                other = clara.form(a, y)
            np.testing.assert_array_equal(other[..., 0], x)
            fixed = (a >= 1.4) | (y <= 107) | (y >= 133)
            np.testing.assert_array_equal(other[fixed], chest[fixed])

    def test_cloth_covers_skin_at_each_detail_level(self):
        # Inspect the authored triangles as well as the idealized surface.
        # In the coarse model a wide face once cut through the embroidery.
        for size in (0, clara.FIT, 200):
            for lod in range(3):
                with self.subTest(size=size, lod=lod), patch.object(clara, "FIT", size):
                    m = mannequin(lod)
                    clara.skin(m)
                    clara.dress(m)
                    skin = profile(m, 0)
                    cloth = profile(m, 1)
                    for y in np.arange(110.55, 122.11, 0.25):
                        x, z = skin(y)
                        u, v = cloth(y)
                        gap = v - np.interp(u, x, z)
                        self.assertTrue(np.all(gap[abs(u) < 14.5] > 0), msg=f"row {y}")

    def test_armholes_share_position_and_weights_with_the_sleeves(self):
        for size in (0, clara.FIT, 200):
            for lod in range(3):
                for side in (-1, 1):
                    with (
                        self.subTest(size=size, lod=lod, side=side),
                        patch.object(clara, "FIT", size),
                    ):
                        m = mannequin(lod)
                        m.bone = "Back"
                        clara.shoulder(m, side)
                        clara.sleeves(m, side)
                        opening = clara.armhole(m, side)

                        def first(name, m=m):
                            return next(
                                i for k, i in m.groups.items() if k.startswith(name)
                            )

                        inset = m.parts[first("armhole inset")]
                        seam = first("sleeve")
                        binding, linen, arm = m.parts[seam : seam + 3]
                        n = len(opening)
                        np.testing.assert_allclose(opening[0], opening[-1], atol=1e-12)
                        np.testing.assert_allclose(
                            inset[0].reshape(n, -1, 3)[::-1, -1], binding[0][:n]
                        )
                        np.testing.assert_allclose(binding[0][-n:], linen[0][:n])
                        self.assertTrue(np.all(inset[4] == BONES.index("Back")))
                        self.assertTrue(np.all(binding[4] == BONES.index("Back")))
                        self.assertTrue(np.all(linen[4][:n, 0] == BONES.index("Back")))
                        self.assertTrue(np.all(linen[5][:n] == 0))
                        self.assertTrue(np.all(linen[5][-n:] == 1))
                        self.assertTrue(np.all(linen[4][-n:, 1] == arm[4][0, 0]))

    def test_held_props_move_as_one_piece_with_the_correct_wrist(self):
        # A greeting or a work motion should never leave the stem, a petal,
        # the canvas ties or either of the innkeepers' trays behind.
        for name, prop in (
            ("mara_finch", "implements"),
            ("owen_brook", "implements"),
            ("ben_tanner", "canvas roll"),
            ("tess_marsh", "water lily"),
        ):
            atlas = paint_atlas(name, False)
            for lod in range(3):
                with self.subTest(name=name, lod=lod):
                    m = author(name, 0, lod, atlas)
                    tools = [
                        i for k, i in m.groups.items() if k.startswith("implements")
                    ]
                    self.assertEqual(len(tools), 2 if name == "tess_marsh" else 1)
                    self.assertIn(
                        tools[-1],
                        [i for k, i in m.groups.items() if k.startswith(prop)],
                    )
                    for start in tools:
                        end = next(
                            (i for i in m.groups.values() if i > start), len(m.parts)
                        )
                        self.assertGreater(end, start)
                        wrist = "LeftWrist" if start == tools[-1] else "RightWrist"
                        for part in m.parts[start:end]:
                            self.assertTrue(np.all(part[4][:, 0] == BONES.index(wrist)))
                            self.assertTrue(np.all(part[5] == 0))

    def test_bracers_move_with_the_forearm_during_a_warning(self):
        # Hand is the elbow-to-wrist bone. Binding to Arm left a separate
        # floating sleeve whenever the worker raised the forearm.
        for name, style in [("salvager", 0), ("salvager", 4), ("kate_rowan", 0)]:
            atlas = paint_atlas(name, False)
            for lod in range(3):
                with self.subTest(name=name, style=style, lod=lod):
                    m = author(name, style, lod, atlas)
                    groups = list(m.groups.items())
                    spans = [
                        (start, groups[i + 1][1])
                        for i, (label, start) in enumerate(groups)
                        if label.startswith("bracer")
                    ]
                    self.assertEqual(len(spans), 2)
                    for (start, end), bone in zip(spans, ("RightHand", "LeftHand")):
                        self.assertGreater(end, start)
                        for part in m.parts[start:end]:
                            self.assertTrue(np.all(part[4][:, 0] == BONES.index(bone)))
                            self.assertTrue(np.all(part[5] == 0))

    def test_paws_reach_the_floor_in_one_weighted_contour(self):
        # Separate toe details can disappear at distance. The surface joining
        # the ankle and shin must extend all the way down at every LOD.
        paws = {
            BONES.index(side + tip)
            for side in ("Left", "Right")
            for tip in ("Wrist", "Ankle")
        }
        for name in (
            "sunpelt",
            "mossback_hare",
            "brambleback",
            "rime_prowler",
            "frostpad",
        ):
            atlas = paint_atlas(name, False)
            for level in range(3):
                with self.subTest(name=name, level=level):
                    model = author(name, 0, level, atlas)
                    legs = model.parts[
                        model.groups["stride1"] : model.groups["muzzle2"]
                    ]
                    planted = []
                    for points, _, _, _, joints, weights, _, _ in legs:
                        links = set(np.unique(joints))
                        if len(links) < 3:
                            continue
                        self.assertAlmostEqual(points[:, 1].min(), 0)
                        sole = points[:, 1] < 0.01
                        self.assertTrue(np.all(weights[sole] > 0.99))
                        self.assertTrue(np.all(np.isin(joints[sole, 1], list(paws))))
                        planted.extend(paws & links)
                    self.assertCountEqual(planted, paws)

    def test_baked_review_mesh_has_valid_indices_and_rig(self):
        for kind, (height, styles) in CATALOG.items():
            for i in range(styles):
                with self.subTest(kind=kind, style=i):
                    data = (MODELS / f"{kind}_{i}.bvskin").read_bytes()
                    previous = float("inf")
                    for level in range(3):
                        vertices, triangles, pivots = unpack(data)
                        self.assertTrue(0 < len(triangles) < previous)
                        previous = len(triangles)
                        self.assertLess(triangles.max(), len(vertices))
                        self.assertLess(vertices["joints"].max(), len(pivots))
                        self.assertAlmostEqual(
                            vertices["p"][:, 1].max(), height, places=5
                        )
                        self.assertTrue(np.isfinite(vertices["p"]).all())
                        self.assertEqual(len(pivots), len(BONES))
                        self.assertTrue(np.isfinite(pivots).all())
                        self.assertAlmostEqual(vertices["p"][:, 1].min(), 0, places=5)
                        self.assertTrue(
                            np.all((vertices["uv"] > 0) & (vertices["uv"] < 65535))
                        )
                        normal_length = np.linalg.norm(vertices["n"] / 32767.0, axis=1)
                        np.testing.assert_allclose(normal_length, 1, atol=5e-5)
                        if level == 0:
                            reference = pivots
                        else:
                            # No root shift or disproportionate head/feet jump at a detail change.
                            self.assertLess(
                                np.abs(pivots - reference).max(), height * 0.035
                            )
                        if kind in WORKERS:
                            self.assertLess(len(triangles), (19000, 8500, 3600)[level])
                        data = data[
                            16 + pivots.nbytes + vertices.nbytes + triangles.nbytes :
                        ]
                    self.assertEqual(len(data), 0)

    def test_appearances_are_distinct_and_use_their_own_atlas(self):
        art = set()
        for kind, (_, styles) in CATALOG.items():
            atlas = (OUT / f"{kind}.png").read_bytes()
            self.assertTrue(atlas.startswith(b"\x89PNG\r\n\x1a\n"), kind)
            # Workers can share painting conventions but not mesh data.
            for i in range(styles):
                mesh = (MODELS / f"{kind}_{i}.bvskin").read_bytes()
                digest = hashlib.sha256(mesh).digest()
                self.assertNotIn(digest, art, kind)
                art.add(digest)
        self.assertEqual(len(art), sum(count for _, count in CATALOG.values()))

    def test_portrait_heights_and_order_match_the_journal(self):
        guide = SOURCE / "Assets/Blockiverse/UI/Resources/People/guide.json"
        people = json.loads(guide.read_text(encoding="utf-8"))["people"]
        self.assertEqual(
            [(person["id"], person["height"]) for person in people],
            [(name, round(height * 100)) for name, (height, _) in NAMED.items()],
        )
