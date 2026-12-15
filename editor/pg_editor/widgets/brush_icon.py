"""Картинка формы кисти Terrain для палитры: белое — сильно, чёрное — не трогает."""
import numpy as np
from PyQt6.QtGui import QIcon, QImage, QPixmap

from ..core.land import terrain


def shape_icon(shape, size=36):
    line = np.linspace(-1, 1, size)
    x, z = np.meshgrid(line, line)
    d2 = x * x + z * z
    force = np.clip(terrain.SHAPES[shape](d2, x * 4, z * 4, 4.0), 0, 1)
    gray = np.ascontiguousarray((force * 255).astype(np.uint8))
    return QIcon(QPixmap.fromImage(QImage(gray.tobytes(), size, size, size, QImage.Format.Format_Grayscale8).copy()))
