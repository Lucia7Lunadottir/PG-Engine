"""Соседние ландшафты: поставить рядом и держать края вместе."""
import numpy as np

from . import terrain
from .. import transforms as tf

CLOSE = .01                 # какую часть размера соседи могут не совпадать
BLEND = .3                  # на какой части нового ландшафта края переходят в ровное поле
EDGES = {(1, 0): (np.s_[:, -1], np.s_[:, 0]), (-1, 0): (np.s_[:, 0], np.s_[:, -1]), (0, 1): (np.s_[-1, :], np.s_[0, :]), (0, -1): (np.s_[0, :], np.s_[-1, :])}


def _lands(scene):
    return {i: terrain.Terrain(e["components"]["Terrain"], tf.origin(scene, i)) for i, e in scene.items() if "Terrain" in e["components"] and tf.visible(scene, i)}


def side_of(a, b):
    """С какой стороны от a стоит b; None — не соседи."""
    if abs(a.size - b.size) > CLOSE * a.size or a.cells != b.cells or abs(a.center.y() - b.center.y()) > 1e-3:
        return None
    x = (b.center.x() - a.center.x()) / a.size
    z = (b.center.z() - a.center.z()) / a.size
    side = round(x), round(z)
    return side if side in EDGES and abs(x - side[0]) < CLOSE and abs(z - side[1]) < CLOSE else None


def free_place(scene, point):
    """(образец, середина нового ландшафта) в этой точке; None — занято или рядом нет ни одного."""
    lands = _lands(scene)
    if any(abs(point.x() - t.center.x()) < t.size / 2 and abs(point.z() - t.center.z()) < t.size / 2 for t in lands.values()):
        return None
    for i, t in lands.items():
        side = round((point.x() - t.center.x()) / t.size), round((point.z() - t.center.z()) / t.size)
        if side in EDGES:
            return i, (t.center.x() + side[0] * t.size, t.center.y(), t.center.z() + side[1] * t.size)
    return None


def made(scene, sample, place):
    """Новый объект: те же слои, края — от соседей."""
    old = scene[sample]
    values = {**old["components"]["Terrain"], "Heights": "", "Paint": "", "Paint2": ""}
    side = terrain.side_of(values)
    center = type(tf.origin(scene, sample))(*place)
    new = terrain.Terrain(values, center)
    heights = np.zeros((side, side))
    ramp = np.clip(1 - np.linspace(0, 1, side) / BLEND, 0, 1) ** 2
    weight = np.zeros((side, side))
    for t in _lands(scene).values():
        where = side_of(new, t)
        if where is None:
            continue
        edge = np.array(t.heights[EDGES[where][1]], float)
        fade = ramp if where in ((-1, 0), (0, -1)) else ramp[::-1]
        part = np.broadcast_to(fade if where[0] else fade[:, None], (side, side))
        heights += part * (edge[:, None] if where[0] else edge[None, :])
        weight += part
    heights = heights / np.maximum(weight, 1)
    values["Heights"] = terrain.encoded(heights.astype("<f4"))
    transform = {**old["components"]["Transform"], "Position": list(place)}
    return {**old, "components": {**old["components"], "Transform": transform, "Terrain": values}}


def welded(scene, changed):
    """Изменённые ландшафты {id: значения} — с краями, общими с соседями. Соседи могут добавиться в ответ."""
    lands = {i: terrain.Terrain(changed.get(i, e["components"]["Terrain"]), tf.origin(scene, i)) for i, e in scene.items() if "Terrain" in e["components"] and tf.visible(scene, i)}
    heights = {i: t.heights for i, t in lands.items()}
    touched = set()
    for i in changed:
        for other, t in lands.items():
            where = side_of(lands[i], t) if other != i else None
            if where is None:
                continue
            mine, yours = EDGES[where]
            mean = (heights[i][mine] + heights[other][yours]) / 2
            for key, edge in ((i, mine), (other, yours)):
                if not np.array_equal(heights[key][edge], mean):
                    heights[key] = heights[key].copy()
                    heights[key][edge] = mean
                    touched.add(key)
    return {i: {**changed.get(i, scene[i]["components"]["Terrain"]), **({"Heights": terrain.encoded(heights[i])} if i in touched else {})} for i in {*changed, *touched}}
