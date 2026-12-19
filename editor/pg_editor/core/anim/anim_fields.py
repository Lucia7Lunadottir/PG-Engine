"""Какие поля можно анимировать и что в них сейчас. Поле называется «Light.Intensity», «Material.Color», «Material.Values.Speed»."""
import json
from pathlib import Path

from .. import schema
from .anim_clip import OBJECT

KINDS = ("float", "int", "bool", "vec2", "vec3", "color")
STEPPED = ("enum", "file", "str", "entity", "sound", "clip", "bone", "text_key", "audio_group", "input_action")     # без плавности: ступенькой
# Transform — свои дорожки Position, Rotation, Scale; физика живёт своим телом и поле в нём на лету не меняется
SKIPPED = ("Transform", "Collider", "RigidBody", "Joint", "Door", "CharacterController")
ACTIVE = "Object.Active"        # объект включён: дорожка-галочка, видна в игре и в Timeline
ENABLED = "Enabled"             # «Light.Enabled» — компонент включён (галочка карточки): в игре его снимают и возвращают
MATERIAL = ("Color", "Metallic", "Roughness", "Emission", "EmissionPower", "Opacity")
MESH = ("Color", "Metallic", "Roughness")


def material_of(doc, project, item):
    """Значения материала объекта; None — материала из файла нет."""
    name = item["components"].get("MeshRenderer", {}).get("Material", "")
    if not name:
        return None
    if name in doc.data["materials"]:
        return doc.data["materials"][name]
    try:
        values = json.loads((Path(project or "") / name).read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None
    return values if isinstance(values, dict) else None


def fields(doc, project, item):
    """[(имя, поле)] — всё, что у этого объекта можно анимировать."""
    result = [(ACTIVE, schema.Field("Active", "bool", True))]
    for name in item["components"]:
        if name != "Transform" and not any(field.name == ENABLED for field in schema.COMPONENTS.get(name, ())):
            result.append((f"{name}.{ENABLED}", schema.Field(ENABLED, "bool", True)))
        if name not in SKIPPED and name in schema.COMPONENTS:            # любой компонент: тяжёлые (земля, навигация) просто пересоберутся
            result += [(f"{name}.{field.name}", field) for field in schema.COMPONENTS[name]
                       if field.kind in STEPPED or field.kind in KINDS and not (name == "MeshRenderer" and field.name in MESH)]    # цвет куба — ниже, с материалом
    if "MeshRenderer" not in item["components"]:
        return result
    material = material_of(doc, project, item)
    if material is None:
        return result + [(f"MeshRenderer.{field.name}", field) for field in schema.COMPONENTS["MeshRenderer"] if field.name in MESH]
    shader = material.get("Shader", "")
    if shader:
        return result + [(f"Material.Values.{field.name}", field) for field in schema.SHADERS.get(shader, ()) if field.kind in KINDS]
    return result + [(f"Material.{field.name}", field) for field in schema.MATERIAL if field.name in MATERIAL]


DEPTH = 3                       # поля детей, внуков и правнуков: «Arm/Lamp/Light.Intensity»


def of(doc, project, item_id):
    """Поля объекта и его детей: у ребёнка перед полем путь по именам."""
    item = doc.data["scene"].get(item_id)
    if not item:
        return []
    return fields(doc, project, item) + [(f"{path}/{name}", field) for path, child in _children(doc.data["scene"], item_id, "", DEPTH)
                                         for name, field in fields(doc, project, child)]


def children(doc, item_id):
    """Пути детей объекта («Wing», «Wing/Feather»): их место, поворот и размер тоже в клипе родителя."""
    return [path for path, _child in _children(doc.data["scene"], item_id, "", DEPTH)]


def child_id(doc, item_id, path):
    """Ребёнок по пути имён; None — такого нет."""
    now = item_id
    scene = doc.data["scene"]
    for name in path.split("/") if path else ():
        now = next((key for key, item_value in scene.items() if item_value.get("parent") == now and item_value["name"] == name), None)
        if now is None:
            return None
    return now


def _children(scene, item_id, above, depth):
    if depth == 0:
        return
    for child_id, child in scene.items():
        if child.get("parent") == item_id and not child.get("folder"):
            path = f"{above}/{child['name']}" if above else child["name"]
            yield path, child
            yield from _children(scene, child_id, path, depth - 1)


def _resolve(doc, item, target):
    """«Lamp/Light.Intensity» у родителя → (ребёнок, «Light.Intensity»)."""
    if "/" not in target:
        return item, target
    path, field = target.rsplit("/", 1)
    scene = doc.data["scene"]
    now = next((key for key, item_value in scene.items() if item_value is item), None)
    for name in path.split("/"):
        now = next((key for key, item_value in scene.items() if item_value.get("parent") == now and item_value["name"] == name), None)
        if now is None:
            return None, field
    return scene[now], field


def find(doc, project, item, target):
    item, target = _resolve(doc, item, target)
    return next((found_field for name, found_field in fields(doc, project, item) if name == target), None) if item else None


def value(doc, project, item, target):
    """Что в поле сейчас."""
    item, target = _resolve(doc, item, target)
    if item is None:
        return None
    if target == ACTIVE:
        return item.get("active", True)
    component, *path = target.split(".")
    if path == [ENABLED] and not any(field.name == ENABLED for field in schema.COMPONENTS.get(component, ())):
        return component not in item.get("off", ())
    values = material_of(doc, project, item) if component == "Material" else item["components"].get(component)
    for key in path:
        values = values.get(key) if isinstance(values, dict) else None
    field = find(doc, project, item, target)
    return field.default if values is None and field else values


def to_key(value, field=None):
    """Значение поля -> число или три числа; у выбора, файла, ссылки — сама строка. None — такое не анимируется."""
    if field is not None and field.kind in STEPPED:
        return str(value)
    if isinstance(value, str):
        digits = value[1:7]
        if not value.startswith("#") or len(digits) != 6:
            return None
        try:
            return [int(digits[offset:offset + 2], 16) / 255 for offset in (0, 2, 4)]
        except ValueError:
            return None
    if isinstance(value, list):
        return [float(number) for number in value] if len(value) in (2, 3) else None
    return float(value)


def from_key(field, key):
    """Обратно: что показать в редакторе поля."""
    if field.kind in STEPPED:
        return str(key)
    if field.kind == "color":
        return "#" + "".join(f"{round(min(1, max(0, channel)) * 255):02x}" for channel in key)
    if field.kind == "bool":
        return key > .5
    return round(key) if field.kind == "int" else key


def target_of(section, path):
    """Поле «Свойств» -> (вид дорожки, цель); None — не анимируется."""
    if section == "materials":
        return ("Field", "Material." + ".".join(path)) if path[0] in (*MATERIAL, "Values") else None
    if section != "scene" or len(path) != 3 or path[0] != "components":
        return None
    if path[1] == "Transform":
        return (path[2], "") if path[2] in OBJECT else None
    return "Field", f"{path[1]}.{path[2]}"
