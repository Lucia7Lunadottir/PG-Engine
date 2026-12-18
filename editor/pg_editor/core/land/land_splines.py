"""Сплайны земли (дороги, реки, маски): объект с TerrainSpline, точки — его дети, как у рельсов камеры.

В сцене земля хранит только лепку и краску. Сплайны подмешиваются к ней в поле Splines, когда сцена уходит в движок
(engine/scene_sync.py) и в собранную игру. Форму считает движок: engine/src/PG.Core/Terrains/LandSplines.cs.
Здесь — та же форма на numpy, чтобы объекты в редакторе вставали на дорогу и в русло, а не на старую землю.
"""
import json
from functools import lru_cache

import numpy

from .. import transforms

COMPONENT = "TerrainSpline"
STEPS = 16                  # как в движке и у рельсов камеры


def points_of(scene, spline_id):
    return [transforms.origin(scene, entity_id) for entity_id, entity in sorted(scene.items(), key=lambda kv: kv[1].get("order", 0))
            if entity["parent"] == spline_id and not entity.get("folder")]


def splines(scene):
    """Все включённые сплайны сцены: (значения компонента, точки в мире)."""
    found = []
    for item_id, entity in sorted(scene.items(), key=lambda kv: kv[1].get("order", 0)):
        values = entity["components"].get(COMPONENT)
        if values is None or not transforms.visible(scene, item_id) or COMPONENT in entity.get("off", ()):
            continue
        points = points_of(scene, item_id)
        if len(points) >= 2:
            found.append((values, points))
    return found


def for_terrain(scene, terrain_id, found=None):
    """Поле Splines для этой земли: точки — в метрах от её середины."""
    center = transforms.origin(scene, terrain_id)
    result = []
    for values, points in splines(scene) if found is None else found:
        result.append({**{key: value for key, value in values.items()},
                       "Points": [[round(point.x() - center.x(), 4), round(point.y() - center.y(), 4), round(point.z() - center.z(), 4)] for point in points]})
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
    for item_id in ids:
        entity = scene.get(item_id)
        if entity is None or COMPONENT in entity["components"]:
            return True
        parent = scene.get(entity["parent"]) if entity.get("parent") else None
        if parent is not None and COMPONENT in parent["components"]:
            return True
    return False


# --- форма на numpy -------------------------------------------------------------------------------------
def curve(points, closed):
    """Катмулл — Ром, как LandSpline.Curve."""
    point_list = [*points, points[0]] if closed and len(points) > 2 else list(points)
    count = len(point_list) - 1

    def at(position):
        return point_list[position % count] if closed and len(points) > 2 else point_list[min(max(position, 0), len(point_list) - 1)]
    result = []
    for index in range(count):
        before = at(index - 1)
        start = point_list[index]
        end = point_list[index + 1]
        after = at(index + 2)
        for step in range(STEPS):
            fraction = step / STEPS
            result.append((start * 2 + (end - before) * fraction + (before * 2 - start * 5 + end * 4 - after) * (fraction * fraction) + (start * 3 - before - end * 3 + after) * (fraction * fraction * fraction)) * .5)
    result.append(point_list[-1])
    return numpy.array(result, float)


def _smooth(fraction):
    fraction = numpy.clip(fraction, 0, 1)
    return fraction * fraction * (3 - 2 * fraction)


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
    heights = numpy.frombuffer(raw, "<f4").reshape(side, side).astype(float)
    for spline in json.loads(lines_json):
        if spline.get("Mode", "Road") == "Mask" or len(spline.get("Points", ())) < 2:
            continue
        heights = _carve(heights, spline, size)
    result = heights.astype("<f4")
    result.setflags(write=False)
    return result


def _carve(heights, spline, size):
    """Одна дорога или река: по каждой точке сетки — расстояние до кривой и высота кривой там, потом край и смешивание."""
    half = max(.1, float(spline.get("Width", 6))) / 2
    falloff = max(0.0, float(spline.get("Falloff", 4)))
    distance, height, box = _nearest(spline, heights.shape[0], size, half + falloff)
    if box is None:
        return heights                                # кривая целиком мимо земли
    distance = distance[box]
    height = height[box]
    near = heights[box]
    edge = numpy.where(distance <= half, 1.0, _smooth(1 - (distance - half) / max(falloff, 1e-3)))
    edge = numpy.where(distance > half + falloff, 0.0, edge)
    if spline.get("Mode", "Road") == "River":
        depth = float(spline.get("Depth", 2))
        across = numpy.minimum(distance / half, 1)
        bed = height - depth * (1 - across * across)
        heights[box] = numpy.where(bed < near, near + (bed - near) * edge, near)
    else:
        heights[box] = near + (height - near) * edge
    return heights


def _nearest(spline, side, size, reach):
    """Для каждой точки сетки: расстояние до ближайшего отрезка кривой (inf — дальше reach), высота кривой в нём
    и прямоугольник, где кривая хоть что-то задевает (None — нигде)."""
    points = numpy.array(spline["Points"], float)
    curve_points = curve(list(points), bool(spline.get("Closed", False)))
    step = size / (side - 1)
    distance = numpy.full((side, side), numpy.inf)
    height = numpy.zeros((side, side))
    box = None
    for start, end in zip(curve_points[:-1], curve_points[1:]):
        rows, cols = _window(start, end, reach, size, step, side)
        if rows is None:
            continue
        box = _joined(box, rows, cols)
        gx = -size / 2 + numpy.arange(cols.start, cols.stop) * step        # x — по столбцам
        gz = -size / 2 + numpy.arange(rows.start, rows.stop) * step        # z — по строкам
        qx = gx[None, :] - start[0]
        qz = gz[:, None] - start[2]
        ab = end[[0, 2]] - start[[0, 2]]
        length = ab @ ab
        fraction = numpy.clip((qx * ab[0] + qz * ab[1]) / length, 0, 1) if length > 0 else numpy.zeros((len(gz), len(gx)))
        distance_to_line = numpy.hypot(qx - ab[0] * fraction, qz - ab[1] * fraction)
        closer = distance_to_line < distance[rows, cols]
        distance[rows, cols] = numpy.where(closer, distance_to_line, distance[rows, cols])
        height[rows, cols] = numpy.where(closer, start[1] + (end[1] - start[1]) * fraction, height[rows, cols])
    return distance, height, box


def _joined(box, rows, cols):
    """Общий прямоугольник прежнего box и окна (rows, cols)."""
    if box is None:
        return rows, cols
    old_rows, old_cols = box
    rows = slice(min(old_rows.start, rows.start), max(old_rows.stop, rows.stop))
    cols = slice(min(old_cols.start, cols.start), max(old_cols.stop, cols.stop))
    return rows, cols


def _window(start, end, reach, size, step, side):
    """Строки и столбцы сетки вокруг отрезка ab с запасом reach; (None, None) — отрезок целиком мимо земли."""
    low_x = min(start[0], end[0]) - reach
    high_x = max(start[0], end[0]) + reach
    low_z = min(start[2], end[2]) - reach
    high_z = max(start[2], end[2]) + reach
    first_col = max(0, int(numpy.floor((low_x + size / 2) / step)))
    last_col = min(side - 1, int(numpy.ceil((high_x + size / 2) / step)))
    first_row = max(0, int(numpy.floor((low_z + size / 2) / step)))
    last_row = min(side - 1, int(numpy.ceil((high_z + size / 2) / step)))
    if first_col > last_col or first_row > last_row:
        return None, None
    return slice(first_row, last_row + 1), slice(first_col, last_col + 1)
