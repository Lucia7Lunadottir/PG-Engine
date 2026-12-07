"""Вкладка «Управление»: действия игры и чем они вызываются."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import (QComboBox, QHBoxLayout, QLabel, QLineEdit, QListWidget, QListWidgetItem, QMenu, QPushButton,
                             QScrollArea, QVBoxLayout, QWidget)

from ..core import input_model as model
from ..core.document import new_id
from ..kit import call, tr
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
        self._layout()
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
        for widget in (self.actions, add, remove, self.pads):
            left.addWidget(widget)
        for widget in (self.name, self.type, bind):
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
        items = self.doc.data["input"]
        if self.current not in items:
            self.current = next(iter(sorted(items, key=lambda i: items[i]["order"])), None)
        self.actions.blockSignals(True)
        self.actions.clear()
        for item_id in sorted(items, key=lambda i: items[i]["order"]):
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
        self.rows, page = [], QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setSpacing(10)
        if action:
            self.name.setText(action["name"])
            self.type.setCurrentIndex(self.type.findData(action["type"]))
            for number, binding in enumerate(action["bindings"]):
                row = make_row(binding)
                row.edited.connect(lambda value, n=number: self._set_binding(n, value))
                row.removed.connect(lambda n=number: self._set_binding(n, None))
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
            self.doc.edit("input.edit", "input", {self.current: {**self.doc.copy("input", self.current), **values}})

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

    def _set_binding(self, number, value):
        bindings = self.doc.copy("input", self.current)["bindings"]
        bindings[number:number + 1] = [value] if value else []
        self._edit(bindings=bindings)

    def add(self):
        taken, number = {a["name"] for a in self.doc.data["input"].values()}, 1
        while f"Action{number}" in taken:
            number += 1
        item_id = self.current = new_id()
        self.doc.edit("input.add", "input", {item_id: {"name": f"Action{number}", "type": "Button", "bindings": [],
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
