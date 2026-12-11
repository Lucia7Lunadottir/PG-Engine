"""Числовые поля: колесо, перетаскивание за подпись, ввод с клавиатуры.

Колесо — шаг, Shift — в десять раз крупнее, Ctrl — в десять раз мельче.
"""
import re

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtGui import QKeySequence, QValidator
from PyQt6.QtWidgets import QDoubleSpinBox, QLabel, QSpinBox

PIXELS_PER_STEP = 4
NUMBER = re.compile(r"[-+]?(\d+[.,]?\d*|[.,]\d+)")          # и «0.5», и «0,5»
BEGUN = re.compile(r"[-+]?[.,]?")                            # число только начали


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
        self.mixed = False
        self.editingFinished.connect(self._finished)

    def show_mixed(self):
        """У выделенных разные числа: «—». Введённое число тогда применяется ко всем, даже если оно совпало с показанным
        (её 11.12: вторая кнопка не приняла Hover Scale — у первой уже было такое число, и поле молчало)."""
        self.mixed = True
        self.lineEdit().setText("—")

    def _finished(self):
        text = self.lineEdit().text().strip()
        if self.mixed and NUMBER.fullmatch(text):
            self.mixed = False
            self.forced.emit(self.valueFromText(text))

    def validate(self, text, pos):
        """Печатать можно любое число: за пределом оно станет ближайшим возможным. Сам Qt такие цифры просто не пускает: вместо 500 выходило 50."""
        number = text.strip()
        if NUMBER.fullmatch(number):
            return QValidator.State.Acceptable, text, pos
        return (QValidator.State.Intermediate if BEGUN.fullmatch(number) else QValidator.State.Invalid), text, pos

    def valueFromText(self, text):
        value = float(text.strip().replace(",", "."))
        return self.kind(min(self.maximum(), max(self.minimum(), value)))

    def nudge(self, steps, modifiers):
        self.interpretText()
        self.setValue(self.value() + self.kind(steps * self.singleStep() * speed(modifiers)))

    def wheelEvent(self, e):
        if not self.hasFocus():
            return e.ignore()   # колесо прокручивает панель, а не меняет число под курсором (её 10.12: значения менялись сами)
        self.nudge(e.angleDelta().y() / 120 or e.angleDelta().x() / 120, e.modifiers())     # с Shift Qt крутит вбок
        e.accept()

    def focusInEvent(self, e):
        super().focusInEvent(e)
        self.selectAll()                        # щёлкнули — можно сразу печатать новое число

    def event(self, e):
        """Ctrl+Z и Ctrl+Shift+Z — отмена редактора, а не набранных в поле цифр (её 10.12: «Ctrl-Z не работает в анимации»:
        число в поле окна «Анимация» после правки остаётся в фокусе и забирало Ctrl+Z себе)."""
        if e.type() == e.Type.ShortcutOverride and (e.matches(QKeySequence.StandardKey.Undo) or e.matches(QKeySequence.StandardKey.Redo)):
            e.ignore()
            return True
        return super().event(e)


class FloatBox(_Number, QDoubleSpinBox):
    kind = float
    forced = pyqtSignal(float)          # число ввели в поле «—»: применить ко всем выделенным

    def __init__(self, low, high):
        super().__init__()
        self.setDecimals(4)
        self.setSingleStep(.1)
        self.setup(low, high)

    def textFromValue(self, value):
        text = super().textFromValue(value)
        point = self.locale().decimalPoint()
        return text.rstrip("0").rstrip(point) if point in text else text


class IntBox(_Number, QSpinBox):
    kind = round
    forced = pyqtSignal(int)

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
        self.box.wheelEvent(e)  # поле само решит: без щелчка в него колесо прокручивает панель
