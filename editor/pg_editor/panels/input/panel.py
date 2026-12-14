"""Вкладка «Управление» в три колонки, как на её снимках 10.12: наборы действий → действия деревом с назначениями и их
частями, у каждого действия «＋» → свойства выбранного (действия или назначения). Правки — через Document.edit (Ctrl+Z)."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QHBoxLayout, QLabel, QScrollArea, QStackedWidget, QToolButton, QVBoxLayout, QWidget

from ...core.input import input_bindings as kinds
from ...core.input import input_model as model
from ...core.document import new_id
from ...kit import call, tr
from .head import MapList
from .props import ActionProps, BindingProps
from .tree import ActionTree


def _title(key):
    label = QLabel()
    label.setObjectName("cardTitle")
    call(label.setText, tr(key))
    return label


class InputEditor(QWidget):
    section = "input"
    shown = pyqtSignal(bool)                # вкладку открыли или закрыли

    def __init__(self, doc):
        super().__init__()
        self.doc = doc
        self.map = model.FIRST_MAP
        self.where = (None, None, None)
        self.pressed = set()
        self.maps = MapList()
        self.tree = ActionTree()
        self.pads = QLabel()
        self.action_props = ActionProps()
        self.binding_props = BindingProps()
        self.props = QStackedWidget()
        self._layout()
        self.maps.chosen.connect(self._use_map)
        self.maps.added.connect(self.add)
        self.maps.renamed.connect(self._rename_map)
        self.tree.chosen.connect(self._choose)
        self.tree.add_wanted.connect(self.add_binding)
        self.tree.remove_wanted.connect(self._remove)
        self.action_props.edited.connect(lambda values: self._edit(**values))
        self.action_props.renamed.connect(self._rename)
        self.binding_props.edited.connect(lambda binding: self._set_binding(self.where[1], binding))
        doc.changed.connect(lambda section, _ids: section == "input" and self.refresh())
        self.show_gamepads([], [])
        self.refresh()

    @property
    def current(self):
        return self.where[0]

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
        middle = QVBoxLayout()
        head = QHBoxLayout()
        add = QToolButton()
        add.setText("＋")
        call(add.setToolTip, tr("input.add"))
        add.clicked.connect(lambda _=False: self.add())
        head.addWidget(_title("input.actions"), 1)
        head.addWidget(add)
        middle.addLayout(head)
        middle.addWidget(self.tree, 1)
        body.addLayout(middle, 4)
        body.addLayout(self._properties(), 4)

    def _properties(self):
        column = QVBoxLayout()
        scroll = QScrollArea()
        self.props_title = _title("input.properties")
        for page in (self.action_props, self.binding_props, QWidget()):
            holder = QWidget()
            holder.setObjectName("inspectorPage")
            inner = QVBoxLayout(holder)
            inner.addWidget(page)
            inner.addStretch()
            self.props.addWidget(holder)
        scroll.setWidgetResizable(True)
        scroll.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)      # свойства — по ширине колонки
        scroll.setWidget(self.props)
        column.addWidget(self.props_title)
        column.addWidget(scroll, 1)
        return column

    # --- данные -> экран --------------------------------------------------------
    def refresh(self):
        items = self.doc.data["input"]
        names = model.maps(self.doc.data["input"])
        action_id, number, part = self.where
        if action_id in items:
            self.map = model.map_of(items[action_id])            # отменили правку — показать её набор
        elif self.map not in names:
            self.map = names[0]
        shown = sorted((i for i in items if model.map_of(items[i]) == self.map), key=lambda i: items[i]["order"])
        if action_id not in shown:
            self.where = (next(iter(shown), None), None, None)
        elif number is not None and number >= len(items[action_id]["bindings"]):
            self.where = (action_id, None, None)                # назначение убрали
        self.maps.show_maps(names, self.map)
        self.tree.show_actions(items, shown, self.where)
        self._show_selected()

    def _show_selected(self):
        action_id, number, part = self.where
        action = self.doc.data["input"].get(action_id)
        if action is None:
            self.props.setCurrentIndex(2)
        elif number is None:
            call(self.props_title.setText, tr("input.action_properties"))
            self.action_props.show_action(action)
            self.props.setCurrentIndex(0)
        else:
            call(self.props_title.setText, tr("input.binding_properties"))
            self.binding_props.show_binding(action["bindings"][number], part, action["type"])
            self.props.setCurrentIndex(1)

    def show_gamepads(self, pads, pressed):
        names = "\n".join(f"🎮 {p['name']} — {p['kind']}" for p in pads)
        buttons = ", ".join(str(tr(f"control.{c.replace('/', '')}")) for c in pressed)
        self.pads.setText((names or str(tr("input.no_pads"))) + (f"\n\n{buttons}" if buttons else ""))
        for control in set(pressed) - self.pressed:
            self.binding_props.hear(control)
        self.pressed = set(pressed)

    def showEvent(self, e):
        super().showEvent(e)
        self.shown.emit(True)

    def hideEvent(self, e):
        super().hideEvent(e)
        self.shown.emit(False)

    # --- действия человека -> данные ------------------------------------------------
    def choose(self, action_id, binding=None, part=None):
        """Выбрать действие, его назначение (номер) или часть составного, как щелчком в дереве."""
        self.where = (action_id, binding, part)
        self.refresh()

    def _choose(self, where):
        self.where = where
        self._show_selected()

    def _edit(self, **values):
        if self.current in self.doc.data["input"]:
            action = {**self.doc.copy("input", self.current), **values}
            self.doc.edit("input.edit", "input", {self.current: {k: v for k, v in action.items() if v is not None}})

    def _rename(self, name):
        action = self.doc.data["input"].get(self.current)
        if action is None or name == action["name"]:
            return
        others = {a["name"] for i, a in self.doc.data["input"].items() if i != self.current}
        if model.valid_name(name, others):              # имя станет словом в C#
            self._edit(name=name)
        else:
            self.action_props.show_action(action)
            call(self.action_props.name.setToolTip, tr("input.bad_name"))

    def _use_map(self, name):
        self.map = name
        self.where = (None, None, None)
        self.refresh()

    def _rename_map(self, old, new):
        items = self.doc.data["input"]
        self.doc.edit("input.map_rename", "input", {i: {**self.doc.copy("input", i), "map": new} for i in items if model.map_of(items[i]) == old})

    def _set_binding(self, number, value):
        bindings = self.doc.copy("input", self.current)["bindings"]
        if value is None:
            self.where = (self.current, None, None)     # номера сдвинулись
        bindings[number:number + 1] = [value] if value else []
        self._edit(bindings=bindings)

    def _remove(self, where):
        action_id, number, _part = where
        self.where = where
        if number is None:
            self.remove()
        else:
            self._set_binding(number, None)

    def add(self, to_map=""):
        """Новое действие; набор появляется вместе с первым своим действием."""
        taken = {a["name"] for a in self.doc.data["input"].values()}
        number = 1
        while f"Action{number}" in taken:
            number += 1
        item_id = new_id()
        self.where = (item_id, None, None)
        self.doc.edit("input.add", "input", {item_id: {"name": f"Action{number}", "type": "Button", "map": to_map or self.map, "bindings": [],
                                                      "order": self.doc.next_order("input")}})

    def remove(self):
        if self.current:
            self.doc.edit("edit.delete", "input", {self.current: None})

    def add_binding(self, action_id, kind=kinds.PLAIN):
        """Новое назначение сразу выделено: его путь видно в свойствах."""
        bindings = self.doc.copy("input", action_id)["bindings"]
        self.where = (action_id, len(bindings), None if kind == kinds.PLAIN else kinds.parts(kinds.NEW[kind])[0][0])
        self.doc.edit("input.edit", "input", {action_id: {**self.doc.copy("input", action_id), "bindings": bindings + [dict(kinds.NEW[kind])]}})
