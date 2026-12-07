"""Импорт модели: рядом с Models/Pony.glb появляются настройки, материалы и картинки.

  Models/Pony.glb.pgmodel        настройки импорта
  Materials/Pony/Body.pgmat      материалы: их можно править
  Textures/Pony/Body.png         картинки из модели
Готовое не перезаписывается: правки человека главнее.
"""
import json
from pathlib import Path

from . import glb, schema
from .document import write_file

SUFFIX = ".pgmodel"


def settings_path(model):
    return Path(f"{model}{SUFFIX}")


def safe(name):
    return "".join(c for c in name if c.isalnum() or c in " -_").strip() or "Material"


def read_settings(model):
    """Настройки модели. Файла нет или он испорчен — обычные."""
    try:
        raw = json.loads(settings_path(model).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        raw = {}
    raw = raw if isinstance(raw, dict) else {}
    links = raw.get("Materials")
    links = {str(k): v for k, v in links.items() if isinstance(v, str)} if isinstance(links, dict) else {}
    return {**schema.fill({k: v for k, v in raw.items() if k != "Materials"}, schema.MODEL), "Materials": links}


def import_model(project, model):
    """Достать из модели материалы и картинки. Возвращает, что создано. ValueError, если модель испорчена."""
    project, model, made = Path(project), Path(model), []
    content, settings = glb.read(model), read_settings(model)
    for material in content.materials:
        linked = settings["Materials"].get(material.name)
        if linked and (project / linked).exists():
            continue
        path = project / "Materials" / safe(model.stem) / f"{safe(material.name)}.pgmat"
        if not path.exists():
            values = {**schema.defaults(schema.MATERIAL), **material.values}
            if material.image in content.images:
                values["Texture"] = _save_image(project, model, material, content.images[material.image], made)
            path.parent.mkdir(parents=True, exist_ok=True)
            write_file(path, values)
            made.append(path)
        settings["Materials"][material.name] = path.relative_to(project).as_posix()
    write_file(settings_path(model), settings)
    return made


def _save_image(project, model, material, image, made):
    suffix, data = image
    path = project / "Textures" / safe(model.stem) / f"{safe(material.name)}{suffix}"
    if not path.exists():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        made.append(path)
    return path.relative_to(project).as_posix()
