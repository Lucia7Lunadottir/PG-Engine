"""Редакторы значений для инспектора. Новый вид поля = новый класс + запись в EDITORS.

У каждого редактора одинаковый интерфейс: set_value(value) и сигнал edited(value).
"""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtGui import QColor
from PyQt6.QtWidgets import (QCheckBox, QColorDialog, QComboBox, QHBoxLayout, QLabel, QLineEdit, QPushButton, QSlider, QWidget)

from ..core import schema
from .shapes_field import ShapesEditor
from .reference_fields import ClipEditor, EntityEditor, FileEditor
from .number_box import DragLabel, FloatBox, IntBox


SLIDER_STEPS = 1000


class _Combo(QComboBox):
    """Прокрутка панели колесом не должна случайно менять выбор."""

    def wheelEvent(self, event):
        event.ignore()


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

    def attach(self, context):
        """Редактор поставили в «Свойства»: context знает документ (doc) и папку проекта (project)."""

    def set_value(self, value):
        raise NotImplementedError

    def label(self):
        """Подпись поля слева."""
        return QLabel(schema.label(self.field.name))


class FloatEditor(FieldEditor):
    box_type = FloatBox

    def build(self):
        self.box = self.box_type(self.field.min, self.field.max)
        self.box.valueChanged.connect(self._changed)
        self.slider = QSlider(Qt.Orientation.Horizontal) if self.field.slider or (self.field.min, self.field.max) == (0, 1) else None
        if self.slider:
            self.slider.setRange(0, SLIDER_STEPS)
            self.slider.valueChanged.connect(lambda v: self.box.setValue(self.box.kind(self.field.min + (self.field.max - self.field.min) * v / SLIDER_STEPS)))
            self.row.addWidget(self.slider, 2)
        self.row.addWidget(self.box, 1)

    def _changed(self, value):
        self._place_slider(value)
        self.edited.emit(value)

    def _place_slider(self, value):
        if self.slider:
            self.slider.blockSignals(True)
            self.slider.setValue(round((value - self.field.min) / ((self.field.max - self.field.min) or 1) * SLIDER_STEPS))
            self.slider.blockSignals(False)

    def label(self):
        return DragLabel(schema.label(self.field.name), self.box)

    def set_value(self, value):
        self.box.blockSignals(True)
        self.box.setValue(value)
        self.box.blockSignals(False)
        self._place_slider(value)


class IntEditor(FloatEditor):
    box_type = IntBox


class Vec3Editor(FieldEditor):
    def build(self):
        self.value, self.boxes = [0, 0, 0], []
        for i, axis in enumerate("XYZ"):
            box = FloatBox(self.field.min, self.field.max)
            box.setDecimals(3)
            box.setMinimumWidth(38)
            box.setProperty("axis", axis)
            box.valueChanged.connect(lambda v, n=i: self._edit(n, v))
            label = DragLabel(axis, box)
            label.setObjectName("axis")
            self.row.addWidget(label)
            self.row.addWidget(box, 1)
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
           "str": StrEditor, "enum": EnumEditor, "color": ColorEditor, "file": FileEditor, "clip": ClipEditor, "shapes": ShapesEditor, "entity": EntityEditor}
