"""
Главное окно редактора. Само почти ничего не делает — собирает части вместе:

    window_parts.py   — из чего окно состоит: вкладки в середине и панели по краям;
    *Actions (app/*)  — «действия»: материалы и модели (assets.py), игра (play.py), графы (graphs.py)…;
    window_wiring.py  — какие сигналы панелей куда подключены.

Здесь остались только короткие обработчики, которым нужны сразу несколько частей окна.
"""
from pathlib import Path

from PyQt6.QtCore import QEvent, QSettings, Qt
from PyQt6.QtWidgets import QMainWindow

from ..core import layout, presets, rects, ui_presets, ui_templates
from ..core.document import Document
from ..core.prefabs import PrefabError
from ..kit import qt, tr
from .stall_watch import StallWatch
from ..core.log import log
from ..engine.lod_preview import LodPreview
from .animation import AnimationActions
from .animator import AnimatorActions
from .assets import AssetActions
from .dock_edges import DockEdges
from .baking import BakeActions, NavBakeActions
from .bone_actions import BoneActions
from .build import BuildActions
from .code_editor import find_component, open_script
from .controls import ControlsActions
from .extensions import Extensions
from .file_links import FileLinks
from .behaviour_watch import BehaviourWatch
from .graphs import KindGraphActions, ShaderActions, VfxActions
from .layers_link import LayersLink
from .tile_palette import TilePaletteLink
from .sprite_editor import SpriteEditorLink
from .sprite_bones import SpriteBonesLink
from .maximize import Maximizer
from .menus import Menus
from .my_panels import MyPanels
from .pages import PageActions
from .play import PlayController
from .references import References
from .renames import Renames, ScriptWatch
from .search_window import SearchActions
from .settings import SettingsActions
from .sound import SoundActions
from .texts import TextActions
from .window_parts import LAYOUT_VERSION, build_docks, build_tabs
from .window_wiring import connect_all
from .workspace import Workspace


class MainWindow(QMainWindow):
    """QMainWindow — окно Qt с меню, вкладками в середине и местами для панелей по краям."""

    def __init__(self, theme_manager=None, engine=None):
        """theme_manager — темы редактора (kit), engine — как запустить движок (None — без движка, в тестах)."""
        super().__init__()
        self.themes = theme_manager
        self.doc = Document()
        self.engine = engine(self.doc) if engine else None
        self.settings = QSettings("PG Engine", "Editor")       # где Qt хранит раскладку окна между запусками
        self.stalls = StallWatch(self)                         # где редактор зависает: ~/.cache/pg-engine/stalls.log
        self.doc.reset(presets.starter(self.doc))
        self.workspace = Workspace(self.doc, self)
        self.resize(1500, 920)
        self.docks_put_back = set()                            # доки, которые встали на свои сохранённые места
        self.docks_added = set()                               # доки, которые уже были в окне: их переставляют, а не возвращают
        self.dock_edges = DockEdges(self)                      # панель у края окна — колонкой или строкой во всё окно
        build_tabs(self)
        build_docks(self)
        self._create_actions()
        connect_all(self)
        self.title()
        self.default_layout = self.saveState(LAYOUT_VERSION)       # «Окно → Сбросить раскладку» вернёт это; все панели уже на местах
        self._restore_layout()
        log.info(str(tr("console.ready")))

    def _create_actions(self):
        """Части, которые делают дело (материалы, игра, графы, звук…). Порядок важен: следующие берут предыдущие."""
        self.assets = AssetActions(self.doc, self.workspace, self.viewport)
        self.inspector.assets = self.assets
        self.play = PlayController(self.doc, self.workspace, self.game_view, preview=self.engine)
        self.clips = AnimationActions(self.doc, self.workspace, self.animation, self.viewport, self.engine)
        self.animators = AnimatorActions(self)
        self.bones = BoneActions(self)
        self.shaders = ShaderActions(self.doc, self.workspace, self.shader_page, lambda: self.tabs.setCurrentWidget(self.shader_page.host))
        self.effects = VfxActions(self.doc, self.workspace, self.vfx_page, lambda: self.tabs.setCurrentWidget(self.vfx_page.host))
        self.own_graphs = KindGraphActions(self.doc, self.workspace, self.graph_page, lambda: self.tabs.setCurrentWidget(self.graph_page.host))
        self.behaviour_watch = BehaviourWatch(self)
        self.sound = SoundActions(self)
        self.languages = TextActions(self)
        self.pages = PageActions(self.doc, self.workspace, self.ui_page, lambda: self.tabs.setCurrentWidget(self.ui_page))
        self.baking = BakeActions(self.doc, self.workspace, self.engine, self.statusBar().showMessage)
        self.nav_baking = NavBakeActions(self.doc, self.workspace, self.engine, self.statusBar().showMessage)
        self.controls = ControlsActions(self.doc, self.workspace, self.input)
        self.layers = LayersLink(self.workspace)           # само окно «Слои и теги» — на C#; здесь его списки и запись в файл проекта
        self.layers.changed.connect(self.inspector.refresh)
        self.panels = MyPanels(self)
        self.renames = Renames(self.doc, self.workspace, self.files)
        self.script_watch = ScriptWatch(self)
        self.settings_window = SettingsActions(self)
        self.search = SearchActions(self)
        self.extensions = Extensions(self)
        self.tile_palette = TilePaletteLink(self)          # окно палитры — на C# (engine/src/PG.Editor/Tiles)
        self.sprite_editor = SpriteEditorLink(self)        # «Редактор спрайтов» — на C# (engine/src/PG.Editor/Sprites)
        self.sprite_bones = SpriteBonesLink(self)          # «Кости спрайта» — на C# (engine/src/PG.Editor/Bones)
        self.lod_preview = LodPreview()                     # снимки уровней LOD для «Свойств» модели (Inspector/LodBar.cs)
        self.lod_preview.ready.connect(self.extensions.note_changed)
        self.builds = BuildActions(self)
        self.menus = Menus(self)
        self.maximizer = Maximizer(self)
        self.links = FileLinks(self)
        self.references = References(self)

    def _restore_layout(self):
        """Размер окна и раскладку панелей — как при прошлом закрытии."""
        for key, restore in (("geometry", self.restoreGeometry), ("layout", lambda saved: self.restoreState(saved, LAYOUT_VERSION))):
            saved = self.settings.value(key)
            if saved:
                restore(saved)
        self.layout_restored = True                 # доки, созданные позже (окна на C#), встанут на свои места сами
        self.game_place.restore()
        self.tabs.choose_named(self.settings.value("center", ""))

    # --- обработчики: им нужны сразу несколько частей окна (подключены в window_wiring.py) ---------------
    def addDockWidget(self, area, dock, *orientation):
        """Док появился после того, как раскладку уже поставили (окна на C# приходят позже): встать туда,
        где он был при закрытии. Его код потом позовёт tabifyDockWidget — для него это уже не сделается.
        «Справа» — значит под «Свойствами»: все доки окна в одной области (app/center_docks.py), и отдельный
        правый край у окна был бы узкой полоской у самой рамки."""
        self.dock_edges.watch(dock)
        if self._put_where_it_was(dock):
            return
        inspector = getattr(self, "docks", {}).get("inspector")
        right = area == Qt.DockWidgetArea.RightDockWidgetArea
        if right and inspector is not None and dock is not inspector and inspector.isVisible() and not inspector.isFloating():
            super().addDockWidget(self.dockWidgetArea(inspector), dock)
            self.splitDockWidget(inspector, dock, Qt.Orientation.Vertical)
            return
        super().addDockWidget(area, dock, *orientation)

    def tabifyDockWidget(self, first, second):
        """Вкладкой к другому — только если док не вернулся на своё сохранённое место."""
        if second in self.docks_put_back:
            return
        super().tabifyDockWidget(first, second)

    def _put_where_it_was(self, dock):
        first_time = dock not in self.docks_added
        self.docks_added.add(dock)
        if not first_time or not getattr(self, "layout_restored", False) or not dock.objectName():
            return False
        if not self.restoreDockWidget(dock):        # Qt знает место, только если док с этим именем был при закрытии
            return False
        self.docks_put_back.add(dock)
        return True

    @property
    def section(self):
        """Раздел документа текущей вкладки: scene, shader, vfx…"""
        return self.tabs.currentWidget().section

    def show_layers(self):
        """Окно «Слои и теги». Без проекта — подсказка."""
        if not self.workspace.project:
            return self.workspace.explain("assets.no_project")
        self.extensions.windows.open_dialog("layers")       # само окно — на C# (engine/src/PG.Editor/Layers)
        return self.layers

    def open_component(self, name):
        """«Редактировать скрипт» у компонента: найти его .cs и открыть на нужной строке."""
        found = find_component(self.workspace.project, name)
        if found:
            open_script(found[0], self.workspace.project, found[1])

    def prefab_from(self, ids):
        """Объекты перетащили из «Иерархии» в «Проект» — сделать из них префаб."""
        self.doc.select("scene", [item_id for item_id in ids if item_id in self.doc.data["scene"]])
        self.workspace.create_prefab()

    def open_place(self, file, line):
        """Двойной щелчок по ошибке: открыть файл на этой строке."""
        path = layout.root(self.workspace.project or "") / file
        if not self.links.logic.problems.reveal(file, line) and path.is_file():      # C# из «Логики» — граф на узле, а не .cs
            open_script(str(path), self.workspace.project, line)

    def count_selected(self):
        """Внизу окна: сколько выделено."""
        count = len(self.doc.selection[self.section])
        self.statusBar().showMessage(str(tr("status.selected", count)) if count else "")

    def back_from_material(self, section):
        """Выделили что-то в сцене — «Свойства» снова показывают сцену."""
        if section == self.section and self.doc.selection[section]:
            self.inspector.show_section(section)

    def changeEvent(self, event):
        """Вернулись в окно: вдруг модель пересохранили в Blender."""
        super().changeEvent(event)
        if event.type() == QEvent.Type.ActivationChange and self.isActiveWindow() and self.engine:
            self.engine.refresh_files()

    def run(self, command):
        """Команда меню (commands.py) для раздела текущей вкладки."""
        self._trigger(command, self.section)

    def run_in_scene(self, command):
        """Команда из меню «Иерархии» — всегда для сцены."""
        self._trigger(command, "scene")

    def _trigger(self, command, section):
        """Выполнить команду; нарушила правило префабов — объяснить словами, а не упасть."""
        try:
            command.trigger(self.doc, section)
        except PrefabError as error:            # правило нарушено — объясняем словами
            self.workspace.explain(str(error))

    def focus(self):
        """Двойной щелчок в списке: показать объект там, где его правят."""
        chosen = self.doc.selection["scene"]
        if chosen and rects.is_element(self.doc.data["scene"][chosen[-1]]):
            self.pages.open_key("")
            self.tabs.setCurrentWidget(self.ui_page)
        else:
            self.viewport.focus_selection()

    def create(self, preset):
        """Меню «Создать»: объект сцены или элемент интерфейса — и показать вкладку, где он виден."""
        page = self.ui_page if preset in ui_presets.ELEMENTS else self.scene_page
        self.tabs.setCurrentWidget(page)
        if preset in ui_templates.TEMPLATES:
            ui_templates.create(self.doc, preset, self.workspace.project, self.doc.path)
            return
        presets.create(self.doc, preset, project=self.workspace.project)

    def show_environment(self, preset):
        """«Окно → Освещение/Небо»: найти или создать объект окружения и показать его «Свойства»."""
        self.tabs.setCurrentWidget(self.scene_page)
        presets.find_or_create(self.doc, preset)
        self.extensions.windows.inspector_dock().raise_()

    def set_theme(self, choice):
        """Сменить тему редактора (меню «Вид»)."""
        if self.themes:
            self.themes.apply(qt.pick_theme(choice))

    def play_changed(self):
        """Игру запустили, собирают или остановили: кнопки, «Профайлер», «Микшер», окно «Игры», «Консоль» при сборке."""
        self.menus.show_play(self.play)
        self.viewport.source.watch(self.play.session)      # «Сцена» в игре — тот же живой мир (scene/viewport_source.py)
        self.profiler.use(self.play.session)
        self.mixer.use(self.play.session)
        if self.play.playing:
            self.game_place.bring()
        else:
            self.game_place.leave()
        if self.play.building:
            self.docks["console"].raise_()

    def reset_layout(self):
        """«Окно → Сбросить раскладку»: панели как при первом запуске."""
        self.maximizer.restore()
        self.restoreState(self.default_layout, LAYOUT_VERSION)
        self.game_place.restore()

    def title(self, *_):
        """Заголовок окна: имя сцены и звёздочка, если есть несохранённое ([*] Qt заменяет сам)."""
        name = Path(self.doc.path).name if self.doc.path else str(tr("file.untitled"))
        self.setWindowTitle(f"{name}[*] — PG Engine")
        self.setWindowModified(not self.doc.undo.isClean())

    def closeEvent(self, event):
        """Окно закрывают: спросить про несохранённое, запомнить раскладку, остановить всё, что работает в фоне."""
        if not self.workspace.can_discard():
            return event.ignore()
        self._save_layout()
        self.workspace.remember_view()          # сцена и камера сцены — в Library проекта
        self.doc.undo.blockSignals(True)        # иначе стек отмены сообщит о себе уже закрытому окну
        self.console.close()
        self._stop_background()
        event.accept()

    def _save_layout(self):
        """Размер окна и раскладка панелей — для следующего запуска (_restore_layout)."""
        self.maximizer.restore()            # развёрнутую панель в раскладку не записываем
        self.settings.setValue("geometry", self.saveGeometry())
        self.settings.setValue("layout", self.saveState(LAYOUT_VERSION))
        self.settings.setValue("center", self.tabs.current_name())

    def _stop_background(self):
        """Остановить игру, сборки, наблюдателей за файлами, звук и движок."""
        self.stalls.stop()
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
