"""Действия над объектами сцены. Не знают ни про окна, ни про мышь."""
import json

from PyQt6.QtGui import QVector3D

from . import presets, rects, transforms as tf
from .land.ground import height_at
from .sections import SECTIONS

AXES = {"x": QVector3D(1, 0, 0), "y": QVector3D(0, 1, 0), "z": QVector3D(0, 0, 1)}


def descendants(doc, ids):
    """Объекты ids и все их дети, внуки…"""
    return SECTIONS["scene"].with_dependents(doc.data["scene"], ids)


def roots(doc, ids):
    """Без тех, чей родитель тоже в списке: они поедут вместе с ним. В порядке дерева."""
    ids = set(ids)
    return [i for i, _ in doc.ordered("scene") if i in ids and not any(p in ids for p in _parents(doc, i))]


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
        i = queue.pop(0)
        if scene[i]["folder"]:
            queue += [c for c, e in doc.ordered("scene") if e["parent"] == i]
        else:
            result.append(i)
    return result


# --- порядок в дереве ---------------------------------------------------------
def reparent(doc, ids, target, where="into"):
    """Положить объекты в target ("into") или рядом с ним ("above", "below")."""
    scene, ids = doc.data["scene"], roots(doc, ids)
    if not ids or (target and target in descendants(doc, ids)):
        return                                  # объект нельзя положить в самого себя
    parent = target if where == "into" else scene[target]["parent"]
    siblings = [i for i, e in doc.ordered("scene") if e["parent"] == parent and i not in ids]
    at = len(siblings) if where == "into" else siblings.index(target) + (where == "below")
    siblings[at:at] = ids
    changes = {}
    for order, i in enumerate(siblings):
        changes[i] = (dict(rects.with_parent(scene, i, parent)) if rects.is_element(scene[i]) else tf.with_parent(scene, i, parent)) if i in ids else doc.copy("scene", i)
        changes[i]["order"] = order
    doc.edit("edit.move", "scene", changes)


def create_folder(doc, name, ids=()):
    """Новая папка; выделенные объекты сразу складываются в неё. Одна отмена на всё."""
    ids = roots(doc, ids)
    parents = {doc.data["scene"][i]["parent"] for i in ids}
    doc.undo.beginMacro("edit.group")
    folder = presets.add(doc, presets.make_folder(doc, name, parents.pop() if len(parents) == 1 else None))
    reparent(doc, ids, folder)
    doc.undo.endMacro()
    doc.select("scene", [folder])
    return folder


def ungroup(doc, ids):
    """Разобрать папки: содержимое остаётся, папка исчезает."""
    scene = doc.data["scene"]
    folders = [i for i in ids if scene[i]["folder"]]
    if not folders:
        return
    doc.undo.beginMacro("edit.ungroup")
    for folder in folders:
        children = [i for i, e in doc.ordered("scene") if e["parent"] == folder]
        reparent(doc, children, folder, "below")
        doc.delete("edit.ungroup", "scene", [folder])
    doc.undo.endMacro()


def toggle_active(doc, ids):
    """Включить или выключить объекты (если хоть один выключен — включить все)."""
    scene = doc.data["scene"]
    value = not all(scene[i]["active"] for i in ids)
    doc.edit("edit.active", "scene", {i: {**doc.copy("scene", i), "active": value} for i in ids})


# --- расстановка ----------------------------------------------------------------
def _shift_each(doc, shifts):
    """Сдвинуть каждый объект на свой вектор — одной отменой."""
    scene = doc.data["scene"]
    changes = {i: tf.moved(scene, scene[i], shift) for i, shift in shifts.items()}
    doc.edit("edit.move", "scene", {i: v for i, v in changes.items() if v})


def align(doc, ids, axis):
    """Выстроить по последнему выделенному."""
    ids, direction = movable(doc, ids), AXES[axis]
    if len(ids) > 1:
        scene = doc.data["scene"]
        anchor = doc.selection["scene"][-1]
        goal = QVector3D.dotProduct(tf.origin(scene, anchor if anchor in ids else ids[-1]), direction)
        _shift_each(doc, {i: direction * (goal - QVector3D.dotProduct(tf.origin(scene, i), direction)) for i in ids})


def distribute(doc, ids, axis):
    """Сделать одинаковые промежутки между крайними объектами."""
    ids, direction, scene = movable(doc, ids), AXES[axis], doc.data["scene"]
    if len(ids) > 2:
        at = {i: QVector3D.dotProduct(tf.origin(scene, i), direction) for i in ids}
        line = sorted(ids, key=at.get)
        step = (at[line[-1]] - at[line[0]]) / (len(line) - 1)
        _shift_each(doc, {i: direction * (at[line[0]] + step * n - at[i]) for n, i in enumerate(line)})


def drop_to_ground(doc, ids):
    """Опустить объекты на землю (End в Unity): низ объекта — на высоту земли под ним."""
    scene = doc.data["scene"]
    shifts = {}
    for i in movable(doc, ids):
        if "Terrain" not in scene[i]["components"]:
            at = tf.origin(scene, i)
            shifts[i] = QVector3D(0, height_at(scene, at.x(), at.z()) + tf.half_height(scene, i) - at.y(), 0)
    _shift_each(doc, shifts)


# --- буфер обмена -----------------------------------------------------------------
def to_text(doc, section, ids):
    """Объекты с детьми текстом для буфера обмена (Ctrl+C), чтобы вставить в другую сцену."""
    keep = SECTIONS[section].with_dependents(doc.data[section], ids)
    items = {i: v for i, v in doc.data[section].items() if i in keep}
    return json.dumps({"pg-engine": section, "items": items, "ids": list(ids)}, ensure_ascii=False)


def paste_text(doc, section, text):
    """False, если в буфере не наши данные."""
    try:
        raw = json.loads(text)
        if raw["pg-engine"] != section:
            return False
        items = raw["items"]
        ids = [i for i in raw["ids"] if i in raw["items"]]
        SECTIONS[section].repair(items)
    except (ValueError, KeyError, TypeError, AttributeError):
        return False
    return bool(doc.insert_copies("edit.paste", section, items, ids))


def has_hero(doc):
    """Есть ли в сцене герой или камера, которые слушаются мыши."""
    for item in doc.data["scene"].values():
        on = {n: v for n, v in item["components"].items() if n not in item.get("off", ())}
        camera = on.get("VirtualCamera", {})
        if presets.HEROES & on.keys() or camera.get("PositionControl") in ("OrbitalFollow", "ThirdPersonFollow") or camera.get("RotationControl") == "PanTilt":
            return True
    return False
