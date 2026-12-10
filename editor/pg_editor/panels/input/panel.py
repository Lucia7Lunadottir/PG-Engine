"""Вкладка «Управление» в три колонки: наборы действий → действия с привязками → свойства выбранного."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtGui import QFont
from PyQt6.QtWidgets import (QFormLayout, QHBoxLayout, QLabel, QLineEdit, QMenu, QScrollArea, QToolButton, QTreeWidget,
                             QTreeWidgetItem, QVBoxLayout, QWidget)

from ...core import input_model as model
from ...core.document import new_id
from ...widgets.safe_combo import SafeCombo
from ...kit import call, tr
from .head import GestureBar, MapList
from .rows import FOR_TYPE, NEW, make_row

ACTION, BINDING = Qt.ItemDataRole.UserRole, Qt.ItemDataRole.UserRole + 1    # id действия; номер привязки (у действия — None)


def binding_title(binding):
    """Как привязку назвать в дереве: «Space», «W / S / A / D», «Нижняя (A / ✕)»."""
    def one(path):
        if not path:
            return str(tr("input.press"))
        name = str(tr(f"control.{path.replace('/', '')}"))
        return name if not name.startswith("control.") else path.split("/")[-1]
    if binding["kind"] == "keys":
        return " / ".join(one(binding[side]) for side in ("up", "down", "left", "right") if side in binding)
    return one(binding.get("path", ""))


class InputEditor(QWidget):
    section = "input"
    shown = pyqtSignal(bool)                # вкладку открыли или закрыли

    def __init__(self, doc):
        super().__init__()
        self.doc, self.current, self.binding, self.rows, self.pressed = doc, None, None, [], set()
        self.tree, self.page, self.pads = QTreeWidget(), QScrollArea(), QLabel()
        self.name, self.type = QLineEdit(), SafeCombo()
        self.map, self.maps, self.gesture, self.open_rows = model.FIRST_MAP, MapList(), GestureBar(), set()
        self._layout()
        self.maps.chosen.connect(self._use_map)
        self.maps.added.connect(self.add)
        self.maps.renamed.connect(self._rename_map)
        self.gesture.edited.connect(lambda values: self._edit(**values))
        self.tree.currentItemChanged.connect(self._choose)
        self.tree.customContextMenuRequested.connect(self._menu)
        self.name.editingFinished.connect(self._rename)
        self.type.activated.connect(lambda i: self._edit(type=self.type.itemData(i)))
        doc.changed.connect(lambda section, _ids: section == "input" and self.refresh())
        self.show_gamepads([], [])
        self.refresh()

    # --- три колонки -------------------------------------------------------------------
    def _layout(self):
        body = QHBoxLayout(self)
        body.setContentsMargins(14, 14, 14, 14)
        body.setSpacing(14)
        first = QVBoxLayout()
        first.addWidget(self.maps, 1)
        self.pads.setObjectName("hint")
        self.pads.setWordWrap(True)
        first.addWidget(self.pads)
        body.addLayout(first, 2)
        body.addLayout(self._actions_column(), 3)
        body.addLayout(self._properties_column(), 4)

    def _actions_column(self):
        column, head = QVBoxLayout(), QHBoxLayout()
        title, add = QLabel(), QToolButton()
        title.setObjectName("cardTitle")
        call(title.setText, tr("input.actions"))
        add.setText("＋")
        call(add.setToolTip, tr("input.add"))
        add.clicked.connect(lambda _=False: self.add())
        head.addWidget(title, 1)
        head.addWidget(add)
        self.tree.setHeaderHidden(True)
        self.tree.setContextMenuPolicy(Qt.ContextMenuPolicy.CustomContextMenu)
        self.tree.setIndentation(18)
        column.addLayout(head)
        column.addWidget(self.tree, 1)
        return column

    def _properties_column(self):
        column, form, self.form_box = QVBoxLayout(), QFormLayout(), QWidget()
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("input.properties"))
        for name in model.TYPES:
            call(self.type.addItem, tr(f"input.type_{name}"), name)
        for key, widget in (("input.name", self.name), ("input.type", self.type), ("input.gesture", self.gesture)):
            label = QLabel()
            call(label.setText, tr(key))
            form.addRow(label, widget)
        self.form_box.setLayout(form)
        self.form = form
        self.bind = QToolButton()
        call(self.bind.setText, tr("input.bind"))
        self.bind.clicked.connect(lambda _=False: self._bind_menu(self.bind))
        self.page.setWidgetResizable(True)
        column.addWidget(title)
        column.addWidget(self.form_box)
        column.addWidget(self.bind, 0, Qt.AlignmentFlag.AlignLeft)
        column.addWidget(self.page, 1)
        return column

    # --- данные -> экран --------------------------------------------------------
    def refresh(self):
        items, names = self.doc.data["input"], model.maps(self.doc.data["input"])
        if self.current in items:
            self.map = model.map_of(items[self.current])        # отменили правку — показать её набор
        elif self.map not in names:
            self.map = names[0]
        shown = sorted((i for i in items if model.map_of(items[i]) == self.map), key=lambda i: items[i]["order"])
        if self.current not in shown:
            self.current, self.binding = next(iter(shown), None), None
        if self.current and self.binding is not None and self.binding >= len(items[self.current]["bindings"]):
            self.binding = None                                 # привязку убрали
        self.maps.show_maps(names, self.map)
        self.tree.blockSignals(True)
        self.tree.clear()
        bold = QFont(self.tree.font())
        bold.setBold(True)
        for item_id in shown:
            top = QTreeWidgetItem(self.tree, [items[item_id]["name"]])
            top.setData(0, ACTION, item_id)
            top.setFont(0, bold)
            for number, binding in enumerate(items[item_id]["bindings"]):
                row = QTreeWidgetItem(top, [binding_title(binding)])
                row.setData(0, ACTION, item_id)
                row.setData(0, BINDING, number)
                if item_id == self.current and number == self.binding:
                    self.tree.setCurrentItem(row)
            top.setExpanded(True)
            if item_id == self.current and self.binding is None:
                self.tree.setCurrentItem(top)
        self.tree.blockSignals(False)
        self._show_selected()

    def _show_selected(self):
        """Третья колонка: выбрано действие — его имя, тип, жест и все привязки; привязка — только она."""
        action = self.doc.data["input"].get(self.current)
        on_action = action is not None and self.binding is None
        for widget in (self.name, self.type):
            widget.setEnabled(action is not None)
        self.form_box.setVisible(action is None or on_action)
        self.bind.setVisible(on_action)
        self.rows, page = [], QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setSpacing(10)
        if action:
            self.name.setText(action["name"])
            self.type.setCurrentIndex(self.type.findData(action["type"]))
            self.gesture.show_action(action)
            self.form.setRowVisible(self.gesture, action["type"] == "Button")
            numbers = range(len(action["bindings"])) if on_action else [self.binding]
            for number in numbers:
                row = make_row(action["bindings"][number], action["type"])
                row.edited.connect(lambda value, n=number: self._set_binding(n, value))
                row.removed.connect(lambda n=number: self._set_binding(n, None))
                row.more.setChecked((self.current, number) in self.open_rows or not on_action)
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
    def choose(self, action_id, binding=None):
        """Выбрать действие или его привязку (номер), как щелчком в дереве."""
        self.current, self.binding = action_id, binding
        self.refresh()

    def _choose(self, item):
        if item:
            self.current, self.binding = item.data(0, ACTION), item.data(0, BINDING)
            self._show_selected()

    def _menu(self, at):
        item = self.tree.itemAt(at)
        if item is None:
            return
        self._choose(item)
        menu = QMenu(self)
        if self.binding is None:
            add = menu.addMenu(str(tr("input.bind")))
            for key in FOR_TYPE[self.doc.data["input"][self.current]["type"]]:
                add.addAction(str(tr(key)), lambda k=key: self.add_binding(k))
            menu.addAction(str(tr("edit.delete")), self.remove)
        else:
            menu.addAction(str(tr("edit.delete")), lambda n=self.binding: self._set_binding(n, None))
        menu.exec(self.tree.viewport().mapToGlobal(at))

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
        self.map, self.current, self.binding = name, None, None
        self.refresh()

    def _rename_map(self, old, new):
        items = self.doc.data["input"]
        self.doc.edit("input.map_rename", "input", {i: {**self.doc.copy("input", i), "map": new} for i in items if model.map_of(items[i]) == old})

    def _set_binding(self, number, value):
        bindings = self.doc.copy("input", self.current)["bindings"]
        if value is None:               # номера сдвинулись
            self.open_rows = {key for key in self.open_rows if key[0] != self.current}
            self.binding = None
        bindings[number:number + 1] = [value] if value else []
        self._edit(bindings=bindings)

    def add(self, to_map=""):
        """Новое действие; набор появляется вместе с первым своим действием."""
        taken, number = {a["name"] for a in self.doc.data["input"].values()}, 1
        while f"Action{number}" in taken:
            number += 1
        item_id = self.current = new_id()
        self.binding = None
        self.doc.edit("input.add", "input", {item_id: {"name": f"Action{number}", "type": "Button", "map": to_map or self.map, "bindings": [],
                                                      "order": self.doc.next_order("input")}})

    def remove(self):
        if self.current:
            self.doc.edit("edit.delete", "input", {self.current: None})

    def add_binding(self, key):
        self.binding = len(self.doc.data["input"][self.current]["bindings"])          # новую сразу видно в свойствах
        self._edit(bindings=self.doc.copy("input", self.current)["bindings"] + [dict(NEW[key])])

    def _bind_menu(self, button):
        if self.current:
            menu = QMenu(self)
            for key in FOR_TYPE[self.doc.data["input"][self.current]["type"]]:
                menu.addAction(str(tr(key)), lambda k=key: self.add_binding(k))
            menu.exec(button.mapToGlobal(button.rect().bottomLeft()))
