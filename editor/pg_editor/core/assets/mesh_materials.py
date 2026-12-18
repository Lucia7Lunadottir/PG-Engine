"""Из каких материалов состоит объект: по одному на каждый слот его модели.

Что главнее: слот объекта (MeshRenderer.Materials) → общий материал объекта (Material) → материал из настроек модели.
"""
from collections import namedtuple
from functools import lru_cache
from pathlib import Path

from . import asset_meta, glb, model_import

# key — постоянный ключ слота: «#2» — материал №2 в файле модели (её 14.12: имена в модели могут повторяться,
#       поэтому как fileID в Unity — номер, а не имя); у детали без материала — имя её узла.
# name — подпись: как материал называется в модели; file — что на самом деле нарисовано; base — что было бы без правки слота
Slot = namedtuple("Slot", "key name file base")


def slots(doc, project, mesh):
    """Слоты компонента MeshRenderer. У готовой формы (куб, шар) слот один — поле Material, и здесь пусто."""
    model = mesh.get("Model", "")
    if not model or not project:
        return []
    parts, links = _model(Path(project) / model)
    links = doc.data["models"].get(model, {}).get("Materials", links)       # настройки модели правят прямо сейчас
    own = mesh.get("Materials") or {}
    common = mesh.get("Material", "")
    result = []
    for key, name in parts:
        base = common or find(links, key, name)
        result.append(Slot(key, name, find(own, key, name) or base, base))
    return result


def mesh_of(doc, project, item_id, component="MeshRenderer", field="Materials", row=-1):
    """Чьи части показывает поле материалов: MeshRenderer объекта, компонент с полем Model (Trees) или строка списка
    (вид дерева у Trees.Kinds). Модель там может быть префабом — тогда его MeshRenderer, а свои Material/Materials поверх."""
    values = ((doc.data["scene"].get(item_id) or {"components": {}})["components"].get(component) or {})
    if row >= 0:
        rows = [row for row in values.get(field) or [] if isinstance(row, dict)]       # ячейку строки спрашивают по имени списка
        values = rows[row] if row < len(rows) else {}
    source = values.get("Model", "") or values.get("Prefab", "")
    if not str(source).endswith(".pgprefab"):
        return values
    under = _prefab_mesh(doc, project, source)
    return {**under, "Material": values.get("Material") or under.get("Material", ""),
            "Materials": {**(under.get("Materials") or {}), **(values.get("Materials") or {})}}


def _prefab_mesh(doc, project, key):
    """MeshRenderer префаба: у корня, иначе у первой части, где он есть."""
    from .prefab_files import parse
    content = doc.data.get("prefabs", {}).get(key)
    if content is None and project:
        try:
            content = parse((Path(project) / key).read_text(encoding="utf-8"))
        except (OSError, ValueError):
            return {}
    items = (content or {}).get("items") or {}
    root = (content or {}).get("root")
    for item_id in sorted(items, key=lambda item_key: item_key != root):
        if mesh := items[item_id].get("components", {}).get("MeshRenderer"):
            return mesh
    return {}


def parts_of(project, model):
    """Слоты модели: [(ключ, подпись)]. Модели нет или испорчена — пусто."""
    if not project or not model:
        return []
    return _model(Path(project) / model)[0]


def find(links, key, name):
    """Материал слота: по ключу «#номер»; записи до 14.12 были по имени — их тоже понимаем."""
    return links.get(key) or links.get(name, "")


def keyed(links, parts):
    """
    Те же назначения, но по ключам: старые записи по имени переходят на «#номер» каждого слота с этим именем.
    Так при первой правке слоты старой сцены перестают сливаться, а то, что было назначено, остаётся.
    """
    result = dict(links)
    for key, name in parts:
        if key != name and key not in result and name in result:
            result[key] = result[name]
    for key, name in parts:
        if key != name:
            result.pop(name, None)
    return result


def used(doc, project, mesh):
    """Файлы материалов, которыми нарисован объект, без повторов."""
    files = [slot.file for slot in slots(doc, project, mesh)] or [mesh.get("Material", "")]
    return [fromkey for fromkey in dict.fromkeys(files) if fromkey and project and (Path(project) / fromkey).is_file()]


def _stamp(path):
    try:
        return path.stat().st_mtime_ns
    except OSError:
        return 0


def _model(path):
    return _read(path, _stamp(path), _stamp(asset_meta.path_of(path)))


@lru_cache(maxsize=256)
def _read(path, _model_time, _meta_time):
    """Слоты модели [(ключ, подпись)] и материалы из её настроек."""
    links = model_import.read_settings(path)["Materials"]
    try:
        inside = glb.contents(path)
        # детали без материала — слотом по имени узла (её 12.12: у сосны ствол без материала, и его нельзя было покрасить)
        parts = [(f"#{number}", name) for number, name in enumerate(inside["materials"])] + [(node, node) for node in inside["bare"]]
        parts = parts or [("Material 0", "Material 0")]           # так движок зовёт деталь без материала
    except (OSError, ValueError):
        parts = [(name, name) for name in links]
    return parts, links
