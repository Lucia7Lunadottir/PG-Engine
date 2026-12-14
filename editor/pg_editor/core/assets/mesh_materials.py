"""Из каких материалов состоит объект: по одному на каждый слот его модели.

Что главнее: слот объекта (MeshRenderer.Materials) → общий материал объекта (Material) → материал из настроек модели.
"""
from collections import namedtuple
from functools import lru_cache
from pathlib import Path

from . import asset_meta, glb, model_import

# name — как материал называется в модели; file — что на самом деле нарисовано; base — что было бы без правки слота
Slot = namedtuple("Slot", "name file base")


def slots(doc, project, mesh):
    """Слоты компонента MeshRenderer. У готовой формы (куб, шар) слот один — поле Material, и здесь пусто."""
    model = mesh.get("Model", "")
    if not model or not project:
        return []
    names, links = _model(Path(project) / model)
    links = doc.data["models"].get(model, {}).get("Materials", links)       # настройки модели правят прямо сейчас
    own = mesh.get("Materials") or {}
    common = mesh.get("Material", "")
    result = []
    for name in names:
        base = common or links.get(name, "")
        result.append(Slot(name, own.get(name) or base, base))
    return result


def used(doc, project, mesh):
    """Файлы материалов, которыми нарисован объект, без повторов."""
    files = [s.file for s in slots(doc, project, mesh)] or [mesh.get("Material", "")]
    return [f for f in dict.fromkeys(files) if f and project and (Path(project) / f).is_file()]


def _stamp(path):
    try:
        return path.stat().st_mtime_ns
    except OSError:
        return 0


def _model(path):
    return _read(path, _stamp(path), _stamp(asset_meta.path_of(path)))


@lru_cache(maxsize=256)
def _read(path, _model_time, _meta_time):
    links = model_import.read_settings(path)["Materials"]
    try:
        inside = glb.contents(path)
        # детали без материала — слотом по имени узла (её 12.12: у сосны ствол без материала, и его нельзя было покрасить)
        names = [*inside["materials"], *inside["bare"]] or ["Material 0"]       # так движок зовёт деталь без материала
    except (OSError, ValueError):
        names = list(links)
    return names, links
