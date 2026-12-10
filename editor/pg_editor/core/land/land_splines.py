"""Сплайны земли (дороги, реки, маски): объект с TerrainSpline, точки — его дети, как у рельсов камеры.

В сцене земля хранит только лепку и краску. Сплайны подмешиваются к ней в поле Splines, когда сцена уходит в движок
(engine/scene_sync.py) и в собранную игру. Форму считает движок: engine/src/PG.Core/Terrains/LandSplines.cs.
Здесь — та же форма на numpy, чтобы объекты в редакторе вставали на дорогу и в русло, а не на старую землю.
"""
import json
from functools import lru_cache

import numpy as np

from .. import transforms as tf

COMPONENT = "TerrainSpline"
STEPS = 16                  # как в движке и у рельсов камеры


def points_of(scene, spline_id):
    return [tf.origin(scene, i) for i, e in sorted(scene.items(), key=lambda kv: kv[1].get("order", 0))
            if e["parent"] == spline_id and not e.get("folder")]


def splines(scene):
    """Все включённые сплайны сцены: (значения компонента, точки в мире)."""
    found = []
    for item_id, entity in sorted(scene.items(), key=lambda kv: kv[1].get("order", 0)):
        values = entity["components"].get(COMPONENT)
        if values is None or not tf.visible(scene, item_id) or COMPONENT in entity.get("off", ()):
            continue
        points = points_of(scene, item_id)
        if len(points) >= 2:
            found.append((values, points))
    return found


def for_terrain(scene, terrain_id, found=None):
    """Поле Splines для этой земли: точки — в метрах от её середины."""
    center = tf.origin(scene, terrain_id)
    result = []
    for values, points in splines(scene) if found is None else found:
        result.append({**{k: v for k, v in values.items()},
                       "Points": [[round(p.x() - center.x(), 4), round(p.y() - center.y(), 4), round(p.z() - center.z(), 4)] for p in points]})
    return result


def with_splines(scene, item_id, record, found=None):
    """Запись для движка: у земли — со сплайнами, остальные как есть."""
    if record is None or "Terrain" not in record["components"]:
        return record
    lines = for_terrain(scene, item_id, found)
    if not lines:
        return record
    return {**record, "components": {**record["components"], "Terrain": {**record["components"]["Terrain"], "Splines": lines}}}


def touches(scene, ids):
    """Задевает ли правка сплайны: сам сплайн, его точка или удалённый объект (мог быть сплайном)."""
    for i in ids:
        entity = scene.get(i)
        if entity is None or COMPONENT in entity["components"]:
            return True
        parent = scene.get(entity["parent"]) if entity.get("parent") else None
        if parent is not None and COMPONENT in parent["components"]:
            return True
    return False


# --- форма на numpy -------------------------------------------------------------------------------------
def curve(points, closed):
    """Катмулл — Ром, как LandSpline.Curve."""
    p = [*points, points[0]] if closed and len(points) > 2 else list(points)
    count = len(p) - 1

    def at(i):
        return p[i % count] if closed and len(points) > 2 else p[min(max(i, 0), len(p) - 1)]
    result = []
    for i in range(count):
        a, b, c, d = at(i - 1), p[i], p[i + 1], at(i + 2)
        for n in range(STEPS):
            t = n / STEPS
            result.append((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * .5)
    result.append(p[-1])
    return np.array(result, float)


def _smooth(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


def shaped(heights, size, lines_json):
    """Высоты после дорог и рек. heights — сетка (side, side); lines_json — поле Splines строкой (для кэша)."""
    return _shaped(heights.tobytes(), heights.shape[0], float(size), lines_json)


@lru_cache(maxsize=16)
def _shaped(raw, side, size, lines_json):
    h = np.frombuffer(raw, "<f4").reshape(side, side).astype(float)
    line = np.linspace(-size / 2, size / 2, side)
    gx, gz = np.meshgrid(line, line)
    for spline in json.loads(lines_json):
        mode = spline.get("Mode", "Road")
        if mode == "Mask" or len(spline.get("Points", ())) < 2:
            continue
        points = np.array(spline["Points"], float)
        c = curve(list(points), bool(spline.get("Closed", False)))
        half, falloff, depth = max(.1, float(spline.get("Width", 6))) / 2, max(0.0, float(spline.get("Falloff", 4))), float(spline.get("Depth", 2))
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
        edge = np.where(distance <= half, 1.0, _smooth(1 - (distance - half) / max(falloff, 1e-3)))
        edge = np.where(distance > half + falloff, 0.0, edge)
        if mode == "River":
            across = np.minimum(distance / half, 1)
            bed = height - depth * (1 - across * across)
            h = np.where(bed < h, h + (bed - h) * edge, h)
        else:
            h = h + (height - h) * edge
    result = h.astype("<f4")
    result.setflags(write=False)
    return result
