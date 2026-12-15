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
        for name in ("kate_rowan", "della_fen", "nell_alder"):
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

                    # Keep the original V. The facing starts on the panel and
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
                    # No skin showing through the panels on either side of the V.
                    for y in np.arange(119.9, 133.1, 0.1):
                        x, z = skin(y)
                        u, v = tunic(y)
                        gap = v - np.interp(u, x, z)
                        self.assertGreater(gap[abs(u) < 13].min(), 0, msg=f"row {y}")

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
        self.assertEqual(len(art), 42)

    def test_portrait_heights_and_order_match_the_journal(self):
        guide = SOURCE / "Assets/Blockiverse/UI/Resources/People/guide.json"
        people = json.loads(guide.read_text(encoding="utf-8"))["people"]
        self.assertEqual(
            [(person["id"], person["height"]) for person in people],
            [(name, round(height * 100)) for name, (height, _) in NAMED.items()],
        )
