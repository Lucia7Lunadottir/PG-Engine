"""Поле-выбор из имён, которые знает документ: группа микшера, действие «Управления». Своё у каждого — только names()."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QLabel, QWidget

from ..core import schema
from ..core.input import input_model


class NameListEditor(QWidget):
    """Список имён; значение, которого в нём уже нет (имя удалили), остаётся видным, чтобы его можно было сменить."""
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.box = _Box()
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.box)
        self.box.activated.connect(lambda row: self.edited.emit(self.box.itemText(row)))

    def attach(self, context):
        self.context = context

    def label(self):
        return QLabel(schema.label(self.field.name))

    def names(self):
        """Какие имена предложить; у каждого вида поля свои."""
        raise NotImplementedError

    def set_value(self, value):
        names = self.names()
        self.box.clear()
        self.box.addItems(names if value in names else [*names, value])
        self.box.setCurrentText(value)


class InputActionEditor(NameListEditor):
    """Действие вкладки «Управление»; пусто — кнопки по умолчанию (TabBar: Q/E и бамперы)."""

    def names(self):
        return ["", *input_model.names(self.context.doc.data["input"])] if self.context else [""]


class _Box(QComboBox):
    def wheelEvent(self, event):
        event.ignore()
