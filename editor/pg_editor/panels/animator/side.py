"""Правая часть «Аниматора»: свойства выбранного состояния или стрелки."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QPushButton, QScrollArea, QToolButton, QVBoxLayout, QWidget

from ...core.anim import controller as ctl, controller_groups as groups
from ...core import schema
from ...kit import call, tr
from ...widgets.combos import choice, number
from .scripts import StateScriptList
from .tree import MotionBox


class AnimatorSide(QScrollArea):
    edited = pyqtSignal(object)         # новый слой

    def __init__(self):
        super().__init__()
        self.setWidgetResizable(True)
        self.context = None
        self.controller = None
        self.layer = None
        self.kind = ""
        self.ids = []
        self.shape = None

    def show_item(self, controller, layer, kind, ids):
        """Перестраивается, только если изменилось само устройство: иначе поле теряло бы ввод."""
        self.controller = controller
        self.layer = layer
        self.kind = kind
        self.ids = [i for i in ids if (i in layer[f"{kind}s"] if kind in ("state", "group") else ctl.find_transition(layer, i))] if layer else []
        shape = (kind, tuple(self.ids), repr([self._data(i) for i in self.ids]), repr(controller["parameters"] if controller else None), tuple(schema.BEHAVIOURS.items()))
        if shape != self.shape:
            self.shape = shape
            self._build()

    def _data(self, i):
        data = self.layer[f"{self.kind}s"][i] if self.kind in ("state", "group") else ctl.find_transition(self.layer, i)
        return {k: v for k, v in data.items() if k not in ("x", "y")}

    def _build(self):
        page = QWidget()
        page.setObjectName("inspectorPage")
        column = QVBoxLayout(page)
        column.setContentsMargins(12, 12, 12, 12)
        if self.kind == "state" and self.ids:
            self._state(column, self.ids[0])
        elif self.kind == "group" and self.ids:
            self._group(column, self.ids[0])
        elif self.kind == "transition" and self.ids:
            for i in self.ids:
                self._transition(column, i)
        else:
            hint = QLabel()
            hint.setWordWrap(True)
            hint.setObjectName("hint")
            call(hint.setText, tr("animator.hint"))
            column.addWidget(hint)
        column.addStretch()
        old = self.takeWidget()
        self.setWidget(page)
        if old:
            old.hide()
            old.deleteLater()

    def _parameters(self, *kinds):
        return [p["name"] for p in self.controller["parameters"] if p["type"] in kinds]

    def _row(self, form, key, widget):
        label = QLabel()
        call(label.setText, tr(key))
        form.addRow(label, widget)

    # --- состояние ------------------------------------------------------------------------
    def _set_state(self, i, **values):
        self.edited.emit(ctl.set_state(self.layer, i, **values))

    def _state(self, column, i):
        data = self.layer["states"][i]
        form = QFormLayout()
        name = QLineEdit(data["name"])
        name.editingFinished.connect(lambda: name.isModified() and name.text().strip() and self._set_state(i, name=name.text().strip()))
        self._row(form, "animator.name", name)
        self._row(form, "animator.speed", number(data["speed"], lambda v: self._set_state(i, speed=v)))
        self._row(form, "animator.speed_parameter", choice(["", *self._parameters("Float")], data["speedParameter"], lambda v: self._set_state(i, speedParameter=v)))
        column.addLayout(form)
        motions = MotionBox(data, self._parameters("Float", "Int"), self.context)
        motions.edited.connect(lambda values: self._set_state(i, **values))
        column.addWidget(motions)
        self._scripts(column, data["behaviours"], lambda v: self._set_state(i, behaviours=v))

    def _scripts(self, column, scripts, changed):
        box = StateScriptList(scripts, self.context)
        box.edited.connect(changed)
        column.addWidget(box)

    def _group(self, column, i):
        data = self.layer["groups"][i]
        form = QFormLayout()
        name = QLineEdit(self.layer["groups"][i]["name"])
        name.editingFinished.connect(lambda: name.isModified() and name.text().strip() and self.edited.emit(groups.change(self.layer, i, name=name.text().strip())))
        self._row(form, "animator.name", name)
        column.addLayout(form)
        self._scripts(column, data["behaviours"], lambda v: self.edited.emit(groups.change(self.layer, i, behaviours=v)))

    # --- стрелка ------------------------------------------------------------------------------
    def _set(self, i, **values):
        self.edited.emit(ctl.set_transition(self.layer, i, **values))

    def _transition(self, column, i):
        t = ctl.find_transition(self.layer, i)
        form = QFormLayout()
        names = {ctl.ANY: "Any State", groups.EXIT: "Exit", **{k: s["name"] for kind in ("states", "groups") for k, s in self.layer[kind].items()}}
        title = QLabel(f"{names.get(t['from'], 'Entry')}  →  {names[t['to']]}")
        title.setObjectName("cardTitle")
        title.setWordWrap(True)
        column.addWidget(title)
        if t["from"] in self.layer["states"] or t["from"] == ctl.ANY:      # у стрелок от группы и от Entry только условия
            self._timing(form, i, t)
            column.addLayout(form)
        label = QLabel()
        call(label.setText, tr("animator.conditions"))
        column.addWidget(label)
        for n in range(len(t["conditions"])):
            column.addLayout(self._condition(i, t, n))
        add = QPushButton()
        call(add.setText, tr("animator.add_condition"))
        add.setEnabled(bool(self.controller["parameters"]))
        add.clicked.connect(lambda: self._set(i, conditions=[*t["conditions"], ctl.new_condition(self.controller)]))
        column.addWidget(add)

    def _timing(self, form, i, t):
        wait = QCheckBox()
        wait.setChecked(t["exitTime"] is not None)
        wait.clicked.connect(lambda on: self._set(i, exitTime=.9 if on else None))
        self._row(form, "animator.has_exit", wait)
        if t["exitTime"] is not None:
            self._row(form, "animator.exit_time", number(t["exitTime"], lambda v: self._set(i, exitTime=v), 0, 100))
        self._row(form, "animator.duration", number(t["duration"], lambda v: self._set(i, duration=v), 0, 60))
        fixed = QCheckBox()
        fixed.setChecked(t["fixed"])
        fixed.clicked.connect(lambda on: self._set(i, fixed=on))
        self._row(form, "animator.fixed", fixed)

    def _condition(self, i, t, n):
        condition = t["conditions"][n]
        row = QHBoxLayout()

        def change(**values):
            self._set(i, conditions=[{**c, **values} if k == n else c for k, c in enumerate(t["conditions"])])

        def pick(name):
            change(parameter=name, mode=ctl.MODES[ctl.kind_of(self.controller, name)][0])
        kind = ctl.kind_of(self.controller, condition["parameter"])
        row.addWidget(choice(self._parameters(*ctl.TYPES), condition["parameter"], pick), 2)
        if kind != "Trigger":
            row.addWidget(choice(list(ctl.MODES[kind]), condition["mode"], lambda v: change(mode=v)), 1)
        if kind in ("Float", "Int"):
            row.addWidget(number(condition["value"], lambda v: change(value=v)), 1)
        remove = QToolButton()
        remove.setText("✕")
        remove.clicked.connect(lambda: self._set(i, conditions=[c for k, c in enumerate(t["conditions"]) if k != n]))
        row.addWidget(remove)
        return row
