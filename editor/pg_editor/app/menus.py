"""Меню и панель кнопок главного окна."""
from PyQt6.QtCore import Qt
from PyQt6.QtGui import QAction, QActionGroup, QKeySequence
from PyQt6.QtWidgets import QMenu, QSizePolicy, QToolButton, QWidget

from .. import commands, kit
from ..core import presets
from ..kit import call, live_i18n, qt, themes, tr
from ..widgets.create_menu import fill_create_menu
from ..widgets.icons import icon, set_icon


class Menus:
    def __init__(self, window):
        self.window = window
        self.keep = []          # держим меню живыми: иначе они перестают переводиться
        self._file()
        self._edit()
        self.create = self._menu("menu.create")
        self._commands(self.create, commands.ORGANIZE[:1])
        self.create.addSeparator()
        self.keep += fill_create_menu(self.create, window.create)
        arrange = self._menu("menu.arrange")
        for group in (commands.ORGANIZE[1:], commands.ARRANGE):
            self._commands(arrange, group)
            arrange.addSeparator()
        world = self._menu("menu.environment")
        for preset in presets.ENVIRONMENT:
            self._action(world, f"preset.{preset}", lambda preset=preset: window.show_environment(preset))
        world.addSeparator()
        self._action(world, "bake.start", window.baking.bake)
        prefab = self._menu("menu.prefab")
        self._action(prefab, "prefab.create", window.workspace.create_prefab, "Ctrl+Shift+P")
        self._commands(prefab, commands.PREFAB)
        play = self._menu("menu.play")
        self.play = self._action(play, "play.start", window.play.toggle, "F5")
        self.pause = self._action(play, "play.pause", window.play.toggle_pause, "F6")
        self.pause.setCheckable(True)
        self.step = self._action(play, "play.step", window.play.step, "F7")
        for action, name in ((self.pause, "pause"), (self.step, "step")):
            set_icon(action, name)
            call(action.setToolTip, live_i18n.format_text("<b>{}</b>&nbsp;&nbsp;({})", tr(f"play.{name}"), action.shortcut().toString()))
        self.build = self._action(play, "scripts.build", window.play.build, "Ctrl+B")
        self._action(play, "build.title", window.builds.open, "Ctrl+Shift+B")
        self._view()
        self._toolbar()
        self.show_play(window.play)

    def _menu(self, key, parent=None):
        menu = QMenu(self.window)
        call(menu.setTitle, tr(key))
        (parent or self.window.menuBar()).addMenu(menu)
        self.keep.append(menu)
        return menu

    def _action(self, menu, key, slot, shortcut=""):
        action = QAction(self.window)
        call(action.setText, tr(key))
        action.setShortcut(QKeySequence(shortcut))
        action.triggered.connect(lambda _checked=False: slot())
        menu.addAction(action)
        self.keep.append(action)
        return action

    def _commands(self, menu, group):
        for command in group:
            self._action(menu, command.key, lambda command=command: self.window.run(command), command.shortcut)

    def _file(self):
        menu = self._menu("menu.file")
        work = self.window.workspace
        self._action(menu, "file.new_project", work.new_project, "Ctrl+Shift+N")
        self._action(menu, "file.open_project", work.open_project, "Ctrl+O")
        menu.addSeparator()
        self._action(menu, "file.new_scene", work.new_scene, "Ctrl+N")
        self.save = self._action(menu, "file.save", work.save, "Ctrl+S")
        self._action(menu, "file.save_as", work.save_as, "Ctrl+Shift+S")
        self._action(menu, "project.migrate", work.migrate)
        menu.addSeparator()
        self._action(menu, "file.quit", self.window.close, "Ctrl+Q")

    def _edit(self):
        menu = self._menu("menu.edit")
        stack = self.window.doc.undo
        self.undo = self._action(menu, "edit.undo", stack.undo, "Ctrl+Z")
        self.redo = self._action(menu, "edit.redo", stack.redo, "Ctrl+Y")
        for action, signal in ((self.undo, stack.canUndoChanged), (self.redo, stack.canRedoChanged)):
            action.setEnabled(False)
            signal.connect(action.setEnabled)
        menu.addSeparator()
        self._commands(menu, commands.EDIT)
        menu.addSeparator()
        self._action(menu, "settings.title", self.window.settings_window.open, "Ctrl+,")
        self._action(menu, "layers.title", self.window.show_layers)
        self._action(menu, "picker.everywhere", self.window.search.everywhere, "Ctrl+K")
        self._action(menu, "edit.focus", self.window.viewport.focus_selection, "F")

    def _view(self):
        menu = self._menu("menu.view")
        for dock in self.window.docks.values():
            menu.addAction(dock.toggleViewAction())
        self.mine = self._menu("panels.menu", menu)
        self.mine.aboutToShow.connect(self._fill_mine)
        self._action(menu, "inspector.another", self.window.search.new_inspector)
        self._action(menu, "ext.new", self.window.extensions.new)
        self._action(menu, "ext.restart", lambda: self.window.extensions.project and self.window.extensions.process and self.window.extensions.start())
        self._action(menu, "engine.check", lambda: self.window.extensions.engine_watch.check(now=True))
        self._action(menu, "panels.new", self.window.panels.new)
        self._action(menu, "view.reset", self.window.reset_layout)
        place = self.window.game_place
        self._action(menu, "view.game_beside", lambda: place.put(not place.beside))
        menu.addSeparator()
        self.themes = self._menu("view.theme", menu)
        self.themes.aboutToShow.connect(self._fill_themes)
        languages = self._menu("view.language", menu)
        group = QActionGroup(self.window)
        for code in kit.catalog.languages:
            action = QAction(kit.catalog.language_name(code), self.window, checkable=True)
            action.setChecked(code == kit.catalog.lang)
            action.triggered.connect(lambda _=False, code=code: kit.catalog.set_language(code))
            group.addAction(action)
            languages.addAction(action)

    def _fill_mine(self):
        self.mine.clear()
        for dock in self.window.panels.docks.values():
            self.mine.addAction(dock.toggleViewAction())

    def _fill_themes(self):
        self.themes.clear()
        for label, value in qt.theme_choices(kit.catalog):
            action = self.themes.addAction(str(label))
            action.setCheckable(True)
            action.setChecked(value == themes.choice())
            action.triggered.connect(lambda _=False, value=value: self.window.set_theme(value))

    def _toolbar(self):
        bar = self.window.addToolBar("main")
        bar.setObjectName("main")
        bar.setMovable(False)
        for action, name in ((self.save, "save"), (self.undo, "undo"), (self.redo, "redo")):
            set_icon(action, name)
            keys = action.shortcut().toString()
            call(action.setToolTip, live_i18n.format_text("<b>{}</b>&nbsp;&nbsp;({})", tr(f"{'file' if name == 'save' else 'edit'}.{name}"), keys))
            bar.addAction(action)
        create = QToolButton()
        play = QToolButton()
        play.setObjectName("play")
        play.setDefaultAction(self.play)
        set_icon(create, "plus")
        create.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextBesideIcon)
        call(create.setText, tr("menu.create"))
        create.setMenu(self.create)
        create.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        bar.addWidget(create)
        self._button(bar, "settings", "settings.title", "Ctrl+,", self.window.settings_window.open)
        box = self._button(bar, "build", "build.title", "Ctrl+Shift+B", self.window.builds.open)
        box.setToolButtonStyle(Qt.ToolButtonStyle.ToolButtonTextBesideIcon)
        call(box.setText, tr("build.button"))
        self._middle(bar, play)

    @staticmethod
    def _button(bar, picture, key, shortcut, run):
        button = QToolButton()
        set_icon(button, picture)
        call(button.setToolTip, live_i18n.format_text("<b>{}</b>&nbsp;&nbsp;({})", tr(key), shortcut))
        button.clicked.connect(lambda: run())
        bar.addWidget(button)
        return button

    def _middle(self, bar, play):
        """Игра — ровно посередине: справа столько же места, сколько слева занимают кнопки."""
        left = QWidget()
        right = QWidget()
        balance = QWidget()
        for space in (left, right):
            space.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Preferred)
        bar.addWidget(left)
        bar.addWidget(play)
        for action in (self.pause, self.step):
            bar.addAction(action)
        bar.addWidget(right)
        balance.setFixedWidth(330)
        bar.addWidget(balance)

    def show_play(self, play):
        key = "play.stop" if play.playing else "play.building" if play.building else "play.start"
        call(self.play.setText, tr(key))
        call(self.play.setToolTip, live_i18n.format_text("<b>{}</b>&nbsp;&nbsp;(F5)", tr(key)))
        self.play.setIcon(icon("stop" if play.playing else "play", "accent"))
        self.play.setEnabled(not play.building)
        self.build.setEnabled(not play.playing and not play.building)
        for action in (self.pause, self.step):
            action.setEnabled(play.playing)
        self.pause.setChecked(play.paused)
