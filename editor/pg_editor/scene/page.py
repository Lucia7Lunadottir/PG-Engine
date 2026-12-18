"""Вкладка «Сцена»: полоса инструментов, их настройки и само окно сцены."""
from PyQt6.QtCore import QSize, Qt, pyqtSignal
from PyQt6.QtGui import QAction, QActionGroup, QKeySequence
from PyQt6.QtWidgets import QComboBox, QHBoxLayout, QLabel, QScrollArea, QSizePolicy, QToolButton, QVBoxLayout, QWidget

from ..core.schema import Field
from ..kit import call, live_i18n, tr
from ..widgets.fields import EDITORS
from ..widgets.icons import set_icon
from .camera import VIEWS
from .gizmo_buttons import scene_buttons
from .tools.placers import PLACERS
from .tools.spaces import SPACES
from .scene_clock import SceneClock
from .viewport import Viewport

DRAW_MODES = ("Shaded", "Wireframe", "ShadedWireframe", "NoShadows")     # имена — как в движке (SceneDraw)
SNAP_STEP = Field("step", "float", .5, min=.01, max=100)
ICON = QSize(20, 20)


def _scrolling(row):
    """Строка инструментов в полосе с прокруткой вбок: иначе «Сцену» нельзя было сделать уже всей строки (её 10.12:
    «ширина не меняется у SceneView» — после кнопок времени строка требовала 1491 точку)."""
    inside = QWidget()
    area = QScrollArea()
    inside.setLayout(row)
    area.setWidget(inside)
    area.setWidgetResizable(True)
    area.setFrameShape(QScrollArea.Shape.NoFrame)
    area.setVerticalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAlwaysOff)
    area.setHorizontalScrollBarPolicy(Qt.ScrollBarPolicy.ScrollBarAsNeeded)
    area.setSizePolicy(QSizePolicy.Policy.Ignored, QSizePolicy.Policy.Fixed)
    area.setFixedHeight(inside.sizeHint().height() + area.horizontalScrollBar().sizeHint().height())
    return area


class ScenePage(QWidget):
    section = "scene"

    tool_used = pyqtSignal(str)         # взяли инструмент: «Плитки» открывают палитру (app/tile_palette.py)

    def __init__(self, doc, engine=None):
        super().__init__()
        self.viewport = Viewport(doc, engine)
        self._references = None             # у кого ссылочные поля параметров инструмента спрашивают проект и сцену (Hint)
        self.clock = SceneClock(self.viewport, engine)
        self.snap = self.viewport.context.snap
        self.buttons, self.group = {}, QActionGroup(self)
        options = self._option_row()
        options.setContentsMargins(8, 4, 8, 4)
        options.setSpacing(6)
        body = QHBoxLayout()
        body.setSpacing(0)
        body.addLayout(self._tool_strip())
        body.addWidget(self.viewport, 1)
        column = QVBoxLayout(self)
        column.setContentsMargins(0, 0, 0, 0)
        column.setSpacing(0)
        column.addWidget(_scrolling(options))
        column.addLayout(body, 1)
        self.use("move")

    def _icon_button(self, action):
        button = QToolButton()
        button.setObjectName("tool")
        button.setIconSize(ICON)
        button.setDefaultAction(action)
        return button

    def _tool_strip(self):
        """Иконки слева, как в 3D-редакторах."""
        strip = QVBoxLayout()
        strip.setContentsMargins(5, 5, 5, 5)
        strip.setSpacing(3)
        for name, tool in self.viewport.tools.items():
            action = QAction(self, checkable=True)
            set_icon(action, name)
            call(action.setText, tr(f"tool.{name}"))
            call(action.setToolTip, live_i18n.format_text("<b>{}</b>&nbsp;&nbsp;({})<br>{}", tr(f"tool.{name}"),
                                                          tool.shortcut, tr(f"tool.{name}.hint")))
            action.setShortcut(QKeySequence(tool.shortcut))
            action.setShortcutContext(Qt.ShortcutContext.WidgetWithChildrenShortcut)
            action.triggered.connect(lambda _=False, name=name: self.use(name))
            self.addAction(action)              # буквы работают, только когда фокус на вкладке сцены
            self.group.addAction(action)
            strip.addWidget(self._icon_button(action))
            self.buttons[name] = action
        strip.addStretch()
        return strip

    def _toggle(self, icon_name, key, field):
        action = QAction(self, checkable=True)
        set_icon(action, icon_name)
        call(action.setToolTip, tr(key))
        action.toggled.connect(lambda on: setattr(self.snap, field, on))
        return action

    def _option_row(self):
        row = QHBoxLayout()
        self.options = QWidget()
        QHBoxLayout(self.options).setContentsMargins(0, 0, 0, 0)
        row.addWidget(self.options)
        row.addStretch()
        self.spaces = QComboBox()
        for name in SPACES:
            call(self.spaces.addItem, tr(f"space.{name}"), name)
        call(self.spaces.setToolTip, tr("space.hint"))
        self.spaces.activated.connect(lambda row: self.use_space(self.spaces.itemData(row)))
        self.use_space("global")
        cycle = QAction(self)
        cycle.setShortcut(QKeySequence("X"))
        cycle.setShortcutContext(Qt.ShortcutContext.WidgetWithChildrenShortcut)
        cycle.triggered.connect(self._next_space)
        self.addAction(cycle)
        self.snap_box = self._toggle("magnet", "snap.enabled", "enabled")
        self.align_box = self._toggle("align", "snap.align", "align")
        self.targets = QComboBox()
        for name in PLACERS:
            call(self.targets.addItem, tr(f"snap.{name}"), name)
        call(self.targets.setToolTip, tr("snap.target"))
        self.targets.activated.connect(lambda row: setattr(self.snap, "target", self.targets.itemData(row)))
        step = EDITORS["float"](SNAP_STEP)
        step.set_value(self.snap.step)
        step.edited.connect(lambda value: setattr(self.snap, "step", value))
        step.setFixedWidth(64)
        call(step.setToolTip, tr("snap.step"))
        for widget in (self.spaces, self._icon_button(self.snap_box), self.targets, step, self._icon_button(self.align_box), *self._view_boxes(),
                       *self._clock_buttons(), *scene_buttons(self, self.viewport.gizmos)):
            row.addWidget(widget)
        return row

    def _view_boxes(self):
        """Откуда смотреть (спереди, сверху…) и как рисовать (каркас, без теней)."""
        views = QComboBox()
        for name in VIEWS:
            call(views.addItem, tr(f"view.{name}"), name)
        views.activated.connect(lambda row: self.viewport.look_from(views.itemData(row)))

        def show_view():                    # вид поменялся не из списка (сцена 2D открылась, память окна): список это показывает
            views.setCurrentIndex(max(0, views.findData(self.viewport.camera.view_name())))
        self.viewport.camera.watchers.append(show_view)
        show_view()
        self.draws = QComboBox()
        for name in DRAW_MODES:
            call(self.draws.addItem, tr(f"draw.{name}"), name)
        call(self.draws.setToolTip, tr("draw.hint"))
        self.draws.activated.connect(lambda row: self.draw_as(self.draws.itemData(row)))
        return views, self.draws

    def _clock_buttons(self):
        """Обновлять постоянно, пауза, заново — время сцены (scene_clock.py)."""
        always = self._clock_action("live", "scene_clock.always", checkable=True)
        always.toggled.connect(self.clock.set_always)
        pause = self._clock_action("pause", "scene_clock.pause", checkable=True)
        pause.toggled.connect(self.clock.set_paused)
        restart = self._clock_action("to_start", "scene_clock.restart", checkable=False)
        restart.triggered.connect(lambda _checked=False: self.clock.restart())
        self.clock_actions = {"always": always, "pause": pause, "restart": restart}
        return [self._icon_button(action) for action in (always, pause, restart)]

    def _clock_action(self, icon_name, key, checkable):
        action = QAction(self, checkable=checkable)
        set_icon(action, icon_name)
        call(action.setToolTip, tr(key))
        return action

    @property
    def references(self):
        return self._references

    @references.setter
    def references(self, context):
        """«Свойства» появляются позже «Сцены»: параметры уже показанного инструмента (Hint у «Двигать») — заново, уже с ними."""
        self._references = context
        self._show_options(self.viewport.tool)

    def draw_as(self, mode):
        """Обычно, каркасом или без теней — меняется только картинка «Сцены», не игра."""
        self.viewport.draw = mode
        self.viewport.update()

    def use_space(self, name):
        self.viewport.context.space_name = name
        self.spaces.setCurrentIndex(self.spaces.findData(name))
        self.viewport.update()

    def _next_space(self):
        names = list(SPACES)
        self.use_space(names[(names.index(self.viewport.context.space_name) + 1) % len(names)])

    def use(self, name):
        self.buttons[name].setChecked(True)
        self.viewport.use(name)
        self._show_options(self.viewport.tool)
        self.tool_used.emit(name)

    def show_options(self, tool):
        """Поля инструмента над «Сценой» заново: значение поменяли не в них (палитра плиток)."""
        self._show_options(tool)

    def take_tool(self, name, values):
        """Инструмент выбрали в «Свойствах» (карточка Terrain): взять его с этими значениями."""
        self.use(name)
        self.viewport.tool.values.update(values)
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
            if hasattr(editor, "attach") and self._references is not None:
                editor.attach(self._references)
            editor.set_value(tool.values[field.name])
            editor.edited.connect(lambda value, field_name=field.name: tool.values.__setitem__(field_name, value))
            row.addWidget(label)
            row.addWidget(editor)
