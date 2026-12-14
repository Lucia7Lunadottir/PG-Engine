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
    nodes = {i for i in chosen if i in items and items[i].get("type") != "link"}
    if not nodes:
        return {}, "logic.collapse_nothing"
    if any(schema.LOGIC_SPECS.get(items[i]["type"], {}).get("event") for i in nodes):
        return {}, "logic.collapse_events"
    file = items[next(iter(nodes))].get("file", "")
    links = {i: v for i, v in items.items() if v.get("type") == "link" and v.get("file", "") == file}
    flow = lambda node, port, out: _ports(items, node)[1 if out else 0].get(port) == "flow"        # noqa: E731
    into = {i: v for i, v in links.items() if v["to"][0] in nodes and v["from"][0] not in nodes}
    out = {i: v for i, v in links.items() if v["from"][0] in nodes and v["to"][0] not in nodes}
    enter = {i: v for i, v in into.items() if flow(*v["to"], False)}
    leave = {i: v for i, v in out.items() if flow(*v["from"], True)}
    if len({tuple(v["to"]) for v in enter.values()}) > 1:
        return {}, "logic.collapse_entries"
    if len({tuple(v["from"]) for v in leave.values()}) > 1:
        return {}, "logic.collapse_exits"
    if len(out) != len(leave):
        return {}, "logic.collapse_values_out"
    return _build(items, nodes, name_of(name), file, enter, leave, {i: v for i, v in into.items() if i not in enter}), ""


def _build(items, nodes, name, file, enter, leave, values):
    mark = {"file": file} if file else {}
    xs, ys = [items[i]["x"] for i in nodes], [items[i]["y"] for i in nodes]
    left, top, right, bottom = min(xs), min(ys), max(xs) + 200, max(ys) + 120
    method, call, changes, params = new_id(), new_id(), {}, {}
    link = lambda a, b: {"type": "link", "from": list(a), "to": list(b), **mark}           # noqa: E731
    for i, v in values.items():                         # значение снаружи — параметр метода
        key = tuple(v["from"])
        if key not in params:
            given = _ports(items, v["from"][0])[1].get(v["from"][1])
            wanted = _ports(items, v["to"][0])[0].get(v["to"][1])
            kind = TYPE_OF.get(given) or TYPE_OF.get(wanted) or "float"
            taken = {p[0] for p in params.values()}
            label = next(f"{v['to'][1]}{n or ''}" for n in range(100) if f"{v['to'][1]}{n or ''}" not in taken)
            params[key] = (label, kind)
            changes[new_id()] = link(key, (call, label))
        changes[i] = None
        changes[new_id()] = link((method, params[key][0]), v["to"])
    entry = next(iter(enter.values()))["to"] if enter else None
    for i, v in enter.items():                          # белый провод снаружи — в Call
        changes[i] = {**v, "to": [call, "Do"]}
    if entry:
        changes[new_id()] = link((method, "Do"), entry)
    for i, v in leave.items():                          # и из выделенного — из Call.Then
        changes[i] = {**v, "from": [call, "Then"]}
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
