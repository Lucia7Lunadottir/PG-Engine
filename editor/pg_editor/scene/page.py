"""Вкладка «Сцена»: панель инструментов, их настройки и само окно сцены."""
from PyQt6.QtCore import Qt
from PyQt6.QtGui import QAction, QActionGroup, QKeySequence
from PyQt6.QtWidgets import QCheckBox, QComboBox, QHBoxLayout, QLabel, QToolButton, QVBoxLayout, QWidget

from ..core.schema import Field
from ..widgets.fields import EDITORS
from ..kit import call, tr
from .camera import VIEWS
from .viewport import Viewport

SNAP_STEP = Field("step", "float", .5, min=.01, max=100)


class ScenePage(QWidget):
    section = "scene"

    def __init__(self, doc):
        super().__init__()
        self.viewport = Viewport(doc)
        self.buttons, self.group = {}, QActionGroup(self)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        for row in (self._tool_row(), self._option_row()):
            row.setContentsMargins(12, 8, 12, 8)
            row.setSpacing(8)
            column.addLayout(row)
        column.addWidget(self.viewport, 1)
        self.use("move")

    def _tool_row(self):
        row = QHBoxLayout()
        for name, tool in self.viewport.tools.items():
            action = QAction(self, checkable=True)
            call(action.setText, tr(f"tool.{name}"))
            call(action.setToolTip, tr(f"tool.{name}.hint") + f"  ({tool.shortcut})")
            action.setShortcut(QKeySequence(tool.shortcut))
            action.setShortcutContext(Qt.ShortcutContext.WidgetWithChildrenShortcut)
            action.triggered.connect(lambda _=False, n=name: self.use(n))
            self.addAction(action)              # буквы работают, только когда фокус на вкладке сцены
            self.group.addAction(action)
            button = QToolButton()
            button.setObjectName("tool")
            button.setDefaultAction(action)
            row.addWidget(button)
            self.buttons[name] = action
        row.addStretch()
        return row

    def _option_row(self):
        row = QHBoxLayout()
        self.options = QWidget()
        QHBoxLayout(self.options).setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.options)
        row.addStretch()
        snap = self.viewport.context.snap
        box = QCheckBox()
        call(box.setText, tr("snap.enabled"))
        box.toggled.connect(lambda on: setattr(snap, "enabled", on))
        step = EDITORS["float"](SNAP_STEP)
        step.set_value(snap.step)
        step.edited.connect(lambda value: setattr(snap, "step", value))
        step.setFixedWidth(70)
        self.snap_box = box
        views = QComboBox()
        for name in VIEWS:
            call(views.addItem, tr(f"view.{name}"), name)
        views.activated.connect(lambda i: self.viewport.look_from(views.itemData(i)))
        for widget in (box, step, views):
            row.addWidget(widget)
        return row

    def use(self, name):
        self.buttons[name].setChecked(True)
        self.viewport.use(name)
        self._show_options(self.viewport.tool)

    def _show_options(self, tool):
        row = self.options.layout()
        while row.count():
            widget = row.takeAt(0).widget()
            widget.hide()
            widget.deleteLater()
        for field in tool.options:
            label = QLabel()
            call(label.setText, tr(f"option.{field.name}"))
            editor = EDITORS[field.kind](field)
            editor.setMinimumWidth(80)
            editor.set_value(tool.values[field.name])
            editor.edited.connect(lambda value, n=field.name: tool.values.__setitem__(n, value))
            row.addWidget(label)
            row.addWidget(editor)
