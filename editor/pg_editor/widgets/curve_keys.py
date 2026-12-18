"""Кривая точно (её 12.12: «Curves неудобный, нельзя настроить плотно»): под полоской — «Время» и «Значение» выбранной
точки, теми же полями-числами, что везде в «Свойствах» (тянуть за подпись или ввести), и «Развернуть» — та же кривая
в большом окне. Как в новых «Свойствах» (engine/src/PG.Editor/Inspector/KeyStrips.cs)."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QDialog, QHBoxLayout, QPushButton, QVBoxLayout, QWidget

from ..core import ramps
from ..kit import call, tr
from .number_box import DragLabel, FloatBox


class KeyNumbers(QWidget):
    """Числа выбранной точки кривой strip; «Развернуть» просит большое окно."""
    expand = pyqtSignal()

    def __init__(self, strip, can_expand=True):
        super().__init__()
        self.strip, row = strip, QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.setSpacing(6)
        self.time = FloatBox(0, 1)
        self.value = FloatBox(-1e6, 1e6)
        self.time.setSingleStep(.01)
        for key, box in (("ramp.time", self.time), ("ramp.value", self.value)):
            row.addWidget(DragLabel(str(tr(key)), box))
            row.addWidget(box, 1)
        self.time.valueChanged.connect(lambda time_value: self._move(time=time_value))
        self.value.valueChanged.connect(lambda number: self._move(value=number))
        if can_expand:
            wide = QPushButton()
            call(wide.setText, tr("ramp.expand"))
            wide.clicked.connect(self.expand)
            row.addWidget(wide)
        strip.chosen_changed.connect(self.show_chosen)

    def show_chosen(self):
        if not self.strip.keys:
            return
        time, value = self.strip.keys[min(self.strip.chosen, len(self.strip.keys) - 1)]
        for box, number in ((self.time, time), (self.value, value)):
            box.blockSignals(True)
            box.setValue(number)
            box.blockSignals(False)

    def _move(self, time=None, value=None):
        chosen_key = self.strip.chosen
        keys = self.strip.keys
        if keys:
            self.strip._set(ramps.move(keys, chosen_key, keys[chosen_key][0] if time is None else time, value))
            self.show_chosen()                  # время могло упереться в соседей


class CurveWindow(QDialog):
    """Та же кривая крупно: правки сразу уходят в поле, из которого открыли."""

    def __init__(self, parent, strip_type, keys, title):
        super().__init__(parent)
        self.setWindowTitle(title)
        self.resize(640, 420)
        self.strip = strip_type(320)
        self.numbers = KeyNumbers(self.strip, can_expand=False)
        column = QVBoxLayout(self)
        column.addWidget(self.strip, 1)
        column.addWidget(self.numbers)
        self.strip.show_keys(keys)
        self.numbers.show_chosen()
