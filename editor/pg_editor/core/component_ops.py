"""Что можно сделать с компонентом: выключить, сбросить, переставить, перенести значения.

Выключенные перечислены в записи объекта: "off": ["RigidBody"]. Значения при этом целы, а движок их не видит.
"""
import json

from . import schema
from .document import replaced

NEVER_OFF = {"Transform"}
CLIP_KIND = "pg-component"


def is_on(item, name):
    """Включён ли компонент name у объекта (галочка у заголовка карточки)."""
    return name not in item.get("off", ())


def switch(doc, ids, name, on):
    """Включить или выключить компонент у объектов (галочка карточки). Transform и другие из NEVER_OFF не выключаются."""
    scene = doc.data["scene"]
    changes = {}
    for item_id in ids:
        if item_id in scene and name in scene[item_id]["components"] and name not in NEVER_OFF:
            off = [component_name for component_name in scene[item_id].get("off", ()) if component_name != name] + ([] if on else [name])
            changes[item_id] = {**{key: value for key, value in scene[item_id].items() if key != "off"}, **({"off": sorted(off)} if off else {})}
    doc.edit("component.switch", "scene", changes)


def add(doc, ids, name):
    """Добавить компонент объектам, у которых его ещё нет, — вместе с тем, что ему нужно (component_needs.json)."""
    scene = doc.data["scene"]
    doc.edit("add component", "scene", {
        item_id: replaced(scene[item_id], ("components",), {**scene[item_id]["components"], **_with_needs(name, scene[item_id]["components"])})
        for item_id in ids if name not in scene[item_id]["components"]})


def _with_needs(name, owned):
    """Сам компонент и то, что нужно ему для работы: герою — тяжесть и прыжок."""
    names = [component_name for component_name in (name, *schema.COMPONENT_NEEDS.get(name, ())) if component_name not in owned]
    return {name: schema.defaults(schema.COMPONENTS[name]) for name in names}


def remove(doc, ids, name):
    """Убрать компонент у объектов (пункт «Убрать компонент» в меню карточки)."""
    switch_off = {item_id: doc.data["scene"][item_id] for item_id in ids if item_id in doc.data["scene"]}
    changes = {}
    for item_key, item in switch_off.items():
        off = [component_name for component_name in item.get("off", ()) if component_name != name]
        changes[item_key] = {**{key: value for key, value in item.items() if key != "off"}, **({"off": off} if off else {}),
                      "components": {component_key: component for component_key, component in item["components"].items() if component_key != name}}
    doc.edit("inspector.remove_component", "scene", changes)


def write(doc, ids, name, values):
    """Подменить значения; те, что не показывают (высоты ландшафта), остаются."""
    scene = doc.data["scene"]
    doc.edit("change", "scene", {item_id: replaced(scene[item_id], ("components", name), {**scene[item_id]["components"][name], **values})
                                 for item_id in ids if item_id in scene and name in scene[item_id]["components"]})


def reset(doc, ids, name):
    """Вернуть все поля компонента к значениям по умолчанию (как Reset в Unity)."""
    write(doc, ids, name, schema.defaults([field for field in schema.COMPONENTS[name] if field.kind != "hidden"]))


def move(doc, ids, name, step):
    """Выше или ниже в списке; Transform всегда первый."""
    scene = doc.data["scene"]
    changes = {}
    for item_id in ids:
        names = list(scene[item_id]["components"])
        at = names.index(name)
        to = at + step
        if 0 < to < len(names) and at:
            names[at], names[to] = names[to], names[at]
            changes[item_id] = {**scene[item_id], "components": {name: scene[item_id]["components"][name] for name in names}}
    if changes:
        doc.edit("component.move", "scene", changes, force=True)


def to_text(item, name):
    """Компонент текстом для буфера обмена (Copy Component)."""
    return json.dumps({CLIP_KIND: name, "values": item["components"][name]})


def from_text(text, name):
    """Значения из буфера обмена для такого же компонента или None."""
    try:
        raw = json.loads(text)
        if raw.get(CLIP_KIND) == name:
            known = {field.name for field in schema.COMPONENTS[name] if field.kind != "hidden"}
            return {key: value for key, value in schema.fill(raw["values"], schema.COMPONENTS[name]).items() if key in known}
    except (ValueError, KeyError, AttributeError, TypeError):
        pass
    return None
