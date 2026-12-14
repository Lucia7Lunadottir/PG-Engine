"""Строка «Свойств»: слой и теги объекта."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QLabel, QMenu, QPushButton, QWidget

from ...core import layers
from ...kit import call, tr

EDIT = object()


class LayerRow(QWidget):
    edited = pyqtSignal(str, object)        # "layer" или "tags" и новое значение
    settings_wanted = pyqtSignal()

    def __init__(self, project):
        super().__init__()
        self.project = project
        self.value = layers.USUAL
        self.mine = []
        row, self.box, self.tags = QHBoxLayout(self), QComboBox(), QPushButton()
        row.setContentsMargins(12, 0, 12, 10)
        row.setSpacing(8)
        for key, widget in (("layers.layer", self.box), ("layers.tags", self.tags)):
            label = QLabel()
            call(label.setText, tr(key))
            row.addWidget(label)
            row.addWidget(widget, 1)
        self.box.wheelEvent = lambda e: e.ignore()          # прокрутка панели не должна менять слой
        self.box.activated.connect(self._chosen)
        self.tags.clicked.connect(self._menu)

    def show_item(self, item):
        self.value = item.get("layer", layers.USUAL)
        self.mine = list(item.get("tags", ()))
        data = layers.load(self.project)
        self.box.clear()
        for name in dict.fromkeys([*layers.all_layers(data), self.value]):
            self.box.addItem(name, name)
        call(self.box.addItem, tr("layers.edit"), EDIT)
        self.box.setCurrentIndex(self.box.findText(self.value))
        self.tags.setText(", ".join(self.mine) or "—")

    def _chosen(self, index):
        if self.box.itemData(index) is EDIT:
            self.box.setCurrentIndex(self.box.findText(self.value))
            self.settings_wanted.emit()
        else:
            self.edited.emit("layer", self.box.itemText(index))

    def toggle(self, tag, on):
        self.edited.emit("tags", [*(t for t in self.mine if t != tag), *([tag] if on else [])])

    def _menu(self):
        menu = QMenu(self)
        for name in dict.fromkeys([*layers.load(self.project)["tags"], *self.mine]):
            action = menu.addAction(name)
            action.setCheckable(True)
            action.setChecked(name in self.mine)
            action.triggered.connect(lambda on, n=name: self.toggle(n, on))
        menu.addSeparator()
        menu.addAction(str(tr("layers.edit")), self.settings_wanted.emit)
        menu.exec(self.tags.mapToGlobal(self.tags.rect().bottomLeft()))
