"""Правая часть «Аниматора»: свойства выбранного состояния или стрелки."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QComboBox, QFormLayout, QHBoxLayout, QLabel, QLineEdit, QPushButton, QScrollArea, QToolButton, QVBoxLayout, QWidget

from ..core import controller as ctl, controller_groups as groups
from ..core import schema
from ..core.schema import Field
from ..kit import call, tr
from ..widgets.number_box import FloatBox
from ..widgets.reference_fields import ClipEditor
from .animator_scripts import StateScriptList


def number(value, changed, low=-1000.0, high=1000.0):
    box = FloatBox(low, high)
    box.setValue(value)
    box.valueChanged.connect(changed)
    return box


def choice(options, value, changed):
    box = QComboBox()
    box.addItems(options)
    if value not in options:
        box.insertItem(0, value)
    box.setCurrentText(value)
    box.textActivated.connect(changed)
    return box


class AnimatorSide(QScrollArea):
    edited = pyqtSignal(object)         # новый слой

    def __init__(self):
        super().__init__()
        self.setWidgetResizable(True)
        self.context, self.controller, self.layer, self.kind, self.ids, self.shape = None, None, None, "", [], None

    def show_item(self, controller, layer, kind, ids):
        """Перестраивается, только если изменилось само устройство: иначе поле теряло бы ввод."""
        self.controller, self.layer, self.kind = controller, layer, kind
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
        data, form = self.layer["states"][i], QFormLayout()
        name = QLineEdit(data["name"])
        name.editingFinished.connect(lambda: name.isModified() and name.text().strip() and self._set_state(i, name=name.text().strip()))
        self._row(form, "animator.name", name)
        self._row(form, "animator.speed", number(data["speed"], lambda v: self._set_state(i, speed=v)))
        self._row(form, "animator.speed_parameter", choice(["", *self._parameters("Float")], data["speedParameter"], lambda v: self._set_state(i, speedParameter=v)))
        column.addLayout(form)
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("animator.tree" if len(data["motions"]) > 1 else "animator.motion"))
        column.addWidget(title)
        if len(data["motions"]) > 1:
            tree = QFormLayout()
            self._row(tree, "animator.parameter", choice(["", *self._parameters("Float", "Int")], data["blend"], lambda v: self._set_state(i, blend=v)))
            column.addLayout(tree)
        for n in range(len(data["motions"])):
            column.addLayout(self._motion(i, data, n))
        add = QPushButton()
        call(add.setText, tr("animator.add_motion"))
        top = max((m["threshold"] for m in data["motions"]), default=0.0)
        add.clicked.connect(lambda: self._set_state(i, motions=[*data["motions"], {"clip": "", "threshold": top + (1 if data["motions"] else 0), "speed": 1.0}]))
        column.addWidget(add)
        self._scripts(column, data["behaviours"], lambda v: self._set_state(i, behaviours=v))

    def _scripts(self, column, scripts, changed):
        box = StateScriptList(scripts, self.context)
        box.edited.connect(changed)
        column.addWidget(box)

    def _group(self, column, i):
        data, form, name = self.layer["groups"][i], QFormLayout(), QLineEdit(self.layer["groups"][i]["name"])
        name.editingFinished.connect(lambda: name.isModified() and name.text().strip() and self.edited.emit(groups.change(self.layer, i, name=name.text().strip())))
        self._row(form, "animator.name", name)
        column.addLayout(form)
        self._scripts(column, data["behaviours"], lambda v: self.edited.emit(groups.change(self.layer, i, behaviours=v)))

    def _motion(self, i, data, n):
        motion, box = data["motions"][n], QVBoxLayout()

        def change(**values):
            self._set_state(i, motions=[{**m, **values} if k == n else m for k, m in enumerate(data["motions"])])
        clip = ClipEditor(Field("Clip", "clip", ""))
        clip.attach(self.context)
        clip.set_value(motion["clip"])
        clip.edited.connect(lambda v: change(clip=v))
        box.addWidget(clip)
        if len(data["motions"]) > 1:
            row = QHBoxLayout()
            remove = QToolButton()
            remove.setText("✕")
            remove.clicked.connect(lambda: self._set_state(i, motions=[m for k, m in enumerate(data["motions"]) if k != n]))
            for key, widget in (("animator.threshold", number(motion["threshold"], lambda v: change(threshold=v))), ("animator.speed", number(motion["speed"], lambda v: change(speed=v)))):
                label = QLabel()
                call(label.setText, tr(key))
                row.addWidget(label)
                row.addWidget(widget, 1)
            row.addWidget(remove)
            box.addLayout(row)
        return box

    # --- стрелка ------------------------------------------------------------------------------
    def _set(self, i, **values):
        self.edited.emit(ctl.set_transition(self.layer, i, **values))

    def _transition(self, column, i):
        t, form = ctl.find_transition(self.layer, i), QFormLayout()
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
        condition, row = t["conditions"][n], QHBoxLayout()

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
