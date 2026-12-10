"""Пункты «Создать…» в меню «Проекта» (правая кнопка): папка, материал, шейдер, VFX, Timeline, данные, скрипт."""
from ...core import schema
from ...core.assets import shader_code
from ...kit import tr


def fill_new(menu, panel, folder):
    """panel — ProjectPanel: его сигналы просят остальной редактор создать файл."""
    where = str(folder)
    menu.addAction(str(tr("folder.new")), lambda: panel.new_folder(folder))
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


def _new_code(panel, folder):
    """Шейдер кодом: файл с заготовкой, сразу ждёт имени."""
    path = shader_code.new(folder)
    if path is None:
        panel.failed.emit(str(folder))
    else:
        panel.rename(str(path))
