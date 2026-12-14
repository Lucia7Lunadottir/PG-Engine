"""Превью картинки в «Свойствах» под её настройками, как окно Preview в Unity: сама картинка на шахматке и её размер."""
from PyQt6.QtCore import Qt, pyqtSlot
from PyQt6.QtGui import QBrush, QColor, QPainter, QPixmap
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ...core.assets import texture_info

SIDE = 256                  # превью не больше этого по стороне
CELL = 8                    # клетка шахматки под прозрачными местами


def checkers(width, height):
    """Серая шахматка: сквозь прозрачные места картинки видно, что они прозрачные."""
    under = QPixmap(width, height)
    under.fill(QColor("#7a7a7a"))
    painter = QPainter(under)
    painter.setPen(Qt.PenStyle.NoPen)
    painter.setBrush(QBrush(QColor("#a0a0a0")))
    for y in range(0, height, CELL):
        for x in range((y // CELL) % 2 * CELL, width, CELL * 2):
            painter.drawRect(x, y, CELL, CELL)
    painter.end()
    return under


class TexturePreview(QWidget):
    """Картинка (вписана в SIDE × SIDE) и строка «1024 × 512 · 340 KB · alpha · → 256 × 128»."""

    def __init__(self, doc, path, key):
        super().__init__()
        self.doc = doc
        self.path = path
        self.key = key
        column = QVBoxLayout(self)
        column.setContentsMargins(14, 8, 14, 8)
        self.picture = QLabel()
        self.picture.setAlignment(Qt.AlignmentFlag.AlignCenter)
        self.about = QLabel()
        self.about.setObjectName("hint")
        self.about.setAlignment(Qt.AlignmentFlag.AlignCenter)
        column.addWidget(self.picture)
        column.addWidget(self.about)
        self.show_file()
        doc.changed.connect(self._changed)      # методом, не лямбдой: виджет живёт меньше документа (dev/PITFALLS.md)

    @pyqtSlot(str, set)
    def _changed(self, section, ids):
        """Поменяли настройки этой картинки (MaxSize) — строка «в игре» другая."""
        if section == "textures" and self.key in ids:
            found = texture_info.info(self.path)
            if found is not None:
                self.about.setText(texture_info.line(found, self.max_size()))

    def max_size(self):
        return int(self.doc.data["textures"].get(self.key, {}).get("MaxSize", 8192) or 8192)

    def show_file(self):
        path = self.path
        found = texture_info.info(path)
        if found is None:
            self.about.setText("—")
            return
        image = QPixmap(str(path)).scaled(SIDE, SIDE, Qt.AspectRatioMode.KeepAspectRatio, Qt.TransformationMode.SmoothTransformation)
        shown = checkers(image.width(), image.height())
        painter = QPainter(shown)
        painter.drawPixmap(0, 0, image)
        painter.end()
        self.picture.setPixmap(shown)
        self.about.setText(texture_info.line(found, self.max_size()))
