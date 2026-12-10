"""Наборы действий и жесты — верх вкладки «Управление»."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import (QDoubleSpinBox, QHBoxLayout, QInputDialog, QLabel, QListWidget, QSpinBox, QToolButton, QVBoxLayout,
                             QWidget)

from ...core import input_model as model
from ...widgets.safe_combo import SafeCombo
from ...kit import call, tr


class MapList(QWidget):
    """Первая колонка: наборы действий (Игра, Меню…). Щелчок — показать набор, двойной — переименовать, ＋ — новый."""
    chosen = pyqtSignal(str)
    added = pyqtSignal(str)
    renamed = pyqtSignal(str, str)

    def __init__(self):
        super().__init__()
        column, head, self.list = QVBoxLayout(self), QHBoxLayout(), QListWidget()
        column.setContentsMargins(0, 0, 0, 0)
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("input.maps"))
        add = QToolButton()
        add.setText("＋")
        call(add.setToolTip, tr("input.map_add"))
        add.clicked.connect(lambda _=False: self._add())
        head.addWidget(title, 1)
        head.addWidget(add)
        column.addLayout(head)
        column.addWidget(self.list, 1)
        call(self.list.setToolTip, tr("input.map_hint"))
        self.list.itemClicked.connect(lambda item: self.chosen.emit(item.text()))
        self.list.itemDoubleClicked.connect(lambda _item: self._rename())

    def show_maps(self, names, current):
        self.list.blockSignals(True)
        self.list.clear()
        self.list.addItems(names)
        found = self.list.findItems(current, Qt.MatchFlag.MatchExactly)
        if found:
            self.list.setCurrentItem(found[0])
        self.list.blockSignals(False)

    def names(self):
        return [self.list.item(i).text() for i in range(self.list.count())]

    def _ask(self, key, text):
        """Имя набора или None: оно станет словом в C#."""
        name, ok = QInputDialog.getText(self, str(tr(key)), str(tr("input.bad_name")), text=text)
        return name if ok and model.valid_name(name, set(self.names())) else None

    def _add(self):
        if name := self._ask("input.map_add", "Menu"):
            self.added.emit(name)

    def _rename(self):
        if self.list.currentItem() and (name := self._ask("input.map_rename", self.list.currentItem().text())):
            self.renamed.emit(self.list.currentItem().text(), name)


class GestureBar(QWidget):
    """Как нажимать: сразу, держать, коротко, несколько раз."""
    edited = pyqtSignal(dict)           # что поменять в действии; None — убрать

    def __init__(self):
        super().__init__()
        row, self.box, self.time, self.count = QHBoxLayout(self), SafeCombo(), QDoubleSpinBox(), QSpinBox()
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
