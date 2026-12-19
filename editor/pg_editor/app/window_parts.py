"""
Из чего собрано главное окно: окна середины («Сцена», «Игра», «Интерфейс»…) и панели по краям
(«Иерархия», «Свойства», «Проект», «Консоль»…). Все они — доки: их таскают, ставят рядом и выносят отдельным окном.

Функции получают главное окно (window) и кладут созданное в его поля: window.inspector, window.files…
Дальше эти поля знают все остальные части (window_wiring.py подключает их сигналы).

Новая панель — EDITOR.md, «Урок 4»: создать в build_docks, добавить строку в DOCKS и имя в TABBED.
Все доки окна — в одной области Qt, колонками: «Иерархия» | окна середины | «Свойства», снизу «Проект» (_arrange).
"""
from PyQt6.QtCore import Qt
from PyQt6.QtWidgets import QDockWidget, QStackedWidget

from ..kit import call, tr
from .center_docks import CenterDocks
from .animation_link import AnimationLink
from .animator_link import AnimatorLink
from .console import ConsoleLink
from .graph_link import GraphLink
from .hierarchy import HierarchyLink
from .input_link import InputLink
from .inspector_link import InspectorLink
from .interface_link import InterfaceLink
from .window_place import WindowPlace
from .canvas_model import CanvasModel
from .page_model import PageDesignerLink
from .mixer_link import MixerLink
from .profiler_link import ProfilerLink
from .project_link import ProjectLink
from .texts_link import TextsLink
from ..scene.game_view import GameView
from ..scene.page import ScenePage
from .game_dock import GamePlace

LEFT = Qt.DockWidgetArea.LeftDockWidgetArea
RIGHT = Qt.DockWidgetArea.RightDockWidgetArea
BOTTOM = Qt.DockWidgetArea.BottomDockWidgetArea

# панель: имя (оно же ключ перевода panel.<имя> и имя для сохранения раскладки), поле окна, край
DOCKS = (
    ("hierarchy", "hierarchy_host", LEFT),
    ("inspector", "properties", RIGHT),
    ("project", "files_host", BOTTOM),
    ("console", "console_host", BOTTOM),
    ("animation", "animation_host", BOTTOM),
    ("profiler", "profiler_host", BOTTOM),
    ("mixer", "mixer_host", BOTTOM),
    ("texts", "texts_host", BOTTOM),
)
TABBED = ("project", "console", "animation", "profiler", "mixer", "texts")      # нижние: вкладками друг над другом
# версия раскладки: 2 — окна середины стали доками (19.12). Раскладку старой версии Qt не применяет — встаёт исходная
LAYOUT_VERSION = 2


def build_tabs(window):
    """Окна середины: доки, сложенные вкладками (app/center_docks.py). Остальной редактор зовёт их window.tabs."""
    window.tabs = CenterDocks(window)
    window.scene_page = ScenePage(window.doc, window.engine)
    window.viewport = window.scene_page.viewport
    window.game_view = GameView()
    window.input = InputLink(window.doc)             # само окно «Управление» — на C#; здесь выбранное, правки и место во вкладке
    window.animator = AnimatorLink(window.doc)        # само окно «Аниматор» — на C#; здесь открытый контроллер, выбранное и место во вкладке
    window.page_designer = PageDesignerLink(window.doc)      # дизайнер страниц HTML — окно на C#; здесь открытая страница и его место
    window.ui_page = InterfaceLink(window.doc, CanvasModel(window.doc), WindowPlace(), window.page_designer)    # холст — тоже окно на C#
    window.shader_page = GraphLink(window.doc, "shader")     # сами окна графов — на C#; здесь открытый файл, правки и место во вкладке
    window.vfx_page = GraphLink(window.doc, "vfx")
    window.graph_page = GraphLink(window.doc, "graph")     # свои виды графов ([GraphKind]): диалоги, квесты, свои
    pages = (
        (window.scene_page, "tab.scene"),
        (window.game_view, "tab.game"),
        (window.ui_page, "tab.ui"),
        (window.input.host, "tab.input"),
        (window.shader_page.host, "tab.shader"),
        (window.vfx_page.host, "tab.vfx"),
        (window.graph_page.host, "tab.graph"),
        (window.animator.host, "tab.animator"),
    )
    for page, key in pages:
        window.tabs.addTab(page, key)


def build_docks(window):
    """Панели по краям. QDockWidget — окно-панель, которое можно таскать и ставить вкладкой (как EditorWindow)."""
    _make_panels(window)
    window.docks = {}
    for name, attribute, area in DOCKS:
        dock = QDockWidget()
        dock.setObjectName(name)                    # по нему Qt запоминает раскладку между запусками
        call(dock.setWindowTitle, tr(f"panel.{name}"))
        dock.setWidget(getattr(window, attribute))
        window.addDockWidget(area, dock)
        window.docks[name] = dock
    _arrange(window)
    window.game_place = GamePlace(window)


def _make_panels(window):
    """Сами панели. «Свойства» — стопка из двух страниц: свойства объекта и стили страницы интерфейса."""
    window.hierarchy = HierarchyLink(window)         # само окно «Иерархия» — на C#; здесь его место в окне редактора
    window.hierarchy_host = window.hierarchy.host
    window.inspector = InspectorLink(window.doc)     # само окно «Свойства» — на C#; здесь что показано, замок и место во вкладке
    window.inspector.dialogs = window
    window.properties = QStackedWidget()
    window.scene_page.references = window.inspector     # полю Hint у «Двигать» нужен выбор объекта, как в «Свойствах»
    window.properties.addWidget(window.inspector.host)
    window.files = ProjectLink()                     # само окно «Проект» — на C#; здесь открытая папка, выделение, файловые действия
    window.files_host = window.files.host
    if hasattr(window.engine, "thumbnail"):
        window.files.thumbs.use_engine(window.engine)    # превью моделей и префабов снимает движок
    window.console = ConsoleLink(window)             # само окно «Консоль» — на C#; здесь его сообщения и место в окне
    window.console_host = window.console.host
    window.animation = AnimationLink(window.doc)     # само окно «Анимация» — на C#; здесь его состояние и место в окне
    window.animation_host = window.animation.host
    window.profiler = ProfilerLink()                 # само окно «Профайлер» — на C#; здесь отчёты игры и место в окне
    window.profiler_host = window.profiler.host
    window.mixer = MixerLink(window.doc)             # само окно «Микшер» — на C#; здесь группы, уровни и место в окне
    window.mixer_host = window.mixer.host
    window.texts = TextsLink(window.doc)             # само окно «Языки» — на C#; здесь открытая таблица и место в окне
    window.texts_host = window.texts.host


def _arrange(window):
    """Начальная раскладка: нижние панели вкладками, видна «Проект», ширины и высота как у Unity."""
    middle = window.tabs.dock_of(window.scene_page)
    hierarchy = window.docks["hierarchy"]
    inspector = window.docks["inspector"]
    window.splitDockWidget(hierarchy, inspector, Qt.Orientation.Horizontal)          # «Иерархия» | «Свойства»
    window.splitDockWidget(hierarchy, window.docks["project"], Qt.Orientation.Vertical)   # под «Иерархией» — нижние панели
    window.splitDockWidget(hierarchy, middle, Qt.Orientation.Horizontal)             # между ними — «Сцена»
    window.tabs.gather()                                                           # остальные окна середины — вкладками к ней
    for name, _attribute, area in DOCKS:                                           # новые панели с краем LEFT — под «Иерархией»
        if area == LEFT and name != "hierarchy":
            window.splitDockWidget(hierarchy, window.docks[name], Qt.Orientation.Vertical)
    for left, right in zip(TABBED, TABBED[1:]):
        window.tabifyDockWidget(window.docks[left], window.docks[right])
    window.docks["project"].raise_()
    window.profiler.watch(window.docks["profiler"])      # движок считает, только пока вкладку профайлера видно
    columns = [hierarchy, middle, inspector]
    window.resizeDocks(columns, [270, window.width() - 270 - 380, 380], Qt.Orientation.Horizontal)
    # нижние панели: 320 точек. Столько и было на деле — их растягивал большой минимум старого «Профайлера»;
    # при 190 в окнах «Консоль» и «Анимация» не видно низа (подробности сообщения, поле значения)
    window.resizeDocks([window.docks["project"]], [320], Qt.Orientation.Vertical)
