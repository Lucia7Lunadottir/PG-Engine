"""Поле-список: строки с одинаковыми полями (правила раскраски земли, слои рассыпки). Поля строки описаны в схеме (item), редакторы — те же, что везде."""
import copy

from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QFormLayout, QFrame, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ..core import schema
from ..kit import call, tr
from .icons import set_icon


class ListRow(QFrame):
    edited = pyqtSignal(object)         # новая строка
    moved = pyqtSignal(int)             # -1 — выше, 1 — ниже
    removed = pyqtSignal()

    def __init__(self, number, fields, values, context):
        super().__init__()
        from .fields import EDITORS                     # fields знает о списке: иначе импорт по кругу
        self.setObjectName("card")
        self.fields, self.values, self.editors = fields, values, {}
        column = QVBoxLayout(self)
        column.setContentsMargins(8, 6, 8, 8)
        head = QHBoxLayout()
        head.addWidget(QLabel(f"#{number + 1}"))
        head.addStretch(1)
        for arrow, key, slot in ((Qt.ArrowType.UpArrow, "list.up", lambda: self.moved.emit(-1)), (Qt.ArrowType.DownArrow, "list.down", lambda: self.moved.emit(1)),
                                 (None, "list.remove", self.removed.emit)):
            button = QToolButton()
            button.setObjectName("tool")
            if arrow is None:
                set_icon(button, "stop")
            else:
                button.setArrowType(arrow)
            call(button.setToolTip, tr(key))
            button.clicked.connect(lambda _=False, s=slot: s())
            head.addWidget(button)
        column.addLayout(head)
        self.form = QFormLayout()
        column.addLayout(self.form)
        for field in fields:
            if field.kind == "header" or not schema.visible(field, values):
                continue
            editor = EDITORS[field.kind](field)
            editor.attach(context)
            editor.set_value(values.get(field.name, field.default))
            editor.edited.connect(lambda value, name=field.name: self.edited.emit({**self.values, name: value}))
            self.editors[field.name] = editor
            self.form.addRow(editor.label(), editor)


class ListEditor(QWidget):
    edited = pyqtSignal(object)

    def __init__(self, field):
        super().__init__()
        self.field, self.context, self.value, self.rows, self.shape = field, None, [], [], None
        self.column = QVBoxLayout(self)
        self.column.setContentsMargins(0, 0, 0, 0)
        self.column.setSpacing(6)
        add = QPushButton()
        call(add.setText, tr("list.add"))
        add.clicked.connect(lambda: self.edited.emit([*self.value, schema.defaults(self.field.item)]))
        self.column.addWidget(add)

    def label(self):
        return QLabel(schema.label(self.field.name))

    def attach(self, context):
        self.context = context

    def set_value(self, value):
        self.value = [schema.fill(row, self.field.item) for row in value if isinstance(row, dict)] if isinstance(value, list) else []
        # перестраиваемся, только если поменялось, какие поля видны: иначе поле теряло бы ввод посреди числа
        shape = [tuple(f.name for f in self.field.item if schema.visible(f, row)) for row in self.value]
        if shape == self.shape:
            for row, values in zip(self.rows, self.value):
                row.values = values
                for name, editor in row.editors.items():
                    editor.set_value(values[name])
            return
        self.shape = shape
        for old in self.rows:
            old.hide()
            old.deleteLater()
        self.rows = []
        for n, values in enumerate(self.value):
            row = ListRow(n, self.field.item, values, self.context)
            row.edited.connect(lambda new, n=n: self.edited.emit([new if k == n else copy.deepcopy(r) for k, r in enumerate(self.value)]))
            row.removed.connect(lambda n=n: self.edited.emit([r for k, r in enumerate(self.value) if k != n]))
            row.moved.connect(lambda way, n=n: self._move(n, way))
            self.column.insertWidget(n, row)
            row.show()
            self.rows.append(row)

    def _move(self, n, way):
        other = n + way
        if 0 <= other < len(self.value):
            rows = list(self.value)
            rows[n], rows[other] = rows[other], rows[n]
            self.edited.emit(rows)
