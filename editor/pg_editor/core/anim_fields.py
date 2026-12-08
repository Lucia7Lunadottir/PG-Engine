"""Какие поля можно анимировать и что в них сейчас. Поле называется «Light.Intensity», «Material.Color», «Material.Values.Speed»."""
import json
from pathlib import Path

from . import schema
from .anim_clip import OBJECT

KINDS = ("float", "int", "bool", "vec2", "vec3", "color")
# меняются каждый кадр без пересборки; остальное (ландшафт, физика, частицы) строится заново и для анимации не годится
COMPONENTS = ("RectTransform", "CanvasGroup", "Image", "Text", "Slider", "Shadow", "Outline", "Light", "Sky", "VolumetricFog", "PostProcessing", "LightZone", "VirtualCamera", "Camera", "GroundSurface",
              "AudioSource", "ReverbZone", "ThirdPersonMovement", "GravityCharacter", "JumpController", "MovementCameraFOV")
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
    result = []
    for name in item["components"]:
        if name in COMPONENTS or schema.is_project_component(name):
            result += [(f"{name}.{f.name}", f) for f in schema.COMPONENTS[name] if f.kind in KINDS]
    if "MeshRenderer" not in item["components"]:
        return result
    material = material_of(doc, project, item)
    if material is None:
        return result + [(f"MeshRenderer.{f.name}", f) for f in schema.COMPONENTS["MeshRenderer"] if f.name in MESH]
    shader = material.get("Shader", "")
    if shader:
        return result + [(f"Material.Values.{f.name}", f) for f in schema.SHADERS.get(shader, ()) if f.kind in KINDS]
    return result + [(f"Material.{f.name}", f) for f in schema.MATERIAL if f.name in MATERIAL]


def of(doc, project, item_id):
    item = doc.data["scene"].get(item_id)
    return fields(doc, project, item) if item else []


def find(doc, project, item, target):
    return next((f for name, f in fields(doc, project, item) if name == target), None)


def value(doc, project, item, target):
    """Что в поле сейчас."""
    component, *path = target.split(".")
    values = material_of(doc, project, item) if component == "Material" else item["components"].get(component)
    for key in path:
        values = values.get(key) if isinstance(values, dict) else None
    field = find(doc, project, item, target)
    return field.default if values is None and field else values


def to_key(value):
    """Значение поля -> число или три числа. None — такое не анимируется."""
    if isinstance(value, str):
        digits = value[1:7]
        if not value.startswith("#") or len(digits) != 6:
            return None
        try:
            return [int(digits[n:n + 2], 16) / 255 for n in (0, 2, 4)]
        except ValueError:
            return None
    if isinstance(value, list):
        return [float(n) for n in value] if len(value) in (2, 3) else None
    return float(value)


def from_key(field, key):
    """Обратно: что показать в редакторе поля."""
    if field.kind == "color":
        return "#" + "".join(f"{round(min(1, max(0, n)) * 255):02x}" for n in key)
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
