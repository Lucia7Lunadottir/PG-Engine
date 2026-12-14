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
        a = at(i - 1)
        b = p[i]
        c = p[i + 1]
        d = at(i + 2)
        for n in range(STEPS):
            t = n / STEPS
            result.append((b * 2 + (c - a) * t + (a * 2 - b * 5 + c * 4 - d) * (t * t) + (b * 3 - a - c * 3 + d) * (t * t * t)) * .5)
    result.append(p[-1])
    return np.array(result, float)


def _smooth(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


_by_grid = {}               # (id сетки, размер, сплайны) → (сама сетка, результат): сетки высот не меняются после создания


def shaped(heights, size, lines_json):
    """Высоты после дорог и рек. heights — сетка (side, side); lines_json — поле Splines строкой (для кэша).
    Зовут на каждое движение мыши по сцене: ключ по самой сетке, а не по её 4 МБ байтов (tobytes и хэш — миллисекунды)."""
    if heights.flags.writeable:                 # сетку могут поменять — только по содержимому
        return _shaped(heights.tobytes(), heights.shape[0], float(size), lines_json)
    key = (id(heights), float(size), lines_json)
    found = _by_grid.get(key)
    if found is not None and found[0] is heights:
        return found[1]
    result = _shaped(heights.tobytes(), heights.shape[0], float(size), lines_json)
    _by_grid[key] = (heights, result)               # держим и сетку: её id не достанется другой
    while len(_by_grid) > 16:
        _by_grid.pop(next(iter(_by_grid)))
    return result


@lru_cache(maxsize=16)
def _shaped(raw, side, size, lines_json):
    """Сама лепка. Каждый отрезок кривой задевает только точки ближе «ширина/2 + Falloff» — их и считаем, в окне вокруг
    отрезка. Раньше каждый отрезок обходил всю сетку: 1,9 с на сдвиг точки сплайна при 1025 точках (её 14.12: лаги)."""
    h = np.frombuffer(raw, "<f4").reshape(side, side).astype(float)
    for spline in json.loads(lines_json):
        if spline.get("Mode", "Road") == "Mask" or len(spline.get("Points", ())) < 2:
            continue
        h = _carve(h, spline, size)
    result = h.astype("<f4")
    result.setflags(write=False)
    return result


def _carve(h, spline, size):
    """Одна дорога или река: по каждой точке сетки — расстояние до кривой и высота кривой там, потом край и смешивание."""
    half = max(.1, float(spline.get("Width", 6))) / 2
    falloff = max(0.0, float(spline.get("Falloff", 4)))
    distance, height, box = _nearest(spline, h.shape[0], size, half + falloff)
    if box is None:
        return h                                # кривая целиком мимо земли
    distance = distance[box]
    height = height[box]
    near = h[box]
    edge = np.where(distance <= half, 1.0, _smooth(1 - (distance - half) / max(falloff, 1e-3)))
    edge = np.where(distance > half + falloff, 0.0, edge)
    if spline.get("Mode", "Road") == "River":
        depth = float(spline.get("Depth", 2))
        across = np.minimum(distance / half, 1)
        bed = height - depth * (1 - across * across)
        h[box] = np.where(bed < near, near + (bed - near) * edge, near)
    else:
        h[box] = near + (height - near) * edge
    return h


def _nearest(spline, side, size, reach):
    """Для каждой точки сетки: расстояние до ближайшего отрезка кривой (inf — дальше reach), высота кривой в нём
    и прямоугольник, где кривая хоть что-то задевает (None — нигде)."""
    points = np.array(spline["Points"], float)
    c = curve(list(points), bool(spline.get("Closed", False)))
    step = size / (side - 1)
    distance = np.full((side, side), np.inf)
    height = np.zeros((side, side))
    box = None
    for a, b in zip(c[:-1], c[1:]):
        rows, cols = _window(a, b, reach, size, step, side)
        if rows is None:
            continue
        box = _joined(box, rows, cols)
        gx = -size / 2 + np.arange(cols.start, cols.stop) * step        # x — по столбцам
        gz = -size / 2 + np.arange(rows.start, rows.stop) * step        # z — по строкам
        qx = gx[None, :] - a[0]
        qz = gz[:, None] - a[2]
        ab = b[[0, 2]] - a[[0, 2]]
        length = ab @ ab
        t = np.clip((qx * ab[0] + qz * ab[1]) / length, 0, 1) if length > 0 else np.zeros((len(gz), len(gx)))
        d = np.hypot(qx - ab[0] * t, qz - ab[1] * t)
        closer = d < distance[rows, cols]
        distance[rows, cols] = np.where(closer, d, distance[rows, cols])
        height[rows, cols] = np.where(closer, a[1] + (b[1] - a[1]) * t, height[rows, cols])
    return distance, height, box


def _joined(box, rows, cols):
    """Общий прямоугольник прежнего box и окна (rows, cols)."""
    if box is None:
        return rows, cols
    old_rows, old_cols = box
    rows = slice(min(old_rows.start, rows.start), max(old_rows.stop, rows.stop))
    cols = slice(min(old_cols.start, cols.start), max(old_cols.stop, cols.stop))
    return rows, cols


def _window(a, b, reach, size, step, side):
    """Строки и столбцы сетки вокруг отрезка ab с запасом reach; (None, None) — отрезок целиком мимо земли."""
    low_x = min(a[0], b[0]) - reach
    high_x = max(a[0], b[0]) + reach
    low_z = min(a[2], b[2]) - reach
    high_z = max(a[2], b[2]) + reach
    first_col = max(0, int(np.floor((low_x + size / 2) / step)))
    last_col = min(side - 1, int(np.ceil((high_x + size / 2) / step)))
    first_row = max(0, int(np.floor((low_z + size / 2) / step)))
    last_row = min(side - 1, int(np.ceil((high_z + size / 2) / step)))
    if first_col > last_col or first_row > last_row:
        return None, None
    return slice(first_row, last_row + 1), slice(first_col, last_col + 1)
