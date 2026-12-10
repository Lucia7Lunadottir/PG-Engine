"""Подробности назначения: вместе с чем нажимать, чувствительность, мёртвая зона, наоборот."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QDoubleSpinBox, QHBoxLayout, QLabel, QToolButton, QWidget

from ...core import input_model as model
from ...widgets.safe_combo import SafeCombo
from ...kit import call, tr
from ...widgets.key_button import KeyButton

USUAL = {"with": "", "scale": 1.0, "deadzone": .15, "invertX": False, "invertY": False}


class BindingOptions(QWidget):
    edited = pyqtSignal(dict)

    def __init__(self, binding):
        super().__init__()
        self.binding, self.row = binding, QHBoxLayout(self)
        self.row.setContentsMargins(0, 6, 0, 0)
        self.row.setSpacing(10)
        self._modifier()
        self.scale = self._number("scale", 0, 100, .05)
        path = binding.get("path", "")
        self.deadzone = self._number("deadzone", 0, .95, .05) if path in model.STICKS or "Trigger" in path else None
        moves = path in model.STICKS + model.MOUSE
        self.inverts = [self._check(name) for name in ("invertX", "invertY")] if moves else []
        self.row.addStretch()

    def set(self, name, value):
        """Обычное значение в файл не пишем."""
        new = {k: v for k, v in self.binding.items() if k != name}
        self.edited.emit(new if value == USUAL[name] else {**new, name: value})

    def _label(self, name):
        text = QLabel()
        call(text.setText, tr(f"input.{name}"))
        self.row.addWidget(text)

    def _modifier(self):
        self._label("with")
        value = self.binding.get("with", "")
        if self.binding.get("path", "").startswith("Pad/"):
            self.modifier = SafeCombo()
            self.modifier.addItem("—", "")
            for name in model.BUTTONS:
                call(self.modifier.addItem, tr(f"control.{name.replace('/', '')}"), name)
            self.modifier.setCurrentIndex(max(0, self.modifier.findData(value)))
            self.modifier.activated.connect(lambda i: self.set("with", self.modifier.itemData(i)))
            return self.row.addWidget(self.modifier)
        self.modifier, clear = KeyButton(value, escape_cancels=True), QToolButton()
        self.modifier.picked.connect(lambda name: self.set("with", name))
        clear.setText("✕")
        clear.clicked.connect(lambda: self.set("with", ""))
        self.row.addWidget(self.modifier)
        if value:
            self.row.addWidget(clear)

    def _number(self, name, low, high, step):
        self._label(name)
        box = QDoubleSpinBox()
        box.setRange(low, high)
        box.setSingleStep(step)
        box.setDecimals(3)
        box.setKeyboardTracking(False)
        box.setFocusPolicy(Qt.FocusPolicy.StrongFocus)
        box.setValue(float(self.binding.get(name, USUAL[name])))
        box.valueChanged.connect(lambda v: self.set(name, round(v, 3)))
        self.row.addWidget(box)
        return box

    def _check(self, name):
        box = QCheckBox()
        call(box.setText, tr(f"input.{name}"))
        box.setChecked(bool(self.binding.get(name)))
        box.toggled.connect(lambda on: self.set(name, on))
        self.row.addWidget(box)
        return box
