"""Переименовала переменную или метод — узлы, которые ссылались на старое имя, переименовываются следом (её 11.12,
«Логика» до production, пункт 2). Какие поля — ссылки, знают описания узлов ([Kind("choice")] [ChoiceFrom(…)] в engine/src/PG.Game/Graphs/Logic): "kind": "choice" с source
variables… или methods. Только в том же файле графа: у другого графа свои переменные."""
from .. import schema

NAMED = {"Variable": "variables", "Method": "methods"}       # чьё имя ищем → какие ссылки на него бывают


def _refs(kind):
    """{тип узла: [поля]}, которые ссылаются на variables… или methods."""
    found = {}
    for node, spec in schema.LOGIC_SPECS.items():
        for name, field in spec.get("fields", {}).items():
            if field.get("kind") == "choice" and field.get("source", "").split(":")[0] == kind:
                found.setdefault(node, []).append(name)
    return found


def names(items):
    """{узел: (тип, файл, имя)} — у переменных и методов: что сравнивать после правки."""
    return {item_key: (item["type"], item.get("file", ""), item.get("values", {}).get("Name", "")) for item_key, item in items.items() if item.get("type") in NAMED}


def follow(before, items):
    """before — names() до правки, items — раздел logic после. Правки ссылающихся узлов: {id: новая запись}."""
    changes = {}
    for key, (kind, file, old) in before.items():
        now = items.get(key)
        new = now.get("values", {}).get("Name", "") if now else old
        if not now or not old or new == old:
            continue
        for item_key, item in items.items():
            fields = _refs(NAMED[kind]).get(item.get("type"), [])
            if item.get("file", "") != file or not fields:
                continue
            values = dict(changes.get(item_key, item)["values"])
            touched = [field for field in fields if values.get(field) == old]
            if touched:
                values.update({field: new for field in touched})
                changes[item_key] = {**changes.get(item_key, item), "values": values}
    return changes
