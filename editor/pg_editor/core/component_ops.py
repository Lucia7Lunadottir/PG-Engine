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
    for i in ids:
        if i in scene and name in scene[i]["components"] and name not in NEVER_OFF:
            off = [n for n in scene[i].get("off", ()) if n != name] + ([] if on else [name])
            changes[i] = {**{k: v for k, v in scene[i].items() if k != "off"}, **({"off": sorted(off)} if off else {})}
    doc.edit("component.switch", "scene", changes)


def add(doc, ids, name):
    """Добавить компонент объектам, у которых его ещё нет, — вместе с тем, что ему нужно (component_needs.json)."""
    scene = doc.data["scene"]
    doc.edit("add component", "scene", {
        i: replaced(scene[i], ("components",), {**scene[i]["components"], **_with_needs(name, scene[i]["components"])})
        for i in ids if name not in scene[i]["components"]})


def _with_needs(name, owned):
    """Сам компонент и то, что нужно ему для работы: герою — тяжесть и прыжок."""
    names = [n for n in (name, *schema.COMPONENT_NEEDS.get(name, ())) if n not in owned]
    return {n: schema.defaults(schema.COMPONENTS[n]) for n in names}


def remove(doc, ids, name):
    """Убрать компонент у объектов (пункт «Убрать компонент» в меню карточки)."""
    switch_off = {i: doc.data["scene"][i] for i in ids if i in doc.data["scene"]}
    changes = {}
    for i, item in switch_off.items():
        off = [n for n in item.get("off", ()) if n != name]
        changes[i] = {**{k: v for k, v in item.items() if k != "off"}, **({"off": off} if off else {}),
                      "components": {n: v for n, v in item["components"].items() if n != name}}
    doc.edit("inspector.remove_component", "scene", changes)


def write(doc, ids, name, values):
    """Подменить значения; те, что не показывают (высоты ландшафта), остаются."""
    scene = doc.data["scene"]
    doc.edit("change", "scene", {i: replaced(scene[i], ("components", name), {**scene[i]["components"][name], **values})
                                 for i in ids if i in scene and name in scene[i]["components"]})


def reset(doc, ids, name):
    """Вернуть все поля компонента к значениям по умолчанию (как Reset в Unity)."""
    write(doc, ids, name, schema.defaults([f for f in schema.COMPONENTS[name] if f.kind != "hidden"]))


def move(doc, ids, name, step):
    """Выше или ниже в списке; Transform всегда первый."""
    scene = doc.data["scene"]
    changes = {}
    for i in ids:
        names = list(scene[i]["components"])
        at = names.index(name)
        to = at + step
        if 0 < to < len(names) and at:
            names[at], names[to] = names[to], names[at]
            changes[i] = {**scene[i], "components": {n: scene[i]["components"][n] for n in names}}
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
            known = {f.name for f in schema.COMPONENTS[name] if f.kind != "hidden"}
            return {k: v for k, v in schema.fill(raw["values"], schema.COMPONENTS[name]).items() if k in known}
    except (ValueError, KeyError, AttributeError, TypeError):
        pass
    return None
