"""Поле «кость»: выбрать из скелета модели, а не вписывать имя по буквам."""
from pathlib import Path

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QDialog, QDialogButtonBox, QHBoxLayout, QLabel, QLineEdit, QPushButton, QTreeWidget, QTreeWidgetItem, QVBoxLayout, QWidget

from ..core import glb, schema
from ..kit import call, tr

ON, OFF = Qt.CheckState.Checked, Qt.CheckState.Unchecked


def split(text):
    return [name for name in (part.strip() for part in text.split(",")) if name]


class BonePicker(QDialog):
    """bones — [(кость, родитель)], родитель раньше ребёнка. several — можно отметить несколько."""
    chosen = pyqtSignal(str)

    def __init__(self, parent, bones, value, several):
        super().__init__(parent)
        self.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        call(self.setWindowTitle, tr("bones.pick"))
        self.resize(420, 600)
        self.several, self.items, now = several, {}, split(value)
        self.search, self.tree = QLineEdit(), QTreeWidget()
        call(self.search.setPlaceholderText, tr("hierarchy.search"))
        self.search.setClearButtonEnabled(True)
        self.search.textChanged.connect(self._filter)
        self.tree.setHeaderHidden(True)
        for name, above in bones:
            item = self.items[name] = QTreeWidgetItem(self.items.get(above, self.tree), [name])
            if several:
                item.setCheckState(0, ON if name in now else OFF)
            elif name in now:
                self.tree.setCurrentItem(item)
        self.foreign = [name for name in now if name not in self.items]        # у этой модели таких нет, но выбор не портим
        self.tree.expandAll()
        self.tree.itemActivated.connect(lambda _i, _c: None if several else self._done())
        buttons = QDialogButtonBox(QDialogButtonBox.StandardButton.Ok | QDialogButtonBox.StandardButton.Cancel)
        buttons.accepted.connect(self._done)
        buttons.rejected.connect(self.reject)
        column = QVBoxLayout(self)
        for widget in (self.search, self.tree, buttons):
            column.addWidget(widget)
        self.search.setFocus()

    def _filter(self, text):
        wanted = text.strip().lower()
        for name, item in self.items.items():
            item.setHidden(True)
        for name, item in self.items.items():
            while item and wanted in name.lower():
                item.setHidden(False)
                item = item.parent()

    def value(self):
        if self.several:
            return ", ".join([*self.foreign, *(name for name, item in self.items.items() if item.checkState(0) == ON)])
        item = self.tree.currentItem()
        return item.text(0) if item else ""

    def _done(self):
        self.chosen.emit(self.value())
        self.accept()


class BoneEditor(QWidget):
    edited = pyqtSignal(object)
    several = False

    def __init__(self, field):
        super().__init__()
        self.field, self.context, self.value, self.picker = field, None, "", None
        self.line, self.button = QLineEdit(), QPushButton("…")
        self.button.setFixedWidth(32)
        self.line.editingFinished.connect(self._typed)
        self.button.clicked.connect(lambda _=False: self.pick())
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.line, 1)
        row.addWidget(self.button)

    def attach(self, context):
        self.context = context

    def label(self):
        return QLabel(schema.label(self.field.name))

    def set_value(self, value):
        self.value = value
        if self.line.text() != value:
            self.line.setText(value)

    def _typed(self):
        if self.line.text() != self.value:
            self.edited.emit(self.line.text())

    def bones(self):
        """Кости модели объекта, а если её нет — ближайшего родителя."""
        scene = self.context.doc.data["scene"] if self.context else {}
        item = scene.get(self.context.item_id) if self.context else None
        while item:
            model = item["components"].get("MeshRenderer", {}).get("Model", "")
            if model and self.context.project:
                try:
                    return glb.bones(Path(self.context.project) / model)
                except (OSError, ValueError):
                    return []
            item = scene.get(item.get("parent"))
        return []

    def pick(self):
        self.picker = BonePicker(self.window(), self.bones(), self.value, self.several)
        self.picker.chosen.connect(self.edited.emit)
        self.picker.show()


class BonesEditor(BoneEditor):
    several = True
