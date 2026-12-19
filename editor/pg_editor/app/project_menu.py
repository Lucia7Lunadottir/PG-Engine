"""Меню правой кнопки в «Проекте»: «Создать…» (папка, сцена, материал, шейдер, VFX, «Логика», Timeline, данные, скрипт, пони),
«Превратить в модель», «Переименовать», копировать — вырезать — вставить — удалить и «Показать в папке».
Окно на C# показывает пункты, которые даёт items(), и говорит, какой выбрали: run()."""
from pathlib import Path

from PyQt6.QtCore import QUrl
from PyQt6.QtGui import QDesktopServices

from ..core import graph_kinds, presets, schema
from ..core.assets import compute_code, shader_code
from ..core.document import Document
from ..core.free_name import free_path
from ..kit import tr
from .project_link import CONVERTIBLE


def item(title, do="", arg="", on=True, items=None):
    return {"title": str(tr(title)) if title else "", "do": do, "arg": arg, "on": on, "items": items or []}


LINE = item("")             # черта между группами


def _new_scene(link, folder):
    """Сцена (её 11.12: «нельзя создать сцену в панели Проект»): камера, свет и небо, как «Файл → Новая сцена»; сразу ждёт имени.
    Открытую сцену не трогает — открыть новую двойным щелчком."""
    path = free_path(folder, "Scene", ".pgscene")
    scene = Document()
    try:
        scene.reset(presets.starter(scene))
        scene.save(path)
    except OSError:
        return link.failed.emit(str(folder))
    link.rename(str(path))


def _new_code(link, folder, kind=shader_code):
    """Шейдер кодом или вычисление: файл с заготовкой, сразу ждёт имени."""
    path = kind.new(folder)
    if path is None:
        link.failed.emit(str(folder))
    else:
        link.rename(str(path))


# что делает пункт «Создать…»: (связка, папка, уточнение)
NEW = {
    "folder": lambda link, folder, _arg: link.new_folder(folder),
    "scene": lambda link, folder, _arg: _new_scene(link, folder),
    "material": lambda link, folder, _arg: link.material_requested.emit(str(folder)),
    "shader": lambda link, folder, _arg: link.shader_requested.emit(str(folder)),
    "shader_code": lambda link, folder, _arg: _new_code(link, folder),
    "compute_code": lambda link, folder, _arg: _new_code(link, folder, compute_code),
    "vfx": lambda link, folder, _arg: link.vfx_requested.emit(str(folder)),
    "logic": lambda link, folder, _arg: link.logic_requested.emit(str(folder)),
    "timeline": lambda link, folder, _arg: link.timeline_requested.emit(str(folder)),
    "data": lambda link, folder, kind: link.data_requested.emit(str(folder), kind),
    "graph": lambda link, folder, kind: link.graph_requested.emit(str(folder), kind),
    "script": lambda link, folder, _arg: link.script_requested.emit(str(folder)),
    "pony": lambda link, folder, _arg: link.pony_requested.emit(str(free_path(folder, "Pony", ".pony"))),     # новый пони: сохранится туда
}


def new_items():
    """Пункты «Создать…» по порядку."""
    data = [{**item(""), "title": kind, "do": "data", "arg": kind} for kind in sorted(schema.DATA)] or [item("data.none", on=False)]
    graphs = [{**item(""), "title": kind.title, "do": "graph", "arg": kind.name} for kind in sorted(graph_kinds.KINDS.values(), key=lambda kind: kind.title)] \
        or [item("graph.none", on=False)]
    shaders = [item("shader.new_graph", "shader"), item("shader.new_code", "shader_code"), item("shader.new_compute", "compute_code")]
    return [item("folder.new", "folder"), item("scene.new", "scene"), item("material.new", "material"), item("shader.new", items=shaders),
            item("vfx.new", "vfx"), item("logic.new", "logic"), item("timeline.new", "timeline"), item("data.new", items=data), item("graph.new", items=graphs),
            item("scripts.new", "script"), item("pony.new", "pony")]


def items(link, path):
    """Меню для файла или папки под мышью; path None — щёлкнули по пустому месту."""
    chosen = bool(link.selection)
    menu = new_items()
    if path is not None and path.suffix.lower() in CONVERTIBLE:
        menu.append(item("model.convert_pony" if path.suffix.lower() == ".pony" else "model.convert", "convert"))
    if path is not None:
        menu.append(item("edit.rename", "rename"))
    menu += [LINE, item("edit.copy", "copy", on=chosen), item("edit.cut", "cut", on=chosen), item("edit.paste", "paste", on=link.ops.can_paste()),
             item("edit.delete", "delete", on=chosen), LINE, item("project.thumbs_rebuild", "thumbs"), item("project.show", "show")]
    return menu


def run(link, do, arg, path):
    """Выполнить пункт меню (или клавишу: copy, cut, paste, delete). path — файл или папка под мышью; None — пустое место."""
    folder = link.folder if path is None else path if path.is_dir() else path.parent
    chosen = list(link.selection)
    if do in NEW:
        NEW[do](link, folder, arg)
    elif do == "convert" and path is not None:
        link.convert_requested.emit(str(path))
    elif do == "rename" and path is not None:
        link.names.start(path)
    elif do == "copy":
        link.ops.copy(chosen)
    elif do == "cut":
        link.ops.cut(chosen)
    elif do == "paste":
        link.ops.paste(folder)
    elif do == "delete":
        link.ops.delete(chosen)
        link.select([path for path in chosen if path.exists()])
    elif do == "thumbs":                    # выделенное, а если ничего — файл или папка под мышью, иначе открытая папка
        link.thumbs.forget(chosen or [path if path is not None else folder])
    elif do == "show":
        QDesktopServices.openUrl(QUrl.fromLocalFile(str(folder)))
    else:
        return False
    link.settle.start()
    return True
