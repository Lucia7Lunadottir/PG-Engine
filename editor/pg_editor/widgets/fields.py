"""Редакторы значений для инспектора. Новый вид поля = новый класс + запись в EDITORS.

У каждого редактора одинаковый интерфейс: set_value(value) и сигнал edited(value).
"""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import (QCheckBox, QColorDialog, QComboBox, QDoubleSpinBox, QHBoxLayout,
                             QLineEdit, QPushButton, QSpinBox, QWidget)


class _NoWheel:
    """Прокрутка панели колесом не должна случайно менять числа."""
    def wheelEvent(self, event):
        if self.hasFocus():
            super().wheelEvent(event)
        else:
            event.ignore()


class _Double(_NoWheel, QDoubleSpinBox):
    def textFromValue(self, value):
        text = super().textFromValue(value)
        point = self.locale().decimalPoint()
        return text.rstrip("0").rstrip(point) if point in text else text


class _Int(_NoWheel, QSpinBox):
    pass


class _Combo(_NoWheel, QComboBox):
    pass


class FieldEditor(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.row = QHBoxLayout(self)
        self.row.setContentsMargins(0, 0, 0, 0)
        self.row.setSpacing(6)
        self.build()

    def build(self):
        raise NotImplementedError

    def set_value(self, value):
        raise NotImplementedError

    def number(self, kind=_Double):
        box = kind()
        box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        box.setKeyboardTracking(False)          # «12.5» — одна правка, а не четыре
        if kind is _Double:
            box.setDecimals(4)
            box.setSingleStep(0.1)
        low, high = self.field.min, self.field.max
        box.setRange(int(low), int(high)) if kind is _Int else box.setRange(low, high)
        box.setButtonSymbols(box.ButtonSymbols.NoButtons)
        box.setMinimumWidth(46)
        self.row.addWidget(box, 1)
        return box


class FloatEditor(FieldEditor):
    box_type = _Double

    def build(self):
        self.box = self.number(self.box_type)
        self.box.valueChanged.connect(self.edited.emit)

    def set_value(self, value):
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)


class IntEditor(FloatEditor):
    box_type = _Int


class Vec3Editor(FieldEditor):
    def build(self):
        self.value = [0, 0, 0]
        self.boxes = []
        for axis in "XYZ":
            box = self.number()
            box.setPrefix(axis + " ")
            box.setProperty("axis", axis)
            box.valueChanged.connect(lambda v, i=len(self.boxes): self._edit(i, v))
            self.boxes.append(box)

    def _edit(self, index, number):
        # остальные оси берём из данных: поле показывает их округлёнными
        self.value[index] = number
        self.edited.emit(list(self.value))

    def set_value(self, value):
        self.value = list(value)
        for box, number in zip(self.boxes, value):
            box.blockSignals(True)
            box.setValue(number)
            box.blockSignals(False)


class BoolEditor(FieldEditor):
    def build(self):
        self.box = QCheckBox()
        self.box.clicked.connect(self.edited.emit)
        self.row.addWidget(self.box)
        self.row.addStretch()

    def set_value(self, value):
        self.box.setChecked(value)


class StrEditor(FieldEditor):
    def build(self):
        self.box = QLineEdit()
        self.box.editingFinished.connect(self._finish)
        self.row.addWidget(self.box)
        self.old = ""

    def _finish(self):
        if self.box.text() != self.old:
            self.old = self.box.text()
            self.edited.emit(self.old)

    def set_value(self, value):
        if value != self.old or not self.box.hasFocus():
            self.old = value
            self.box.setText(value)


class EnumEditor(FieldEditor):
    def build(self):
        self.box = _Combo()
        self.box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        self.box.addItems(self.field.options)
        self.box.textActivated.connect(self.edited.emit)
        self.row.addWidget(self.box)

    def set_value(self, value):
        self.box.setCurrentIndex(self.box.findText(value))


class ColorEditor(FieldEditor):
    def build(self):
        self.button = QPushButton()
        self.button.clicked.connect(self._pick)
        self.row.addWidget(self.button)
        self.value = "#ffffff"

    def _pick(self):
        color = QColorDialog.getColor(QColor(self.value), self.window())
        if color.isValid():
            self.edited.emit(color.name())

    def set_value(self, value):
        self.value = value
        dark = QColor(value).lightnessF() < .55
        self.button.setText(value)
        self.button.setStyleSheet(f"background: {QColor(value).name()}; color: {'white' if dark else 'black'};")


EDITORS = {"float": FloatEditor, "int": IntEditor, "vec3": Vec3Editor, "bool": BoolEditor,
           "str": StrEditor, "enum": EnumEditor, "color": ColorEditor}
