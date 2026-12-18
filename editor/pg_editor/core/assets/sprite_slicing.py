"""Нарезка картинки на спрайты для «Редактора спрайтов»: сеткой или по прозрачности. Спрайт — строка паспорта картинки
(«import» → Sprites, описание полей — engine/src/PG.Game/Core/Assets/SpriteSliceRow.cs)."""
from pathlib import Path

import numpy
from PyQt6.QtGui import QImage

MOST = 4096                 # больше спрайтов из одной картинки не режем: окно и список их не покажут
CLEAR = 8                   # пиксель с прозрачностью не больше этой считается пустым (края после сжатия бывают не нулевые)
PIVOTS = {"Center": (.5, .5), "Bottom": (.5, 0), "Top": (.5, 1), "Left": (0, .5), "Right": (1, .5),
          "BottomLeft": (0, 0), "BottomRight": (1, 0), "TopLeft": (0, 1), "TopRight": (1, 1)}


def row(name, x, y, width, height, pivot=(.5, .5)):
    return {"Name": name, "Position": [float(x), float(y)], "Size": [float(width), float(height)], "Pivot": [float(pivot[0]), float(pivot[1])]}


def grid(stem, width, height, columns, rows, pivot=(.5, .5)):
    """Сетка columns × rows: спрайты слева направо, сверху вниз — как кадры SpriteAnimation и номера плиток."""
    columns, rows = max(1, int(columns)), max(1, int(rows))
    cell_width, cell_height = width // columns, height // rows
    if cell_width < 1 or cell_height < 1:
        return []
    cells = [(column, line) for line in range(rows) for column in range(columns)][:MOST]
    return [row(f"{stem}_{index}", column * cell_width, line * cell_height, cell_width, cell_height, pivot) for index, (column, line) in enumerate(cells)]


def by_cell_size(stem, width, height, cell_width, cell_height, pivot=(.5, .5)):
    """Сетка по размеру клетки в пикселях: сколько целых клеток помещается."""
    cell_width, cell_height = max(1, int(cell_width)), max(1, int(cell_height))
    return grid(stem, width - width % cell_width, height - height % cell_height, width // cell_width, height // cell_height, pivot)


def alpha_of(path):
    """Прозрачность картинки массивом [y, x]; None — не читается."""
    image = QImage(str(path))
    if image.isNull():
        return None
    image = image.convertToFormat(QImage.Format.Format_RGBA8888)
    bits = image.constBits()
    bits.setsize(image.sizeInBytes())
    pixels = numpy.frombuffer(bits, numpy.uint8).reshape(image.height(), image.bytesPerLine())[:, :image.width() * 4]
    return pixels[:, 3::4].copy()


def by_transparency(stem, alpha, pivot=(.5, .5)):
    """Каждая фигура на прозрачном фоне — свой спрайт. Режет по пустым полосам: сначала строки, потом в каждой строке
    столбцы, и так, пока режется (лист спрайтов почти всегда раскладывается так целиком). Порядок — сверху вниз, слева направо."""
    solid = alpha > CLEAR
    found = []
    _cut(solid, 0, 0, True, found)
    found.sort(key=lambda box: (box[1], box[0]))
    return [row(f"{stem}_{index}", *box, pivot) for index, box in enumerate(found[:MOST])]


def _cut(solid, left, top, across, found):
    """Кусок solid с углом (left, top): обрезать пустые края и разрезать по пустым полосам."""
    rows, columns = numpy.flatnonzero(solid.any(axis=1)), numpy.flatnonzero(solid.any(axis=0))
    if not len(rows) or len(found) >= MOST:
        return
    solid = solid[rows[0]:rows[-1] + 1, columns[0]:columns[-1] + 1]
    left, top = left + int(columns[0]), top + int(rows[0])
    for direction in ((True, False) if across else (False, True)):
        bands = _bands(solid.any(axis=1) if direction else solid.any(axis=0))
        if len(bands) > 1:
            for start, end in bands:
                part = solid[start:end] if direction else solid[:, start:end]
                _cut(part, left if direction else left + start, top + start if direction else top, not direction, found)
            return
    found.append((left, top, solid.shape[1], solid.shape[0]))


def _bands(filled):
    """Полосы подряд идущих непустых строк (или столбцов): [(начало, конец)]."""
    edges = numpy.flatnonzero(numpy.diff(numpy.concatenate(([0], filled.astype(numpy.int8), [0]))))
    return list(zip(edges[::2].tolist(), edges[1::2].tolist()))


def names(doc, project, picture):
    """Имена спрайтов картинки для поля Slice: из открытых настроек (раздел textures), иначе из её паспорта."""
    if not picture:
        return []
    values = doc.data["textures"].get(picture)
    if values is None and project:
        from . import asset_meta
        values = asset_meta.read(Path(project) / picture).get("import", {})
    return [sprite.get("Name", "") for sprite in (values or {}).get("Sprites") or [] if sprite.get("Name")]
