"""Поле числа и выпадающий список: сразу со значением и обработчиком."""
from PyQt6.QtWidgets import QComboBox

from .number_box import FloatBox


def number(value, changed, low=-1000.0, high=1000.0):
    box = FloatBox(low, high)
    box.setValue(value)
    box.valueChanged.connect(changed)
    return box


def choice(options, value, changed):
    box = QComboBox()
    box.addItems(options)
    if value not in options:
        box.insertItem(0, value)
    box.setCurrentText(value)
    box.textActivated.connect(changed)
    return box
