"""Группы состояний аниматора (Sub-State Machine). Данные неизменяемые: каждая функция возвращает новый слой.

Группа лежит в layer["groups"][id]: name, x, y, parent ("" — сам слой), default, behaviours. У состояния поле group.
Стрелка может начинаться у состояния, группы, ANY или «entry:<группа>», а вести к состоянию, группе или EXIT.
"""
from . import controller as ctl
from ..document import new_id

EXIT = "exit"
UP = "up"
ENTRY = "entry:"
DEPTH = 32


def group(name, x=0.0, y=0.0, parent=""):
    return {"name": name, "x": x, "y": y, "parent": parent, "default": "", "behaviours": []}


def home(one, key):
    """В какой группе лежит состояние или группа."""
    if key in one["states"]:
        return one["states"][key]["group"]
    return one["groups"].get(key, {}).get("parent", "")


def chain(one, key):
    """Группы от самого слоя до key включительно: ["", "air", "fall"]."""
    path = []
    while key and key not in path and len(path) < DEPTH:
        path.insert(0, key)
        key = home(one, key)
    return ["", *path]


def shown(one, key, current):
    """Чем состояние или группа видны внутри группы current: сами, группой, где лежат, или «снаружи» (UP)."""
    path = chain(one, key)
    if current not in path[:-1]:
        return UP
    return path[path.index(current) + 1]


def ends(one, t, current):
    """(начало, конец) стрелки внутри группы current или None, если её отсюда не видно."""
    start = t["from"]
    if start.startswith(ENTRY):
        a = ENTRY if start[len(ENTRY):] == current else None
    else:
        a = start if start == ctl.ANY else shown(one, start, current)
    if t["to"] == EXIT:
        b = EXIT if not start.startswith(ENTRY) and start != ctl.ANY and home(one, start) == current else None
    else:
        b = shown(one, t["to"], current)
    return None if a is None or b is None or a == b or (a == ctl.ANY and b == UP) else (a, b)


def known(one, t):
    """Оба конца стрелки существуют."""
    places = one["states"].keys() | one["groups"].keys()
    start = t.get("from")
    end = t.get("to")
    begins = start in places or start == ctl.ANY or (isinstance(start, str) and start.startswith(ENTRY) and (start == ENTRY or start[len(ENTRY):] in one["groups"]))
    return begins and (end in places or (end == EXIT and start in places))


def clean(one):
    """После удаления: стрелки без концов и начала, которых больше нет."""
    places = one["states"].keys() | one["groups"].keys()
    groups = {i: {**g, "default": g["default"] if g["default"] in places else _first(one, i)} for i, g in one["groups"].items()}
    return {**one, "groups": groups, "transitions": [t for t in one["transitions"] if known(one, t)],
            "default": one["default"] if one["default"] in places else _first(one, "") or next(iter(one["states"]), "")}


def _first(one, where):
    return next((i for kind in ("states", "groups") for i in one[kind] if home(one, i) == where), "")


def add(one, new):
    """Возвращает слой и id новой группы."""
    i = new_id()
    return {**one, "groups": {**one["groups"], i: new}}, i


def change(one, i, **values):
    return {**one, "groups": {**one["groups"], i: {**one["groups"][i], **values}}}


def move(one, key, **values):
    """Сдвинуть состояние или группу."""
    return ctl.set_state(one, key, **values) if key in one["states"] else change(one, key, **values)


def put_into(one, key, where):
    """Переложить в группу where."""
    if key in one["states"]:
        return ctl.set_state(one, key, group=where)
    return one if key in chain(one, where) else change(one, key, parent=where)


def set_default(one, where, key):
    return change(one, where, default=key) if where else {**one, "default": key}


def gather(one, keys, current, name):
    """Сложить в новую группу. Возвращает слой и id группы."""
    items = [one["states"].get(k) or one["groups"][k] for k in keys]
    x = min(i["x"] for i in items)
    y = min(i["y"] for i in items)
    start = one["groups"][current]["default"] if current else one["default"]
    one, i = add(one, group(name, x, y, current))
    for key in keys:
        one = put_into(one, key, i)
    inner = start if start in keys else keys[0]
    one = change(one, i, default=inner)
    return (set_default(one, current, i) if start in keys else one), i


def dissolve(one, i):
    """Разобрать группу: всё, что внутри, — наружу. Стрелки к группе ведут теперь к её первому состоянию."""
    gone = one["groups"][i]
    parent = home(one, i)
    for key in [k for k in (*one["states"], *one["groups"]) if home(one, k) == i]:
        one = put_into(one, key, parent)
    start = gone["default"]

    def swap(key):
        return start if key == i else key
    links = [{**t, "to": swap(t["to"])} for t in one["transitions"] if t["from"] != i and t["from"] != ENTRY + i]
    groups = {k: {**g, "default": swap(g["default"])} for k, g in one["groups"].items() if k != i}
    return clean({**one, "groups": groups, "transitions": links, "default": swap(one["default"])})


def remove(one, i):
    """Убрать группу со всем, что внутри."""
    inside = {k for k in (*one["states"], *one["groups"]) if i in chain(one, k)}
    return clean({**one, **{kind: {k: v for k, v in one[kind].items() if k not in inside} for kind in ("states", "groups")}})
