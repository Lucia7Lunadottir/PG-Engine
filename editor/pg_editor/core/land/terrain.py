"""Ландшафт: сетка высот и четыре слоя краски.

Сетки хранятся в сцене одной сжатой строкой, поэтому отмена и сохранение работают как обычно.
"""
from abc import ABC, abstractmethod
import base64
from functools import cached_property, lru_cache
import json
import zlib

import numpy as np

from . import land_splines

RES = 129                   # точек по стороне, если не выбрано иное
SIDES = (129, 257, 513, 1025)
LAYERS = 8                  # слоёв краски; в сцене это два поля: Paint — слои 1–4, Paint2 — 5–8
PER_FIELD = 4


BAND = 64                   # сетка хранится полосами по столько рядов: кисть перепаковывает только задетые
MARK = "2:"                 # строка с полосами; без пометки — старая, одним куском


def _pack(rows):
    return base64.b64encode(zlib.compress(rows.tobytes(), 1)).decode()


def _encode(array, old="", rows=None):
    """old и rows — прежняя строка и какие ряды изменились: остальные полосы берутся готовыми."""
    side = len(array)
    count = (side + BAND - 1) // BAND
    ready = old[len(MARK):].split(",") if old.startswith(MARK) and rows else []
    if len(ready) != count:
        ready = [None] * count
        rows = slice(0, side)
    for n in range(rows.start // BAND, (rows.stop + BAND - 1) // BAND):
        ready[n] = _pack(array[n * BAND:(n + 1) * BAND])
    return MARK + ",".join(ready)


def encoded(heights):
    """Строка для поля Heights."""
    return _encode(np.ascontiguousarray(heights, "<f4"))


@lru_cache(maxsize=256)
def _unpack(text, limit):
    try:
        return zlib.decompressobj().decompress(base64.b64decode(text, validate=True), limit)
    except (ValueError, zlib.error):
        return None


def _decode(text, dtype, depth):
    """Сетка (side, side, depth) или None, если строка пустая или испорчена."""
    point = np.dtype(dtype).itemsize * depth
    parts = text[len(MARK):].split(",") if text.startswith(MARK) else [text]
    bands = [_unpack(p, SIDES[-1] ** 2 * point + 1) for p in parts[:SIDES[-1]]]
    if None in bands:
        return None
    raw = b"".join(bands)
    side = next((s for s in SIDES if s * s * point == len(raw)), None)
    return np.frombuffer(raw, dtype).reshape(side, side, depth) if side else None


def _fit(array, side):
    """Точность поменяли, а форма земли остаётся."""
    old = len(array)
    if old == side:
        return array
    at = np.linspace(0, old - 1, side)
    low = np.minimum(at.astype(int), old - 2)
    part = (at - low)[:, None, None]
    rows = array[low] * (1 - part) + array[low + 1] * part
    part = part.transpose(1, 0, 2)
    result = rows[:, low] * (1 - part) + rows[:, low + 1] * part
    return (np.rint(result) if array.dtype.kind == "u" else result).astype(array.dtype)


_fresh = {}                 # строка высот → сетка, которую только что сделала кисть: не распаковывать её обратно


def heights_of(text, side=RES):
    """Сетка высот (side × side) из строки поля Heights. Только что нарисованная кистью — готовая, без распаковки."""
    made = _fresh.get(text)
    if made is not None and len(made) == side:
        return made
    return _heights_decoded(text, side)


def _remember(text, heights):
    """Запомнить сетку для строки, которую сделали из неё сами (держим только последние 4)."""
    heights = np.ascontiguousarray(heights, "<f4")
    heights.setflags(write=False)
    _fresh[text] = heights
    while len(_fresh) > 4:
        _fresh.pop(next(iter(_fresh)))


@lru_cache(maxsize=32)
def _heights_decoded(text, side):
    array = _decode(text, "<f4", 1)
    if array is None or not np.isfinite(array).all():
        array = np.zeros((side, side, 1), "<f4")
    array = _fit(array, side)[..., 0]
    array.setflags(write=False)
    return array


@lru_cache(maxsize=32)
def paint_of(text, side=RES, first=True):
    """Одно поле краски, по четыре доли на точку. Пустое Paint — всё первым слоем, пустое Paint2 — нули."""
    array = _decode(text, "u1", PER_FIELD)
    if array is None:
        array = np.zeros((side, side, PER_FIELD), "u1")
        array[..., 0] = 255 if first else 0
    array = _fit(array, side)
    array.setflags(write=False)
    return array


def side_of(values):
    side = values.get("Resolution", "")
    return int(side) if side in map(str, SIDES) else RES


class Terrain:
    """Ландшафт в мире. Стоит ровно: учитывается только положение."""

    def __init__(self, values, center, lines=()):
        """lines — поле Splines (land_splines.for_terrain): дороги и реки меняют только то, на что встают объекты, не саму лепку."""
        self.size = values["Size"]
        self.center = center
        self.cells = side_of(values) - 1
        self.heights = heights_of(values["Heights"], self.cells + 1)
        self._paint = (values["Paint"], values.get("Paint2", ""))
        self.ground = land_splines.shaped(self.heights, self.size, json.dumps(lines)) if lines else self.heights

    @cached_property
    def paint(self):
        """Доли всех восьми слоёв, (side, side, 8). Собирается только кистью краски."""
        low, high = self._paint
        return np.concatenate([paint_of(low, self.cells + 1), paint_of(high, self.cells + 1, False)], -1)

    def paint_window(self, window):
        """Доли восьми слоёв только под кистью. Склеивать всю краску (1025 × 1025 × 8 байт) на каждый шаг кисти
        стоило 8 мс — на урезанной частоте процессора это и были лаги кисти (её 14.12)."""
        low, high = self._paint
        side = self.cells + 1
        return np.concatenate([paint_of(low, side)[window], paint_of(high, side, False)[window]], -1)

    @property
    def step(self):
        return self.size / self.cells

    def axes(self):
        """Координаты столбцов (x) и рядов (z) сетки."""
        line = np.linspace(-self.size / 2, self.size / 2, self.cells + 1)
        return line + self.center.x(), line + self.center.z()

    def sample(self, x, z):
        """Высоты в точках мира; NaN за краем. x, z — массивы."""
        u = (np.asarray(x, float) - self.center.x()) / self.size + .5
        v = (np.asarray(z, float) - self.center.z()) / self.size + .5
        inside = (u >= 0) & (u <= 1) & (v >= 0) & (v <= 1)
        gx, gz = (np.where(inside, t, 0) * self.cells for t in (u, v))
        ix, iz = (np.minimum(g.astype(int), self.cells - 1) for g in (gx, gz))
        fx = gx - ix
        fz = gz - iz
        h = self.ground
        top = h[iz, ix] * (1 - fx) + h[iz, ix + 1] * fx
        low = h[iz + 1, ix] * (1 - fx) + h[iz + 1, ix + 1] * fx
        return np.where(inside, top * (1 - fz) + low * fz + self.center.y(), np.nan)

    def window(self, x, z, radius):
        """Часть сетки, которую задевает кисть, с запасом в две точки."""
        def part(at, center):
            low, high = ((at - center + sign * radius) / self.step + self.cells / 2 for sign in (-1, 1))
            return slice(max(0, int(low) - 2), max(0, min(self.cells + 1, int(high) + 4)))
        return part(z, self.center.z()), part(x, self.center.x())

    def falloff(self, x, z, radius, window, shape="Soft"):
        """Сила кисти в точках окна: 1 в центре, 0 за радиусом. shape — форма кисти (SHAPES)."""
        xs, zs = self.axes()
        gx = xs[window[1]][None, :]
        gz = zs[window[0]][:, None]
        d2 = ((gx - x) ** 2 + (gz - z) ** 2) / radius ** 2
        return SHAPES.get(shape, SHAPES["Soft"])(d2, gx, gz, radius)


def _hash(x, z):
    h = (x * 374761393 + z * 668265263) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return (h ^ (h >> 16)) / 0xFFFFFFFF


def _noise(x, z):
    """Гладкий шум 0…1 по координатам мира."""
    ix = np.floor(x).astype(np.int64)
    iz = np.floor(z).astype(np.int64)
    fx = x - ix
    fz = z - iz
    fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz)
    a = _hash(ix, iz)
    b = _hash(ix + 1, iz)
    c = _hash(ix, iz + 1)
    d = _hash(ix + 1, iz + 1)
    return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz


# формы кисти, как набор кистей у Terrain: d2 — квадрат расстояния в радиусах
SHAPES = {
    "Soft": lambda d2, x, z, r: np.clip(1 - d2, 0, 1) ** 2,
    "Hard": lambda d2, x, z, r: np.clip((1 - np.sqrt(d2)) / .15, 0, 1),
    "Noise": lambda d2, x, z, r: np.clip(1 - d2, 0, 1) ** 2 * _noise(x * 6 / r, z * 6 / r),
}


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
        rows, columns = heights.shape
        p = np.pad(heights, 1, mode="edge")
        mean = sum(p[1 + dz:rows + 1 + dz, 1 + dx:columns + 1 + dx] for dz in (-1, 0, 1) for dx in (-1, 0, 1)) / 9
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


BRUSHES = {"Raise": Raise(), "Lower": Lower(), "Smooth": Smooth(), "Flatten": Flatten(), "SetHeight": Flatten(), "Paint": Paint()}


def painted(values, weights, rows=None):
    """Значения Terrain с новой краской (side, side, 8). Paint2 пишется, только если слои 5–8 где-то есть."""
    low, high = (np.ascontiguousarray(weights[..., n:n + PER_FIELD]).astype("u1") for n in (0, PER_FIELD))
    result = {**values, "Paint": _encode(low, values["Paint"], rows)}
    if high.any() or values.get("Paint2"):
        result["Paint2"] = _encode(high, values.get("Paint2", ""), rows)
    return result


def brushed(values, terrain, brush, point, radius, strength, target, layer, shape="Soft"):
    """Значения компонента Terrain после одного касания кисти."""
    window = terrain.window(point.x(), point.z(), radius)
    force = terrain.falloff(point.x(), point.z(), radius, window, shape) * strength
    if not force.size:
        return values               # мимо земли
    under = terrain.paint_window(window).astype("f8")
    heights, paint = BRUSHES[brush].stroke(terrain.heights[window].astype("f8"), under, force, target - terrain.center.y(), layer)
    if brush == "Paint":
        result = terrain.paint.copy()
        result[window] = np.clip(np.rint(paint), 0, 255)
        return painted(values, result, window[0])
    result = terrain.heights.copy()
    result[window] = heights
    text = _encode(result, values["Heights"], window[0])
    _remember(text, result)
    return {**values, "Heights": text}
