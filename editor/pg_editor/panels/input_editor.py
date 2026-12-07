"""Вкладка «Управление»: действия игры и чем они вызываются."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import (QComboBox, QHBoxLayout, QLabel, QLineEdit, QListWidget, QListWidgetItem, QMenu, QPushButton,
                             QScrollArea, QVBoxLayout, QWidget)

from ..core import input_model as model
from ..core.document import new_id
from ..kit import call, tr
from .input_head import GestureBar, MapBar
from .input_rows import FOR_TYPE, NEW, make_row

ID = Qt.ItemDataRole.UserRole


class InputEditor(QWidget):
    section = "input"
    shown = pyqtSignal(bool)                # вкладку открыли или закрыли

    def __init__(self, doc):
        super().__init__()
        self.doc, self.current, self.rows, self.pressed = doc, None, [], set()
        self.actions, self.page, self.pads = QListWidget(), QScrollArea(), QLabel()
        self.name, self.type = QLineEdit(), QComboBox()
        self.map, self.maps, self.gesture, self.open_rows = model.FIRST_MAP, MapBar(), GestureBar(), set()
        self._layout()
        self.maps.chosen.connect(self._use_map)
        self.maps.added.connect(self.add)
        self.maps.renamed.connect(self._rename_map)
        self.gesture.edited.connect(lambda values: self._edit(**values))
        self.actions.currentItemChanged.connect(self._choose)
        self.name.editingFinished.connect(self._rename)
        self.type.activated.connect(lambda i: self._edit(type=self.type.itemData(i)))
        doc.changed.connect(lambda section, _ids: section == "input" and self.refresh())
        self.show_gamepads([], [])
        self.refresh()

    def _layout(self):
        self.page.setWidgetResizable(True)
        self.pads.setObjectName("hint")
        self.pads.setWordWrap(True)
        for name in model.TYPES:
            call(self.type.addItem, tr(f"input.type_{name}"), name)
        add, remove, bind = QPushButton(), QPushButton(), QPushButton()
        for button, key, slot in ((add, "input.add", self.add), (remove, "edit.delete", self.remove), (bind, "input.bind", lambda: self._bind_menu(bind))):
            call(button.setText, tr(key))
            button.clicked.connect(lambda _=False, s=slot: s())
        left, right, head, body = QVBoxLayout(), QVBoxLayout(), QHBoxLayout(), QHBoxLayout(self)
        for widget in (self.maps, self.actions, add, remove, self.pads):
            left.addWidget(widget)
        for widget in (self.name, self.type, self.gesture, bind):
            head.addWidget(widget)
        right.addLayout(head)
        right.addWidget(self.page)
        for column, stretch in ((left, 1), (right, 3)):
            column.setSpacing(10)
            body.addLayout(column, stretch)
        body.setContentsMargins(14, 14, 14, 14)
        body.setSpacing(14)

    # --- данные -> экран --------------------------------------------------------
    def refresh(self):
        items, names = self.doc.data["input"], model.maps(self.doc.data["input"])
        if self.current in items:
            self.map = model.map_of(items[self.current])        # отменили правку — показать её набор
        elif self.map not in names:
            self.map = names[0]
        shown = sorted((i for i in items if model.map_of(items[i]) == self.map), key=lambda i: items[i]["order"])
        if self.current not in shown:
            self.current = next(iter(shown), None)
        self.maps.show_maps(names, self.map)
        self.actions.blockSignals(True)
        self.actions.clear()
        for item_id in shown:
            row = QListWidgetItem(items[item_id]["name"], self.actions)
            row.setData(ID, item_id)
            if item_id == self.current:
                self.actions.setCurrentItem(row)
        self.actions.blockSignals(False)
        self._show_action()

    def _show_action(self):
        action = self.doc.data["input"].get(self.current)
        for widget in (self.name, self.type):
            widget.setEnabled(action is not None)
        self.gesture.setVisible(False)
        self.rows, page = [], QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setSpacing(10)
        if action:
            self.name.setText(action["name"])
            self.type.setCurrentIndex(self.type.findData(action["type"]))
            self.gesture.show_action(action)
            for number, binding in enumerate(action["bindings"]):
                row = make_row(binding)
                row.edited.connect(lambda value, n=number: self._set_binding(n, value))
                row.removed.connect(lambda n=number: self._set_binding(n, None))
                row.more.setChecked((self.current, number) in self.open_rows)
                row.opened.connect(lambda on, key=(self.current, number): (self.open_rows.add if on else self.open_rows.discard)(key))
                column.addWidget(row)
                self.rows.append(row)
        column.addStretch()
        old = self.page.takeWidget()
        self.page.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()           # не сразу: сигнал мог прийти от кнопки внутри

    def show_gamepads(self, pads, pressed):
        names = "\n".join(f"🎮 {p['name']} — {p['kind']}" for p in pads)
        buttons = ", ".join(str(tr(f"control.{c.replace('/', '')}")) for c in pressed)
        self.pads.setText((names or str(tr("input.no_pads"))) + (f"\n\n{buttons}" if buttons else ""))
        for control in set(pressed) - self.pressed:
            any(row.hear(control) for row in self.rows)
        self.pressed = set(pressed)

    def showEvent(self, e):
        super().showEvent(e)
        self.shown.emit(True)

    def hideEvent(self, e):
        super().hideEvent(e)
        self.shown.emit(False)

    # --- действия человека -> данные ------------------------------------------------
    def _choose(self, row):
        if row:
            self.current = row.data(ID)
            self._show_action()

    def _edit(self, **values):
        if self.current in self.doc.data["input"]:
            action = {**self.doc.copy("input", self.current), **values}
            self.doc.edit("input.edit", "input", {self.current: {k: v for k, v in action.items() if v is not None}})

    def _names(self):
        return {a["name"] for i, a in self.doc.data["input"].items() if i != self.current}

    def _rename(self):
        action = self.doc.data["input"].get(self.current)
        if action is None or self.name.text() == action["name"]:
            return
        if model.valid_name(self.name.text(), self._names()):
            self._edit(name=self.name.text())
        else:                           # имя станет словом в C#
            self.name.setText(action["name"])
            call(self.name.setToolTip, tr("input.bad_name"))

    def _use_map(self, name):
        self.map, self.current = name, None
        self.refresh()

    def _rename_map(self, old, new):
        items = self.doc.data["input"]
        self.doc.edit("input.map_rename", "input", {i: {**self.doc.copy("input", i), "map": new} for i in items if model.map_of(items[i]) == old})

    def _set_binding(self, number, value):
        bindings = self.doc.copy("input", self.current)["bindings"]
        if value is None:               # номера сдвинулись
            self.open_rows = {key for key in self.open_rows if key[0] != self.current}
        bindings[number:number + 1] = [value] if value else []
        self._edit(bindings=bindings)

    def add(self, to_map=""):
        """Новое действие; набор появляется вместе с первым своим действием."""
        taken, number = {a["name"] for a in self.doc.data["input"].values()}, 1
        while f"Action{number}" in taken:
            number += 1
        item_id = self.current = new_id()
        self.doc.edit("input.add", "input", {item_id: {"name": f"Action{number}", "type": "Button", "map": to_map or self.map, "bindings": [],
                                                      "order": self.doc.next_order("input")}})

    def remove(self):
        if self.current:
            self.doc.edit("edit.delete", "input", {self.current: None})

    def add_binding(self, key):
        self._edit(bindings=self.doc.copy("input", self.current)["bindings"] + [dict(NEW[key])])

    def _bind_menu(self, button):
        if self.current:
            menu = QMenu(self)
            for key in FOR_TYPE[self.doc.data["input"][self.current]["type"]]:
                menu.addAction(str(tr(key)), lambda k=key: self.add_binding(k))
            menu.exec(button.mapToGlobal(button.rect().bottomLeft()))
