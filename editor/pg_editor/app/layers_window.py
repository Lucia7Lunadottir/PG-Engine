"""Окно «Слои и теги»: списки и таблица, кто с кем сталкивается. Записывается сразу."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QDialog, QGridLayout, QHBoxLayout, QInputDialog, QLabel, QListWidget, QPushButton, QScrollArea, QVBoxLayout, QWidget

from ..core import layers
from ..kit import call, tr


class NameList(QWidget):
    added = pyqtSignal(str)
    removed = pyqtSignal(str)

    def __init__(self, title, hint):
        super().__init__()
        column, buttons, self.list = QVBoxLayout(self), QHBoxLayout(), QListWidget()
        head, about = QLabel(), QLabel()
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
        return [self.list.item(i).text() for i in range(self.list.count())]

    def show_names(self, names):
        self.list.clear()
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
        self.project, self.data, self.boxes = project, layers.load(project), {}
        call(self.setWindowTitle, tr("layers.title"))
        self.resize(980, 560)
        self.layer_list, self.tag_list, self.page = NameList("layers.layers", "layers.layers_hint"), NameList("layers.tags", "layers.tags_hint"), QScrollArea()
        self.page.setWidgetResizable(True)
        row = QHBoxLayout(self)
        for widget, stretch in ((self.layer_list, 1), (self.tag_list, 1), (self.page, 3)):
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
        self.layer_list.show_names(self.data["layers"])
        self.tag_list.show_names(self.data["tags"])
        names, page = layers.all_layers(self.data), QWidget()
        page.setObjectName("inspectorPage")
        column, grid = QVBoxLayout(page), QGridLayout()
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("layers.matrix"))
        column.addWidget(title)
        column.addLayout(grid)
        column.addStretch()
        self.boxes = {}
        for y, a in enumerate(names):
            grid.addWidget(QLabel(a), y + 1, 0)
            for x, b in enumerate(reversed(names[y:])):
                if y == 0:
                    grid.addWidget(QLabel(b), 0, x + 1, Qt.AlignmentFlag.AlignHCenter)
                box = QCheckBox()
                box.setChecked(layers.collides(self.data, a, b))
                box.setToolTip(f"{a} + {b}")
                box.clicked.connect(lambda on, p=(a, b): self.use(layers.set_collides(self.data, *p, on)))
                grid.addWidget(box, y + 1, x + 1, Qt.AlignmentFlag.AlignHCenter)
                self.boxes[a, b] = box
        grid.setColumnStretch(len(names) + 1, 1)
        old = self.page.takeWidget()
        self.page.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()           # не сразу: сигнал мог прийти от галочки внутри
