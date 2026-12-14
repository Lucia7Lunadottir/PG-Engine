"""Окно «Слои и теги»: списки и таблица, кто с кем сталкивается. Записывается сразу."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QDialog, QHBoxLayout, QInputDialog, QLabel, QListWidget, QListWidgetItem, QPushButton, QVBoxLayout, QWidget

from ..core import layers
from ..kit import call, tr
from ..widgets.framed import framed
from .collision_table import CollisionTable


class NameList(QWidget):
    added = pyqtSignal(str)
    removed = pyqtSignal(str)

    def __init__(self, title, hint):
        super().__init__()
        column, buttons, self.list = QVBoxLayout(self), QHBoxLayout(), framed(QListWidget())
        head = QLabel()
        about = QLabel()
        head.setObjectName("cardTitle")
        about.setObjectName("hint")
        about.setWordWrap(True)
        call(head.setText, tr(title))
        call(about.setText, tr(hint))
        for text, slot in (("＋", self.ask), ("✕", self._remove)):
            button = QPushButton(text)
            button.clicked.connect(lambda _=False, s=slot: s())
            buttons.addWidget(button)
        for widget in (head, about, self.list):
            column.addWidget(widget)
        column.addLayout(buttons)

    def names(self):
        return [self.list.item(i).text() for i in range(self.list.count()) if self.list.item(i).flags() & Qt.ItemFlag.ItemIsSelectable]

    def show_names(self, names, fixed=()):
        """fixed — встроенные (Default): видны серыми, их не убрать и не переименовать."""
        self.list.clear()
        for name in fixed:
            item = QListWidgetItem(name)
            item.setFlags(Qt.ItemFlag.NoItemFlags)
            item.setForeground(self.palette().placeholderText())          # серый: встроенный
            call(item.setToolTip, tr("layers.builtin"))
            self.list.addItem(item)
        self.list.addItems(names)

    def ask(self):
        name, ok = QInputDialog.getText(self, "PG Engine", str(tr("input.bad_name")))
        if ok and layers.valid_name(name, self.names()):
            self.added.emit(name)

    def _remove(self):
        if item := self.list.currentItem():
            self.removed.emit(item.text())


class LayersWindow(QDialog):
    changed = pyqtSignal()

    def __init__(self, project, parent=None):
        super().__init__(parent)
        self.project = project
        self.data = layers.load(project)
        call(self.setWindowTitle, tr("layers.title"))
        self.resize(980, 560)
        self.layer_list = NameList("layers.layers", "layers.layers_hint")
        self.tag_list = NameList("layers.tags", "layers.tags_hint")
        self.table = CollisionTable()
        self.page = QWidget()
        self.table.toggled.connect(lambda a, b, on: self.use(layers.set_collides(self.data, a, b, on)))
        column = QVBoxLayout(self.page)
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("layers.matrix"))
        column.addWidget(title)
        column.addWidget(self.table, 0, Qt.AlignmentFlag.AlignLeft)
        column.addStretch()
        row = QHBoxLayout(self)
        row.setSpacing(18)
        for widget, stretch in ((self.layer_list, 1), (self.tag_list, 1), (self.page, 2)):
            row.addWidget(widget, stretch)
        self.layer_list.added.connect(lambda n: self.use({**self.data, "layers": [*self.data["layers"], n]}))
        self.layer_list.removed.connect(lambda n: self.use(layers.remove_layer(self.data, n)))
        self.tag_list.added.connect(lambda n: self.use({**self.data, "tags": [*self.data["tags"], n]}))
        self.tag_list.removed.connect(lambda n: self.use({**self.data, "tags": [t for t in self.data["tags"] if t != n]}))
        self._show()

    def use(self, data):
        self.data = data
        layers.save(self.project, data)
        self._show()
        self.changed.emit()

    def _show(self):
        self.layer_list.show_names(self.data["layers"], fixed=[layers.USUAL])
        self.tag_list.show_names(self.data["tags"])
        self.table.show_data(self.data)

    @property
    def boxes(self):
        return self.table.boxes
