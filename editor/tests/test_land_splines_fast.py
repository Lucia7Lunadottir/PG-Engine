"""Её 14.12: Terrain Spline лагал. Лепка дорог и рек считала каждый отрезок кривой по всей сетке земли (1,9 с на сдвиг
точки при 1025 точках); теперь — только около отрезка (34 мс). Результат должен быть тем же, что у честного счёта."""
import json

import numpy
import pytest

from pg_editor.core.land import land_splines


def honest(heights, size, lines):
    """Прежний счёт: каждый отрезок — по всей сетке. Образец для сравнения."""
    heights = heights.astype(float)
    side = heights.shape[0]
    line = numpy.linspace(-size / 2, size / 2, side)
    gx, gz = numpy.meshgrid(line, line)
    for spline in lines:
        if spline.get("Mode", "Road") == "Mask" or len(spline.get("Points", ())) < 2:
            continue
        curve_points = land_splines.curve(list(numpy.array(spline["Points"], float)), bool(spline.get("Closed", False)))
        half = max(.1, float(spline.get("Width", 6))) / 2
        falloff = max(0.0, float(spline.get("Falloff", 4)))
        distance, height = numpy.full(heights.shape, numpy.inf), numpy.zeros(heights.shape)
        for start, end in zip(curve_points[:-1], curve_points[1:]):
            ab = end[[0, 2]] - start[[0, 2]]
            length = ab @ ab
            qx, qz = gx - start[0], gz - start[2]
            fraction = numpy.clip((qx * ab[0] + qz * ab[1]) / length, 0, 1) if length > 0 else numpy.zeros(heights.shape)
            distance_to_line = numpy.hypot(qx - ab[0] * fraction, qz - ab[1] * fraction)
            closer = distance_to_line < distance
            distance = numpy.where(closer, distance_to_line, distance)
            height = numpy.where(closer, start[1] + (end[1] - start[1]) * fraction, height)
        edge = numpy.where(distance <= half, 1.0, land_splines._smooth(1 - (distance - half) / max(falloff, 1e-3)))
        edge = numpy.where(distance > half + falloff, 0.0, edge)
        if spline.get("Mode", "Road") == "River":
            across = numpy.minimum(distance / half, 1)
            bed = height - float(spline.get("Depth", 2)) * (1 - across * across)
            heights = numpy.where(bed < heights, heights + (bed - heights) * edge, heights)
        else:
            heights = heights + (height - heights) * edge
    return heights.astype("<f4")


@pytest.mark.parametrize("seed", range(6))
def test_fast_carving_equals_the_honest_one(seed):
    rng = numpy.random.default_rng(seed)
    side, size = 129, 100.0
    heights = (rng.random((side, side)) * 4).astype("<f4")
    lines = []
    for step in range(3):
        points = (rng.random((rng.integers(2, 6), 3)) - .5) * [140, 4, 140]       # бывают и за краем земли
        lines.append({"Mode": ["Road", "River", "Mask"][step % 3], "Width": float(rng.uniform(1, 12)),
                      "Falloff": float(rng.uniform(0, 8)), "Depth": 2.0, "Closed": bool(step % 2), "Points": points.tolist()})
    fast = land_splines.shaped(heights, size, json.dumps(lines))
    assert numpy.allclose(fast, honest(heights, size, lines), atol=1e-5)
    assert not numpy.array_equal(fast, heights)                                         # дорога правда что-то поменяла


def test_curve_entirely_off_the_land_changes_nothing():
    heights = numpy.zeros((65, 65), "<f4")
    far = [{"Mode": "Road", "Width": 4, "Falloff": 2, "Points": [[500, 3, 500], [600, 3, 520]]}]
    assert numpy.array_equal(land_splines.shaped(heights, 50.0, json.dumps(far)), heights)
