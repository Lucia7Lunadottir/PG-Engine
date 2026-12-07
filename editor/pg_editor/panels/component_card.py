"""Компонент в «Свойствах», как в Unity: стрелка, значок, выключатель, название, меню «⋮»."""
from PyQt6.QtCore import QSize, Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QFormLayout, QFrame, QHBoxLayout, QLabel, QMenu, QPushButton, QToolButton, QVBoxLayout, QWidget

from ..core import schema
from ..kit import call, tr
from ..widgets.component_icons import component_icon
from ..widgets.fields import EDITORS
from ..widgets.icons import set_icon

LABEL_WIDTH = 118
# пункты меню: имя и есть ли черта перед ним
ACTIONS = (("reset", False), ("up", True), ("down", False), ("copy", True), ("paste", False), ("remove", True))


class ComponentCard(QFrame):
    edited = pyqtSignal(tuple, object)          # путь внутри записи, значение
    action = pyqtSignal(str, str)               # что сделать, имя компонента
    switched = pyqtSignal(str, bool)
    ready_set = pyqtSignal(tuple, dict)         # путь, готовый набор значений
    code_wanted = pyqtSignal(str)
    folded = pyqtSignal(str, bool)

    def __init__(self, group, context, folded):
        super().__init__()
        self.group, self.editors = group, []
        self.setObjectName("card")
        box = QVBoxLayout(self)
        box.setContentsMargins(0, 0, 0, 0)
        box.setSpacing(0)
        box.addWidget(self._head())
        self.body = QWidget()
        self.body.setObjectName("cardBody")
        inside = QVBoxLayout(self.body)
        inside.setContentsMargins(16, 4, 12, 12)
        inside.setSpacing(8)
        if ready := schema.COMPONENT_PRESETS.get(group.title):
            inside.addLayout(self._ready(ready))
        inside.addLayout(self._fields(context))
        box.addWidget(self.body)
        self.fold(folded)

    def _head(self):
        head = QWidget()
        head.setObjectName("cardHead")
        head.mousePressEvent = lambda e: self._pressed(e)
        row = QHBoxLayout(head)
        row.setContentsMargins(6, 3, 6, 3)
        row.setSpacing(6)
        self.arrow, picture, self.switch = QToolButton(), QLabel(), QCheckBox()
        self.arrow.clicked.connect(self._toggle)
        picture.setPixmap(component_icon(self.group.title).pixmap(QSize(18, 18)))
        call(self.switch.setToolTip, tr("component.switch"))
        self.switch.clicked.connect(lambda on: self.switched.emit(self.group.title, on))
        if not self.group.removable:            # показывать явно нельзя: пока нет родителя, это отдельное окно
            self.switch.hide()
        title = QLabel(schema.label(self.group.title))
        title.setObjectName("cardTitle")
        for widget in (self.arrow, picture, self.switch):
            row.addWidget(widget)
        row.addWidget(title, 1)
        if self.group.path and self.group.path[0] == "components":
            more = QToolButton()
            set_icon(more, "more")
            more.clicked.connect(lambda: self._menu(more.mapToGlobal(more.rect().bottomLeft())))
            row.addWidget(more)
        return head

    def _pressed(self, event):
        if event.button() == Qt.MouseButton.RightButton and self.group.path[:1] == ("components",):
            self._menu(event.globalPosition().toPoint())
        elif event.button() == Qt.MouseButton.LeftButton:
            self._toggle()

    def build_menu(self):
        menu, name = QMenu(self), self.group.title
        for what, line in ACTIONS:
            if what in ("up", "down", "remove") and not self.group.removable:
                continue
            if line:
                menu.addSeparator()
            menu.addAction(str(tr(f"component.{what}")), lambda w=what: self.action.emit(w, name))
        if schema.is_project_component(name):
            menu.addSeparator()
            menu.addAction(str(tr("inspector.code")), lambda: self.code_wanted.emit(name))
        return menu

    def _menu(self, at):
        self.build_menu().exec(at)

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
        self.form.setVerticalSpacing(5)
        self.form.setHorizontalSpacing(8)
        self.form.setLabelAlignment(Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter)
        self.form.setFieldGrowthPolicy(QFormLayout.FieldGrowthPolicy.AllNonFixedFieldsGrow)
        for field in self.group.fields:
            if field.kind not in EDITORS and field.kind != "header":       # скрытые данные, например высоты ландшафта
                continue
            if field.kind == "header":
                title = QLabel(field.name)
                title.setObjectName("fieldsTitle")
                self.form.addRow(title)
                continue
            editor = EDITORS[field.kind](field)
            editor.attach(context)
            path = (*self.group.path, field.name)
            editor.edited.connect(lambda value, p=path: self.edited.emit(p, value))
            label = editor.label()
            label.setToolTip(field.tip)
            label.setMinimumWidth(LABEL_WIDTH)
            self.form.addRow(label, editor)
            self.editors.append((path, editor))
        return self.form

    def show_values(self, item):
        values = item
        for key in self.group.path:
            values = values.get(key, {})
        on = self.group.title not in item.get("off", ())
        self.switch.setChecked(on)
        self.body.setEnabled(on)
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
