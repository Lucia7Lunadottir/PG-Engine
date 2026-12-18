"""Поля «кривая» и «градиент»: точки тянутся мышью, двойной щелчок добавляет, правая кнопка убирает."""
from PyQt6.QtCore import QPointF, QRectF, Qt, pyqtSignal
from PyQt6.QtGui import QBrush, QColor, QLinearGradient, QPainter, QPainterPath, QPen
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QVBoxLayout, QWidget

from ..core import ramps, schema
from ..kit import call, qt, tr
from .color import ColorButton
from .curve_keys import CurveWindow, KeyNumbers
from .safe_slider import SafeSlider

# поле по краям; как близко надо попасть мышью
EDGE = 9
GRAB = 11


class _Keys(QWidget):
    """Ключи на полоске времени. Рисует их наследник."""
    edited = pyqtSignal(list)
    chosen_changed = pyqtSignal()

    def __init__(self, height):
        super().__init__()
        self.setFixedHeight(height)
        self.setMinimumWidth(80)
        self.keys = []
        self.chosen = 0
        self.dragging = False
        call(self.setToolTip, tr("ramp.hint"))

    def show_keys(self, keys):
        """Показать точки (из данных), не отправляя правку. Выбранная точка — та же, если ещё есть."""
        self.keys, self.chosen = keys, min(self.chosen, len(keys) - 1)
        self.update()

    def x_of(self, time):
        """Время 0…1 → x в полосе (с отступом EDGE по краям)."""
        return EDGE + time * (self.width() - 2 * EDGE)

    def time_at(self, x):
        """x в полосе → время 0…1."""
        return min(1.0, max(0.0, (x - EDGE) / max(1, self.width() - 2 * EDGE)))

    def point(self, key_index):
        """Где на полосе нарисована точка номер n. Пишет наследник."""
        raise NotImplementedError

    def made(self, at):
        """Новый ключ там, где щёлкнули."""
        raise NotImplementedError

    def dragged(self, key_index, at):
        """Точки после того, как точку n протащили в at: (точки, какая выбрана). Пишет наследник."""
        raise NotImplementedError

    def near(self, at):
        """Номер точки рядом с at (не дальше GRAB точек экрана) или −1."""
        close = [(QPointF(self.point(step) - at).manhattanLength(), step) for step in range(len(self.keys))]
        found = min(close, default=(GRAB + 1, -1))
        return found[1] if found[0] <= GRAB else -1

    def _set(self, result):
        """Принять новые точки и выбранную, перерисовать и отправить edited."""
        keys, self.chosen = result
        if keys != self.keys:
            self.keys = keys
            self.edited.emit(keys)
        self.chosen_changed.emit()
        self.update()

    def mousePressEvent(self, event):
        """Нажали: рядом с точкой — выбрать её и начать тянуть; правая кнопка по точке — убрать (последнюю не убирает)."""
        key_index = self.near(event.position())
        if key_index < 0:
            return
        if event.button() == Qt.MouseButton.RightButton:
            return self._set(ramps.remove(self.keys, key_index))
        self.chosen = key_index
        self.dragging = True
        self.chosen_changed.emit()
        self.update()

    def mouseMoveEvent(self, event):
        """Тянут точку."""
        if self.dragging:
            self._set(self.dragged(self.chosen, event.position()))

    def mouseReleaseEvent(self, event):
        """Отпустили — больше не тянем."""
        self.dragging = False

    def mouseDoubleClickEvent(self, event):
        """Двойной щелчок по пустому месту — новая точка там."""
        if self.near(event.position()) < 0:
            self._set(ramps.put(self.keys, self.made(event.position())))


class CurveStrip(_Keys):
    """Полоса кривой: время слева направо, значение снизу вверх (как AnimationCurve в инспекторе Unity)."""
    def __init__(self, height=96):
        super().__init__(height)
        self.top = 1.0
        self.low = 0.0

    def show_keys(self, keys):
        """Показать точки; высота полосы — от min(0, точек) до max(1, точек); пока тянут, она не меняется."""
        super().show_keys(keys)
        if not self.dragging:               # пока тянут, сетка стоит на месте
            values = [key[1] for key in keys]
            self.top = max(1.0, *values)
            self.low = min(0.0, *values)
            self.update()

    def y_of(self, value):
        """Значение → y в полосе (больше — выше)."""
        return EDGE + (self.top - value) / (self.top - self.low) * (self.height() - 2 * EDGE)

    def value_at(self, y):
        """y в полосе → значение."""
        return self.top - (y - EDGE) / (self.height() - 2 * EDGE) * (self.top - self.low)

    def point(self, key_index):
        """Где нарисована точка n."""
        return QPointF(self.x_of(self.keys[key_index][0]), self.y_of(self.keys[key_index][1]))

    def made(self, at):
        """Новая точка там, где дважды щёлкнули: [время, значение]."""
        return [round(self.time_at(at.x()), 4), round(self.value_at(at.y()), 4)]

    def dragged(self, key_index, at):
        """Точку n протащили в at: новое время и значение (не ниже нуля, если кривая неотрицательная)."""
        return ramps.move(self.keys, key_index, self.time_at(at.x()), max(0.0 if self.low >= 0 else -1e6, self.value_at(at.y())))

    def paintEvent(self, _e):
        """Нарисовать сетку, кривую и точки (выбранная — ярче)."""
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        painter.setPen(QPen(qt.theme_color("surface1"), 1))
        painter.setBrush(qt.theme_color("mantle"))
        painter.drawRoundedRect(QRectF(self.rect()).adjusted(.5, .5, -.5, -.5), 4, 4)
        for value in {self.low, self.top}:
            painter.drawLine(QPointF(EDGE, self.y_of(value)), QPointF(self.width() - EDGE, self.y_of(value)))
        if not self.keys:
            return
        path = QPainterPath(QPointF(EDGE, self.y_of(ramps.at(self.keys, 0.0))))
        for index in range(1, 61):
            path.lineTo(self.x_of(index / 60), self.y_of(ramps.at(self.keys, index / 60)))
        painter.setPen(QPen(qt.theme_color("accent"), 2))
        painter.setBrush(Qt.BrushStyle.NoBrush)
        painter.drawPath(path)
        for step in range(len(self.keys)):
            painter.setBrush(qt.theme_color("accent" if step == self.chosen else "text"))
            painter.setPen(QPen(qt.theme_color("crust"), 1))
            painter.drawEllipse(self.point(step), 5, 5)
        painter.setPen(qt.theme_color("subtext"))
        painter.drawText(QRectF(EDGE + 2, 2, 80, 16), f"{self.top:g}")


class ColorStrip(_Keys):
    """Полоса градиента: цвета слева направо, точки-ручки под полосой (как Gradient в Unity)."""
    BAR = 26

    def __init__(self):
        super().__init__(self.BAR + 20)

    def point(self, key_index):
        """Ручка точки n — под полосой цвета."""
        return QPointF(self.x_of(self.keys[key_index][0]), self.BAR + 9)

    def near(self, at):
        """Ручка рядом по горизонтали (высота не важна)."""
        close = [(abs(self.point(step).x() - at.x()), step) for step in range(len(self.keys))]
        found = min(close, default=(GRAB + 1, -1))
        return found[1] if found[0] <= GRAB - 3 else -1

    def made(self, at):
        """Новая точка: цвет — тот, что уже был в этом месте градиента."""
        time = round(self.time_at(at.x()), 4)
        return [time, *ramps.color_at(self.keys, time)]

    def dragged(self, key_index, at):
        """Точку двигают только по времени."""
        return ramps.move(self.keys, key_index, self.time_at(at.x()))

    def paintEvent(self, _e):
        """Нарисовать градиент в шашечках (видна прозрачность) и ручки."""
        painter = QPainter(self)
        painter.setRenderHint(QPainter.RenderHint.Antialiasing)
        bar = QRectF(EDGE, 1, self.width() - 2 * EDGE, self.BAR)
        painter.fillRect(bar, QColor("#9a9a9a"))                  # шахматка: сквозь неё видна прозрачность
        painter.fillRect(bar, QBrush(QColor("#6a6a6a"), Qt.BrushStyle.Dense4Pattern))
        gradient = QLinearGradient(bar.topLeft(), bar.topRight())
        for time, color, opacity in self.keys:
            shade = QColor(color)
            shade.setAlphaF(opacity)
            gradient.setColorAt(time, shade)
        painter.fillRect(bar, gradient)
        for index, (_time, color, _opacity) in enumerate(self.keys):
            painter.setBrush(QColor(color))
            painter.setPen(QPen(qt.theme_color("accent" if index == self.chosen else "text"), 2))
            at = self.point(index)
            painter.drawPolygon([QPointF(at.x(), self.BAR + 2), QPointF(at.x() + 6, self.BAR + 9), QPointF(at.x() + 6, self.BAR + 17), QPointF(at.x() - 6, self.BAR + 17), QPointF(at.x() - 6, self.BAR + 9)])


class RampEditor(QWidget):
    """Кривая: полоска, под ней числа выбранной точки и «Развернуть»."""
    edited = pyqtSignal(object)
    strip_type = CurveStrip
    clean = staticmethod(ramps.clean)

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
        """Контекст «Свойств» кривой не нужен."""
        pass

    def label(self):
        """Подпись поля слева."""
        return QLabel(schema.label(self.field.name))

    def set_value(self, value):
        """Показать точки из данных (испорченные — по умолчанию)."""
        self.strip.show_keys(self.clean(value))
        if hasattr(self, "numbers"):
            self.numbers.show_chosen()


class GradientEditor(RampEditor):
    """Цвет по жизни: под полоской — цвет и прозрачность выбранной точки."""
    strip_type = ColorStrip
    clean = staticmethod(ramps.clean_colors)

    def __init__(self, field):
        super().__init__(field)
        self.color = ColorButton()
        self.opacity = SafeSlider(Qt.Orientation.Horizontal)
        row = QHBoxLayout()
        self.opacity.setRange(0, 100)
        call(self.opacity.setToolTip, tr("ramp.opacity"))
        self.color.edited.connect(lambda value: self._change(1, value))
        self.opacity.valueChanged.connect(lambda value: self._change(2, value / 100))
        self.strip.chosen_changed.connect(self._show_chosen)
        row.addWidget(self.color, 1)
        row.addWidget(self.opacity, 1)
        self.column.addLayout(row)

    def set_value(self, value):
        """Показать градиент и цвет выбранной точки."""
        super().set_value(value)
        self._show_chosen()

    def _show_chosen(self):
        """Кнопка цвета под полосой — цвет выбранной точки."""
        if self.strip.keys:
            _time, color, opacity = self.strip.keys[self.strip.chosen]
            self.color.show_color(color)
            self.opacity.blockSignals(True)
            self.opacity.setValue(round(opacity * 100))
            self.opacity.blockSignals(False)

    def _change(self, part, value):
        """Выбрали цвет кнопкой — поменять цвет выбранной точки."""
        key_index = self.strip.chosen
        keys = self.strip.keys
        key = [*keys[key_index][:part], value, *keys[key_index][part + 1:]]
        self.strip._set(([*keys[:key_index], key, *keys[key_index + 1:]], key_index))
