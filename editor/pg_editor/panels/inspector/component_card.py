"""Компонент в «Свойствах»: стрелка, значок, выключатель, название, меню «⋮»."""
from PyQt6.QtCore import QSize, Qt, pyqtSignal
from PyQt6.QtWidgets import QCheckBox, QFormLayout, QFrame, QGridLayout, QHBoxLayout, QLabel, QMenu, QPushButton, QSizePolicy, QToolButton, QVBoxLayout, QWidget

from ...core import schema
from ...kit import call, tr
from ...widgets.component_icons import component_icon
from ...widgets.field_menu import FieldMenu
from ...widgets.fields import EDITORS
from ...widgets.icons import set_icon

LABEL_WIDTH = 116
# пункты меню: имя и есть ли черта перед ним
ACTIONS = (("reset", False), ("up", True), ("down", False), ("copy", True), ("paste", False), ("remove", True))
EXTRA = {"Terrain": ("heightmap_import", "heightmap_export")}     # свои пункты меню у компонента


class FieldsHeader(QPushButton):
    """Заголовок раздела внутри компонента. Щелчок сворачивает его поля."""
    flipped = pyqtSignal(str, bool)

    def __init__(self, field, folded):
        super().__init__()
        self.field = field
        self.folded = folded
        self.rows = []
        self.key = ""
        self.setObjectName("fieldsTitle")
        self.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Fixed)
        self.clicked.connect(self._flip)
        self._show()

    def _flip(self):
        self.folded = not self.folded
        self._show()
        self.flipped.emit(self.key, self.folded)

    def _show(self):
        self.setText(("▸  " if self.folded else "▾  ") + schema.label(self.field.name))


class ComponentCard(QFrame):
    edited = pyqtSignal(tuple, object)          # путь внутри записи, значение
    action = pyqtSignal(str, str)               # что сделать, имя компонента
    switched = pyqtSignal(str, bool)
    ready_set = pyqtSignal(tuple, dict)         # путь, готовый набор значений
    code_wanted = pyqtSignal(str)
    folded = pyqtSignal(str, bool)
    buttons = ()                                # кнопки полей вида button; у карточек со своими полями их нет

    def __init__(self, group, context, folded):
        super().__init__()
        self.group = group
        self.editors = []
        self.values = {}
        self.setObjectName("card")
        box = QVBoxLayout(self)
        box.setContentsMargins(0, 0, 0, 0)
        box.setSpacing(0)
        box.addWidget(self._head())
        self.body = QWidget()
        self.body.setObjectName("cardBody")
        inside = QVBoxLayout(self.body)
        inside.setContentsMargins(14, 6, 10, 10)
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
        self.arrow = QToolButton()
        picture = QLabel()
        self.switch = QCheckBox()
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
        menu = QMenu(self)
        name = self.group.title
        for what, line in ACTIONS:
            if what in ("up", "down", "remove") and not self.group.removable:
                continue
            if line:
                menu.addSeparator()
            menu.addAction(str(tr(f"component.{what}")), lambda w=what: self.action.emit(w, name))
        if name in EXTRA:
            menu.addSeparator()
            for what in EXTRA[name]:
                menu.addAction(str(tr(f"component.{what}")), lambda w=what: self.action.emit(w, name))
        if schema.is_project_component(name):
            menu.addSeparator()
            menu.addAction(str(tr("inspector.code")), lambda: self.code_wanted.emit(name))
        return menu

    def _menu(self, at):
        self.build_menu().exec(at)

    def _ready(self, ready):
        """Кнопки готовых наборов значений: «День», «Закат»…"""
        grid = QGridLayout()
        columns = 3 if len(ready) > 4 else 4
        grid.setSpacing(6)
        for n, (name, values) in enumerate(ready.items()):
            button = QPushButton()
            button.setObjectName("ready")
            call(button.setText, tr(f"ready.{name}"))
            button.clicked.connect(lambda _=False, v=values: self.ready_set.emit(self.group.path, v))
            grid.addWidget(button, n // columns, n % columns)
        return grid

    def _fields(self, context):
        self.form = QFormLayout()
        self.headers = []
        self.buttons = []
        self.form.setVerticalSpacing(4)
        self.form.setHorizontalSpacing(8)
        self.form.setLabelAlignment(Qt.AlignmentFlag.AlignLeft | Qt.AlignmentFlag.AlignVCenter)
        self.form.setFieldGrowthPolicy(QFormLayout.FieldGrowthPolicy.AllNonFixedFieldsGrow)
        if schema.is_project_component(self.group.title):
            self._script_row()
        for field in self.group.fields:
            if field.kind == "header":
                header = FieldsHeader(field, f"{self.group.title}/{field.name}" in context.folded_headers)
                header.flipped.connect(lambda key, on: (context.folded_headers.add if on else context.folded_headers.discard)(key))
                header.flipped.connect(lambda _key, _on: self._show_rows())
                header.key = f"{self.group.title}/{field.name}"
                self.form.addRow(header)
                self.headers.append(header)
            elif field.kind == "button":        # «Запечь свет», «Запечь навигацию»: команда редактора для этого объекта
                self._button(field)
            elif field.kind in EDITORS:         # остальное — скрытые данные, например высоты ландшафта
                self._field(field, context)
        return self.form

    def _field(self, field, context):
        editor = EDITORS[field.kind](field)
        editor.attach(context)
        path = (*self.group.path, field.name)
        editor.edited.connect(lambda value: self.edited.emit(path, value))
        label = editor.label()
        editor.setDisabled(field.locked)
        label.setToolTip(str(tr("field.locked")) if field.locked else field.tip)
        label.setFixedWidth(LABEL_WIDTH)
        FieldMenu(editor, label, lambda: self.values.get(field.name, field.default))
        self.form.addRow(label, editor)
        self.editors.append((path, editor))
        if self.headers:
            self.headers[-1].rows.append(editor)

    def _button(self, field):
        button = QPushButton()
        call(button.setText, tr(f"button.{field.do}"))
        button.setToolTip(field.tip)
        button.clicked.connect(lambda _=False: self.action.emit(f"do:{field.do}", self.group.title))
        button.field = field                # прятать по when, как поля
        self.form.addRow(button)
        self.buttons.append(button)
        if self.headers:
            self.headers[-1].rows.append(button)

    def _script_row(self):
        """Первая строка — сам скрипт, щелчок открывает код."""
        button = QPushButton()
        label = QLabel("Script")
        button.setObjectName("reference")
        button.setText(f"{self.group.title}.cs")
        button.setIcon(component_icon(self.group.title))
        call(button.setToolTip, tr("inspector.code"))
        button.clicked.connect(lambda: self.code_wanted.emit(self.group.title))
        label.setFixedWidth(LABEL_WIDTH)
        self.form.addRow(label, button)

    def show_values(self, item):
        values = item
        for key in self.group.path:
            values = values.get(key, {})
        # поле могло появиться в коде позже, чем объект в сцене
        self.values = values = {**schema.defaults(self.group.fields), **values}
        on = self.group.title not in item.get("off", ())
        self.switch.setChecked(on)
        self.body.setEnabled(on)
        for _path, editor in self.editors:
            editor.set_value(values[editor.field.name])
        self._show_rows()

    def show_mixed(self, items):
        """Выделено несколько: поля, где у них разное, показывают «—»."""
        for _path, editor in self.editors:
            if not hasattr(editor, "show_mixed"):          # картинки, ссылки: показывают последнего, как прежде
                continue
            values = []
            for item in items:
                value = item
                for key in (*self.group.path, editor.field.name):
                    value = value.get(key) if isinstance(value, dict) else None
                values.append(editor.field.default if value is None else value)
            editor.show_mixed(values)

    def _show_rows(self):
        """Какие строки видно: режим компонента и свёрнутые разделы."""
        hidden = {row for header in self.headers if header.folded for row in header.rows}
        for editor in [e for _path, e in self.editors] + list(self.buttons):
            self.form.setRowVisible(editor, editor not in hidden and schema.visible(editor.field, self.values))
        for header in self.headers:
            alive = any(schema.visible(row.field, self.values) for row in header.rows)
            self.form.setRowVisible(header, alive and schema.visible(header.field, self.values))

    def _toggle(self):
        self.fold(not self.body.isHidden())
        self.folded.emit(self.group.title, self.body.isHidden())

    def fold(self, on):
        self.body.setHidden(on)
        self.arrow.setText("▸" if on else "▾")
