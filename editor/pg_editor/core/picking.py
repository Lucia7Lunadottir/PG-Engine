"""Во что попадает луч: нужно для щелчка по объекту и привязки к поверхности."""
from dataclasses import dataclass
import math

import numpy as np
from PyQt6.QtGui import QVector3D

from . import shapes, transforms as tf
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
    x, y, z = (n / 2 for n in size)
    matrix = tf.world_matrix(scene, item_id)
    return [matrix.map(middle + QVector3D(a, b, c)) for a in (-x, x) for b in (-y, y) for c in (-z, z)]


def _box(start, direction, size):
    """(доля луча, нормаль) для коробки в её собственных координатах."""
    near = -math.inf
    far = math.inf
    normal = None
    for i in range(3):
        half = size[i] / 2
        o = start[i]
        d = direction[i]
        if abs(d) < 1e-9:
            if abs(o) > half:
                return None
            continue
        a, b = sorted(((-half - o) / d, (half - o) / d))
        if a > near:
            near = a
            normal = QVector3D(*(-math.copysign(1, d) if k == i else 0 for k in range(3)))
        far = min(far, b)
    return (near, normal) if normal is not None and 0 < near <= far else None


def _sphere(start, direction, size):
    radius = size[0] / 2
    a = QVector3D.dotProduct(direction, direction)
    b = QVector3D.dotProduct(start, direction)
    inside = b * b - a * (QVector3D.dotProduct(start, start) - radius * radius)
    if a < 1e-12 or inside < 0:
        return None
    t = (-b - math.sqrt(inside)) / a
    return (t, start + direction * t) if t > 0 else None


SHAPES = {"Sphere": _sphere}        # остальные формы приближаем коробкой


def cast(scene, start, direction, skip=()):
    """Ближайший объект на луче или None."""
    best = None
    for i, entity in scene.items():
        body = shapes.of(entity)
        if body is None or i in skip or not tf.visible(scene, i):
            continue
        matrix = tf.world_matrix(scene, i)
        inverse, ok = matrix.inverted()
        if not ok:
            continue
        middle, size = body
        mesh = entity["components"]["MeshRenderer"]
        shape = _box if mesh.get("Model") else SHAPES.get(mesh["Mesh"], _box)
        found = shape(inverse.map(start) - middle, inverse.mapVector(direction), size)
        if found and (best is None or found[0] < best.distance):
            normal = inverse.transposed().mapVector(found[1]).normalized()
            best = Hit(i, start + direction * found[0], normal, found[0])
    return best


def land(scene, start, direction):
    """Ближайший Terrain на луче или None: у земли нет коробки, луч идёт по её высотам (её 14.12: щелчок по земле не выделял)."""
    length = direction.length()
    if length < 1e-9:
        return None
    d = direction / length
    t = np.geomspace(.1, LAND_LIMIT, LAND_STEPS)
    x, y, z = (start[i] + d[i] * t for i in range(3))
    best = None
    for item_id, terrain in ground.terrains(scene).items():
        gap = y - terrain.sample(x, z)                             # за краем земли высота NaN: сравнение ложно
        below = np.flatnonzero(gap <= 0)
        if not len(below):
            continue
        n = below[0]
        metres = float(t[n])
        if n > 0 and gap[n - 1] > 0:                               # уточнить между двумя шагами: иначе ошибка в сантиметры
            metres = float(t[n - 1] + (t[n] - t[n - 1]) * gap[n - 1] / (gap[n - 1] - gap[n]))
        distance = metres / length                                 # доля луча, как у cast: их можно сравнивать
        if best is None or distance < best.distance:
            best = Hit(item_id, start + d * metres, QVector3D(0, 1, 0), distance)
    return best


def nearest(scene, start, direction, skip=()):
    """Что под лучом ближе: тело объекта или земля."""
    hits = [h for h in (cast(scene, start, direction, skip), land(scene, start, direction)) if h]
    return min(hits, key=lambda h: h.distance, default=None)
