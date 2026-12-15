"""
Провода главного окна: какой сигнал какой панели куда подключён.

Панели друг о друге не знают (правило слоёв: ARCHITECTURE.md). «Проект» говорит «открой сцену» сигналом
open_scene, а кто откроет — решается здесь: window.workspace.open_scene. Не понимаешь, что происходит
по щелчку в панели, — ищи здесь её сигнал.
"""
from pathlib import Path

from ..kit import tr
from ..core.log import log
from .code_editor import open_script


def connect_all(window):
    """Подключить всё: «Проект», «Свойства», вкладки, движок, заголовок окна."""
    connect_files(window)
    _connect_tabs(window)
    _connect_inspector(window)
    _connect_scene(window)
    _connect_engine(window)
    window.doc.path_changed.connect(window.title)
    window.doc.undo.cleanChanged.connect(window.title)


def connect_files(window):
    """Панель «Проект»: двойной щелчок, перетаскивание, «Создать…»."""
    files = window.files
    camera = window.viewport.camera
    files.open_scene.connect(window.workspace.open_scene)
    files.failed.connect(lambda text: window.workspace.error("file.save_failed", text))
    files.script_requested.connect(window.workspace.ask_script)
    files.open_controller.connect(window.animators.open_file)
    files.open_script.connect(lambda path: open_script(path, window.workspace.project))
    files.entity_dropped.connect(window.prefab_from)
    files.picked.connect(lambda path: _show_script_if_code(window, path))
    files.place_prefab.connect(window.workspace.stage.open)          # двойной щелчок — открыть префаб, как в Unity
    files.place_model.connect(lambda path: window.assets.place_model(path, camera.target))
    files.picked.connect(window.sound.show_file)
    window.assets.sound_dropped.connect(window.sound.place)
    files.picked.connect(window.assets.open_settings)
    files.picked_many.connect(window.assets.open_many)
    files.files_dropped.connect(window.assets.bring_all)
    files.open_page.connect(window.pages.open)
    files.convert_requested.connect(lambda path: window.assets.convert(path, camera.target))
    files.pony_requested.connect(window.assets.ponies.open)
    window.workspace.project_opened.connect(files.set_root)


def _connect_tabs(window):
    """Переключили вкладку — «Свойства» показывают её раздел; щелчок по узлу графа — его свойства."""
    window.tabs.currentChanged.connect(lambda _index: _tab_changed(window))
    window.tabs.currentChanged.connect(lambda _index: _show_right_properties(window))
    window.ui_page.stack.currentChanged.connect(lambda _index: _show_right_properties(window))
    window.ui_page.model.shown.connect(window.extensions.note_changed)       # новая раскладка холста — его окну на C#
    window.ui_page.changed.connect(window.extensions.note_changed)           # и полосе «что открыто» над обоими окнами
    for told in (window.page_designer.model.shown, window.page_designer.model.picked):          # и страницы HTML — её окну
        told.connect(window.extensions.note_changed)
    for graph in (window.shader_page, window.vfx_page):              # окна графов на C#: о щелчке по узлу говорит связка
        graph.touched.connect(lambda section=graph.section: window.inspector.show_section(section))


def _connect_inspector(window):
    """«Свойства»: открыть скрипт, слои, настройки файла, кнопки компонентов, инструменты сцены."""
    inspector = window.inspector
    inspector.layers_wanted.connect(window.show_layers)
    inspector.file_wanted.connect(lambda key: window.assets.open_settings(Path(window.workspace.project) / key))
    inspector.script_wanted.connect(lambda path: open_script(path, window.workspace.project))
    inspector.code_wanted.connect(window.open_component)
    inspector.command_wanted.connect(window.extensions.commands.pressed)        # кнопки компонентов: «Запечь…»
    inspector.tool_wanted.connect(lambda name, values: _take_tool(window, name, values))
    window.assets.settings_opened.connect(inspector.show_section)
    window.workspace.project_opened.connect(lambda folder: setattr(inspector, "project", folder))


def _connect_scene(window):
    """Сцена, «Иерархия», выделение, «Консоль», игра."""
    window.console.open_code.connect(window.open_place)
    window.doc.selected.connect(lambda _section: window.count_selected())
    window.doc.selected.connect(window.back_from_material)
    window.hierarchy.command.connect(window.run_in_scene)
    window.hierarchy.prefab_requested.connect(window.workspace.create_prefab)
    window.hierarchy.focus_requested.connect(window.focus)
    window.viewport.file_dropped.connect(window.assets.drop)
    window.play.changed.connect(window.play_changed)
    window.play.building_soon.connect(window.controls.write_code)


def _connect_engine(window):
    """Движок (если редактор запущен с ним): готов, потерян, открыть проект — и запустить."""
    engine = window.engine
    if not engine:
        return
    engine.ready.connect(lambda device: log.info("%s %s", tr("engine.ready"), device))
    engine.ready.connect(lambda _device: window.workspace.stage.tell_engine())       # движок перезапустился в режиме префаба
    engine.lost.connect(lambda key: log.warning(str(tr(key))))
    window.assets.listen(engine)
    window.workspace.project_opened.connect(engine.open_project)
    engine.start()


# --- обработчики, которым нужны сразу несколько частей окна -------------------------------------------
def _tab_changed(window):
    """Переключили вкладку: «Свойства» показывают её раздел, внизу — сколько выделено."""
    window.inspector.show_section(window.section)
    window.count_selected()


def _show_right_properties(window):
    """Справа — свойства объекта или, на вкладке «Интерфейс» со стилями, стили (для расширений на C#)."""
    styles = window.tabs.currentWidget() is window.ui_page and window.ui_page.stack.currentIndex()
    window.page_styles = bool(styles)               # новые «Свойства» показывают стили элемента (PageStylePage на C#)
    window.extensions.windows.show_properties(1 if styles else 0)
    window.extensions.note_selection()


def _show_script_if_code(window, path):
    """Щёлкнули по .cs в «Проекте» — показать код в «Свойствах»."""
    if path.endswith(".cs") and Path(path).is_file():
        window.inspector.show_script(path)


def _take_tool(window, name, values):
    """Кнопка инструмента в карточке (у Terrain): перейти в «Сцену» и взять инструмент."""
    window.tabs.setCurrentWidget(window.scene_page)
    window.scene_page.take_tool(name, values)
