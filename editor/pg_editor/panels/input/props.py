"""Правая колонка «Управления» — как свойства в окне Input Actions (её снимки и документация, 10.12).
Действие: Action (имя, Action Type, Control Type, Initial State Check), Interactions, Processors.
Назначение: Binding (Path — список устройств с «Слушать» или текстом по «T», Composite Part), Processors.
Составное: Composite (Composite Type и его параметры: Mode у 2D, Min/Max/Which Side Wins у оси), Processors."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QHBoxLayout, QLineEdit, QPushButton, QSizePolicy, QToolButton, QVBoxLayout, QWidget

from ...core.input import input_bindings as kinds
from ...kit import call, tr
from ...widgets.safe_combo import SafeCombo
from .picker import ControlPicker
from .stack import Section, StackList, caption, editor, form, narrow
from .tree import path_title


def _combo(items, prefix, value):
    box = narrow(SafeCombo())
    for name in items:
        call(box.addItem, tr(f"{prefix}{name}"), name)
    box.setCurrentIndex(max(0, box.findData(value)))
    return box


class ActionProps(QWidget):
    edited = pyqtSignal(dict)           # что поменять в действии; None — убрать ключ
    renamed = pyqtSignal(str)

    def __init__(self):
        super().__init__()
        self.action = None
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.main = Section("input.section_action")
        self.name = QLineEdit()
        self.name.editingFinished.connect(lambda: self.renamed.emit(self.name.text()))
        self.kind = _combo(kinds.ACTION_TYPES, "input.action_", "Value")
        self.control = _combo(kinds.CONTROL_TYPES, "input.control_", "Vector2")
        for row, name in enumerate(kinds.CONTROL_TYPES):
            if kinds.CONTROL_TYPES[name] is None:               # Bone, Eyes, Pose — устройства VR, их пока нет
                self.control.model().item(row).setEnabled(False)
                self.control.model().item(row).setToolTip(str(tr("input.control_vr")))
        self.initial = QCheckBox()
        self.kind.activated.connect(lambda _i: self._types())
        self.control.activated.connect(lambda _i: self._types())
        self.initial.toggled.connect(lambda on: self.edited.emit({"initial": True if on else None}))
        self.rows = form()
        for key, widget in (("input.name", self.name), ("input.action_type", self.kind), ("input.control_type", self.control), ("input.initial", self.initial)):
            self.rows.addRow(caption(key), widget)
        self.main.inside.addLayout(self.rows)
        self.interactions = StackList("input.interactions", "input.interaction_")
        self.processors = StackList("input.processors", "input.processor_")
        self._wire(self.interactions, "interactions", kinds.INTERACTIONS)
        self._wire(self.processors, "processors", kinds.PROCESSORS)
        for part in (self.main, self.interactions, self.processors):
            self.column.addWidget(part)

    def _wire(self, stack, key, table):
        now = lambda: list(self.action.get(key, []))          # noqa: E731
        stack.added.connect(lambda name: self.edited.emit({key: kinds.added(now(), name, table)}))
        stack.removed.connect(lambda i: self.edited.emit({key: kinds.removed(now(), i) or None}))
        stack.moved.connect(lambda i, step: self.edited.emit({key: kinds.moved(now(), i, step)}))
        stack.changed.connect(lambda i, k, v: self.edited.emit({key: kinds.changed(now(), i, k, v)}))

    def show_action(self, action):
        self.action = action
        self.name.setText(action["name"])
        for box, value in ((self.kind, kinds.action_type(action)), (self.control, kinds.control_type(action))):
            box.blockSignals(True)
            box.setCurrentIndex(max(0, box.findData(value)))
            box.blockSignals(False)
        self.initial.blockSignals(True)
        self.initial.setChecked(bool(action.get("initial")))
        self.initial.blockSignals(False)
        self.rows.setRowVisible(self.control, action["type"] != "Button")
        self.rows.setRowVisible(self.initial, kinds.action_type(action) != "Value")        # у Value проверка и так всегда есть
        self.interactions.show_items(action.get("interactions", []), tuple(kinds.INTERACTIONS))
        self.processors.show_items(action.get("processors", []), kinds.FOR_VALUE[action["type"]])

    def _types(self):
        new = kinds.with_types(self.action, self.kind.currentData(), self.control.currentData())
        self.edited.emit({"type": new["type"], "pass": new.get("pass"), "control": new.get("control")})


class PathField(QWidget):
    """Путь назначения: кнопка — окно со всеми устройствами, поиском и «Слушать»; «T» — написать путь текстом."""
    picked = pyqtSignal(str)

    def __init__(self, path, action_type):
        super().__init__()
        self.path = path
        self.action_type = action_type
        self.picker = None
        row = QHBoxLayout(self)
        row.setContentsMargins(0, 0, 0, 0)
        self.button = QPushButton(f"{path_title(path)}  ▾")
        self.text = QLineEdit(path)
        self.typing = QToolButton()
        self.button.clicked.connect(lambda _=False: self.choose())
        for wide in (self.button, self.text):                   # длинный путь не распирает колонку: ширина — по ней
            wide.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Fixed)
            wide.setMinimumWidth(80)
        self.button.setToolTip(path)
        self.text.hide()
        self.text.editingFinished.connect(lambda: self.text.text() != self.path and self.picked.emit(self.text.text().strip()))
        self.typing.setText("T")
        self.typing.setCheckable(True)
        call(self.typing.setToolTip, tr("input.path_text"))
        self.typing.toggled.connect(lambda on: (self.button.setVisible(not on), self.text.setVisible(on)))
        row.addWidget(self.button, 1)
        row.addWidget(self.text, 1)
        row.addWidget(self.typing)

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
        self.binding = None
        self.part = None
        self.path_button = None
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        self.main = Section("input.section_binding")
        self.rows = form()
        self.main.inside.addLayout(self.rows)
        self.processors = StackList("input.processors", "input.processor_")
        now = lambda: list(self.binding.get("processors", []))          # noqa: E731
        self.processors.added.connect(lambda name: self._set("processors", kinds.added(now(), name, kinds.PROCESSORS)))
        self.processors.removed.connect(lambda i: self._set("processors", kinds.removed(now(), i)))
        self.processors.moved.connect(lambda i, step: self._set("processors", kinds.moved(now(), i, step)))
        self.processors.changed.connect(lambda i, k, v: self._set("processors", kinds.changed(now(), i, k, v)))
        column.addWidget(self.main)
        column.addWidget(self.processors)

    def _set(self, key, value):
        self.edited.emit({k: v for k, v in {**self.binding, key: value}.items() if v != []})

    def show_binding(self, binding, part, action_type):
        """part — ключ части составного (up, with…) или None: само назначение."""
        self.binding = binding
        self.part = part
        self.path_button = None
        while self.rows.rowCount():
            self.rows.removeRow(0)
        kind = kinds.kind_of(binding)
        call(self.main.fold.setText, tr("input.section_composite" if part is None and kind != kinds.PLAIN else "input.section_binding"))
        if part is None and kind != kinds.PLAIN:
            self._composite(kind, action_type)
        else:
            key = part or "path"
            self.path_button = PathField(binding.get(key, ""), action_type)
            self.path_button.picked.connect(lambda path: self.edited.emit(kinds.set_part(self.binding, key, path)))
            self.rows.addRow(caption("input.path"), self.path_button)
            if part is not None:
                self.rows.addRow(caption("input.composite_part"), self._part_box(kind, part))
        self.processors.setVisible(part is None)
        self.processors.show_items(binding.get("processors", []), kinds.FOR_VALUE[action_type])

    def _composite(self, kind, action_type):
        box = _combo([k for k in kinds.FOR_TYPE[action_type] if k != kinds.PLAIN] or kinds.COMPOSITES, "input.composite_", kind)
        box.activated.connect(lambda _i: self.edited.emit(kinds.convert(self.binding, box.currentData())))
        self.rows.addRow(caption("input.composite_type"), box)
        for key, usual in kinds.COMPOSITE_PARAMS.get(kind, {}).items():         # Mode у 2D; Min, Max, Which Side Wins у оси
            self.rows.addRow(caption(f"input.value_{key}"), editor(key, self.binding.get(key, usual), lambda v, k=key: self._set(k, v)))

    def _part_box(self, kind, part):
        """Сменить часть: пути двух частей меняются местами."""
        box = narrow(SafeCombo())
        for key, _path in kinds.parts(self.binding):
            call(box.addItem, tr(kinds.part_title(kind, key)), key)
        box.setCurrentIndex(max(0, box.findData(part)))
        box.activated.connect(lambda _i: self.edited.emit({**self.binding, part: self.binding.get(box.currentData(), ""),
                                                            box.currentData(): self.binding.get(part, "")}))
        return box

    def hear(self, control):
        return self.path_button is not None and self.path_button.hear(control)
