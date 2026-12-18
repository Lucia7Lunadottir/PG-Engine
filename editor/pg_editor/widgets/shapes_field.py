"""Мимика: ползунок на каждую фигуру модели."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QGridLayout, QLabel, QWidget

from ..core import field_choices
from ..kit import tr
from .safe_slider import SafeSlider


class ShapesEditor(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.value = {}
        self.sliders = {}
        self.source = None
        self.grid = QGridLayout(self)
        self.grid.setContentsMargins(0, 0, 0, 0)
        self.grid.setVerticalSpacing(4)

    def label(self):
        return QLabel("")

    def attach(self, context):
        self.context = context

    def _names(self):
        """Фигуры модели выделенного объекта."""
        item = self.context.doc.data["scene"].get(self.context.item_id) if self.context else None
        model = (item or {"components": {}})["components"].get("MeshRenderer", {}).get("Model", "")
        if not model or not self.context.project:
            return None, []
        return model, field_choices.shapes_of(self.context.doc.data["scene"], self.context.item_id, self.context.project)

    def set_value(self, value):
        self.value = dict(value) if isinstance(value, dict) else {}
        source, names = self._names()
        if self.source != (source, names):
            self.source = source, names
            self._build(names)
        for name, slider in self.sliders.items():
            slider.blockSignals(True)
            slider.setValue(round(float(self.value.get(name, 0)) * 100))
            slider.blockSignals(False)

    def _build(self, names):
        while self.grid.count():
            widget = self.grid.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        self.sliders = {}
        if not names:
            self.grid.addWidget(QLabel(str(tr("shapes.none"))), 0, 0)
        for row, name in enumerate(names):
            slider = self.sliders[name] = SafeSlider(Qt.Orientation.Horizontal)
            slider.setRange(0, 100)
            slider.valueChanged.connect(lambda number, name=name: self._edit(name, number / 100))
            self.grid.addWidget(QLabel(name), row, 0)
            self.grid.addWidget(slider, row, 1)

    def _edit(self, name, value):
        self.value = {**self.value, name: value}
        if not value:
            del self.value[name]
        self.edited.emit(dict(self.value))
