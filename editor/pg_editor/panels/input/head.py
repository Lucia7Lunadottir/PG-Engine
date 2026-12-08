"""Наборы действий и жесты — верх вкладки «Управление»."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QComboBox, QDoubleSpinBox, QHBoxLayout, QInputDialog, QSpinBox, QToolButton, QWidget

from ...core import input_model as model
from ...kit import call, tr


class MapBar(QWidget):
    """Какой набор действий показан: Игра, Меню…"""
    chosen = pyqtSignal(str)
    added = pyqtSignal(str)
    renamed = pyqtSignal(str, str)

    def __init__(self):
        super().__init__()
        row, self.box = QHBoxLayout(self), QComboBox()
        row.setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.box, 1)
        self.box.activated.connect(lambda i: self.chosen.emit(self.box.itemText(i)))
        for text, key, slot in (("✎", "input.map_rename", self._rename), ("＋", "input.map_add", self._add)):
            button = QToolButton()
            button.setText(text)
            call(button.setToolTip, tr(key))
            button.clicked.connect(lambda _=False, s=slot: s())
            row.addWidget(button)
        call(self.box.setToolTip, tr("input.map_hint"))

    def show_maps(self, names, current):
        self.box.clear()
        self.box.addItems(names)
        self.box.setCurrentText(current)

    def _ask(self, key, text):
        """Имя нового набора или None: оно станет словом в C#."""
        name, ok = QInputDialog.getText(self, str(tr(key)), str(tr("input.bad_name")), text=text)
        taken = {self.box.itemText(i) for i in range(self.box.count())}
        return name if ok and model.valid_name(name, taken) else None

    def _add(self):
        if name := self._ask("input.map_add", "Menu"):
            self.added.emit(name)

    def _rename(self):
        if self.box.count() and (name := self._ask("input.map_rename", self.box.currentText())):
            self.renamed.emit(self.box.currentText(), name)


class GestureBar(QWidget):
    """Как нажимать: сразу, держать, коротко, несколько раз."""
    edited = pyqtSignal(dict)           # что поменять в действии; None — убрать

    def __init__(self):
        super().__init__()
        row, self.box, self.time, self.count = QHBoxLayout(self), QComboBox(), QDoubleSpinBox(), QSpinBox()
        row.setContentsMargins(0, 0, 0, 0)
        for name in model.GESTURES:
            call(self.box.addItem, tr(f"input.gesture_{name}"), name)
        self.time.setRange(.05, 10)
        self.time.setSingleStep(.05)
        self.count.setRange(2, 10)
        for spin, key in ((self.time, "input.gesture_time"), (self.count, "input.gesture_count")):
            spin.setKeyboardTracking(False)
            spin.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
            call(spin.setToolTip, tr(key))
        self.box.activated.connect(lambda i: self._choose(self.box.itemData(i)))
        self.time.valueChanged.connect(lambda v: self.edited.emit({"time": round(v, 2)}))
        self.count.valueChanged.connect(lambda v: self.edited.emit({"count": v}))
        for widget in (self.box, self.time, self.count):
            row.addWidget(widget)

    def _choose(self, name):
        plain = name == "Press"
        self.edited.emit({"interaction": None if plain else name, "time": None if plain else model.GESTURES[name], "count": 2 if name == "MultiTap" else None})

    def show_action(self, action):
        name = action.get("interaction", "Press")
        self.setVisible(action["type"] == "Button")
        for widget in (self.box, self.time, self.count):
            widget.blockSignals(True)
        self.box.setCurrentIndex(max(0, self.box.findData(name)))
        self.time.setValue(float(action.get("time", model.GESTURES.get(name) or .4)))
        self.count.setValue(int(action.get("count", 2)))
        for widget in (self.box, self.time, self.count):
            widget.blockSignals(False)
        self.time.setVisible(name != "Press")
        self.count.setVisible(name == "MultiTap")
