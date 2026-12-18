"""Файл звука в «Свойствах»: волна, ▶ и метки петли. Вступление звучит один раз, дальше музыка крутится от метки до метки."""

from PyQt6.QtCore import QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QPainter, QPen
from PyQt6.QtWidgets import QWidget

from ..kit import qt

# точек до метки; за сколько секунд до стыка начинать слушать
NEAR = 8
BEFORE = 3.0
LONGEST = 36000.0


class Wave(QWidget):
    sought = pyqtSignal(float)          # доля от нуля до единицы
    loop_moved = pyqtSignal(float, float)       # доли: начало и конец петли

    def __init__(self):
        super().__init__()
        self.peaks = []
        self.part = 0.0
        self.loop = None
        self.grab = None
        self.setMinimumHeight(110)
        self.setMouseTracking(True)
        self.setCursor(Qt.CursorShape.PointingHandCursor)

    def _near(self, x):
        """Какая метка под мышью: 0 — начало, 1 — конец."""
        return next((end_index for end_index in (0, 1) if self.loop and abs(self.loop[end_index] * self.width() - x) <= NEAR), None)

    def mousePressEvent(self, event):
        self.grab = self._near(event.position().x())
        if self.grab is None:
            self.sought.emit(min(1.0, max(0.0, event.position().x() / max(1, self.width()))))

    def mouseMoveEvent(self, event):
        x = min(1.0, max(0.0, event.position().x() / max(1, self.width())))
        if self.grab is None:
            return self.setCursor(Qt.CursorShape.PointingHandCursor if self._near(event.position().x()) is None else Qt.CursorShape.SizeHorCursor)
        start, end = self.loop
        self.loop = (min(x, end - .001), end) if self.grab == 0 else (start, max(x, start + .001))
        self.loop_moved.emit(*self.loop)
        self.update()

    def mouseReleaseEvent(self, _e):
        self.grab = None

    def paintEvent(self, _event):
        painter = QPainter(self)
        width = self.width()
        height = self.height()
        painter.fillRect(self.rect(), qt.theme_color("crust"))
        color = qt.theme_color("accent")
        pale = qt.theme_color("subtext")
        step = width / max(1, len(self.peaks))
        for index, peak in enumerate(self.peaks):
            high = max(1.0, peak * height * .95)
            inside = not self.loop or self.loop[0] <= index / len(self.peaks) <= self.loop[1]
            painter.fillRect(QRectF(index * step, (height - high) / 2, max(1.0, step * .8), high), color if inside else pale)
        for index, at in enumerate(self.loop or ()):
            painter.setPen(QPen(qt.theme_color("text"), 2))
            painter.drawLine(int(at * width), 0, int(at * width), height)
            painter.fillRect(QRectF(at * width if index == 0 else at * width - 10, 0, 10, 14), qt.theme_color("text"))
        if self.part > 0:
            painter.fillRect(QRectF(self.part * width - 1, 0, 2, height), qt.theme_color("red"))
