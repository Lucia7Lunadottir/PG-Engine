"""Ландшафт: сетка высот и восемь слоёв краски — чтение и запись строк поля Terrain, высота земли в точке.

Сетки хранятся в сцене одной сжатой строкой, поэтому отмена и сохранение работают как обычно. Кисть (лепка и краска) —
в движке: engine/src/PG.Core/Terrains/TerrainBrush.cs (её выбор 16.12, ядро по частям на C#).
"""
import base64
from functools import cached_property, lru_cache
import json
import zlib

import numpy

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
    for step in range(rows.start // BAND, (rows.stop + BAND - 1) // BAND):
        ready[step] = _pack(array[step * BAND:(step + 1) * BAND])
    return MARK + ",".join(ready)


def encoded(heights):
    """Строка для поля Heights."""
    return _encode(numpy.ascontiguousarray(heights, "<f4"))


@lru_cache(maxsize=256)
def _unpack(text, limit):
    try:
        return zlib.decompressobj().decompress(base64.b64decode(text, validate=True), limit)
    except (ValueError, zlib.error):
        return None


def _decode(text, dtype, depth):
    """Сетка (side, side, depth) или None, если строка пустая или испорчена."""
    point = numpy.dtype(dtype).itemsize * depth
    parts = text[len(MARK):].split(",") if text.startswith(MARK) else [text]
    bands = [_unpack(part, SIDES[-1] ** 2 * point + 1) for part in parts[:SIDES[-1]]]
    if None in bands:
        return None
    raw = b"".join(bands)
    side = next((side_cells for side_cells in SIDES if side_cells * side_cells * point == len(raw)), None)
    return numpy.frombuffer(raw, dtype).reshape(side, side, depth) if side else None


def _fit(array, side):
    """Точность поменяли, а форма земли остаётся."""
    old = len(array)
    if old == side:
        return array
    at = numpy.linspace(0, old - 1, side)
    low = numpy.minimum(at.astype(int), old - 2)
    part = (at - low)[:, None, None]
    rows = array[low] * (1 - part) + array[low + 1] * part
    part = part.transpose(1, 0, 2)
    result = rows[:, low] * (1 - part) + rows[:, low + 1] * part
    return (numpy.rint(result) if array.dtype.kind == "u" else result).astype(array.dtype)


def heights_of(text, side=RES):
    """Сетка высот (side × side) из строки поля Heights."""
    return _heights_decoded(text, side)


@lru_cache(maxsize=32)
def _heights_decoded(text, side):
    array = _decode(text, "<f4", 1)
    if array is None or not numpy.isfinite(array).all():
        array = numpy.zeros((side, side, 1), "<f4")
    array = _fit(array, side)[..., 0]
    array.setflags(write=False)
    return array


def painted(values, weights, rows=None):
    """Значения Terrain с новой краской (side, side, 8). Paint2 пишется, только если слои 5–8 где-то есть."""
    low, high = (numpy.ascontiguousarray(weights[..., offset:offset + PER_FIELD]).astype("u1") for offset in (0, PER_FIELD))
    result = {**values, "Paint": _encode(low, values["Paint"], rows)}
    if high.any() or values.get("Paint2"):
        result["Paint2"] = _encode(high, values.get("Paint2", ""), rows)
    return result


@lru_cache(maxsize=32)
def paint_of(text, side=RES, first=True):
    """Одно поле краски, по четыре доли на точку. Пустое Paint — всё первым слоем, пустое Paint2 — нули."""
    array = _decode(text, "u1", PER_FIELD)
    if array is None:
        array = numpy.zeros((side, side, PER_FIELD), "u1")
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
        """Доли всех восьми слоёв, (side, side, 8): для удаления слоя и картинки земли без движка."""
        low, high = self._paint
        return numpy.concatenate([paint_of(low, self.cells + 1), paint_of(high, self.cells + 1, False)], -1)

    @property
    def step(self):
        return self.size / self.cells

    def axes(self):
        """Координаты столбцов (x) и рядов (z) сетки."""
        line = numpy.linspace(-self.size / 2, self.size / 2, self.cells + 1)
        return line + self.center.x(), line + self.center.z()

    def sample(self, x, z):
        """Высоты в точках мира; NaN за краем. x, z — массивы."""
        u_fraction = (numpy.asarray(x, float) - self.center.x()) / self.size + .5
        v_fraction = (numpy.asarray(z, float) - self.center.z()) / self.size + .5
        inside = (u_fraction >= 0) & (u_fraction <= 1) & (v_fraction >= 0) & (v_fraction <= 1)
        gx, gz = (numpy.where(inside, fraction, 0) * self.cells for fraction in (u_fraction, v_fraction))
        ix, iz = (numpy.minimum(grid_position.astype(int), self.cells - 1) for grid_position in (gx, gz))
        fx = gx - ix
        fz = gz - iz
        heights = self.ground
        top = heights[iz, ix] * (1 - fx) + heights[iz, ix + 1] * fx
        low = heights[iz + 1, ix] * (1 - fx) + heights[iz + 1, ix + 1] * fx
        return numpy.where(inside, top * (1 - fz) + low * fz + self.center.y(), numpy.nan)

