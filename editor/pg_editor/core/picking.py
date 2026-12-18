"""Во что попадает луч: нужно для щелчка по объекту и привязки к поверхности."""
from dataclasses import dataclass
import math

import numpy
from PyQt6.QtGui import QVector3D

from . import shapes, transforms
from .land import ground

LAND_STEPS = 1500           # сколько точек луча проверяем по земле
LAND_LIMIT = 5000.0         # дальше этого землю не ищем, м



@dataclass(frozen=True)
class Hit:
    item_id: str
    point: QVector3D
    normal: QVector3D
    distance: float             # доля луча, только для сравнения


def corners(scene, item_id):
    """Углы коробки объекта в мире."""
    middle, size = shapes.of(scene[item_id])
    x, y, z = (length / 2 for length in size)
    matrix = transforms.world_matrix(scene, item_id)
    return [matrix.map(middle + QVector3D(offset_x, offset_y, offset_z)) for offset_x in (-x, x) for offset_y in (-y, y) for offset_z in (-z, z)]


def _box(start, direction, size):
    """(доля луча, нормаль) для коробки в её собственных координатах."""
    near = -math.inf
    far = math.inf
    normal = None
    for other_index in range(3):
        half = size[other_index] / 2
        origin = start[other_index]
        step = direction[other_index]
        if abs(step) < 1e-9:
            if abs(origin) > half:
                return None
            continue
        enter, leave = sorted(((-half - origin) / step, (half - origin) / step))
        if enter > near:
            near = enter
            normal = QVector3D(*(-math.copysign(1, step) if index == other_index else 0 for index in range(3)))
        far = min(far, leave)
    return (near, normal) if normal is not None and 0 < near <= far else None


def _sphere(start, direction, size):
    radius = size[0] / 2
    square_length = QVector3D.dotProduct(direction, direction)
    along = QVector3D.dotProduct(start, direction)
    inside = along * along - square_length * (QVector3D.dotProduct(start, start) - radius * radius)
    if square_length < 1e-12 or inside < 0:
        return None
    hit_distance = (-along - math.sqrt(inside)) / square_length
    return (hit_distance, start + direction * hit_distance) if hit_distance > 0 else None


SHAPES = {"Sphere": _sphere}        # остальные формы приближаем коробкой


def cast(scene, start, direction, skip=()):
    """Ближайший объект на луче или None."""
    best = None
    for key, entity in scene.items():
        body = shapes.of(entity)
        if body is None or key in skip or not transforms.visible(scene, key):
            continue
        matrix = transforms.world_matrix(scene, key)
        inverse, ok = matrix.inverted()
        if not ok:
            continue
        middle, size = body
        mesh = entity["components"]["MeshRenderer"]
        shape = _box if mesh.get("Model") else SHAPES.get(mesh["Mesh"], _box)
        found = shape(inverse.map(start) - middle, inverse.mapVector(direction), size)
        if found and (best is None or found[0] < best.distance):
            normal = inverse.transposed().mapVector(found[1]).normalized()
            best = Hit(key, start + direction * found[0], normal, found[0])
    return best


def land(scene, start, direction):
    """Ближайший Terrain на луче или None: у земли нет коробки, луч идёт по её высотам (её 14.12: щелчок по земле не выделял)."""
    length = direction.length()
    if length < 1e-9:
        return None
    unit_direction = direction / length
    distances = numpy.geomspace(.1, LAND_LIMIT, LAND_STEPS)
    x, y, z = (start[index] + unit_direction[index] * distances for index in range(3))
    best = None
    for item_id, terrain in ground.terrains(scene).items():
        gap = y - terrain.sample(x, z)                             # за краем земли высота NaN: сравнение ложно
        below = numpy.flatnonzero(gap <= 0)
        if not len(below):
            continue
        first_below = below[0]
        metres = float(distances[first_below])
        if first_below > 0 and gap[first_below - 1] > 0:                               # уточнить между двумя шагами: иначе ошибка в сантиметры
            metres = float(distances[first_below - 1] + (distances[first_below] - distances[first_below - 1]) * gap[first_below - 1] / (gap[first_below - 1] - gap[first_below]))
        distance = metres / length                                 # доля луча, как у cast: их можно сравнивать
        if best is None or distance < best.distance:
            best = Hit(item_id, start + unit_direction * metres, QVector3D(0, 1, 0), distance)
    return best


def nearest(scene, start, direction, skip=()):
    """Что под лучом ближе: тело объекта или земля."""
    hits = [hit for hit in (cast(scene, start, direction, skip), land(scene, start, direction)) if hit]
    return min(hits, key=lambda hit: hit.distance, default=None)
