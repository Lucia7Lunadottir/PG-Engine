"""Префабы: образец и его копии в сцене.

Копия — обычные объекты с пометкой source: {"prefab": путь, "id": кто это в образце}.
Образец лежит в разделе документа prefabs, поэтому правки префаба тоже отменяются по Ctrl+Z.
Образец изменился -> в копиях меняется всё, кроме того, что в них поправили вручную.
"""
from copy import deepcopy

from . import transforms
from .document import new_id
from .sections import SECTIONS, relink

OWN_KEYS = ("parent", "order", "source")        # место корня в дереве у каждой копии своё
INNER_OWN_KEYS = ("order", "source")            # родитель части — как в образце (переехала в нём — переедет и в копиях); номер порядка у копии свой
PLACE = ("Position", "Rotation")                # корень копии стоит там, куда его поставили
_MISSING = object()


def relink_placed(record, mapping):
    """Как relink, но и родитель: часть префаба сравнивается с образцом вместе с тем, под какой частью она стоит."""
    result = relink(record, mapping)
    if result.get("parent") in mapping:
        result["parent"] = mapping[result["parent"]]
    return result


class PrefabError(ValueError):
    """Текст — ключ перевода."""


def merge(base, new, mine):
    """Трёхсторонне: нетронутое в mine получает новое значение, тронутое остаётся."""
    if all(isinstance(value, dict) for value in (base, new, mine)):
        result = {}
        for key in [*mine, *(key_name for key_name in new if key_name not in mine)]:
            value = merge(*(version.get(key, _MISSING) for version in (base, new, mine)))
            if value is not _MISSING:
                result[key] = value
        return result
    chosen = new if mine == base else mine
    return chosen if chosen is _MISSING else deepcopy(chosen)      # метку «нет поля» не копировать: копия — уже не она


class Instance:
    """Одна копия префаба в сцене."""

    def __init__(self, doc, root):
        self.doc = doc
        self.root = root
        self.path = doc.data["scene"][root]["source"]["prefab"]
        self.prefab = doc.data["prefabs"][self.path]

    def members(self):
        """{id в образце: id в сцене} и [добавленные вручную объекты]."""
        scene = self.doc.data["scene"]
        known = {}
        extra = []
        for with_dependent in SECTIONS["scene"].with_dependents(scene, [self.root]):
            source = scene[with_dependent].get("source") or {}
            inner = source.get("id") if source.get("prefab") == self.path else None
            if inner in self.prefab["items"] and inner not in known and (inner != self.prefab["root"] or with_dependent == self.root):
                known[inner] = with_dependent
            else:
                extra.append(with_dependent)
        known[self.prefab["root"]] = self.root
        return known, [entity_id for entity_id in extra if entity_id != self.root]

    def comparable(self, inner, item):
        """Запись без того, что у каждой копии своё."""
        own = OWN_KEYS if inner == self.prefab["root"] else INNER_OWN_KEYS
        result = {key: deepcopy(value) for key, value in item.items() if key not in own}
        if inner == self.prefab["root"]:
            result.pop("name", None)
            transform = result["components"].get("Transform", {})
            for key in PLACE:
                transform.pop(key, None)
        return result

    def is_modified(self):
        known, extra = self.members()
        items = self.prefab["items"]
        scene = self.doc.data["scene"]
        inner_ids = {value: key for key, value in known.items()}
        return bool(extra) or set(known) != set(items) or any(
            self.comparable(key, relink_placed(scene[value], inner_ids)) != self.comparable(key, items[key]) for key, value in known.items())

    def changes_for(self, new):
        """Правки сцены, переводящие эту копию с нынешнего образца на new."""
        scene = self.doc.data["scene"]
        old = self.prefab["items"]
        known, _extra = self.members()
        deleted_here = set(old) - set(known)
        ids = {**known, **{item: new_id() for item in new["items"] if item not in known and item not in deleted_here}}
        inner_ids = {value: key for key, value in known.items()}
        changes = {}
        for inner, record in new["items"].items():
            if inner in known:
                entity_id = known[inner]
                merged = merge(self.comparable(inner, old[inner]), self.comparable(inner, record),
                               self.comparable(inner, relink_placed(scene[entity_id], inner_ids)))
                changes[entity_id] = _put_back(scene[entity_id], relink_placed(merged, ids))
            elif inner in ids and record["parent"] in ids:
                changes[ids[inner]] = {**relink(record, ids), "parent": ids[record["parent"]],
                                       "source": {"prefab": self.path, "id": inner}}
        removed = {value for key, value in known.items() if key not in new["items"]}
        changes.update({with_dependent: None for with_dependent in SECTIONS["scene"].with_dependents(scene, removed)})
        return changes


def _put_back(item, compared):
    """Вернуть в запись сравнённую часть, сохранив своё место."""
    result = {**deepcopy(item), **deepcopy({key: value for key, value in compared.items() if key != "components"})}
    result["components"] = deepcopy(compared["components"])
    for key in PLACE:
        mine = item["components"].get("Transform", {})
        if key in mine and "Transform" in result["components"]:
            result["components"]["Transform"].setdefault(key, deepcopy(mine[key]))
    return result


# --- поиск копий ------------------------------------------------------------------
def is_root(doc, item_id):
    source = doc.data["scene"][item_id].get("source")
    prefab = source and doc.data["prefabs"].get(source["prefab"])
    return bool(prefab) and source["id"] == prefab["root"]


def find(doc, item_id):
    """Копия, в которую входит объект, или None."""
    scene = doc.data["scene"]
    while item_id in scene:
        if is_root(doc, item_id):
            return Instance(doc, item_id)
        item_id = scene[item_id]["parent"]
    return None


def instances(doc, path):
    return [Instance(doc, entity_id) for entity_id in doc.data["scene"] if is_root(doc, entity_id) and doc.data["scene"][entity_id]["source"]["prefab"] == path]


# --- действия -----------------------------------------------------------------------
def _snapshot(scene, root, ids):
    """Образец из объектов сцены; ids: {id в сцене: id в образце}."""
    items = {}
    for item_id_key, inner in ids.items():
        record = {key: value for key, value in relink(scene[item_id_key], ids).items() if key != "source"}
        record["parent"] = ids[record["parent"]] if item_id_key != root else None
        items[inner] = record
    return {"root": ids[root], "items": items}


def create(doc, root, path):
    """Сделать объект префабом; сам он становится первой копией."""
    scene = doc.data["scene"]
    members = SECTIONS["scene"].with_dependents(scene, [root])
    if scene[root]["folder"]:
        raise PrefabError("prefab.folder")
    if find(doc, root) or any(is_root(doc, member) for member in members):
        raise PrefabError("prefab.nested")
    ids = {member: new_id() for member in members}
    content = _snapshot(scene, root, ids)
    doc.undo.beginMacro("prefab.create")
    doc.edit("prefab.create", "prefabs", {path: content})
    doc.edit("prefab.create", "scene", {item_id_key: {**doc.copy("scene", item_id_key), "source": {"prefab": path, "id": inner}}
                                        for item_id_key, inner in ids.items()})
    doc.undo.endMacro()


def instantiate(doc, path, content, position=None):
    """Поставить копию в сцену."""
    ids = {inner: new_id() for inner in content["items"]}
    changes = {ids[inner]: {**relink(record, ids), "parent": ids.get(record["parent"]),
                            "source": {"prefab": path, "id": inner}} for inner, record in content["items"].items()}
    root = ids[content["root"]]
    changes[root]["order"] = doc.next_order("scene")
    if position is not None:
        changes[root]["components"]["Transform"]["Position"] = transforms.numbers(position)
    doc.undo.beginMacro("prefab.place")
    if doc.data["prefabs"].get(path) != content:
        update(doc, path, content)
    doc.edit("prefab.place", "scene", changes)
    doc.undo.endMacro()
    doc.select("scene", [root])
    return root


def update(doc, path, content):
    """Новый образец: обновить все копии в сцене."""
    changes = {}
    for instance in instances(doc, path):
        changes.update(instance.changes_for(content))
    doc.undo.beginMacro("prefab.update")
    doc.edit("prefab.update", "prefabs", {path: content})
    doc.edit("prefab.update", "scene", changes)
    doc.undo.endMacro()


def apply(doc, item_id):
    """Изменения этой копии — в образец, а оттуда во все остальные."""
    instance = find(doc, item_id)
    if instance is None:
        return
    scene = doc.data["scene"]
    known, extra = instance.members()
    if any(is_root(doc, entity_id) for entity_id in extra):
        raise PrefabError("prefab.nested")
    ids = {value: inner for inner, value in known.items()} | {value: new_id() for value in extra}
    content = _snapshot(scene, instance.root, ids)
    old_root = instance.prefab["items"][instance.prefab["root"]]
    new_root = content["items"][content["root"]]
    new_root["name"], new_root["order"] = old_root["name"], old_root["order"]
    for key in PLACE:
        new_root["components"]["Transform"][key] = deepcopy(old_root["components"]["Transform"][key])
    doc.undo.beginMacro("prefab.apply")
    doc.edit("prefab.apply", "scene", {entity_id: {**doc.copy("scene", entity_id), "source": {"prefab": instance.path, "id": ids[entity_id]}}
                                       for entity_id in extra})
    update_others(doc, instance, content)
    doc.undo.endMacro()


def update_others(doc, instance, content):
    changes = {}
    for other in instances(doc, instance.path):
        if other.root != instance.root:
            changes.update(other.changes_for(content))
    doc.edit("prefab.apply", "prefabs", {instance.path: content})
    doc.edit("prefab.apply", "scene", changes)


def revert(doc, item_id):
    """Вернуть копию к образцу. Добавленные в неё объекты остаются."""
    instance = find(doc, item_id)
    if instance is None:
        return
    scene, (known, _extra) = doc.data["scene"], instance.members()
    ids = {inner: known.get(inner) or new_id() for inner in instance.prefab["items"]}
    changes = {}
    for inner, record in instance.prefab["items"].items():
        entity_id = ids[inner]
        if inner in known:
            changes[entity_id] = _put_back(scene[entity_id], instance.comparable(inner, relink(record, ids)))
            if inner != instance.prefab["root"]:
                changes[entity_id]["components"] = relink(record, ids)["components"]
                changes[entity_id]["parent"] = ids[record["parent"]]
        else:
            changes[entity_id] = {**relink(record, ids), "parent": ids[record["parent"]],
                          "source": {"prefab": instance.path, "id": inner}}
    doc.edit("prefab.revert", "scene", changes)


def unpack(doc, item_id):
    """Отвязать копию от префаба: дальше это обычные объекты."""
    if instance := find(doc, item_id):
        known, _extra = instance.members()
        doc.edit("prefab.unpack", "scene", {
            entity_id: {key: value for key, value in doc.copy("scene", entity_id).items() if key != "source"} for entity_id in known.values()})
