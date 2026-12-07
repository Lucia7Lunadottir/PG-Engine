"""Карточка компонента в «Свойствах»: сворачивается, убирается, открывает свой код."""
from PyQt6.QtCore import Qt, pyqtSignal
from PyQt6.QtWidgets import QFormLayout, QFrame, QHBoxLayout, QLabel, QPushButton, QToolButton, QVBoxLayout, QWidget

from ..core import schema
from ..kit import call, tr
from ..widgets.fields import EDITORS


class ComponentCard(QFrame):
    edited = pyqtSignal(tuple, object)          # путь внутри записи, значение
    removed = pyqtSignal(str)
    ready_set = pyqtSignal(tuple, dict)         # путь, готовый набор значений
    code_wanted = pyqtSignal(str)
    folded = pyqtSignal(str, bool)

    def __init__(self, group, context, folded):
        super().__init__()
        self.group, self.editors = group, []
        self.setObjectName("card")
        box = QVBoxLayout(self)
        box.setContentsMargins(14, 8, 14, 10)
        box.setSpacing(8)
        box.addLayout(self._head())
        self.body = QWidget()
        self.body.setObjectName("cardBody")
        inside = QVBoxLayout(self.body)
        inside.setContentsMargins(0, 0, 0, 4)
        inside.setSpacing(10)
        if ready := schema.COMPONENT_PRESETS.get(group.title):
            inside.addLayout(self._ready(ready))
        inside.addLayout(self._fields(context))
        box.addWidget(self.body)
        self.fold(folded)

    def _head(self):
        head = QHBoxLayout()
        self.arrow = QToolButton()
        self.arrow.clicked.connect(self._toggle)
        head.addWidget(self.arrow)
        title = QLabel(self.group.title)
        title.setObjectName("cardTitle")
        title.setCursor(Qt.CursorShape.PointingHandCursor)
        title.mousePressEvent = lambda _e: self._toggle()
        head.addWidget(title, 1)
        if schema.is_project_component(self.group.title):
            self._button(head, "C#", "inspector.code", lambda: self.code_wanted.emit(self.group.title))
        if self.group.removable:
            self._button(head, "✕", "inspector.remove_component", lambda: self.removed.emit(self.group.removable))
        return head

    @staticmethod
    def _button(row, text, key, slot):
        button = QToolButton()
        button.setText(text)
        call(button.setToolTip, tr(key))
        button.clicked.connect(lambda _=False: slot())
        row.addWidget(button)

    def _ready(self, ready):
        """Кнопки готовых наборов значений: «День», «Закат»…"""
        row = QHBoxLayout()
        row.setSpacing(6)
        for name, values in ready.items():
            button = QPushButton()
            button.setObjectName("ready")
            call(button.setText, tr(f"ready.{name}"))
            button.clicked.connect(lambda _=False, v=values: self.ready_set.emit(self.group.path, v))
            row.addWidget(button)
        return row

    def _fields(self, context):
        self.form = QFormLayout()
        self.form.setVerticalSpacing(9)
        self.form.setHorizontalSpacing(12)
        self.form.setRowWrapPolicy(QFormLayout.RowWrapPolicy.WrapLongRows)
        self.form.setFieldGrowthPolicy(QFormLayout.FieldGrowthPolicy.AllNonFixedFieldsGrow)
        for field in self.group.fields:
            if field.kind not in EDITORS:       # скрытые данные, например высоты ландшафта
                continue
            editor = EDITORS[field.kind](field)
            editor.attach(context)
            path = (*self.group.path, field.name)
            editor.edited.connect(lambda value, p=path: self.edited.emit(p, value))
            self.form.addRow(editor.label(), editor)
            self.editors.append((path, editor))
        return self.form

    def show_values(self, item):
        values = item
        for key in self.group.path:
            values = values.get(key, {})
        for _path, editor in self.editors:
            # поле могло появиться в коде позже, чем объект в сцене
            editor.set_value(values.get(editor.field.name, editor.field.default))
            self.form.setRowVisible(editor, schema.visible(editor.field, values))

    def _toggle(self):
        self.fold(not self.body.isHidden())
        self.folded.emit(self.group.title, self.body.isHidden())

    def fold(self, on):
        self.body.setHidden(on)
        self.arrow.setText("▸" if on else "▾")
