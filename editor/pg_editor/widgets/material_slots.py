"""Материалы модели: слот на каждый, как список Materials."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QLabel, QVBoxLayout, QWidget

from ..core.assets import mesh_materials
from ..core.schema import Field
from ..kit import tr
from .reference_fields import FileEditor


class _Slot(FileEditor):
    """base — материал самой модели: он виден, пока слот не поменяли."""
    base = ""

    def set_value(self, value):
        super().set_value(value or self.base)
        if not value and not self.base:
            self.button.setText(str(tr("materials.inside")))


class MaterialSlots(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field = field
        self.context = None
        self.value = {}
        self.slots = {}
        self.names = []
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.column.setSpacing(3)

    def label(self):
        return QLabel(str(tr("materials.title")))

    def attach(self, context):
        self.context = context

    def _found(self):
        item = self.context.doc.data["scene"].get(self.context.item_id) if self.context else None
        mesh = (item or {"components": {}})["components"].get("MeshRenderer", {})
        return mesh_materials.slots(self.context.doc, self.context.project, mesh) if mesh else []

    def set_value(self, value):
        self.value = dict(value) if isinstance(value, dict) else {}
        found = self._found()
        if [s.name for s in found] != self.names:
            self._build([s.name for s in found])
        for slot in found:
            editor = self.slots[slot.name]
            editor.base = slot.base
            editor.set_value(self.value.get(slot.name, ""))

    def _build(self, names):
        while self.column.count():
            widget = self.column.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        self.names = names
        self.slots = {}
        for name in names:
            editor = _Slot(Field(name, "file", "", options=("pgmat",)))
            title = QLabel(name)
            editor.attach(self.context)
            editor.edited.connect(lambda file, n=name: self._edit(n, file))
            self.slots[name] = editor
            self.column.addWidget(title)
            self.column.addWidget(editor)

    def _edit(self, name, file):
        """Пусто или тот же, что у модели, — слот снова следует за моделью."""
        self.value = {k: v for k, v in self.value.items() if k != name}
        if file and file != self.slots[name].base:
            self.value[name] = file
        self.edited.emit(dict(self.value))
