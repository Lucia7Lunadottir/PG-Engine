"""Где земля: ландшафты сцены, а где их нет — плоскость y = 0."""
import numpy

from . import land_splines
from .. import transforms
from .terrain import Terrain

RAY_STEPS = 1500


def terrains(scene):
    found = land_splines.splines(scene)
    return {key: Terrain(value["components"]["Terrain"], transforms.origin(scene, key), land_splines.for_terrain(scene, key, found) if found else ())
            for key, value in scene.items() if "Terrain" in value["components"] and transforms.visible(scene, key)}


def heights(scene_terrains, x, z):
    """Высота земли в точках (массивы)."""
    x, z = numpy.asarray(x, float), numpy.asarray(z, float)
    result = numpy.full(x.shape, numpy.nan)
    for terrain in scene_terrains.values():
        result = numpy.fmax(result, terrain.sample(x, z))
    return numpy.nan_to_num(result, nan=0.0)


def height_at(scene, x, z):
    return float(heights(terrains(scene), numpy.array([x]), numpy.array([z]))[0])


def raycast(scene, start, direction, limit):
    """Точка земли на луче или None."""
    found = terrains(scene)
    vector = direction.normalized()
    if not found:
        distance = -start.y() / vector.y() if abs(vector.y()) > 1e-6 else -1.0
        return start + vector * distance if 0 < distance < limit else None
    distance = numpy.geomspace(.1, limit, RAY_STEPS)
    gap = start.y() + vector.y() * distance - heights(found, start.x() + vector.x() * distance, start.z() + vector.z() * distance)
    below = numpy.flatnonzero(gap <= 0)
    if not len(below):
        return None
    first_below = below[0]
    if first_below == 0:
        return start
    fraction_between = gap[first_below - 1] / (gap[first_below - 1] - gap[first_below])      # уточнить между двумя последними шагами
    hit = start + vector * float(distance[first_below - 1] + (distance[first_below] - distance[first_below - 1]) * fraction_between)
    hit.setY(float(heights(found, numpy.array([hit.x()]), numpy.array([hit.z()]))[0]))
    return hit


def on_plane(start, direction, normal, through=None):
    """Где луч пересекает плоскость (через through, по умолчанию через начало мира) с нормалью normal; None — не пересекает."""
    from PyQt6.QtGui import QVector3D
    through = through or QVector3D(0, 0, 0)
    across = QVector3D.dotProduct(direction, normal)
    if abs(across) < 1e-6:
        return None
    distance = QVector3D.dotProduct(through - start, normal) / across
    return start + direction * distance if distance > 0 else None
