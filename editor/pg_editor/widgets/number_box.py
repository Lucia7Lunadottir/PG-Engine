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
    """Во сколько раз шаг крупнее: Shift — 10, Ctrl — 0.1, иначе 1."""
    if modifiers & Qt.KeyboardModifier.ShiftModifier:
        return 10.0
    return .1 if modifiers & Qt.KeyboardModifier.ControlModifier else 1.0


class _Number:
    """
    Общее у целого и дробного поля. Это «примесь» (mixin): класс без своего Qt-предка, который подмешивают
    вторым родителем — FloatBox(_Number, QDoubleSpinBox). В C# так делают общий код через интерфейс
    с реализацией по умолчанию. Методы с именами Qt (validate, wheelEvent…) заменяют поведение спинбокса Qt.
    """

    def setup(self, low, high):
        """Вызвать из конструктора наследника: пределы, без стрелок, правка только по Enter или уходу из поля."""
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
        """Ввод закончен. Если показывали «—» — отправить число всем выделенным (forced), даже совпадающее."""
        text = self.lineEdit().text().strip()
        if self.mixed and NUMBER.fullmatch(text):
            self.mixed = False
            self.forced.emit(self.valueFromText(text))

    def validate(self, text, pos):
        """Печатать можно любое число: за пределом оно станет ближайшим возможным. Сам Qt такие цифры просто не пускает: вместо 500 выходило 50."""
        number = text.strip()
        if NUMBER.fullmatch(number):
            return QValidator.State.Acceptable, text, pos
        if BEGUN.fullmatch(number):
            return QValidator.State.Intermediate, text, pos        # «-» или «0,» — ещё печатают
        return QValidator.State.Invalid, text, pos

    def valueFromText(self, text):
        """Текст → число: запятая как точка, за пределом — ближайшее возможное."""
        value = float(text.strip().replace(",", "."))
        return self.kind(min(self.maximum(), max(self.minimum(), value)))

    def nudge(self, steps, modifiers):
        """Сдвинуть число на steps шагов (колесо, перетаскивание подписи) с учётом Shift и Ctrl."""
        self.interpretText()
        self.setValue(self.value() + self.kind(steps * self.singleStep() * speed(modifiers)))

    def wheelEvent(self, event):
        """Колесо меняет число, только если в поле уже щёлкнули: иначе колесо прокручивает панель
        (её 10.12: значения менялись сами). Один щелчок колеса — 120 единиц; с Shift Qt крутит вбок (x)."""
        if not self.hasFocus():
            return event.ignore()
        steps = event.angleDelta().y() / 120 or event.angleDelta().x() / 120
        self.nudge(steps, event.modifiers())
        event.accept()

    def focusInEvent(self, event):
        """Щёлкнули в поле — выделить текст: можно сразу печатать новое число."""
        super().focusInEvent(event)
        self.selectAll()                        # щёлкнули — можно сразу печатать новое число

    def event(self, qt_event):
        """Ctrl+Z и Ctrl+Shift+Z — отмена редактора, а не набранных в поле цифр (её 10.12: «Ctrl-Z не работает в анимации»:
        число в поле окна «Анимация» после правки остаётся в фокусе и забирало Ctrl+Z себе)."""
        if qt_event.type() == qt_event.Type.ShortcutOverride and (qt_event.matches(QKeySequence.StandardKey.Undo) or qt_event.matches(QKeySequence.StandardKey.Redo)):
            qt_event.ignore()
            return True
        return super().event(qt_event)


class FloatBox(_Number, QDoubleSpinBox):
    """Дробное число. Показывает без лишних нулей: 0.5, а не 0.5000."""
    kind = float
    forced = pyqtSignal(float)          # число ввели в поле «—»: применить ко всем выделенным

    def __init__(self, low, high):
        super().__init__()
        self.setDecimals(4)
        self.setSingleStep(.1)
        self.setup(low, high)

    def textFromValue(self, value):
        """Число → текст в поле: Qt зовёт сам. Срезаем нули в конце и точку, если после неё ничего."""
        text = super().textFromValue(value)
        point = self.locale().decimalPoint()
        return text.rstrip("0").rstrip(point) if point in text else text


class IntBox(_Number, QSpinBox):
    """Целое число."""
    kind = round
    forced = pyqtSignal(int)

    def __init__(self, low, high):
        super().__init__()
        self.setup(int(low), int(high))


class DragLabel(QLabel):
    """Подпись, за которую тянут влево-вправо, чтобы менять число."""

    def __init__(self, text, box):
        super().__init__(text)
        self.box = box
        self.last = None
        self.rest = 0.0
        self.setCursor(Qt.CursorShape.SizeHorCursor)

    def mousePressEvent(self, event):
        """Нажали на подпись: запомнить, откуда тянут."""
        if event.button() == Qt.MouseButton.LeftButton:
            self.last = event.globalPosition().x()
            self.rest = 0.0

    def mouseMoveEvent(self, event):
        """Тянут: каждые PIXELS_PER_STEP точек — шаг числа. Дробные остатки копим в rest, чтобы медленное движение тоже считалось."""
        if self.last is None:
            return
        x = event.globalPosition().x()
        self.rest += (x - self.last) / PIXELS_PER_STEP
        self.last = x
        whole = int(self.rest)
        if whole:
            self.rest -= whole
            self.box.nudge(whole, event.modifiers())

    def mouseReleaseEvent(self, _e):
        """Отпустили — больше не тянем."""
        self.last = None

    def wheelEvent(self, event):
        """Колесо над подписью — как над полем."""
        self.box.wheelEvent(event)  # поле само решит: без щелчка в него колесо прокручивает панель
