"""Её 14.12: Terrain Spline лагал. Лепка дорог и рек считала каждый отрезок кривой по всей сетке земли (1,9 с на сдвиг
точки при 1025 точках); теперь — только около отрезка (34 мс). Результат должен быть тем же, что у честного счёта."""
import json

import numpy as np
import pytest

from pg_editor.core.land import land_splines as ls


def honest(h, size, lines):
    """Прежний счёт: каждый отрезок — по всей сетке. Образец для сравнения."""
    h = h.astype(float)
    side = h.shape[0]
    line = np.linspace(-size / 2, size / 2, side)
    gx, gz = np.meshgrid(line, line)
    for spline in lines:
        if spline.get("Mode", "Road") == "Mask" or len(spline.get("Points", ())) < 2:
            continue
        c = ls.curve(list(np.array(spline["Points"], float)), bool(spline.get("Closed", False)))
        half = max(.1, float(spline.get("Width", 6))) / 2
        falloff = max(0.0, float(spline.get("Falloff", 4)))
        distance, height = np.full(h.shape, np.inf), np.zeros(h.shape)
        for a, b in zip(c[:-1], c[1:]):
            ab = b[[0, 2]] - a[[0, 2]]
            length = ab @ ab
            qx, qz = gx - a[0], gz - a[2]
            t = np.clip((qx * ab[0] + qz * ab[1]) / length, 0, 1) if length > 0 else np.zeros(h.shape)
            d = np.hypot(qx - ab[0] * t, qz - ab[1] * t)
            closer = d < distance
            distance = np.where(closer, d, distance)
            height = np.where(closer, a[1] + (b[1] - a[1]) * t, height)
        edge = np.where(distance <= half, 1.0, ls._smooth(1 - (distance - half) / max(falloff, 1e-3)))
        edge = np.where(distance > half + falloff, 0.0, edge)
        if spline.get("Mode", "Road") == "River":
            across = np.minimum(distance / half, 1)
            bed = height - float(spline.get("Depth", 2)) * (1 - across * across)
            h = np.where(bed < h, h + (bed - h) * edge, h)
        else:
            h = h + (height - h) * edge
    return h.astype("<f4")


@pytest.mark.parametrize("seed", range(6))
def test_fast_carving_equals_the_honest_one(seed):
    rng = np.random.default_rng(seed)
    side, size = 129, 100.0
    h = (rng.random((side, side)) * 4).astype("<f4")
    lines = []
    for n in range(3):
        points = (rng.random((rng.integers(2, 6), 3)) - .5) * [140, 4, 140]       # бывают и за краем земли
        lines.append({"Mode": ["Road", "River", "Mask"][n % 3], "Width": float(rng.uniform(1, 12)),
                      "Falloff": float(rng.uniform(0, 8)), "Depth": 2.0, "Closed": bool(n % 2), "Points": points.tolist()})
    fast = ls.shaped(h, size, json.dumps(lines))
    assert np.allclose(fast, honest(h, size, lines), atol=1e-5)
    assert not np.array_equal(fast, h)                                         # дорога правда что-то поменяла


def test_curve_entirely_off_the_land_changes_nothing():
    h = np.zeros((65, 65), "<f4")
    far = [{"Mode": "Road", "Width": 4, "Falloff": 2, "Points": [[500, 3, 500], [600, 3, 520]]}]
    assert np.array_equal(ls.shaped(h, 50.0, json.dumps(far)), h)
