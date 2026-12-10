"""Правая колонка «Управления»: свойства выбранного действия или назначения (её снимки 10.12).
Действие: имя, Action Type (Value / Button / Pass Through), Control Type, Interactions.
Назначение: путь (список устройств, поиск, «Слушать»), вид составного, часть, Processors."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QFormLayout, QLabel, QLineEdit, QPushButton, QVBoxLayout, QWidget

from ...core import input_bindings as kinds
from ...kit import call, tr
from ...widgets.safe_combo import SafeCombo
from .picker import ControlPicker
from .stack import StackList
from .tree import path_title

INTERACTIONS = {"Hold": {"time": .4}, "MultiTap": {"time": .3, "count": 2.0}, "Press": {}, "Tap": {"time": .2}}


def _combo(items, prefix):
    box = SafeCombo()
    for name in items:
        call(box.addItem, tr(f"{prefix}{name}"), name)
    return box


def _choose(box, value):
    box.blockSignals(True)
    box.setCurrentIndex(max(0, box.findData(value)))
    box.blockSignals(False)


class ActionProps(QWidget):
    edited = pyqtSignal(dict)           # что поменять в действии; None — убрать ключ
    renamed = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.action = None
        column, form = QVBoxLayout(self), QFormLayout()
        column.setContentsMargins(0, 0, 0, 0)
        self.name = QLineEdit()
        self.name.editingFinished.connect(lambda: self.renamed.emit(self.name.text()))
        self.kind, self.control = _combo(kinds.ACTION_TYPES, "input.action_"), _combo(kinds.CONTROL_TYPES, "input.control_")
        self.kind.activated.connect(lambda _i: self._types())
        self.control.activated.connect(lambda _i: self._types())
        for key, widget in (("input.name", self.name), ("input.action_type", self.kind), ("input.control_type", self.control)):
            caption = QLabel()
            call(caption.setText, tr(key))
            form.addRow(caption, widget)
        self.form = form
        column.addLayout(form)
        self.interactions = StackList("input.interactions", tuple(INTERACTIONS), "input.interaction_")
        self.interactions.added.connect(lambda name: self.edited.emit({"interaction": name, **INTERACTIONS[name]}))
        self.interactions.removed.connect(lambda _n: self.edited.emit({"interaction": None, "time": None, "count": None}))
        self.interactions.changed.connect(lambda key, value: self.edited.emit({key: int(value) if key == "count" else value}))
        column.addWidget(self.interactions)

    def show_action(self, action):
        self.action = action
        self.name.setText(action["name"])
        _choose(self.kind, kinds.action_type(action))
        _choose(self.control, kinds.control_type(action))
        self.form.setRowVisible(self.control, action["type"] != "Button")
        name = action.get("interaction")
        self.interactions.show_items([(name, INTERACTIONS.get(name, {}))] if name else [], action)

    def _types(self):
        new = kinds.with_types(self.action, self.kind.currentData(), self.control.currentData())
        self.edited.emit({"type": new["type"], "pass": new.get("pass")})


class PathButton(QPushButton):
    """Путь назначения: щелчок — окно со всеми устройствами, поиском и «Слушать»."""
    picked = pyqtSignal(str)

    def __init__(self, path, action_type):
        super().__init__(f"{path_title(path)}  ▾")
        self.path, self.action_type, self.picker = path, action_type, None
        self.clicked.connect(lambda _=False: self.choose())

    def choose(self):
        self.picker = ControlPicker(self.window(), self.action_type, self.path)
        self.picker.chosen.connect(self.picked.emit)
        self.picker.destroyed.connect(lambda: setattr(self, "picker", None))
        self.picker.show()

    def hear(self, control):
        """Геймпад: нажали кнопку, пока окно «Слушает»."""
        if self.picker is not None:
            self.picker.hear(control)
            return True
        return False


class BindingProps(QWidget):
    edited = pyqtSignal(dict)           # назначение целиком после правки

    def __init__(self):
        super().__init__()
        self.binding, self.part, self.path_button = None, None, None
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.form, self.holder = QFormLayout(), QWidget()
        self.holder.setLayout(self.form)
        self.column.addWidget(self.holder)
        self.processors = StackList("input.processors", tuple(kinds.PROCESSORS), "input.processor_")
        self.processors.added.connect(lambda name: self.edited.emit(kinds.add_processor(self.binding, name)))
        self.processors.removed.connect(lambda name: self.edited.emit(kinds.remove_processor(self.binding, name)))
        self.processors.changed.connect(lambda key, value: self.edited.emit({**self.binding, key: value}))
        self.column.addWidget(self.processors)

    def show_binding(self, binding, part, action_type):
        """part — ключ части составного (up, with…) или None: само назначение."""
        self.binding, self.part = binding, part
        while self.form.rowCount():
            self.form.removeRow(0)
        kind = kinds.kind_of(binding)
        if part is None and kind != kinds.PLAIN:
            box = _combo([k for k in kinds.FOR_TYPE[action_type] if k != kinds.PLAIN] or kinds.COMPOSITES, "input.composite_")
            _choose(box, kind)
            box.activated.connect(lambda _i: self.edited.emit(kinds.convert(self.binding, box.currentData())))
            self._row("input.composite_type", box)
        else:
            key = part or "path"
            self.path_button = PathButton(binding.get(key, ""), action_type)
            self.path_button.picked.connect(lambda path: self.edited.emit(kinds.set_part(self.binding, key, path)))
            self._row("input.path", self.path_button)
            if part is not None:
                self._row("input.composite_part", self._part_box(kind, part))
        self.processors.setVisible(part is None)
        self.processors.show_items([(n, kinds.PROCESSORS[n]) for n in kinds.processors(binding)], binding)

    def _part_box(self, kind, part):
        """Сменить часть: пути двух частей меняются местами."""
        keys = [k for k, _ in kinds.parts(self.binding)]
        box = SafeCombo()
        for key in keys:
            call(box.addItem, tr(kinds.part_title(kind, key)), key)
        _choose(box, part)
        box.activated.connect(lambda _i: self.edited.emit({**self.binding, part: self.binding.get(box.currentData(), ""),
                                                            box.currentData(): self.binding.get(part, "")}))
        return box

    def _row(self, key, widget):
        caption = QLabel()
        call(caption.setText, tr(key))
        self.form.addRow(caption, widget)

    def hear(self, control):
        return self.path_button is not None and self.path_button.hear(control)

