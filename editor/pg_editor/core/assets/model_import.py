"""Импорт модели: рядом с Models/Pony.glb появляются настройки, материалы и картинки.

  Models/Pony.glb.meta           паспорт: номер, настройки импорта и что внутри
  Materials/Pony/Body.pgmat      материалы: их можно править
  Textures/Pony/Body.png         картинки из модели
Готовое не перезаписывается: правки человека главнее.
"""
import json
from pathlib import Path

from . import asset_meta, glb
from .. import schema
from ..document import write_file

OLD_SUFFIX = ".pgmodel"         # так настройки назывались до паспортов


def imported(model):
    return asset_meta.path_of(model).exists()


def _raw(model):
    meta = asset_meta.read(model)
    if "import" in meta:
        return meta["import"]
    try:
        return json.loads(Path(f"{model}{OLD_SUFFIX}").read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return {}


def write_settings(model, settings):
    asset_meta.write(model, **{"import": settings})


def safe(name):
    return "".join(character for character in name if character.isalnum() or character in " -_").strip() or "Material"


def read_settings(model):
    """Настройки модели. Файла нет или он испорчен — обычные."""
    raw = _raw(model)
    raw = raw if isinstance(raw, dict) else {}
    links = raw.get("Materials")
    links = {str(key): value for key, value in links.items() if isinstance(value, str)} if isinstance(links, dict) else {}
    if not isinstance(raw.get("Lods"), list):
        raw = {**raw, **lods_from_old(raw)}
    return {**schema.fill({key: value for key, value in raw.items() if key != "Materials"}, schema.MODEL), "Materials": links}


def lods_from_old(raw):
    """До 17.12 LOD задавали LodLevels, LodQuality, LodMode и Lod0…Lod3 (её: «LOD настроить невозможно») — теперь списком
    Lods, как LOD Group в Unity. Пороги Screen-режима переходят как были: последний — «не рисовать ниже», выше него — импостор; Auto — пороги
    по умолчанию 50, 25, 10 % с импостором ниже. Доли треугольников — как строил движок: LodQuality в степени номера уровня."""
    quality = min(max(float(raw.get("LodQuality", .5) or .5), .1), .9)
    count = min(max(int(raw.get("LodLevels", 3) or 0), 0), 3) + 1
    shares = [round(100 * quality ** index, 1) for index in range(count)]
    if raw.get("LodMode") == "Screen":
        edges = []
        for index in range(4):
            edge = float(raw.get(f"Lod{index}", 0) or 0)
            if edge <= 0 or (edges and edge >= edges[-1]):
                break
            edges.append(edge)
        if len(edges) > 1:      # последний порог был «ниже — не рисовать»; между ним и строками — импостор, как раньше (10 %)
            rows = [{"Screen": screen_share, "Triangles": shares[min(index, len(shares) - 1)], "Parts": ""} for index, screen_share in enumerate(edges[:-1])]
            return {"Lods": rows, "Impostor": True, "Cull": edges[-1]}
    rows = [{"Screen": screen_share, "Triangles": share, "Parts": ""} for screen_share, share in zip((50.0, 25.0, 10.0, 5.0), shares)]
    return {"Lods": rows, "Impostor": True, "Cull": 0.0}


def import_model(project, model):
    """Достать из модели материалы и картинки. Возвращает, что создано. ValueError, если модель испорчена."""
    project, model, made = Path(project), Path(model), []
    content = glb.read(model)
    settings = read_settings(model)
    legacy = dict(settings["Materials"])        # записи до 14.12 — по имени материала
    names = [material.name for material in content.materials]
    for number, material in enumerate(content.materials):
        key = f"#{number}"                      # слот — номер материала в модели, а не имя: имена могут повторяться (её 14.12)
        settings["Materials"].pop(material.name, None)
        linked = legacy.get(key) or legacy.get(material.name)
        if linked and (project / linked).exists():
            settings["Materials"][key] = linked
            continue
        twin = names.count(material.name) > 1           # одинаковые имена — разные файлы: «Body 0.pgmat», «Body 3.pgmat»
        file = f"{safe(material.name)} {number}" if twin else safe(material.name)
        path = project / "Materials" / safe(model.stem) / f"{file}.pgmat"
        if not path.exists():
            values = {**schema.defaults(schema.MATERIAL), **material.values}
            if material.image in content.images:
                values["Texture"] = _save_image(project, model, material, content.images[material.image], made)
            path.parent.mkdir(parents=True, exist_ok=True)
            write_file(path, values)
            made.append(path)
        settings["Materials"][key] = path.relative_to(project).as_posix()
    for node in glb.contents(model)["bare"]:          # деталь без материала (ствол из FBX): свой белый материал, слот по узлу
        linked = settings["Materials"].get(node)
        if linked and (project / linked).exists():
            continue
        path = project / "Materials" / safe(model.stem) / f"{safe(node)}.pgmat"
        if not path.exists():
            path.parent.mkdir(parents=True, exist_ok=True)
            write_file(path, schema.defaults(schema.MATERIAL))
            made.append(path)
        settings["Materials"][node] = path.relative_to(project).as_posix()
    write_settings(model, settings)
    asset_meta.write(model, contents=glb.contents(model))
    return made


def _save_image(project, model, material, image, made):
    suffix, data = image
    path = project / "Textures" / safe(model.stem) / f"{safe(material.name)}{suffix}"
    if not path.exists():
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_bytes(data)
        made.append(path)
    return path.relative_to(project).as_posix()
