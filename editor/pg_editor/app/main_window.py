"""Главное окно: только собирает части вместе."""
from pathlib import Path

from PyQt6.QtCore import QEvent, QSettings, Qt
from PyQt6.QtWidgets import QDockWidget, QMainWindow, QStackedWidget, QTabWidget

from ..core import layout, presets, rects, ui_presets
from ..core.document import Document
from ..core.prefabs import PrefabError
from ..kit import call, qt, tr
from .animator import AnimatorActions
from .animation import AnimationActions
from .assets import AssetActions
from .baking import BakeActions, NavBakeActions
from .bone_actions import BoneActions
from .build import BuildActions
from .code_editor import find_component, open_script
from .controls import ControlsActions
from .extensions import Extensions
from .file_links import FileLinks
from .game_dock import GamePlace
from .graphs import ShaderActions, VfxActions
from .layers_window import LayersWindow
from .maximize import Maximizer
from .menus import Menus
from .my_panels import MyPanels
from ..panels.animation.panel import AnimationPanel
from ..panels.animator.panel import AnimatorPanel
from ..panels.inspector.field_keys import FieldKeys
from ..panels.shared.canvas import SectionView
from ..panels.console.panel import ConsolePanel, log
from ..panels.graph.panel import GraphEditor
from ..panels.hierarchy.panel import HierarchyPanel
from ..panels.input.panel import InputEditor
from ..panels.inspector.panel import InspectorPanel
from ..panels.mixer.panel import MixerPanel
from ..panels.texts.panel import TextsPanel
from ..panels.profiler.panel import ProfilerPanel
from ..panels.project.panel import ProjectPanel
from ..panels.interface.panel import InterfacePage
from ..scene.game_view import GameView
from ..scene.page import ScenePage
from .pages import PageActions
from .play import PlayController
from .references import References
from .renames import Renames, ScriptWatch
from .sound import SoundActions
from .settings import SettingsActions
from .search_window import SearchActions
from .texts import TextActions
from .workspace import Workspace

LEFT, RIGHT, BOTTOM = (Qt.DockWidgetArea.LeftDockWidgetArea, Qt.DockWidgetArea.RightDockWidgetArea,
                       Qt.DockWidgetArea.BottomDockWidgetArea)


class MainWindow(QMainWindow):
    def __init__(self, theme_manager=None, engine=None):
        super().__init__()
        self.themes, self.doc = theme_manager, Document()
        self.engine = engine(self.doc) if engine else None
        self.settings = QSettings("PG Engine", "Editor")
        self.doc.reset(presets.starter(self.doc))
        self.workspace = Workspace(self.doc, self)
        self.resize(1500, 920)
        self._build_tabs()
        self._build_docks()
        self.assets = self.inspector.assets = AssetActions(self.doc, self.workspace, self.viewport)
        self.play = PlayController(self.doc, self.workspace, self.game_view, preview=self.engine)
        self.clips = AnimationActions(self.doc, self.workspace, self.animation, self.viewport, self.engine)
        FieldKeys(self.inspector).wanted.connect(self.clips.key_field)
        self.animators, self.bones = AnimatorActions(self), BoneActions(self)
        self.shaders = ShaderActions(self.doc, self.workspace, self.shader_page, lambda: self.tabs.setCurrentWidget(self.shader_page))
        self.effects = VfxActions(self.doc, self.workspace, self.vfx_page, lambda: self.tabs.setCurrentWidget(self.vfx_page))
        self.sound, self.languages = SoundActions(self), TextActions(self)
        self.pages = PageActions(self.doc, self.workspace, self.ui_page, lambda: self.tabs.setCurrentWidget(self.ui_page))
        self.baking, self.nav_baking = (kind(self.doc, self.workspace, self.engine, self.statusBar().showMessage) for kind in (BakeActions, NavBakeActions))
        self.controls = ControlsActions(self.doc, self.workspace, self.input_editor)
        self.panels, self.renames, self.script_watch = MyPanels(self), Renames(self.doc, self.workspace, self.files), ScriptWatch(self)
        self.settings_window = SettingsActions(self)
        self.search, self.extensions, self.builds = SearchActions(self), Extensions(self), BuildActions(self)
        self.menus, self.maximizer, self.links, self.references = Menus(self), Maximizer(self), FileLinks(self), References(self)
        self._connect()
        self._title()
        for key, restore in (("geometry", self.restoreGeometry), ("layout", self.restoreState)):
            if saved := self.settings.value(key):
                restore(saved)
        self.game_place.restore()
        log.info(str(tr("console.ready")))

    def _build_tabs(self):
        self.tabs = QTabWidget()
        self.tabs.setDocumentMode(True)
        self.tabs.tabBar().setDrawBase(False)
        self.scene_page = ScenePage(self.doc, self.engine)
        self.viewport = self.scene_page.viewport
        self.game_view, self.input_editor, self.animator = GameView(), InputEditor(self.doc), AnimatorPanel(self.doc)
        self.ui_page = InterfacePage(self.doc)
        self.shader_page, self.vfx_page = GraphEditor(self.doc, "shader"), GraphEditor(self.doc, "vfx")
        for page, key in ((self.scene_page, "tab.scene"), (self.game_view, "tab.game"), (self.ui_page, "tab.ui"), (self.input_editor, "tab.input"),
                          (self.shader_page, "tab.shader"), (self.vfx_page, "tab.vfx"), (self.animator, "tab.animator")):
            call(self.tabs.addTab, page, tr(key))
        self.setCentralWidget(self.tabs)

    def _build_docks(self):
        self.hierarchy, self.inspector, self.properties = HierarchyPanel(self.doc), InspectorPanel(self.doc), QStackedWidget()     # «Свойства» объекта или страницы
        self.scene_page.references = self.inspector         # полю Hint у «Двигать» нужен выбор объекта, как в «Свойствах»
        for page in (self.inspector, self.ui_page.pages.styles):
            self.properties.addWidget(page)
        self.files, self.console, self.animation, self.profiler, self.docks = ProjectPanel(), ConsolePanel(), AnimationPanel(self.doc), ProfilerPanel(), {}
        self.mixer, self.texts = MixerPanel(self.doc), TextsPanel(self.doc)
        for name, widget, area in (("hierarchy", self.hierarchy, LEFT), ("inspector", self.properties, RIGHT),
                                   ("project", self.files, BOTTOM), ("console", self.console, BOTTOM), ("animation", self.animation, BOTTOM),
                                   ("profiler", self.profiler, BOTTOM), ("mixer", self.mixer, BOTTOM), ("texts", self.texts, BOTTOM)):
            dock = QDockWidget()
            dock.setObjectName(name)
            call(dock.setWindowTitle, tr(f"panel.{name}"))
            dock.setWidget(widget)
            self.addDockWidget(area, dock)
            self.docks[name] = dock
        self.setCorner(Qt.Corner.BottomRightCorner, RIGHT)
        row = ("project", "console", "animation", "profiler", "mixer", "texts")
        for left, right in zip(row, row[1:]):
            self.tabifyDockWidget(self.docks[left], self.docks[right])
        self.docks["project"].raise_()
        self.resizeDocks([self.docks["hierarchy"], self.docks["inspector"]], [270, 380], Qt.Orientation.Horizontal)
        self.resizeDocks([self.docks["project"]], [190], Qt.Orientation.Vertical)
        self.game_place = GamePlace(self)
        self.default_layout = self.saveState()

    def _connect(self):
        self._connect_files()
        self.tabs.currentChanged.connect(lambda _i: (self.inspector.show_section(self.section), self._count()))
        for moment in (self.tabs.currentChanged, self.ui_page.stack.currentChanged):
            moment.connect(lambda _i: self.extensions.windows.show_properties(1 if self.tabs.currentWidget() is self.ui_page and self.ui_page.stack.currentIndex() else 0))
        self.workspace.project_opened.connect(self.files.set_root)
        self.ui_page.view.picture_dropped.connect(lambda path, x, y: self.pages.drop_picture(self.assets.bring(path), x, y))
        self.inspector.layers_wanted.connect(self.show_layers)
        self.inspector.file_wanted.connect(lambda key: self.assets.open_settings(Path(self.workspace.project) / key))
        self.console.open_code.connect(self._open_place)
        self.inspector.script_wanted.connect(lambda path: open_script(path, self.workspace.project))
        self.inspector.code_wanted.connect(self._open_component)
        self.inspector.command_wanted.connect(lambda name, item: self.extensions.commands.pressed(name, item))      # кнопки компонентов: «Запечь…»
        self.inspector.tool_wanted.connect(lambda name, values: (self.tabs.setCurrentWidget(self.scene_page), self.scene_page.take_tool(name, values)))
        self.doc.selected.connect(lambda _section: self._count())
        self.hierarchy.command.connect(self.run_in_scene)
        self.hierarchy.prefab_requested.connect(self.workspace.create_prefab)
        self.viewport.file_dropped.connect(self.assets.drop)
        self.assets.settings_opened.connect(self.inspector.show_section)
        self.workspace.project_opened.connect(lambda folder: setattr(self.inspector, "project", folder))
        self.doc.selected.connect(self._back_from_material)
        for page in (self.tabs.widget(i) for i in range(self.tabs.count())):
            if isinstance(getattr(page, "view", None), SectionView):        # щелчок по уже выделенной ноде тоже возвращает её свойства
                page.view.touched.connect(lambda section=page.section: self.inspector.show_section(section))
        self.hierarchy.focus_requested.connect(self._focus)
        self.play.changed.connect(self._play_changed)
        self.play.building_soon.connect(self.controls.write_code)
        if self.engine:
            self.engine.ready.connect(lambda device: log.info("%s %s", tr("engine.ready"), device))
            self.engine.lost.connect(lambda key: log.warning(str(tr(key))))
            self.assets.listen(self.engine)
            self.workspace.project_opened.connect(self.engine.open_project)
            self.engine.start()
        self.doc.path_changed.connect(self._title)
        self.doc.undo.cleanChanged.connect(self._title)

    def _connect_files(self):
        """Панель «Проект»."""
        self.files.open_scene.connect(self.workspace.open_scene)
        self.files.failed.connect(lambda text: self.workspace.error("file.save_failed", text))
        self.files.script_requested.connect(self.workspace.ask_script)
        self.files.open_controller.connect(self.animators.open_file)
        self.files.open_script.connect(lambda path: open_script(path, self.workspace.project))
        self.files.entity_dropped.connect(self._prefab_from)
        self.files.picked.connect(lambda path: path.endswith(".cs") and Path(path).is_file() and self.inspector.show_script(path))
        self.files.place_prefab.connect(lambda path: self.workspace.place_prefab(path, self.viewport.camera.target))
        self.files.place_model.connect(lambda path: self.assets.place_model(path, self.viewport.camera.target))
        self.files.picked.connect(self.sound.show_file)
        self.assets.sound_dropped.connect(self.sound.place)
        self.files.picked.connect(self.assets.open_settings)
        self.files.picked_many.connect(self.assets.open_many)
        self.files.files_dropped.connect(self.assets.bring_all)
        self.files.open_page.connect(self.pages.open)
        self.files.convert_requested.connect(lambda path: self.assets.convert(path, self.viewport.camera.target))
        self.files.pony_requested.connect(self.assets.ponies.open)

    @property
    def section(self):
        return self.tabs.currentWidget().section

    def show_layers(self):
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        window = LayersWindow(self.workspace.project, self)
        window.setAttribute(Qt.WidgetAttribute.WA_DeleteOnClose)
        window.changed.connect(self.inspector.refresh)
        window.open()
        return window

    def _open_component(self, name):
        if found := find_component(self.workspace.project, name):
            open_script(found[0], self.workspace.project, found[1])

    def _prefab_from(self, ids):
        self.doc.select("scene", [i for i in ids if i in self.doc.data["scene"]])
        self.workspace.create_prefab()

    def _open_place(self, file, line):
        """Двойной щелчок по ошибке: открыть файл на этой строке."""
        path = layout.root(self.workspace.project or "") / file
        if not self.links.logic.problems.reveal(file, line) and path.is_file():      # C# из «Логики» — граф на узле, а не .cs
            open_script(str(path), self.workspace.project, line)

    def _count(self):
        """Внизу окна: сколько выделено."""
        n = len(self.doc.selection[self.section])
        self.statusBar().showMessage(str(tr("status.selected", n)) if n else "")

    def _back_from_material(self, section):
        """Выделили что-то в сцене — «Свойства» снова показывают сцену."""
        if section == self.section and self.doc.selection[section]:
            self.inspector.show_section(section)

    def changeEvent(self, event):
        """Вернулись в окно: вдруг модель пересохранили в Blender."""
        super().changeEvent(event)
        if event.type() == QEvent.Type.ActivationChange and self.isActiveWindow() and self.engine:
            self.engine.refresh_files()

    def run(self, command):
        self._trigger(command, self.section)

    def run_in_scene(self, command):
        self._trigger(command, "scene")

    def _trigger(self, command, section):
        try:
            command.trigger(self.doc, section)
        except PrefabError as error:            # правило нарушено — объясняем словами
            self.workspace.explain(str(error))

    def _focus(self):
        """Двойной щелчок в списке: показать объект там, где его правят."""
        chosen = self.doc.selection["scene"]
        if chosen and rects.is_element(self.doc.data["scene"][chosen[-1]]):
            self.pages.open_key("")
            self.tabs.setCurrentWidget(self.ui_page)
        else:
            self.viewport.focus_selection()

    def create(self, preset):
        self.tabs.setCurrentWidget(self.ui_page if preset in ui_presets.ELEMENTS else self.scene_page)
        presets.create(self.doc, preset)

    def show_environment(self, preset):
        self.tabs.setCurrentWidget(self.scene_page)
        presets.find_or_create(self.doc, preset)
        self.extensions.windows.inspector_dock().raise_()

    def set_theme(self, choice):
        if self.themes:
            self.themes.apply(qt.pick_theme(choice))

    def _play_changed(self):
        self.menus.show_play(self.play)
        self.profiler.use(self.play.session)
        self.mixer.use(self.play.session)
        (self.game_place.bring if self.play.playing else self.game_place.leave)()
        if self.play.building:
            self.docks["console"].raise_()

    def reset_layout(self):
        self.maximizer.restore()
        self.restoreState(self.default_layout)
        self.game_place.put(self.game_place.beside)

    def _title(self, *_):
        name = Path(self.doc.path).name if self.doc.path else str(tr("file.untitled"))
        self.setWindowTitle(f"{name}[*] — PG Engine")
        self.setWindowModified(not self.doc.undo.isClean())

    def closeEvent(self, event):
        if not self.workspace.can_discard():
            return event.ignore()
        self.maximizer.restore()            # развёрнутую панель в раскладку не записываем
        self.settings.setValue("geometry", self.saveGeometry())
        self.settings.setValue("layout", self.saveState())
        self.doc.undo.blockSignals(True)        # иначе стек отмены сообщит о себе уже закрытому окну
        log.removeHandler(self.console.handler)
        self.play.close()
        self.builds.stop()
        self.extensions.builder.stop()
        self.extensions.stop()
        self.pages.stop()
        self.sound.stop()
        self.assets.converter.stop()
        self.controls.watch.stop()
        if self.engine:
            self.engine.stop()
        event.accept()
