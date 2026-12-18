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
        self.parts = []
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
        parts = [(slot.key, slot.name) for slot in found]
        if parts != self.parts:
            self._build(parts)
        for slot in found:
            editor = self.slots[slot.key]
            editor.base = slot.base
            editor.set_value(mesh_materials.find(self.value, slot.key, slot.name))

    def _build(self, parts):
        """Строка на слот: подпись — имя материала в модели, ключ — его номер (одинаковые имена не сливаются)."""
        while self.column.count():
            widget = self.column.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        self.parts = parts
        self.slots = {}
        for key, name in parts:
            editor = _Slot(Field(name, "file", "", options=("pgmat",)))
            title = QLabel(name)
            editor.attach(self.context)
            editor.edited.connect(lambda file, key=key: self._edit(key, file))
            self.slots[key] = editor
            self.column.addWidget(title)
            self.column.addWidget(editor)

    def _edit(self, key, file):
        """Пусто или тот же, что у модели, — слот снова следует за моделью. Старые записи по имени — на ключи."""
        self.value = {item_key: value for item_key, value in mesh_materials.keyed(self.value, self.parts).items() if item_key != key}
        if file and file != self.slots[key].base:
            self.value[key] = file
        self.edited.emit(dict(self.value))
