"""Кнопки «Гизмо» и «Сетка» над сценой и кнопка «Гизмо» в окне «Игра»."""
from PyQt6.QtCore import QSettings, QSize, Qt
from PyQt6.QtGui import QAction, QKeySequence
from PyQt6.QtWidgets import QMenu, QToolButton

from ..kit import call, tr
from ..widgets.icons import set_icon
from .gizmo_options import KINDS

ICON = QSize(20, 20)
GAME_KEY = "game/gizmos"


class StayingMenu(QMenu):
    """Меню, которое не закрывается от щелчка: галочки удобно ставить подряд."""

    def mouseReleaseEvent(self, event):
        action = self.actionAt(event.position().toPoint())
        if action and action.isEnabled() and not action.isSeparator():
            action.trigger()
        else:
            super().mouseReleaseEvent(event)


def _switch(parent, options, name, shortcut=None):
    """Действие-переключатель, которое всегда совпадает с настройкой."""
    action = QAction(parent, checkable=True)

    def show():
        action.setChecked(options.values[name])
    show()
    action.toggled.connect(lambda on: options.set(name, on))
    options.changed.connect(show)
    if shortcut:
        action.setShortcut(QKeySequence(shortcut))
        action.setShortcutContext(Qt.ShortcutContext.WidgetWithChildrenShortcut)
        parent.addAction(action)
    return action


def _button(action):
    button = QToolButton()
    button.setObjectName("tool")
    button.setIconSize(ICON)
    button.setDefaultAction(action)
    return button


def scene_buttons(page, options):
    """[сетка, гизмо, список галочек] для полосы над сценой."""
    grid = _switch(page, options, "grid")
    everything = _switch(page, options, "all", "G")
    for action, icon, key in ((grid, "grid", "gizmos.grid"), (everything, "gizmos", "gizmos.all")):
        set_icon(action, icon)
        call(action.setToolTip, tr(key))
    return [_button(grid), _button(everything), _list_button(page, options)]


def _list_button(page, options):
    button = QToolButton()
    menu = StayingMenu(page)
    button.setObjectName("tool")
    button.setArrowType(Qt.ArrowType.DownArrow)
    button.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
    button.setStyleSheet("QToolButton::menu-indicator { image: none; }")
    call(button.setToolTip, tr("gizmos.list"))
    for key, on in (("gizmos.show_all", True), ("gizmos.hide_all", False)):
        action = menu.addAction("")
        call(action.setText, tr(key))
        action.triggered.connect(lambda _=False, value=on: options.set_kinds(value))
    menu.addSeparator()
    for name in KINDS:
        action = _switch(menu, options, name)
        call(action.setText, tr(f"gizmos.{name}"))
        menu.addAction(action)
    button.setMenu(menu)
    return button


class GameGizmos(QToolButton):
    """Рамки камеры поверх окна «Игра»."""

    def __init__(self, view):
        super().__init__(view)
        settings = QSettings("PG Engine", "Editor")
        set_icon(self, "gizmos")
        self.setCheckable(True)
        self.setFocusPolicy(Qt.FocusPolicy.NoFocus)     # клавиши должны оставаться у игры
        call(self.setToolTip, tr("gizmos.game"))
        self.setChecked(settings.value(GAME_KEY, True, type=bool))
        self.toggled.connect(lambda on: settings.setValue(GAME_KEY, on))
        self.toggled.connect(lambda _on: view.update())
