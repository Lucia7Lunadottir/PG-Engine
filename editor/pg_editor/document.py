"""Документ сцены: данные, выделение, отмена действий, сохранение.

Данные лежат в разделах (scene, ui, shader, vfx). Раздел — словарь {id: запись}.
Любая правка идёт через edit(): поэтому Ctrl+Z одинаково работает во всех окнах.
"""
from copy import deepcopy
import json
import uuid

from PyQt6.QtCore import QIODevice, QObject, QSaveFile, pyqtSignal
from PyQt6.QtGui import QUndoCommand, QUndoStack

SECTIONS = ("scene", "ui", "shader", "vfx")
FORMAT = 1


def new_id():
    return uuid.uuid4().hex[:12]


class _Edit(QUndoCommand):
    def __init__(self, doc, text, section, before, after, merge):
        super().__init__(text)
        self.doc, self.section, self.before, self.after = doc, section, before, after
        self.merge = merge

    def id(self):
        return 1 if self.merge else -1

    def mergeWith(self, other):
        if (self.merge, self.section, set(self.after)) != (other.merge, other.section, set(other.after)):
            return False
        self.after = other.after
        return True

    def redo(self):
        self.doc._write(self.section, self.after)

    def undo(self):
        self.doc._write(self.section, self.before)


class Document(QObject):
    changed = pyqtSignal(str, set)        # раздел, какие id изменились
    selected = pyqtSignal(str)            # раздел
    loaded = pyqtSignal()
    path_changed = pyqtSignal()

    def __init__(self):
        super().__init__()
        self.undo = QUndoStack(self)
        self.path = None
        self.data = {s: {} for s in SECTIONS}
        self.selection = {s: [] for s in SECTIONS}

    # --- правки -------------------------------------------------------
    def edit(self, text, section, changes, merge=None):
        """changes: {id: новая запись или None для удаления}.
        merge — одинаковая метка склеивает подряд идущие правки (перетаскивание) в одну отмену."""
        items = self.data[section]
        before = {i: deepcopy(items.get(i)) for i in changes}
        after = deepcopy(changes)
        if before != after:
            self.undo.push(_Edit(self, str(text), section, before, after, merge))

    def patch(self, text, section, item_id, keys, value, merge=None):
        """Изменить одно значение: keys — путь внутри записи."""
        item = self.copy(section, item_id)
        target = item
        for k in keys[:-1]:
            target = target[k]
        target[keys[-1]] = value
        self.edit(text, section, {item_id: item}, merge)

    def copy(self, section, item_id):
        return deepcopy(self.data[section][item_id])

    def _write(self, section, values):
        items = self.data[section]
        for item_id, value in values.items():
            if value is None:
                items.pop(item_id, None)
            else:
                items[item_id] = deepcopy(value)
        self.changed.emit(section, set(values))
        kept = [i for i in self.selection[section] if i in items]
        if kept != self.selection[section]:
            self.select(section, kept)

    def select(self, section, ids):
        ids = list(ids)
        if ids != self.selection[section]:
            self.selection[section] = ids
            self.selected.emit(section)

    def ordered(self, section):
        return sorted(self.data[section].items(), key=lambda pair: pair[1].get("order", 0))

    def next_order(self, section):
        return max((v.get("order", 0) for v in self.data[section].values()), default=0) + 1

    # --- иерархия сцены -----------------------------------------------
    def descendants(self, ids):
        result, scene = set(ids), self.data["scene"]
        grew = True
        while grew:
            more = {i for i, e in scene.items() if e["parent"] in result} - result
            result |= more
            grew = bool(more)
        return result

    def delete(self, text, section, ids):
        ids = set(ids)
        items = self.data[section]
        if section == "scene":
            ids = self.descendants(ids)
        elif section in ("shader", "vfx"):      # вместе с узлом исчезают его провода
            ids |= {i for i, v in items.items() if v["type"] == "link"
                    and (v["from"][0] in ids or v["to"][0] in ids)}
        if ids:
            self.edit(text, section, {i: None for i in ids})

    def duplicate(self, text, section, ids):
        items = self.data[section]
        source = self.descendants(ids) if section == "scene" else set(ids)
        source = {i for i in source if items[i].get("type") != "link"}
        ids_map = {i: new_id() for i in source}
        order, changes = self.next_order(section), {}
        for old, item in self.ordered(section):
            if old not in source:
                continue
            copy = deepcopy(item)
            if section == "scene":
                copy["parent"] = ids_map.get(item["parent"], item["parent"])
            else:
                copy["x"] += 24
                copy["y"] += 24
            copy["order"] = order
            order += 1
            changes[ids_map[old]] = copy
        if section in ("shader", "vfx"):
            for item in list(items.values()):
                if item["type"] == "link" and item["from"][0] in source and item["to"][0] in source:
                    changes[new_id()] = {"type": "link",
                                         "from": [ids_map[item["from"][0]], item["from"][1]],
                                         "to": [ids_map[item["to"][0]], item["to"][1]]}
        if changes:
            self.edit(text, section, changes)
            self.select(section, [ids_map[i] for i in ids if i in ids_map])

    # --- файл ---------------------------------------------------------
    def reset(self, data=None, path=None):
        self.undo.clear()
        self.data = data or {s: {} for s in SECTIONS}
        self.selection = {s: [] for s in SECTIONS}
        self.path = path
        self.loaded.emit()
        for s in SECTIONS:
            self.selected.emit(s)
        self.path_changed.emit()

    def load(self, path):
        """Сначала полностью проверяем файл и только потом заменяем открытую сцену."""
        with open(path, encoding="utf-8") as f:
            raw = json.load(f)
        self.reset(validate(raw), str(path))

    def save(self, path):
        raw = {"format": FORMAT, **self.data}
        out = QSaveFile(str(path))        # пишет рядом и подменяет: сбой не портит старый файл
        if not out.open(QIODevice.OpenModeFlag.WriteOnly):
            raise OSError(out.errorString())
        out.write(json.dumps(raw, ensure_ascii=False, indent=1).encode())
        if not out.commit():
            raise OSError(out.errorString())
        self.path = str(path)
        self.undo.setClean()
        self.path_changed.emit()


def _fill(values, fields):
    """Недостающие поля получают значения по умолчанию, значения неверного вида — тоже."""
    result = dict(values) if isinstance(values, dict) else {}
    for f in fields:
        value = result.get(f.name)
        good = type(value) is type(f.default) or (
            f.kind == "float" and isinstance(value, (int, float)) and not isinstance(value, bool))
        if f.kind == "vec3":
            good = isinstance(value, list) and len(value) == 3 and all(
                isinstance(n, (int, float)) and not isinstance(n, bool) for n in value)
        if not good:
            result[f.name] = deepcopy(f.default)
    return result


def validate(raw):
    from . import schema
    if not isinstance(raw, dict) or raw.get("format") != FORMAT:
        raise ValueError("unknown scene format")
    data = {}
    for section in SECTIONS:
        items = raw.get(section, {})
        if not isinstance(items, dict) or not all(isinstance(v, dict) for v in items.values()):
            raise ValueError(f"bad section: {section}")
        data[section] = deepcopy(items)
    try:
        scene = data["scene"]
        for item in scene.values():
            item.setdefault("parent", None)
            item.setdefault("active", True)
            item.setdefault("order", 0)
            item["name"] = str(item["name"])
            components = item["components"]
            components.setdefault("Transform", {})
            for name, fields in schema.COMPONENTS.items():
                if name in components:          # неизвестные компоненты сохраняем как есть
                    components[name] = _fill(components[name], fields)
        for start, item in scene.items():       # потерянные родители и круги
            seen, parent = {start}, item["parent"]
            while parent is not None:
                if parent not in scene or parent in seen:
                    item["parent"] = None
                    break
                seen.add(parent)
                parent = scene[parent]["parent"]
        for i, item in data["ui"].items():
            data["ui"][i] = {"order": 0, **_fill(item, schema.UI_TYPES[item["type"]])}
        for section in ("shader", "vfx"):
            items, types = data[section], schema.GRAPHS[section]
            for item in items.values():
                if item["type"] != "link":
                    item["x"], item["y"] = float(item["x"]), float(item["y"])
                    item["values"] = _fill(item.get("values"), types[item["type"]].fields)
            for i, item in list(items.items()):
                if item["type"] == "link":
                    (a, out), (b, inp) = item["from"], item["to"]
                    if not (a in items and b in items and out in types[items[a]["type"]].outputs
                            and inp in types[items[b]["type"]].inputs):
                        del items[i]
    except (KeyError, TypeError, AttributeError) as error:
        raise ValueError(f"bad scene data: {error!r}") from error
    return data
