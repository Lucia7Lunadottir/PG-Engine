"""Числовые поля как в Unity: колесо, перетаскивание за подпись, ввод с клавиатуры.

Колесо — шаг, Shift — в десять раз крупнее, Ctrl — в десять раз мельче.
"""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QDoubleSpinBox, QLabel, QSpinBox

PIXELS_PER_STEP = 4


def speed(modifiers):
    if modifiers & Qt.KeyboardModifier.ShiftModifier:
        return 10.0
    return .1 if modifiers & Qt.KeyboardModifier.ControlModifier else 1.0


class _Number:
    def setup(self, low, high):
        self.setFocusPolicy(Qt.FocusPolicy.ClickFocus)
        self.setKeyboardTracking(False)         # «12.5» — одна правка, а не четыре
        self.setButtonSymbols(self.ButtonSymbols.NoButtons)
        self.setMinimumWidth(46)
        self.setRange(low, high)

    def nudge(self, steps, modifiers):
        self.interpretText()
        self.setValue(self.value() + self.kind(steps * self.singleStep() * speed(modifiers)))

    def wheelEvent(self, e):
        self.nudge(e.angleDelta().y() / 120 or e.angleDelta().x() / 120, e.modifiers())     # с Shift Qt крутит вбок
        e.accept()

    def focusInEvent(self, e):
        super().focusInEvent(e)
        self.selectAll()                        # щёлкнули — можно сразу печатать новое число


class FloatBox(_Number, QDoubleSpinBox):
    kind = float

    def __init__(self, low, high):
        super().__init__()
        self.setDecimals(4)
        self.setSingleStep(.1)
        self.setup(low, high)

    def textFromValue(self, value):
        text = super().textFromValue(value)
        point = self.locale().decimalPoint()
        return text.rstrip("0").rstrip(point) if point in text else text

    def valueFromText(self, text):
        return super().valueFromText(self._any_point(text))

    def validate(self, text, pos):
        return super().validate(self._any_point(text), pos)

    def _any_point(self, text):
        """И «0.5», и «0,5»."""
        return text.replace(".", self.locale().decimalPoint()).replace(",", self.locale().decimalPoint())


class IntBox(_Number, QSpinBox):
    kind = round

    def __init__(self, low, high):
        super().__init__()
        self.setup(int(low), int(high))


class DragLabel(QLabel):
    """Подпись, за которую тянут влево-вправо, чтобы менять число."""

    def __init__(self, text, box):
        super().__init__(text)
        self.box, self.last, self.rest = box, None, 0.0
        self.setCursor(Qt.CursorShape.SizeHorCursor)

    def mousePressEvent(self, e):
        if e.button() == Qt.MouseButton.LeftButton:
            self.last, self.rest = e.globalPosition().x(), 0.0

    def mouseMoveEvent(self, e):
        if self.last is None:
            return
        x = e.globalPosition().x()
        self.rest += (x - self.last) / PIXELS_PER_STEP
        self.last = x
        whole = int(self.rest)
        if whole:
            self.rest -= whole
            self.box.nudge(whole, e.modifiers())

    def mouseReleaseEvent(self, _e):
        self.last = None

    def wheelEvent(self, e):
        self.box.wheelEvent(e)
