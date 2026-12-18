"""Соседние ландшафты: поставить рядом новый. Края после мазка сшивает движок: engine/src/PG.Core/Terrains/LandWeld.cs."""
import numpy

from . import terrain
from .. import transforms

CLOSE = .01                 # какую часть размера соседи могут не совпадать
BLEND = .3                  # на какой части нового ландшафта края переходят в ровное поле
EDGES = {(1, 0): (numpy.s_[:, -1], numpy.s_[:, 0]), (-1, 0): (numpy.s_[:, 0], numpy.s_[:, -1]), (0, 1): (numpy.s_[-1, :], numpy.s_[0, :]), (0, -1): (numpy.s_[0, :], numpy.s_[-1, :])}


def _lands(scene):
    return {key: terrain.Terrain(value["components"]["Terrain"], transforms.origin(scene, key)) for key, value in scene.items() if "Terrain" in value["components"] and transforms.visible(scene, key)}


def side_of(first, second):
    """С какой стороны от a стоит b; None — не соседи."""
    if abs(first.size - second.size) > CLOSE * first.size or first.cells != second.cells or abs(first.center.y() - second.center.y()) > 1e-3:
        return None
    x = (second.center.x() - first.center.x()) / first.size
    z = (second.center.z() - first.center.z()) / first.size
    side = round(x), round(z)
    return side if side in EDGES and abs(x - side[0]) < CLOSE and abs(z - side[1]) < CLOSE else None


def free_place(scene, point):
    """(образец, середина нового ландшафта) в этой точке; None — занято или рядом нет ни одного."""
    lands = _lands(scene)
    if any(abs(point.x() - land.center.x()) < land.size / 2 and abs(point.z() - land.center.z()) < land.size / 2 for land in lands.values()):
        return None
    for land_key, land in lands.items():
        side = round((point.x() - land.center.x()) / land.size), round((point.z() - land.center.z()) / land.size)
        if side in EDGES:
            return land_key, (land.center.x() + side[0] * land.size, land.center.y(), land.center.z() + side[1] * land.size)
    return None


def made(scene, sample, place):
    """Новый объект: те же слои, края — от соседей."""
    old = scene[sample]
    values = {**old["components"]["Terrain"], "Heights": "", "Paint": "", "Paint2": ""}
    side = terrain.side_of(values)
    center = type(transforms.origin(scene, sample))(*place)
    new = terrain.Terrain(values, center)
    heights = numpy.zeros((side, side))
    ramp = numpy.clip(1 - numpy.linspace(0, 1, side) / BLEND, 0, 1) ** 2
    weight = numpy.zeros((side, side))
    for land in _lands(scene).values():
        where = side_of(new, land)
        if where is None:
            continue
        edge = numpy.array(land.heights[EDGES[where][1]], float)
        fade = ramp if where in ((-1, 0), (0, -1)) else ramp[::-1]
        part = numpy.broadcast_to(fade if where[0] else fade[:, None], (side, side))
        heights += part * (edge[:, None] if where[0] else edge[None, :])
        weight += part
    heights = heights / numpy.maximum(weight, 1)
    values["Heights"] = terrain.encoded(heights.astype("<f4"))
    transform = {**old["components"]["Transform"], "Position": list(place)}
    return {**old, "components": {**old["components"], "Transform": transform, "Terrain": values}}
