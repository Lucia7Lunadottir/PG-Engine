"""Пункты «Создать…» в меню «Проекта» (правая кнопка): папка, сцена, материал, шейдер, VFX, Timeline, данные, скрипт, пони."""
from ...core import presets, schema
from ...core.document import Document
from ...core.assets import shader_code
from ...kit import tr
from .file_ops import free_path


def fill_new(menu, panel, folder):
    """panel — ProjectPanel: его сигналы просят остальной редактор создать файл."""
    where = str(folder)
    menu.addAction(str(tr("folder.new")), lambda: panel.new_folder(folder))
    menu.addAction(str(tr("scene.new")), lambda: _new_scene(panel, folder))
    menu.addAction(str(tr("material.new")), lambda: panel.material_requested.emit(where))
    shaders = menu.addMenu(str(tr("shader.new")))
    shaders.addAction(str(tr("shader.new_graph")), lambda: panel.shader_requested.emit(where))
    shaders.addAction(str(tr("shader.new_code")), lambda: _new_code(panel, folder))
    menu.addAction(str(tr("vfx.new")), lambda: panel.vfx_requested.emit(where))
    menu.addAction(str(tr("logic.new")), lambda: panel.logic_requested.emit(where))
    menu.addAction(str(tr("timeline.new")), lambda: panel.timeline_requested.emit(where))
    data = menu.addMenu(str(tr("data.new")))
    for kind in sorted(schema.DATA):
        data.addAction(kind, lambda k=kind: panel.data_requested.emit(where, k))
    if not schema.DATA:
        data.addAction(str(tr("data.none"))).setEnabled(False)
    menu.addAction(str(tr("scripts.new")), lambda: panel.script_requested.emit(where))
    menu.addAction(str(tr("pony.new")), lambda: panel.pony_requested.emit(str(free_path(folder, "Pony", ".pony"))))     # новый пони: сохранится туда


def _new_code(panel, folder):
    """Шейдер кодом: файл с заготовкой, сразу ждёт имени."""
    path = shader_code.new(folder)
    if path is None:
        panel.failed.emit(str(folder))
    else:
        panel.rename(str(path))


def _new_scene(panel, folder):
    """Сцена (её 11.12: «нельзя создать сцену в панели Проект»): камера, свет и небо, как «Файл → Новая сцена»; сразу ждёт имени.
    Открытую сцену не трогает — открыть новую двойным щелчком."""
    path = free_path(folder, "Scene", ".pgscene")
    scene = Document()
    try:
        scene.reset(presets.starter(scene))
        scene.save(path)
    except OSError:
        panel.failed.emit(str(folder))
        return
    panel.rename(str(path))

