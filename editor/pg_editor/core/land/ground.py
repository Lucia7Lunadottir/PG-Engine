"""Где земля: ландшафты сцены, а где их нет — плоскость y = 0."""
import numpy as np

from . import land_splines
from .. import transforms as tf
from .terrain import Terrain

RAY_STEPS = 1500


def terrains(scene):
    found = land_splines.splines(scene)
    return {i: Terrain(e["components"]["Terrain"], tf.origin(scene, i), land_splines.for_terrain(scene, i, found) if found else ())
            for i, e in scene.items() if "Terrain" in e["components"] and tf.visible(scene, i)}


def heights(scene_terrains, x, z):
    """Высота земли в точках (массивы)."""
    x, z = np.asarray(x, float), np.asarray(z, float)
    result = np.full(x.shape, np.nan)
    for terrain in scene_terrains.values():
        result = np.fmax(result, terrain.sample(x, z))
    return np.nan_to_num(result, nan=0.0)


def height_at(scene, x, z):
    return float(heights(terrains(scene), np.array([x]), np.array([z]))[0])


def raycast(scene, start, direction, limit):
    """Точка земли на луче или None."""
    found = terrains(scene)
    d = direction.normalized()
    if not found:
        t = -start.y() / d.y() if abs(d.y()) > 1e-6 else -1.0
        return start + d * t if 0 < t < limit else None
    t = np.geomspace(.1, limit, RAY_STEPS)
    gap = start.y() + d.y() * t - heights(found, start.x() + d.x() * t, start.z() + d.z() * t)
    below = np.flatnonzero(gap <= 0)
    if not len(below):
        return None
    n = below[0]
    if n == 0:
        return start
    k = gap[n - 1] / (gap[n - 1] - gap[n])      # уточнить между двумя последними шагами
    hit = start + d * float(t[n - 1] + (t[n] - t[n - 1]) * k)
    hit.setY(float(heights(found, np.array([hit.x()]), np.array([hit.z()]))[0]))
    return hit
