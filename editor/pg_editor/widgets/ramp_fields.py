"""Поля «кривая» и «градиент»: точки тянутся мышью, двойной щелчок добавляет, правая кнопка убирает."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QBrush, QColor, QLinearGradient, QPainter, QPainterPath, QPen
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QVBoxLayout, QWidget

from ..core import ramps, schema
from ..kit import call, qt, tr
from .color import ColorButton
from .curve_keys import CurveWindow, KeyNumbers
from .safe_slider import SafeSlider

EDGE, GRAB = 9, 11              # поле по краям; как близко надо попасть мышью


class _Keys(QWidget):
    """Ключи на полоске времени. Рисует их наследник."""
    edited = pyqtSignal(list)
    chosen_changed = pyqtSignal()

    def __init__(self, height):
        super().__init__()
        self.setFixedHeight(height)
        self.setMinimumWidth(80)
        self.keys, self.chosen, self.dragging = [], 0, False
        call(self.setToolTip, tr("ramp.hint"))

    def show_keys(self, keys):
        self.keys, self.chosen = keys, min(self.chosen, len(keys) - 1)
        self.update()

    def x_of(self, time):
        return EDGE + time * (self.width() - 2 * EDGE)

    def time_at(self, x):
        return min(1.0, max(0.0, (x - EDGE) / max(1, self.width() - 2 * EDGE)))

    def point(self, n):
        raise NotImplementedError

    def made(self, at):
        """Новый ключ там, где щёлкнули."""
        raise NotImplementedError

    def dragged(self, n, at):
        raise NotImplementedError

    def near(self, at):
        close = [(QPointF(self.point(n) - at).manhattanLength(), n) for n in range(len(self.keys))]
        found = min(close, default=(GRAB + 1, -1))
        return found[1] if found[0] <= GRAB else -1

    def _set(self, result):
        keys, self.chosen = result
        if keys != self.keys:
            self.keys = keys
            self.edited.emit(keys)
        self.chosen_changed.emit()
        self.update()

    def mousePressEvent(self, e):
        n = self.near(e.position())
        if n < 0:
            return
        if e.button() == Qt.MouseButton.RightButton:
            return self._set(ramps.remove(self.keys, n))
        self.chosen, self.dragging = n, True
        self.chosen_changed.emit()
        self.update()

    def mouseMoveEvent(self, e):
        if self.dragging:
            self._set(self.dragged(self.chosen, e.position()))

    def mouseReleaseEvent(self, e):
        self.dragging = False

    def mouseDoubleClickEvent(self, e):
        if self.near(e.position()) < 0:
            self._set(ramps.put(self.keys, self.made(e.position())))


class CurveStrip(_Keys):
    def __init__(self, height=96):
        super().__init__(height)
        self.top, self.low = 1.0, 0.0

    def show_keys(self, keys):
        super().show_keys(keys)
        if not self.dragging:               # пока тянут, сетка стоит на месте
            values = [k[1] for k in keys]
            self.top, self.low = max(1.0, *values), min(0.0, *values)
            self.update()

    def y_of(self, value):
        return EDGE + (self.top - value) / (self.top - self.low) * (self.height() - 2 * EDGE)

    def value_at(self, y):
        return self.top - (y - EDGE) / (self.height() - 2 * EDGE) * (self.top - self.low)

    def point(self, n):
        return QPointF(self.x_of(self.keys[n][0]), self.y_of(self.keys[n][1]))

    def made(self, at):
        return [round(self.time_at(at.x()), 4), round(self.value_at(at.y()), 4)]

    def dragged(self, n, at):
        return ramps.move(self.keys, n, self.time_at(at.x()), max(0.0 if self.low >= 0 else -1e6, self.value_at(at.y())))

    def paintEvent(self, _e):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        p.setPen(QPen(qt.theme_color("surface1"), 1))
        p.setBrush(qt.theme_color("mantle"))
        p.drawRoundedRect(QRectF(self.rect()).adjusted(.5, .5, -.5, -.5), 4, 4)
        for value in {self.low, self.top}:
            p.drawLine(QPointF(EDGE, self.y_of(value)), QPointF(self.width() - EDGE, self.y_of(value)))
        if not self.keys:
            return
        path = QPainterPath(QPointF(EDGE, self.y_of(ramps.at(self.keys, 0.0))))
        for i in range(1, 61):
            path.lineTo(self.x_of(i / 60), self.y_of(ramps.at(self.keys, i / 60)))
        p.setPen(QPen(qt.theme_color("accent"), 2))
        p.setBrush(Qt.BrushStyle.NoBrush)
        p.drawPath(path)
        for n in range(len(self.keys)):
            p.setBrush(qt.theme_color("accent" if n == self.chosen else "text"))
            p.setPen(QPen(qt.theme_color("crust"), 1))
            p.drawEllipse(self.point(n), 5, 5)
        p.setPen(qt.theme_color("subtext"))
        p.drawText(QRectF(EDGE + 2, 2, 80, 16), f"{self.top:g}")


class ColorStrip(_Keys):
    BAR = 26

    def __init__(self):
        super().__init__(self.BAR + 20)

    def point(self, n):
        return QPointF(self.x_of(self.keys[n][0]), self.BAR + 9)

    def near(self, at):
        close = [(abs(self.point(n).x() - at.x()), n) for n in range(len(self.keys))]
        found = min(close, default=(GRAB + 1, -1))
        return found[1] if found[0] <= GRAB - 3 else -1

    def made(self, at):
        time = round(self.time_at(at.x()), 4)
        return [time, *ramps.color_at(self.keys, time)]

    def dragged(self, n, at):
        return ramps.move(self.keys, n, self.time_at(at.x()))

    def paintEvent(self, _e):
        p = QPainter(self)
        p.setRenderHint(QPainter.RenderHint.Antialiasing)
        bar = QRectF(EDGE, 1, self.width() - 2 * EDGE, self.BAR)
        p.fillRect(bar, QColor("#9a9a9a"))                  # шахматка: сквозь неё видна прозрачность
        p.fillRect(bar, QBrush(QColor("#6a6a6a"), Qt.BrushStyle.Dense4Pattern))
        gradient = QLinearGradient(bar.topLeft(), bar.topRight())
        for time, color, opacity in self.keys:
            shade = QColor(color)
            shade.setAlphaF(opacity)
            gradient.setColorAt(time, shade)
        p.fillRect(bar, gradient)
        for n, (_time, color, _opacity) in enumerate(self.keys):
            p.setBrush(QColor(color))
            p.setPen(QPen(qt.theme_color("accent" if n == self.chosen else "text"), 2))
            at = self.point(n)
            p.drawPolygon([QPointF(at.x(), self.BAR + 2), QPointF(at.x() + 6, self.BAR + 9), QPointF(at.x() + 6, self.BAR + 17), QPointF(at.x() - 6, self.BAR + 17), QPointF(at.x() - 6, self.BAR + 9)])


class RampEditor(QWidget):
    """Кривая: полоска, под ней числа выбранной точки и «Развернуть»."""
    edited = pyqtSignal(object)
    strip_type, clean = CurveStrip, staticmethod(ramps.clean)

    def __init__(self, field):
        super().__init__()
        self.field, self.strip, self.column = field, self.strip_type(), QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.column.setSpacing(6)
        self.column.addWidget(self.strip)
        self.strip.edited.connect(self.edited.emit)
        if self.strip_type is CurveStrip:
            self.numbers = KeyNumbers(self.strip)
            self.numbers.expand.connect(self.open_wide)
            self.column.addWidget(self.numbers)

    def open_wide(self):
        """Большое окно той же кривой: что там правят, сразу здесь и в данных."""
        wide = CurveWindow(self.window(), CurveStrip, self.strip.keys, str(schema.label(self.field.name)))
        wide.strip.edited.connect(lambda keys: (self.strip.show_keys(keys), self.numbers.show_chosen(), self.edited.emit(keys)))
        self.wide = wide
        wide.show()

    def attach(self, context):
        pass

    def label(self):
        return QLabel(schema.label(self.field.name))

    def set_value(self, value):
        self.strip.show_keys(self.clean(value))
        if hasattr(self, "numbers"):
            self.numbers.show_chosen()


class GradientEditor(RampEditor):
    """Цвет по жизни: под полоской — цвет и прозрачность выбранной точки."""
    strip_type, clean = ColorStrip, staticmethod(ramps.clean_colors)

    def __init__(self, field):
        super().__init__(field)
        self.color, self.opacity, row = ColorButton(), SafeSlider(Qt.Orientation.Horizontal), QHBoxLayout()
        self.opacity.setRange(0, 100)
        call(self.opacity.setToolTip, tr("ramp.opacity"))
        self.color.edited.connect(lambda value: self._change(1, value))
        self.opacity.valueChanged.connect(lambda value: self._change(2, value / 100))
        self.strip.chosen_changed.connect(self._show_chosen)
        row.addWidget(self.color, 1)
        row.addWidget(self.opacity, 1)
        self.column.addLayout(row)

    def set_value(self, value):
        super().set_value(value)
        self._show_chosen()

    def _show_chosen(self):
        if self.strip.keys:
            _time, color, opacity = self.strip.keys[self.strip.chosen]
            self.color.show_color(color)
            self.opacity.blockSignals(True)
            self.opacity.setValue(round(opacity * 100))
            self.opacity.blockSignals(False)

    def _change(self, part, value):
        n, keys = self.strip.chosen, self.strip.keys
        key = [*keys[n][:part], value, *keys[n][part + 1:]]
        self.strip._set(([*keys[:n], key, *keys[n + 1:]], n))
