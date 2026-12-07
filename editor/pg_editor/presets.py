"""Готовые объекты для меню «Создать»: имя -> компоненты и нестандартные значения."""
from . import schema
from .document import new_id
from .kit import tr

PRESETS = {
    "empty": ("Entity", {}),
    "cube": ("Cube", {"MeshRenderer": {}, "Collider": {}}),
    "camera": ("Camera", {"Camera": {}}),
    "light": ("Light", {"Light": {"GodRays": True}}),
    "fog": ("Volumetric Fog", {"VolumetricFog": {}}),
    "pony": ("Pony", {"MeshRenderer": {"Mesh": "Pony"}, "Rig": {}, "Collider": {"Shape": "Capsule"}}),
    "crowd": ("Crowd", {"Crowd": {}, "MeshRenderer": {"Mesh": "Pony"}, "VatAnimation": {}}),
}


def make(doc, preset, parent=None):
    name, parts = PRESETS[preset]
    components = {c: {**schema.defaults(schema.COMPONENTS[c]), **values}
                  for c, values in {"Transform": {}, **parts}.items()}
    return {"name": name, "parent": parent, "active": True,
            "order": doc.next_order("scene"), "components": components}


def create(doc, preset, parent=None):
    item_id = new_id()
    doc.edit(tr("edit.create"), "scene", {item_id: make(doc, preset, parent)})
    doc.select("scene", [item_id])
    return item_id


def starter(doc):
    """Сцена, с которой начинается новый проект."""
    data = {"scene": {}, "ui": {}, "shader": {}, "vfx": {}}
    for order, (preset, pos, rot) in enumerate((("camera", [0, 3, 8], [-15, 0, 0]),
                                                ("light", [3, 6, 2], [-50, 30, 0]),
                                                ("pony", [0, 0.5, 0], [0, 0, 0]))):
        item = make(doc, preset)
        item["order"] = order
        item["components"]["Transform"].update(Position=pos, Rotation=rot)
        data["scene"][new_id()] = item
    return data
