"""Действия над объектами сцены. Не знают ни про окна, ни про мышь."""
import json

from PyQt6.QtGui import QVector3D

from . import presets, rects, transforms
from .land.ground import height_at
from .sections import SECTIONS

AXES = {"x": QVector3D(1, 0, 0), "y": QVector3D(0, 1, 0), "z": QVector3D(0, 0, 1)}


def descendants(doc, ids):
    """Объекты ids и все их дети, внуки…"""
    return SECTIONS["scene"].with_dependents(doc.data["scene"], ids)


def roots(doc, ids):
    """Без тех, чей родитель тоже в списке: они поедут вместе с ним. В порядке дерева."""
    ids = set(ids)
    return [entity_id for entity_id, _ in doc.ordered("scene") if entity_id in ids and not any(parent in ids for parent in _parents(doc, entity_id))]


def _parents(doc, item_id):
    """Родитель, дед… объекта — снизу вверх."""
    scene = doc.data["scene"]
    while (item_id := scene[item_id]["parent"]) in scene:
        yield item_id


def movable(doc, ids):
    """Что на самом деле двигать: вместо папки — её содержимое."""
    scene = doc.data["scene"]
    result = []
    queue = roots(doc, ids)
    while queue:
        entity_id = queue.pop(0)
        if scene[entity_id]["folder"]:
            queue += [child_id for child_id, entity in doc.ordered("scene") if entity["parent"] == entity_id]
        else:
            result.append(entity_id)
    return result


# --- порядок в дереве ---------------------------------------------------------
def reparent(doc, ids, target, where="into"):
    """Положить объекты в target ("into") или рядом с ним ("above", "below")."""
    scene, ids = doc.data["scene"], roots(doc, ids)
    if not ids or (target and target in descendants(doc, ids)):
        return                                  # объект нельзя положить в самого себя
    parent = target if where == "into" else scene[target]["parent"]
    siblings = [entity_id for entity_id, entity in doc.ordered("scene") if entity["parent"] == parent and entity_id not in ids]
    at = len(siblings) if where == "into" else siblings.index(target) + (where == "below")
    siblings[at:at] = ids
    changes = {}
    for order, sibling in enumerate(siblings):
        changes[sibling] = (dict(rects.with_parent(scene, sibling, parent)) if rects.is_element(scene[sibling]) else transforms.with_parent(scene, sibling, parent)) if sibling in ids else doc.copy("scene", sibling)
        changes[sibling]["order"] = order
    doc.edit("edit.move", "scene", changes)


def create_folder(doc, name, ids=()):
    """Новая папка; выделенные объекты сразу складываются в неё. Одна отмена на всё."""
    ids = roots(doc, ids)
    parents = {doc.data["scene"][item_id]["parent"] for item_id in ids}
    doc.undo.beginMacro("edit.group")
    folder = presets.add(doc, presets.make_folder(doc, name, parents.pop() if len(parents) == 1 else None))
    reparent(doc, ids, folder)
    doc.undo.endMacro()
    doc.select("scene", [folder])
    return folder


def ungroup(doc, ids):
    """Разобрать папки: содержимое остаётся, папка исчезает."""
    scene = doc.data["scene"]
    folders = [item_id for item_id in ids if scene[item_id]["folder"]]
    if not folders:
        return
    doc.undo.beginMacro("edit.ungroup")
    for folder in folders:
        children = [entity_id for entity_id, entity in doc.ordered("scene") if entity["parent"] == folder]
        reparent(doc, children, folder, "below")
        doc.delete("edit.ungroup", "scene", [folder])
    doc.undo.endMacro()


def toggle_active(doc, ids):
    """Включить или выключить объекты (если хоть один выключен — включить все)."""
    scene = doc.data["scene"]
    value = not all(scene[item_id]["active"] for item_id in ids)
    doc.edit("edit.active", "scene", {item_id: {**doc.copy("scene", item_id), "active": value} for item_id in ids})


# --- расстановка ----------------------------------------------------------------
def _shift_each(doc, shifts):
    """Сдвинуть каждый объект на свой вектор — одной отменой."""
    scene = doc.data["scene"]
    changes = {shift_key: transforms.moved(scene, scene[shift_key], shift) for shift_key, shift in shifts.items()}
    doc.edit("edit.move", "scene", {change_key: change for change_key, change in changes.items() if change})


def align(doc, ids, axis):
    """Выстроить по последнему выделенному."""
    ids, direction = movable(doc, ids), AXES[axis]
    if len(ids) > 1:
        scene = doc.data["scene"]
        anchor = doc.selection["scene"][-1]
        goal = QVector3D.dotProduct(transforms.origin(scene, anchor if anchor in ids else ids[-1]), direction)
        _shift_each(doc, {item_id: direction * (goal - QVector3D.dotProduct(transforms.origin(scene, item_id), direction)) for item_id in ids})


def distribute(doc, ids, axis):
    """Сделать одинаковые промежутки между крайними объектами."""
    ids, direction, scene = movable(doc, ids), AXES[axis], doc.data["scene"]
    if len(ids) > 2:
        at = {item_id: QVector3D.dotProduct(transforms.origin(scene, item_id), direction) for item_id in ids}
        line = sorted(ids, key=at.get)
        step = (at[line[-1]] - at[line[0]]) / (len(line) - 1)
        _shift_each(doc, {entity_id: direction * (at[line[0]] + step * index - at[entity_id]) for index, entity_id in enumerate(line)})


def drop_to_ground(doc, ids):
    """Опустить объекты на землю (End в Unity): низ объекта — на высоту земли под ним."""
    scene = doc.data["scene"]
    shifts = {}
    for entity_id in movable(doc, ids):
        if "Terrain" not in scene[entity_id]["components"]:
            at = transforms.origin(scene, entity_id)
            shifts[entity_id] = QVector3D(0, height_at(scene, at.x(), at.z()) + transforms.half_height(scene, entity_id) - at.y(), 0)
    _shift_each(doc, shifts)


# --- буфер обмена -----------------------------------------------------------------
def to_text(doc, section, ids):
    """Объекты с детьми текстом для буфера обмена (Ctrl+C), чтобы вставить в другую сцену."""
    keep = SECTIONS[section].with_dependents(doc.data[section], ids)
    items = {key: value for key, value in doc.data[section].items() if key in keep}
    return json.dumps({"pg-engine": section, "items": items, "ids": list(ids)}, ensure_ascii=False)


def paste_text(doc, section, text):
    """False, если в буфере не наши данные."""
    try:
        raw = json.loads(text)
        if raw["pg-engine"] != section:
            return False
        items = raw["items"]
        ids = [entity_id for entity_id in raw["ids"] if entity_id in raw["items"]]
        SECTIONS[section].repair(items)
    except (ValueError, KeyError, TypeError, AttributeError):
        return False
    return bool(doc.insert_copies("edit.paste", section, items, ids))


def has_hero(doc):
    """Есть ли в сцене герой или камера, которые слушаются мыши."""
    for item in doc.data["scene"].values():
        on = {component_key: component for component_key, component in item["components"].items() if component_key not in item.get("off", ())}
        camera = on.get("VirtualCamera", {})
        if presets.HEROES & on.keys() or camera.get("PositionControl") in ("OrbitalFollow", "ThirdPersonFollow") or camera.get("RotationControl") == "PanTilt":
            return True
    return False
