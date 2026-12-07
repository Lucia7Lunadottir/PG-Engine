"""Меню и панель кнопок главного окна."""
from PyQt6.QtGui import QAction, QActionGroup, QKeySequence
from PyQt6.QtWidgets import QMenu, QSizePolicy, QToolButton, QWidget

from .. import commands, kit
from ..core import presets
from ..kit import call, qt, themes, tr


class Menus:
    def __init__(self, window):
        self.window = window
        self.keep = []          # держим меню живыми: иначе они перестают переводиться
        self._file()
        self._edit()
        self.create = self._menu("menu.create")
        self._commands(self.create, commands.ORGANIZE[:1])
        self.create.addSeparator()
        for preset in presets.PRESETS:
            self._action(self.create, f"preset.{preset}", lambda p=preset: window.create(p))
        arrange = self._menu("menu.arrange")
        for group in (commands.ORGANIZE[1:], commands.ARRANGE):
            self._commands(arrange, group)
            arrange.addSeparator()
        self._commands(self._menu("arrange.ui", arrange), commands.UI_ARRANGE)
        prefab = self._menu("menu.prefab")
        self._action(prefab, "prefab.create", window.workspace.create_prefab, "Ctrl+Shift+P")
        self._commands(prefab, commands.PREFAB)
        self._view()
        self._toolbar()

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
            self._action(menu, command.key, lambda c=command: self.window.run(c), command.shortcut)

    def _file(self):
        menu, work = self._menu("menu.file"), self.window.workspace
        self._action(menu, "file.new_project", work.new_project, "Ctrl+Shift+N")
        self._action(menu, "file.open_project", work.open_project, "Ctrl+O")
        menu.addSeparator()
        self._action(menu, "file.new_scene", work.new_scene, "Ctrl+N")
        self.save = self._action(menu, "file.save", work.save, "Ctrl+S")
        self._action(menu, "file.save_as", work.save_as, "Ctrl+Shift+S")
        menu.addSeparator()
        self._action(menu, "file.quit", self.window.close, "Ctrl+Q")

    def _edit(self):
        menu, stack = self._menu("menu.edit"), self.window.doc.undo
        self.undo = self._action(menu, "edit.undo", stack.undo, "Ctrl+Z")
        self.redo = self._action(menu, "edit.redo", stack.redo, "Ctrl+Y")
        for action, signal in ((self.undo, stack.canUndoChanged), (self.redo, stack.canRedoChanged)):
            action.setEnabled(False)
            signal.connect(action.setEnabled)
        menu.addSeparator()
        self._commands(menu, commands.EDIT)
        menu.addSeparator()
        self._action(menu, "edit.focus", self.window.viewport.focus_selection, "Ctrl+F")

    def _view(self):
        menu = self._menu("menu.view")
        for dock in self.window.docks.values():
            menu.addAction(dock.toggleViewAction())
        self._action(menu, "view.reset", self.window.reset_layout)
        menu.addSeparator()
        self.themes = self._menu("view.theme", menu)
        self.themes.aboutToShow.connect(self._fill_themes)
        languages, group = self._menu("view.language", menu), QActionGroup(self.window)
        for code in kit.catalog.languages:
            action = QAction(kit.catalog.language_name(code), self.window, checkable=True)
            action.setChecked(code == kit.catalog.lang)
            action.triggered.connect(lambda _=False, c=code: kit.catalog.set_language(c))
            group.addAction(action)
            languages.addAction(action)

    def _fill_themes(self):
        self.themes.clear()
        for label, value in qt.theme_choices(kit.catalog):
            action = self.themes.addAction(str(label))
            action.setCheckable(True)
            action.setChecked(value == themes.choice())
            action.triggered.connect(lambda _=False, v=value: self.window.set_theme(v))

    def _toolbar(self):
        bar = self.window.addToolBar("main")
        bar.setObjectName("main")
        bar.setMovable(False)
        for action in (self.save, self.undo, self.redo):
            bar.addAction(action)
        create, play, space = QToolButton(), QToolButton(), QWidget()
        call(create.setText, tr("menu.create_button"))
        create.setMenu(self.create)
        create.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        space.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Preferred)
        call(play.setText, tr("play.button"))
        call(play.setToolTip, tr("play.no_engine"))
        play.setEnabled(False)                  # включится, когда появится C#-движок
        for widget in (create, space, play):
            bar.addWidget(widget)
