"""Готовые объекты для меню «Создать»: имя -> компоненты и нестандартные значения."""
from . import schema
from .document import new_id

PRESETS = {
    "empty": ("Entity", {}),
    "cube": ("Cube", {"MeshRenderer": {}, "Collider": {}}),
    "tree": ("Tree", {"MeshRenderer": {"Mesh": "Tree", "Color": "#5fa36a"}, "ShadowProxy": {"Shape": "Tree"}}),
    "terrain": ("Terrain", {"Terrain": {}}),
    "camera": ("Camera", {"Camera": {}}),
    "light": ("Light", {"Light": {"GodRays": True}}),
    "light_zone": ("Light Zone", {"LightZone": {}}),
    "dark_zone": ("Darkness Zone", {"LightZone": {"Mode": "Darkness", "Color": "#5a5f9e"}}),
    "fog": ("Volumetric Fog", {"VolumetricFog": {}}),
    "pony": ("Pony", {"MeshRenderer": {"Mesh": "Pony"}, "Rig": {}, "Collider": {"Shape": "Capsule"}}),
    "crowd": ("Crowd", {"Crowd": {}, "MeshRenderer": {"Mesh": "Pony"}, "VatAnimation": {}}),
}


def _record(doc, name, parent, components, folder=False):
    return {"name": name, "parent": parent, "active": True, "folder": folder,
            "order": doc.next_order("scene"), "components": components}


def make(doc, preset, parent=None):
    name, parts = PRESETS[preset]
    return _record(doc, name, parent, {
        c: {**schema.defaults(schema.COMPONENTS[c]), **values} for c, values in {"Transform": {}, **parts}.items()})


def make_folder(doc, name, parent=None):
    """Папка — только для порядка в редакторе: у неё нет компонентов, в игре её не существует."""
    return _record(doc, name, parent, {}, folder=True)


def add(doc, record):
    item_id = new_id()
    doc.edit("edit.create", "scene", {item_id: record})
    doc.select("scene", [item_id])
    return item_id


def create(doc, preset, parent=None):
    return add(doc, make(doc, preset, parent))


def starter(doc):
    """Сцена, с которой начинается новый проект."""
    data = {"scene": {}}
    for order, (preset, pos, rot) in enumerate((("camera", [0, 3, 8], [-15, 0, 0]),
                                                ("light", [3, 6, 2], [-50, 30, 0]),
                                                ("pony", [0, 0.5, 0], [0, 0, 0]))):
        item = make(doc, preset)
        item["order"] = order
        item["components"]["Transform"].update(Position=pos, Rotation=rot)
        data["scene"][new_id()] = item
    return data
