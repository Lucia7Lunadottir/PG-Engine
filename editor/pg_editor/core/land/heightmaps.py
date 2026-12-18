"""Карта высот из файла и в файл, как Import/Export Raw у Terrain.

PNG — 16 бит серым (подойдёт и обычная картинка), верх картинки — дальний край земли (+Z), как карта сверху.
RAW — 16 бит без заголовка, младший байт первым, первая строка — ближний край (-Z), как принято у RAW карт высот.
Чёрное = Low, белое = High (метры). Экспорт в PNG записывает Low и High в сам файл: обратный импорт вернёт ту же землю.
"""
from pathlib import Path

import numpy
from PyQt6.QtGui import QImage

from . import terrain

RANGE_KEY = "PG-Height-Range"           # «low high» в текстовом блоке PNG
FILTER = "PNG, RAW (*.png *.raw *.r16)"


class HeightmapError(ValueError):
    """Файл не читается как карта высот."""


def _levels(path):
    """Числа 0…1 строками от ближнего края (-Z) к дальнему; и диапазон, если файл его помнит."""
    path = Path(path)
    if path.suffix.lower() in (".raw", ".r16"):
        raw = numpy.fromfile(path, "<u2")
        side = int(round(len(raw) ** .5))
        if side < 2 or side * side != len(raw):
            raise HeightmapError(str(path))
        return raw.reshape(side, side) / 65535.0, None
    image = QImage(str(path))
    if image.isNull() or image.width() < 2 or image.height() < 2:
        raise HeightmapError(str(path))
    known = None
    try:
        low, high = (float(part) for part in image.text(RANGE_KEY).split())
        known = (low, high)
    except ValueError:
        pass
    image = image.convertToFormat(QImage.Format.Format_Grayscale16)
    width = image.width()
    height = image.height()
    rows = numpy.frombuffer(image.constBits().asstring(image.sizeInBytes()), "<u2").reshape(height, image.bytesPerLine() // 2)[:, :width]
    return numpy.flipud(rows) / 65535.0, known


def range_of(path):
    """(low, high), записанные в файле, или None."""
    return _levels(path)[1]


def read(path, side, low, high):
    """Высоты (side × side, метры) из файла. Неквадратная картинка растягивается на землю."""
    levels, _ = _levels(path)
    square = levels
    if levels.shape[0] != levels.shape[1]:
        samples = max(levels.shape)
        ys = numpy.linspace(0, levels.shape[0] - 1, samples)
        xs = numpy.linspace(0, levels.shape[1] - 1, samples)
        square = numpy.array([numpy.interp(xs, numpy.arange(levels.shape[1]), row) for row in levels])
        square = numpy.array([numpy.interp(ys, numpy.arange(levels.shape[0]), col) for col in square.T]).T
    fitted = terrain._fit(square[..., None].astype("<f4"), side)[..., 0]
    return (low + fitted * (high - low)).astype("<f4")


def write(path, heights):
    """Записать высоты; возвращает (low, high) — какие метры стали чёрным и белым."""
    path = Path(path)
    heights = numpy.asarray(heights, float)
    low = float(heights.min())
    high = float(heights.max())
    span = high - low if high > low else 1.0
    levels = numpy.rint((heights - low) / span * 65535).astype("<u2")
    if path.suffix.lower() in (".raw", ".r16"):
        levels.tofile(path)
        return low, high
    rows = numpy.ascontiguousarray(numpy.flipud(levels))
    image = QImage(rows.tobytes(), rows.shape[1], rows.shape[0], rows.shape[1] * 2, QImage.Format.Format_Grayscale16).copy()
    image.setText(RANGE_KEY, f"{low:.4f} {high:.4f}")
    if not image.save(str(path), "PNG"):
        raise OSError(str(path))
    return low, high
