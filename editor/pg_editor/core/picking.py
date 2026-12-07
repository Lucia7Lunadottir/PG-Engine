"""Во что попадает луч: нужно для щелчка по объекту и привязки к поверхности."""
from dataclasses import dataclass
import math

from PyQt6.QtGui import QVector3D

from . import schema, transforms as tf

NONE = (1.0, 1.0, 1.0)


@dataclass(frozen=True)
class Hit:
    item_id: str
    point: QVector3D
    normal: QVector3D
    distance: float             # доля луча, только для сравнения


def mesh_size(entity):
    """Размер формы объекта или None, если формы нет."""
    mesh = entity["components"].get("MeshRenderer")
    return None if mesh is None else schema.MESHES.get(mesh["Mesh"], NONE)


def corners(scene, item_id):
    """Углы коробки объекта в мире."""
    x, y, z = (n / 2 for n in mesh_size(scene[item_id]))
    matrix = tf.world_matrix(scene, item_id)
    return [matrix.map(QVector3D(a, b, c)) for a in (-x, x) for b in (-y, y) for c in (-z, z)]


def _box(start, direction, size):
    """(доля луча, нормаль) для коробки в её собственных координатах."""
    near, far, normal = -math.inf, math.inf, None
    for i in range(3):
        half, o, d = size[i] / 2, start[i], direction[i]
        if abs(d) < 1e-9:
            if abs(o) > half:
                return None
            continue
        a, b = sorted(((-half - o) / d, (half - o) / d))
        if a > near:
            near, normal = a, QVector3D(*(-math.copysign(1, d) if k == i else 0 for k in range(3)))
        far = min(far, b)
    return (near, normal) if normal is not None and 0 < near <= far else None


def _sphere(start, direction, size):
    radius = size[0] / 2
    a, b = QVector3D.dotProduct(direction, direction), QVector3D.dotProduct(start, direction)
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
        size = mesh_size(entity)
        if size is None or i in skip or not tf.visible(scene, i):
            continue
        matrix = tf.world_matrix(scene, i)
        inverse, ok = matrix.inverted()
        if not ok:
            continue
        shape = SHAPES.get(entity["components"]["MeshRenderer"]["Mesh"], _box)
        found = shape(inverse.map(start), inverse.mapVector(direction), size)
        if found and (best is None or found[0] < best.distance):
            normal = inverse.transposed().mapVector(found[1]).normalized()
            best = Hit(i, start + direction * found[0], normal, found[0])
    return best
