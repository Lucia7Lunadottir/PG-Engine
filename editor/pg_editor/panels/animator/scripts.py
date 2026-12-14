"""Скрипты состояний (StateMachineBehaviour) в правой части «Аниматора»."""
from PyQt6.QtCore import pyqtSignal
from PyQt6.QtWidgets import QFormLayout, QFrame, QHBoxLayout, QLabel, QMenu, QPushButton, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...kit import call, tr
from ...widgets.fields import EDITORS


def _hint(key):
    label = QLabel()
    label.setObjectName("hint")
    label.setWordWrap(True)
    call(label.setText, tr(key))
    return label


def fitting(value, field):
    """Значение для поля. Unity пишет «да» и «нет» числами 1 и 0."""
    if isinstance(value, (int, float)) and field.kind in ("bool", "int"):
        value = bool(value) if field.kind == "bool" else int(value)
    return value if schema.valid(value, field) else field.default


class StateScriptList(QWidget):
    edited = pyqtSignal(list)           # новый список скриптов

    def __init__(self, scripts, context):
        super().__init__()
        self.scripts, self.context, self.column = scripts, context, QVBoxLayout(self)
        self.column.setContentsMargins(0, 10, 0, 0)
        title = QLabel()
        title.setObjectName("cardTitle")
        call(title.setText, tr("animator.scripts"))
        self.column.addWidget(title)
        for n, script in enumerate(scripts):
            self.column.addWidget(self._card(n, script))
        add = QPushButton()
        call(add.setText, tr("animator.add_script"))
        add.clicked.connect(lambda: self._menu(add))
        self.column.addWidget(add)
        if not schema.BEHAVIOURS:
            add.setEnabled(False)
            self.column.addWidget(_hint("animator.no_scripts"))

    def _menu(self, button):
        menu = QMenu(self)
        for name in sorted(schema.BEHAVIOURS):
            menu.addAction(name, lambda n=name: self.add(n))
        menu.exec(button.mapToGlobal(button.rect().bottomLeft()))

    def add(self, name):
        self.edited.emit([*self.scripts, {"type": name, "values": {}}])

    def remove(self, number):
        self.edited.emit([s for n, s in enumerate(self.scripts) if n != number])

    def change(self, number, name, value):
        self.edited.emit([{**s, "values": {**s.get("values", {}), name: value}} if n == number else s for n, s in enumerate(self.scripts)])

    def _card(self, number, script):
        card = QFrame()
        head = QHBoxLayout()
        form = QFormLayout()
        card.setObjectName("card")
        column = QVBoxLayout(card)
        remove = QToolButton()
        remove.setText("✕")
        remove.clicked.connect(lambda: self.remove(number))
        head.addWidget(QLabel(script["type"]), 1)
        head.addWidget(remove)
        column.addLayout(head)
        column.addLayout(form)
        values = script.get("values", {})
        if script["type"] not in schema.BEHAVIOURS:
            for name, value in values.items():      # из Unity: класса ещё нет, но значения ждут его
                form.addRow(schema.label(name.lstrip("_")), QLabel(str(value)))
            column.addWidget(_hint("animator.script_missing"))
            return card
        for field in schema.BEHAVIOURS[script["type"]]:
            if field.kind == "header":
                form.addRow(QLabel(field.name))
            elif field.kind in EDITORS:
                form.addRow(schema.label(field.name.lstrip("_")), self._field(number, field, values.get(field.name, field.default)))
        return card

    def _field(self, number, field, value):
        editor = EDITORS[field.kind](field)
        if hasattr(editor, "attach"):
            editor.attach(self.context)
        editor.set_value(fitting(value, field))
        editor.setToolTip(field.tip)
        editor.edited.connect(lambda v: self.change(number, field.name, v))
        return editor
