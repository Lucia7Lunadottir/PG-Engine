"""Строки назначений во вкладке «Управление». Новый вид назначения = класс + строка в ROWS."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QComboBox, QFrame, QGridLayout, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout

from ...core import input_model as model
from ...kit import call, tr
from ...widgets.key_button import KeyButton
from .options import BindingOptions


class BindingRow(QFrame):
    edited = pyqtSignal(dict)
    removed = pyqtSignal()
    opened = pyqtSignal(bool)               # показать подробности

    def __init__(self, binding):
        super().__init__()
        self.binding = dict(binding)
        self.setObjectName("card")
        column, self.row = QVBoxLayout(self), QHBoxLayout()
        column.setContentsMargins(14, 10, 10, 10)
        column.addLayout(self.row)
        self.row.setSpacing(10)
        self.build()
        self.row.addStretch()
        self.more, self.options = QToolButton(checkable=True), BindingOptions(self.binding)
        self.more.setText("⚙")
        call(self.more.setToolTip, tr("input.more"))
        self.options.hide()
        self.options.edited.connect(self.edited)
        self.more.toggled.connect(self.options.setVisible)
        self.more.toggled.connect(self.opened)
        self.row.addWidget(self.more)
        column.addWidget(self.options)
        remove = QToolButton()
        remove.setText("✕")
        remove.clicked.connect(self.removed)
        self.row.addWidget(remove)

    def build(self):
        raise NotImplementedError

    def set(self, **values):
        self.binding.update(values)
        self.edited.emit(dict(self.binding))

    def label(self, key):
        text = QLabel()
        call(text.setText, tr(key))
        self.row.addWidget(text)

    def hear(self, control):
        """На геймпаде нажали кнопку. True — строка её ждала."""
        return False


class KeyRow(BindingRow):
    """Одна клавиша или кнопка мыши."""

    def build(self):
        self.label("input.key")
        self.button = KeyButton(self.binding.get("path", ""))
        self.button.picked.connect(lambda name: self.set(path=name))
        self.row.addWidget(self.button)


class KeysRow(BindingRow):
    """Четыре клавиши."""
    sides = ("up", "left", "down", "right")

    def build(self):
        """Клавиши сеткой по две в ряд: узкая колонка свойств не обрезает строку."""
        self.buttons, grid = {}, QGridLayout()
        grid.setHorizontalSpacing(8)
        grid.setVerticalSpacing(4)
        for n, side in enumerate(self.sides):
            text = QLabel()
            call(text.setText, tr(f"input.{side}"))
            button = KeyButton(self.binding.get(side, ""))
            button.picked.connect(lambda name, s=side: self.set(**{s: name}))
            grid.addWidget(text, n // 2, (n % 2) * 2)
            grid.addWidget(button, n // 2, (n % 2) * 2 + 1)
            self.buttons[side] = button
        self.row.addLayout(grid)


class PairRow(KeysRow):
    """Две клавиши для оси."""
    sides = ("left", "right")


class ListRow(BindingRow):
    """Выбор из списка."""
    title, controls = "", ()

    def build(self):
        self.label(self.title)
        self.box = QComboBox()
        for name in self.controls:
            call(self.box.addItem, tr(f"control.{name.replace('/', '')}"), name)
        self.box.setCurrentIndex(self.box.findData(self.binding.get("path")))
        self.box.activated.connect(lambda i: self.set(path=self.box.itemData(i)))
        self.row.addWidget(self.box)


class StickRow(ListRow):
    title, controls = "input.stick", model.STICKS


class MouseRow(ListRow):
    title, controls = "input.mouse", model.MOUSE


class PadRow(ListRow):
    """Кнопка геймпада: из списка или нажать её."""
    title, controls = "input.pad", model.BUTTONS

    def build(self):
        super().build()
        self.listen = QPushButton(checkable=True)
        call(self.listen.setText, tr("input.listen"))
        self.row.addWidget(self.listen)

    def hear(self, control):
        if not (self.listen.isChecked() and control in self.controls):
            return False
        self.listen.setChecked(False)
        self.box.setCurrentIndex(self.box.findData(control))
        self.set(path=control)
        return True


# что можно добавить: ключ меню -> начальное назначение
NEW = {"input.key": model.control(""), "input.pad": model.control("Pad/South"), "input.keys": model.WASD,
       "input.stick": model.control("Pad/LeftStick"), "input.mouse": model.control("Mouse/Delta"),
       "input.pair": {"kind": "keys", "left": "Key/A", "right": "Key/D"}}
FOR_TYPE = {"Button": ("input.key", "input.pad"), "Axis": ("input.pair", "input.stick", "input.pad", "input.mouse"),
            "Vector2": ("input.keys", "input.stick", "input.mouse")}


def make_row(binding):
    path = binding.get("path", "")
    if binding["kind"] == "keys":
        return KeysRow(binding) if "up" in binding or "down" in binding else PairRow(binding)
    for kind in (StickRow, MouseRow, PadRow):
        if path in kind.controls:
            return kind(binding)
    return KeyRow(binding)
