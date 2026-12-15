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
        return next((n for n in (0, 1) if self.loop and abs(self.loop[n] * self.width() - x) <= NEAR), None)

    def mousePressEvent(self, e):
        self.grab = self._near(e.position().x())
        if self.grab is None:
            self.sought.emit(min(1.0, max(0.0, e.position().x() / max(1, self.width()))))

    def mouseMoveEvent(self, e):
        x = min(1.0, max(0.0, e.position().x() / max(1, self.width())))
        if self.grab is None:
            return self.setCursor(Qt.CursorShape.PointingHandCursor if self._near(e.position().x()) is None else Qt.CursorShape.SizeHorCursor)
        start, end = self.loop
        self.loop = (min(x, end - .001), end) if self.grab == 0 else (start, max(x, start + .001))
        self.loop_moved.emit(*self.loop)
        self.update()

    def mouseReleaseEvent(self, _e):
        self.grab = None

    def paintEvent(self, _event):
        p = QPainter(self)
        w = self.width()
        h = self.height()
        p.fillRect(self.rect(), qt.theme_color("crust"))
        color = qt.theme_color("accent")
        pale = qt.theme_color("subtext")
        step = w / max(1, len(self.peaks))
        for n, peak in enumerate(self.peaks):
            high = max(1.0, peak * h * .95)
            inside = not self.loop or self.loop[0] <= n / len(self.peaks) <= self.loop[1]
            p.fillRect(QRectF(n * step, (h - high) / 2, max(1.0, step * .8), high), color if inside else pale)
        for n, at in enumerate(self.loop or ()):
            p.setPen(QPen(qt.theme_color("text"), 2))
            p.drawLine(int(at * w), 0, int(at * w), h)
            p.fillRect(QRectF(at * w if n == 0 else at * w - 10, 0, 10, 14), qt.theme_color("text"))
        if self.part > 0:
            p.fillRect(QRectF(self.part * w - 1, 0, 2, h), qt.theme_color("red"))
