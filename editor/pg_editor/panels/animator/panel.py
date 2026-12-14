"""Окно «Аниматор»: контроллер анимаций, как Animator."""
from pathlib import Path

from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QLabel, QPushButton, QSplitter, QToolButton, QVBoxLayout, QWidget

from ...core.anim import controller as ctl, controller_groups as groups
from ...kit import call, tr
from .graph import AnimatorGraph
from .lists import AnimatorLists
from .side import AnimatorSide


class AnimatorPanel(QWidget):
    section = "controllers"
    new_wanted = pyqtSignal()
    open_wanted = pyqtSignal(str)
    list_wanted = pyqtSignal()

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.project = None
        self.key = ""
        self.layer = 0
        self.kind = ""
        self.ids = []
        self.graph = AnimatorGraph()
        self.lists = AnimatorLists()
        self.side = AnimatorSide()
        self.combo = QComboBox()
        self.note = QLabel()
        self.side.context = self
        self.path = QHBoxLayout()
        self.path_shown = None
        split = QSplitter()
        middle = QWidget()
        middle_column = QVBoxLayout()
        middle.setLayout(middle_column)
        middle_column.setContentsMargins(0, 0, 0, 0)
        middle_column.addLayout(self.path)
        middle_column.addWidget(self.graph, 1)
        for widget in (self.lists, middle, self.side):
            split.addWidget(widget)
        split.setSizes([240, 800, 320])
        split.setStretchFactor(1, 1)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addLayout(self._bar())
        column.addWidget(split, 1)
        self.lists.layer_chosen.connect(self._choose_layer)
        self.lists.edited.connect(self._write)
        self.graph.edited.connect(self._write_layer)
        self.side.edited.connect(self._write_layer)
        self.graph.picked.connect(self._pick)
        self.graph.entered.connect(self._show_path)
        doc.changed.connect(lambda s, ids: s == "controllers" and self.key in ids and self.refresh())
        self.refresh()

    def _bar(self):
        row = QHBoxLayout()
        new = QPushButton()
        row.setContentsMargins(8, 5, 8, 5)
        self.combo.setMinimumWidth(240)
        self.combo.activated.connect(lambda i: self.open_wanted.emit(self.combo.itemData(i)))
        call(new.setText, tr("animator.new"))
        new.clicked.connect(self.new_wanted.emit)
        self.note.setObjectName("hint")
        for widget in (self.combo, new, self.note):
            row.addWidget(widget)
        row.addStretch()
        return row

    @property
    def item_id(self):
        return None

    @property
    def controller(self):
        return self.doc.data["controllers"].get(self.key)

    def showEvent(self, e):
        super().showEvent(e)
        self.list_wanted.emit()

    def show_files(self, keys):
        """Контроллеры проекта."""
        self.combo.clear()
        self.combo.addItem("—", "")
        for key in keys:
            self.combo.addItem(Path(key).stem, key)
        self.combo.setCurrentIndex(max(0, self.combo.findData(self.key)))

    def open(self, key):
        self.key = key
        self.layer = 0
        self.kind = ""
        self.ids = []
        self.graph.group = ""
        self.combo.setCurrentIndex(max(0, self.combo.findData(key)))
        self.refresh()
        self.graph.fit()

    def refresh(self):
        controller = self.controller
        self.layer = min(self.layer, len(controller["layers"]) - 1) if controller else 0
        layer = controller["layers"][self.layer] if controller else None
        self.lists.show_controller(controller, self.layer)
        self.graph.show_layer(layer)
        self.side.show_item(controller, layer, self.kind, self.ids)
        self._show_path()
        if not controller:
            call(self.note.setText, tr("animator.empty"))
        self.note.setVisible(not controller)

    def _show_path(self):
        """Где мы: «Base Layer › Air › Fall». По каждому слову можно щёлкнуть."""
        layer = self.controller["layers"][self.layer] if self.controller else None
        names = [(g, layer["groups"][g]["name"] if g else layer["name"]) for g in groups.chain(layer, self.graph.group)] if layer else []
        if names == self.path_shown:
            return
        self.path_shown = names
        while self.path.count():
            if old := self.path.takeAt(0).widget():
                old.hide()
                old.deleteLater()           # не сразу: сигнал мог прийти от неё
        for n, (key, name) in enumerate(names):
            button = QToolButton()
            button.setText(("› " if n else "") + name)
            button.setAutoRaise(True)
            button.clicked.connect(lambda _=False, k=key: self.graph.enter(k))
            self.path.addWidget(button)
        self.path.addStretch()

    def _choose_layer(self, number):
        self.layer = number
        self.kind = ""
        self.ids = []
        self.graph.group = ""
        self.refresh()
        self.graph.fit()

    def _pick(self, kind, ids):
        self.kind = kind
        self.ids = [i for i in ids if i != ctl.ANY]
        controller = self.controller
        self.side.show_item(controller, controller["layers"][self.layer] if controller else None, kind if self.ids else "", self.ids)

    def _write(self, controller):
        if controller and self.controller:
            self.doc.edit("animator.edit", "controllers", {self.key: controller})

    def _write_layer(self, layer):
        if self.controller:
            self._write(ctl.with_layer(self.controller, self.layer, layer))

    def set_mask(self, number, mask):
        self._write(ctl.with_layer(self.controller, number, {**self.controller["layers"][number], "mask": mask}))

    def show_live(self, message):
        """Движок рассказал, что делает аниматор в идущей игре."""
        controller = self.controller
        if controller and self.layer < len(message["layers"]):
            now = message["layers"][self.layer]
            self.graph.show_live(list(controller["layers"][self.layer]["states"]), now["state"], now["next"], now["progress"])
            self.lists.show_live(message["values"])

    def stop_live(self):
        self.graph.show_live([], -1, -1, 0)
        self.lists.shape = None
        self.refresh()
