"""«Свернуть в метод» (её 11.12, «Логика» до production, пункт 3), как Collapse to Function в Unreal.

Выделенные узлы становятся телом нового метода: узел Method перед ними, а на их месте в цепочке — узел Call. Белый
провод, входивший в выделенное, входит в Call; выходивший — выходит из Call.Then. Значение, приходившее снаружи,
становится параметром метода: снаружи оно подключено к Call, внутри берётся из Method. Метод с телом — в рамке с его
именем. Всё — одной правкой документа: один Ctrl+Z отменяет.

Нельзя (возвращается ключ перевода, ничего не меняется): в выделенное входит или из него выходит больше одного белого
провода, внутри событие (OnStart…), значение из выделенного нужно снаружи."""
from .. import schema
from . import ports as logic_ports
from ..document import new_id
from .names import name_of

TYPE_OF = {"float": "float", "bool": "bool", "string": "Text", "vector3": "Vector3", "color": "Color", "object": "Object", "array": "Object[]"}


def _ports(items, node):
    return logic_ports.ports("logic", items[node], items)


def collapse(items, chosen, name):
    """items — раздел logic; chosen — номера выделенных узлов. (правки документа, ""), или ({}, ключ причины)."""
    nodes = {node_key for node_key in chosen if node_key in items and items[node_key].get("type") != "link"}
    if not nodes:
        return {}, "logic.collapse_nothing"
    if any(schema.LOGIC_SPECS.get(items[node]["type"], {}).get("event") for node in nodes):
        return {}, "logic.collapse_events"
    file = items[next(iter(nodes))].get("file", "")
    links = {item_key: item for item_key, item in items.items() if item.get("type") == "link" and item.get("file", "") == file}
    flow = lambda node, port, out: _ports(items, node)[1 if out else 0].get(port) == "flow"        # noqa: E731
    into = {link_key: link for link_key, link in links.items() if link["to"][0] in nodes and link["from"][0] not in nodes}
    out = {link_key: link for link_key, link in links.items() if link["from"][0] in nodes and link["to"][0] not in nodes}
    enter = {key: value for key, value in into.items() if flow(*value["to"], False)}
    leave = {key: value for key, value in out.items() if flow(*value["from"], True)}
    if len({tuple(link["to"]) for link in enter.values()}) > 1:
        return {}, "logic.collapse_entries"
    if len({tuple(link["from"]) for link in leave.values()}) > 1:
        return {}, "logic.collapse_exits"
    if len(out) != len(leave):
        return {}, "logic.collapse_values_out"
    return _build(items, nodes, name_of(name), file, enter, leave, {key: value for key, value in into.items() if key not in enter}), ""


def _build(items, nodes, name, file, enter, leave, values):
    mark = {"file": file} if file else {}
    xs, ys = [items[node]["x"] for node in nodes], [items[node]["y"] for node in nodes]
    left, top, right, bottom = min(xs), min(ys), max(xs) + 200, max(ys) + 120
    method, call, changes, params = new_id(), new_id(), {}, {}
    link = lambda source, target: {"type": "link", "from": list(source), "to": list(target), **mark}           # noqa: E731
    for node_key, value in values.items():                         # значение снаружи — параметр метода
        key = tuple(value["from"])
        if key not in params:
            given = _ports(items, value["from"][0])[1].get(value["from"][1])
            wanted = _ports(items, value["to"][0])[0].get(value["to"][1])
            kind = TYPE_OF.get(given) or TYPE_OF.get(wanted) or "float"
            taken = {param[0] for param in params.values()}
            label = next(f"{value['to'][1]}{step or ''}" for step in range(100) if f"{value['to'][1]}{step or ''}" not in taken)
            params[key] = (label, kind)
            changes[new_id()] = link(key, (call, label))
        changes[node_key] = None
        changes[new_id()] = link((method, params[key][0]), value["to"])
    entry = next(iter(enter.values()))["to"] if enter else None
    for node_key, value in enter.items():                          # белый провод снаружи — в Call
        changes[node_key] = {**value, "to": [call, "Do"]}
    if entry:
        changes[new_id()] = link((method, "Do"), entry)
    for node_key, value in leave.items():                          # и из выделенного — из Call.Then
        changes[node_key] = {**value, "from": [call, "Then"]}
    source = items.get(next(iter(enter.values()))["from"][0]) if enter else None
    at = (source["x"] + 260, source["y"]) if source else (left - 300, bottom + 80)
    changes[method] = {"type": "Method", "x": left - 260, "y": top, **mark,
                       "values": {**schema.defaults(schema.GRAPHS["logic"]["Method"].fields), "Name": name,
                                  "Params": [{"Name": label, "Type": kind} for label, kind in params.values()]}}
    changes[call] = {"type": "Call", "x": at[0], "y": at[1], **mark, "values": {**schema.defaults(schema.GRAPHS["logic"]["Call"].fields), "Name": name}}
    changes[new_id()] = {"type": "Comment", "x": left - 290, "y": top - 60, **mark,
                         "values": {**schema.defaults(schema.GRAPHS["logic"]["Comment"].fields), "Text": name,
                                    "Width": right - left + 330, "Height": bottom - top + 110}}
    return changes
