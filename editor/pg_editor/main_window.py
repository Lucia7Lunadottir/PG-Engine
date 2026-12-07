"""Главное окно: собирает панели и команды вместе."""
from pathlib import Path

from PyQt6.QtCore import QSettings, Qt
from PyQt6.QtGui import QAction, QActionGroup, QKeySequence
from PyQt6.QtWidgets import (QApplication, QDockWidget, QFileDialog, QMainWindow, QMenu, QMessageBox,
                             QSizePolicy, QTabWidget, QToolButton, QWidget)

from . import kit, presets
from .document import Document
from .kit import call, qt, themes, tr
from .panels.console import ConsolePanel, log
from .panels.graph import GraphEditor
from .panels.hierarchy import HierarchyPanel
from .panels.inspector import InspectorPanel
from .panels.project import ProjectPanel
from .panels.ui_designer import UiDesigner
from .panels.viewport import Viewport

SCENE_FILTER = "PG Scene (*.pgscene)"
LEFT, RIGHT, BOTTOM = (Qt.DockWidgetArea.LeftDockWidgetArea, Qt.DockWidgetArea.RightDockWidgetArea,
                       Qt.DockWidgetArea.BottomDockWidgetArea)


class MainWindow(QMainWindow):
    def __init__(self, theme_manager=None):
        super().__init__()
        self.themes, self.doc, self.project = theme_manager, Document(), None
        self.settings = QSettings("PG Engine", "Editor")
        self.resize(1500, 920)
        self.doc.reset(presets.starter(self.doc))
        self.viewport = Viewport(self.doc)
        self.tabs = QTabWidget()
        self.tabs.setDocumentMode(True)
        self.tabs.tabBar().setDrawBase(False)
        for page, key in ((self.viewport, "tab.scene"), (UiDesigner(self.doc), "tab.ui"),
                          (GraphEditor(self.doc, "shader"), "tab.shader"), (GraphEditor(self.doc, "vfx"), "tab.vfx")):
            call(self.tabs.addTab, page, tr(key))
        self.setCentralWidget(self.tabs)
        self.inspector, self.files, self.console = InspectorPanel(self.doc), ProjectPanel(), ConsolePanel()
        self.hierarchy = HierarchyPanel(self.doc)
        self.docks = {}
        for name, widget, area in (("hierarchy", self.hierarchy, LEFT), ("inspector", self.inspector, RIGHT),
                                   ("project", self.files, BOTTOM), ("console", self.console, BOTTOM)):
            dock = QDockWidget()
            dock.setObjectName(name)
            call(dock.setWindowTitle, tr(f"panel.{name}"))
            dock.setWidget(widget)
            self.addDockWidget(area, dock)
            self.docks[name] = dock
        self.setCorner(Qt.Corner.BottomRightCorner, RIGHT)
        self.tabifyDockWidget(self.docks["project"], self.docks["console"])
        self.docks["project"].raise_()
        self.resizeDocks([self.docks["hierarchy"], self.docks["inspector"]], [270, 380], Qt.Orientation.Horizontal)
        self.resizeDocks([self.docks["project"]], [210], Qt.Orientation.Vertical)
        self.default_layout = self.saveState()
        self._menus()
        self._toolbar()
        self.statusBar()
        self.tabs.currentChanged.connect(lambda i: self.inspector.show_section(self.section))
        self.files.open_scene.connect(self.open_scene)
        self.doc.path_changed.connect(self._title)
        self.doc.undo.cleanChanged.connect(self._title)
        self._title()
        if geometry := self.settings.value("geometry"):
            self.restoreGeometry(geometry)
        if state := self.settings.value("layout"):
            self.restoreState(state)
        log.info(str(tr("console.ready")))

    @property
    def section(self):
        return self.tabs.currentWidget().section

    # --- меню -----------------------------------------------------------------
    def _action(self, menu, key, slot, shortcut=None):
        action = QAction(self)
        call(action.setText, tr(key))
        if shortcut:
            action.setShortcut(QKeySequence(shortcut))
        action.triggered.connect(lambda _checked=False: slot())
        menu.addAction(action)
        return action

    def _menu(self, key, parent=None):
        menu = QMenu(self)
        call(menu.setTitle, tr(key))
        (parent or self.menuBar()).addMenu(menu)
        return menu

    def _menus(self):
        file = self._menu("menu.file")
        self._action(file, "file.new_project", self.new_project, "Ctrl+Shift+N")
        self._action(file, "file.open_project", self.open_project, "Ctrl+O")
        file.addSeparator()
        self._action(file, "file.new_scene", self.new_scene, "Ctrl+N")
        self.save_action = self._action(file, "file.save", self.save, "Ctrl+S")
        self._action(file, "file.save_as", self.save_as, "Ctrl+Shift+S")
        file.addSeparator()
        self._action(file, "file.quit", self.close, "Ctrl+Q")

        edit = self._menu("menu.edit")
        self.undo_action = self._action(edit, "edit.undo", self.doc.undo.undo, "Ctrl+Z")
        self.redo_action = self._action(edit, "edit.redo", self.doc.undo.redo, "Ctrl+Y")
        for action, signal in ((self.undo_action, self.doc.undo.canUndoChanged), (self.redo_action, self.doc.undo.canRedoChanged)):
            action.setEnabled(False)
            signal.connect(action.setEnabled)
        edit.addSeparator()
        self._action(edit, "edit.duplicate", lambda: self._on_selection(self.doc.duplicate, "edit.duplicate"), "Ctrl+D")
        self._action(edit, "edit.delete", lambda: self._on_selection(self.doc.delete, "edit.delete"), "Delete")
        self._action(edit, "edit.focus", self.viewport.focus_selection, "Ctrl+F")

        self.create_menu = self._menu("menu.create")
        for preset in presets.PRESETS:
            self._action(self.create_menu, f"preset.{preset}", lambda p=preset: self.create(p))

        view = self._menu("menu.view")
        for dock in self.docks.values():
            view.addAction(dock.toggleViewAction())
        self._action(view, "view.reset", lambda: self.restoreState(self.default_layout))
        view.addSeparator()
        self.theme_menu = self._menu("view.theme", view)
        self.theme_menu.aboutToShow.connect(self._fill_themes)
        languages = self._menu("view.language", view)
        group = QActionGroup(self)
        for code in kit.catalog.languages:
            action = QAction(kit.catalog.language_name(code), self, checkable=True)
            action.setChecked(code == kit.catalog.lang)
            action.triggered.connect(lambda _=False, c=code: kit.catalog.set_language(c))
            group.addAction(action)
            languages.addAction(action)

    def _fill_themes(self):
        self.theme_menu.clear()
        chosen = themes.choice()
        for label, value in qt.theme_choices(kit.catalog):
            action = self.theme_menu.addAction(str(label))
            action.setCheckable(True)
            action.setChecked(value == chosen)
            action.triggered.connect(lambda _=False, v=value: self.themes and self.themes.apply(qt.pick_theme(v)))

    def _toolbar(self):
        bar = self.addToolBar("main")
        bar.setObjectName("main")
        bar.setMovable(False)
        bar.addAction(self.save_action)
        bar.addAction(self.undo_action)
        bar.addAction(self.redo_action)
        create = QToolButton()
        call(create.setText, tr("menu.create_button"))
        create.setMenu(self.create_menu)
        create.setPopupMode(QToolButton.ToolButtonPopupMode.InstantPopup)
        bar.addWidget(create)
        space = QWidget()
        space.setSizePolicy(QSizePolicy.Policy.Expanding, QSizePolicy.Policy.Preferred)
        bar.addWidget(space)
        play = QToolButton()
        call(play.setText, tr("play.button"))
        call(play.setToolTip, tr("play.no_engine"))
        play.setEnabled(False)          # включится, когда появится C#-движок
        bar.addWidget(play)

    # --- команды ----------------------------------------------------------------
    def _on_selection(self, command, key):
        if chosen := list(self.doc.selection[self.section]):
            command(tr(key), self.section, chosen)

    def create(self, preset):
        self.tabs.setCurrentWidget(self.viewport)
        presets.create(self.doc, preset)

    def _title(self, *_):
        name = Path(self.doc.path).name if self.doc.path else str(tr("file.untitled"))
        self.setWindowTitle(f"{name}[*] — PG Engine")
        self.setWindowModified(not self.doc.undo.isClean())

    def _error(self, key, error):
        log.error("%s %s", tr(key), error)
        QMessageBox.warning(self, "PG Engine", f"{tr(key)}\n\n{error}")

    def can_discard(self):
        """Спросить про несохранённое. False — остаёмся в текущей сцене."""
        focus = QApplication.focusWidget()
        if focus:
            focus.clearFocus()          # дописать значение из поля, которое ещё редактируют
        if self.doc.undo.isClean():
            return True
        box = QMessageBox(QMessageBox.Icon.Question, "PG Engine", str(tr("save.question")), parent=self)
        save = box.addButton(str(tr("save.yes")), QMessageBox.ButtonRole.AcceptRole)
        drop = box.addButton(str(tr("save.no")), QMessageBox.ButtonRole.DestructiveRole)
        cancel = box.addButton(str(tr("save.cancel")), QMessageBox.ButtonRole.RejectRole)
        box.setDefaultButton(save)
        box.setEscapeButton(cancel)
        box.exec()
        return box.clickedButton() is drop or (box.clickedButton() is save and self.save())

    def new_scene(self):
        if self.can_discard():
            self.doc.reset(presets.starter(self.doc))

    def open_scene(self, path):
        if self.can_discard():
            self._load(path)

    def _load(self, path):
        try:
            self.doc.load(path)
            log.info("%s %s", tr("file.opened"), path)
            return True
        except (OSError, ValueError) as error:
            self._error("file.open_failed", error)
            return False

    def save(self):
        return self._save_to(self.doc.path) if self.doc.path else self.save_as()

    def save_as(self):
        start = str(Path(self.project or Path.home()) / "Scene.pgscene")
        path, _ = QFileDialog.getSaveFileName(self, str(tr("file.save_as")), start, SCENE_FILTER)
        if path and not path.endswith(".pgscene"):
            path += ".pgscene"
            if Path(path).exists():     # о замене этого имени диалог не спрашивал
                self._error("file.save_failed", f"{path}: {tr('file.exists')}")
                return False
        return bool(path) and self._save_to(path)

    def _save_to(self, path):
        focus = QApplication.focusWidget()
        if focus:
            focus.clearFocus()
        try:
            self.doc.save(path)
        except OSError as error:
            self._error("file.save_failed", error)
            return False
        log.info("%s %s", tr("file.saved"), path)
        return True

    def new_project(self):
        folder = QFileDialog.getExistingDirectory(self, str(tr("file.new_project")))
        if folder and self.can_discard():
            self.make_project(folder)

    def make_project(self, folder):
        """Создать папки и первую сцену; существующие файлы не трогаем."""
        scene = Path(folder) / "Scenes" / "Main.pgscene"
        try:
            for name in ("Scenes", "Scripts", "Models", "Textures", "Audio"):
                (Path(folder) / name).mkdir(exist_ok=True)
            if not scene.exists():
                fresh = Document()
                fresh.reset(presets.starter(fresh))
                fresh.save(scene)
        except OSError as error:
            return self._error("file.save_failed", error)
        self.show_project(folder)

    def open_project(self):
        folder = QFileDialog.getExistingDirectory(self, str(tr("file.open_project")))
        if folder and self.can_discard():
            self.show_project(folder)

    def show_project(self, folder):
        self.project = str(folder)
        self.files.set_root(folder)
        main = Path(folder) / "Scenes" / "Main.pgscene"
        if not (main.exists() and self._load(main)):
            self.doc.reset(presets.starter(self.doc))   # чтобы Ctrl+S не записал сцену прошлого проекта

    def closeEvent(self, event):
        if not self.can_discard():
            return event.ignore()
        self.settings.setValue("geometry", self.saveGeometry())
        self.settings.setValue("layout", self.saveState())
        log.removeHandler(self.console.handler)
        event.accept()
