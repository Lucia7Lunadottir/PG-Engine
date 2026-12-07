"""Ландшафт: сетка высот и четыре слоя краски.

Сетки хранятся в сцене одной сжатой строкой, поэтому отмена и сохранение работают как обычно.
"""
from abc import ABC, abstractmethod
import base64
from functools import lru_cache
import zlib

import numpy as np

RES = 129                   # точек по стороне
LAYERS = 4


def _encode(array):
    return base64.b64encode(zlib.compress(array.tobytes(), 1)).decode()


def _decode(text, dtype, shape):
    """None, если строка пустая или испорчена."""
    size = int(np.prod(shape)) * np.dtype(dtype).itemsize
    try:
        raw = zlib.decompressobj().decompress(base64.b64decode(text, validate=True), size + 1)
    except (ValueError, zlib.error):
        return None
    return np.frombuffer(raw, dtype).reshape(shape) if len(raw) == size else None


@lru_cache(maxsize=32)
def heights_of(text):
    array = _decode(text, "<f4", (RES, RES))
    if array is None or not np.isfinite(array).all():
        array = np.zeros((RES, RES), "<f4")
    array.setflags(write=False)
    return array


@lru_cache(maxsize=32)
def paint_of(text):
    array = _decode(text, "u1", (RES, RES, LAYERS))
    if array is None:
        array = np.zeros((RES, RES, LAYERS), "u1")
        array[..., 0] = 255
    array.setflags(write=False)
    return array


class Terrain:
    """Ландшафт в мире. Стоит ровно: учитывается только положение, как в Unity."""

    def __init__(self, values, center):
        self.size, self.center = values["Size"], center
        self.heights, self.paint = heights_of(values["Heights"]), paint_of(values["Paint"])

    @property
    def step(self):
        return self.size / (RES - 1)

    def axes(self):
        """Координаты столбцов (x) и рядов (z) сетки."""
        line = np.linspace(-self.size / 2, self.size / 2, RES)
        return line + self.center.x(), line + self.center.z()

    def sample(self, x, z):
        """Высоты в точках мира; NaN за краем. x, z — массивы."""
        u = (np.asarray(x, float) - self.center.x()) / self.size + .5
        v = (np.asarray(z, float) - self.center.z()) / self.size + .5
        inside = (u >= 0) & (u <= 1) & (v >= 0) & (v <= 1)
        gx, gz = (np.where(inside, t, 0) * (RES - 1) for t in (u, v))
        ix, iz = (np.minimum(g.astype(int), RES - 2) for g in (gx, gz))
        fx, fz, h = gx - ix, gz - iz, self.heights
        top = h[iz, ix] * (1 - fx) + h[iz, ix + 1] * fx
        low = h[iz + 1, ix] * (1 - fx) + h[iz + 1, ix + 1] * fx
        return np.where(inside, top * (1 - fz) + low * fz + self.center.y(), np.nan)

    def falloff(self, x, z, radius):
        """Сила кисти в каждой точке сетки: 1 в центре, 0 за радиусом."""
        xs, zs = self.axes()
        d2 = ((xs[None, :] - x) ** 2 + (zs[:, None] - z) ** 2) / radius ** 2
        return np.clip(1 - d2, 0, 1) ** 2


# --- кисти ------------------------------------------------------------------------
class TerrainBrush(ABC):
    """Меняет сетки; force — falloff, умноженный на силу. Ничего не знает о мыши."""

    @abstractmethod
    def stroke(self, heights, paint, force, target, layer):
        """Возвращает (высоты, краску)."""


class Raise(TerrainBrush):
    sign = 1

    def stroke(self, heights, paint, force, target, layer):
        return heights + force * self.sign, paint


class Lower(Raise):
    sign = -1


class Smooth(TerrainBrush):
    def stroke(self, heights, paint, force, target, layer):
        p = np.pad(heights, 1, mode="edge")
        mean = sum(p[1 + dz:RES + 1 + dz, 1 + dx:RES + 1 + dx] for dz in (-1, 0, 1) for dx in (-1, 0, 1)) / 9
        return heights + (mean - heights) * np.clip(force, 0, 1), paint


class Flatten(TerrainBrush):
    """Выровнять по высоте, с которой начали мазок."""
    def stroke(self, heights, paint, force, target, layer):
        return heights + (target - heights) * np.clip(force, 0, 1), paint


class Paint(TerrainBrush):
    def stroke(self, heights, paint, force, target, layer):
        goal = np.zeros(LAYERS)
        goal[layer] = 255
        k = np.clip(force, 0, 1)[..., None]
        return heights, paint + np.where(k > 0, np.copysign(np.ceil(np.abs((goal - paint) * k)), goal - paint), 0)


BRUSHES = {"Raise": Raise(), "Lower": Lower(), "Smooth": Smooth(), "Flatten": Flatten(), "Paint": Paint()}


def brushed(values, terrain, brush, point, radius, strength, target, layer):
    """Значения компонента Terrain после одного касания кисти."""
    force = terrain.falloff(point.x(), point.z(), radius) * strength
    heights, paint = BRUSHES[brush].stroke(terrain.heights.astype("f8"), terrain.paint.astype("f8"),
                                           force, target - terrain.center.y(), layer)
    return {**values, "Heights": _encode(heights.astype("<f4")),
            "Paint": _encode(np.clip(np.rint(paint), 0, 255).astype("u1"))}
