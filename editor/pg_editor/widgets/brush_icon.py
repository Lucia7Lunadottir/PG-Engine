"""Картинка формы кисти Terrain для палитры: белое — сильно, чёрное — не трогает.

Только картинка значка. Сама кисть — в движке: engine/src/PG.Core/Terrains/TerrainBrush.cs (там те же формулы форм)."""
import numpy
from PyQt6.QtGui import QIcon, QImage, QPixmap


def _hash(x, z):
    hash_value = (x * 374761393 + z * 668265263) & 0xFFFFFFFF
    hash_value = ((hash_value ^ (hash_value >> 13)) * 1274126177) & 0xFFFFFFFF
    return (hash_value ^ (hash_value >> 16)) / 0xFFFFFFFF


def _noise(x, z):
    ix, iz = numpy.floor(x).astype(numpy.int64), numpy.floor(z).astype(numpy.int64)
    fx, fz = x - ix, z - iz
    fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz)
    corner_00, corner_10, corner_01, corner_11 = _hash(ix, iz), _hash(ix + 1, iz), _hash(ix, iz + 1), _hash(ix + 1, iz + 1)
    return corner_00 + (corner_10 - corner_00) * fx + (corner_01 - corner_00) * fz + (corner_00 - corner_10 - corner_01 + corner_11) * fx * fz


# формы кисти, как у TerrainBrush.Falloff: d2 — квадрат расстояния в радиусах
SHAPES = {
    "Soft": lambda d2, x, z, radius: numpy.clip(1 - d2, 0, 1) ** 2,
    "Hard": lambda d2, x, z, radius: numpy.clip((1 - numpy.sqrt(d2)) / .15, 0, 1),
    "Noise": lambda d2, x, z, radius: numpy.clip(1 - d2, 0, 1) ** 2 * _noise(x * 6 / radius, z * 6 / radius),
}


def shape_icon(shape, size=36):
    line = numpy.linspace(-1, 1, size)
    x, z = numpy.meshgrid(line, line)
    d2 = x * x + z * z
    force = numpy.clip(SHAPES[shape](d2, x * 4, z * 4, 4.0), 0, 1)
    gray = numpy.ascontiguousarray((force * 255).astype(numpy.uint8))
    return QIcon(QPixmap.fromImage(QImage(gray.tobytes(), size, size, size, QImage.Format.Format_Grayscale8).copy()))
