"""Переименовала переменную или метод — узлы, которые ссылались на старое имя, переименовываются следом (её 11.12,
«Логика» до production, пункт 2). Какие поля — ссылки, знают описания узлов (Field.Choice в engine/src/PG.LogicGraph/Constructs): "kind": "choice" с source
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
    return {i: (v["type"], v.get("file", ""), v.get("values", {}).get("Name", "")) for i, v in items.items() if v.get("type") in NAMED}


def follow(before, items):
    """before — names() до правки, items — раздел logic после. Правки ссылающихся узлов: {id: новая запись}."""
    changes = {}
    for i, (kind, file, old) in before.items():
        now = items.get(i)
        new = now.get("values", {}).get("Name", "") if now else old
        if not now or not old or new == old:
            continue
        for j, v in items.items():
            fields = _refs(NAMED[kind]).get(v.get("type"), [])
            if v.get("file", "") != file or not fields:
                continue
            values = dict(changes.get(j, v)["values"])
            touched = [f for f in fields if values.get(f) == old]
            if touched:
                values.update({f: new for f in touched})
                changes[j] = {**changes.get(j, v), "values": values}
    return changes
