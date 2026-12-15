"""Превью картинки в «Свойствах» под её настройками, как окно Preview в Unity: сама картинка на шахматке и её размер."""
from PyQt6.QtCore import Qt
from PyQt6.QtGui import QBrush, QColor, QPainter, QPixmap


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
