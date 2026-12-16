"""Картинка формы кисти Terrain для палитры: белое — сильно, чёрное — не трогает.

Только картинка значка. Сама кисть — в движке: engine/src/PG.Core/Terrains/TerrainBrush.cs (там те же формулы форм)."""
import numpy as np
from PyQt6.QtGui import QIcon, QImage, QPixmap


def _hash(x, z):
    h = (x * 374761393 + z * 668265263) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return (h ^ (h >> 16)) / 0xFFFFFFFF


def _noise(x, z):
    ix, iz = np.floor(x).astype(np.int64), np.floor(z).astype(np.int64)
    fx, fz = x - ix, z - iz
    fx, fz = fx * fx * (3 - 2 * fx), fz * fz * (3 - 2 * fz)
    a, b, c, d = _hash(ix, iz), _hash(ix + 1, iz), _hash(ix, iz + 1), _hash(ix + 1, iz + 1)
    return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz


# формы кисти, как у TerrainBrush.Falloff: d2 — квадрат расстояния в радиусах
SHAPES = {
    "Soft": lambda d2, x, z, r: np.clip(1 - d2, 0, 1) ** 2,
    "Hard": lambda d2, x, z, r: np.clip((1 - np.sqrt(d2)) / .15, 0, 1),
    "Noise": lambda d2, x, z, r: np.clip(1 - d2, 0, 1) ** 2 * _noise(x * 6 / r, z * 6 / r),
}


def shape_icon(shape, size=36):
    line = np.linspace(-1, 1, size)
    x, z = np.meshgrid(line, line)
    d2 = x * x + z * z
    force = np.clip(SHAPES[shape](d2, x * 4, z * 4, 4.0), 0, 1)
    gray = np.ascontiguousarray((force * 255).astype(np.uint8))
    return QIcon(QPixmap.fromImage(QImage(gray.tobytes(), size, size, size, QImage.Format.Format_Grayscale8).copy()))
