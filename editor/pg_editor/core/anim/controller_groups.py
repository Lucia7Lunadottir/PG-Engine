"""Группы состояний аниматора (Sub-State Machine). Данные неизменяемые: каждая функция возвращает новый слой.

Группа лежит в layer["groups"][id]: name, x, y, parent ("" — сам слой), default, behaviours. У состояния поле group.
Стрелка может начинаться у состояния, группы, ANY или «entry:<группа>», а вести к состоянию, группе или EXIT.
"""
from . import controller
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


def ends(one, transition, current):
    """(начало, конец) стрелки внутри группы current или None, если её отсюда не видно."""
    start = transition["from"]
    if start.startswith(ENTRY):
        start_key = ENTRY if start[len(ENTRY):] == current else None
    else:
        start_key = start if start == controller.ANY else shown(one, start, current)
    if transition["to"] == EXIT:
        end_key = EXIT if not start.startswith(ENTRY) and start != controller.ANY and home(one, start) == current else None
    else:
        end_key = shown(one, transition["to"], current)
    return None if start_key is None or end_key is None or start_key == end_key or (start_key == controller.ANY and end_key == UP) else (start_key, end_key)


def known(one, transition):
    """Оба конца стрелки существуют."""
    places = one["states"].keys() | one["groups"].keys()
    start = transition.get("from")
    end = transition.get("to")
    begins = start in places or start == controller.ANY or (isinstance(start, str) and start.startswith(ENTRY) and (start == ENTRY or start[len(ENTRY):] in one["groups"]))
    return begins and (end in places or (end == EXIT and start in places))


def clean(one):
    """После удаления: стрелки без концов и начала, которых больше нет."""
    places = one["states"].keys() | one["groups"].keys()
    groups = {group_key: {**group_record, "default": group_record["default"] if group_record["default"] in places else _first(one, group_key)} for group_key, group_record in one["groups"].items()}
    return {**one, "groups": groups, "transitions": [transition for transition in one["transitions"] if known(one, transition)],
            "default": one["default"] if one["default"] in places else _first(one, "") or next(iter(one["states"]), "")}


def _first(one, where):
    return next((item_key for kind in ("states", "groups") for item_key in one[kind] if home(one, item_key) == where), "")


def add(one, new):
    """Возвращает слой и id новой группы."""
    group_key = new_id()
    return {**one, "groups": {**one["groups"], group_key: new}}, group_key


def change(one, group_key, **values):
    return {**one, "groups": {**one["groups"], group_key: {**one["groups"][group_key], **values}}}


def move(one, key, **values):
    """Сдвинуть состояние или группу."""
    return controller.set_state(one, key, **values) if key in one["states"] else change(one, key, **values)


def put_into(one, key, where):
    """Переложить в группу where."""
    if key in one["states"]:
        return controller.set_state(one, key, group=where)
    return one if key in chain(one, where) else change(one, key, parent=where)


def set_default(one, where, key):
    return change(one, where, default=key) if where else {**one, "default": key}


def gather(one, keys, current, name):
    """Сложить в новую группу. Возвращает слой и id группы."""
    items = [one["states"].get(key) or one["groups"][key] for key in keys]
    x = min(item["x"] for item in items)
    y = min(item["y"] for item in items)
    start = one["groups"][current]["default"] if current else one["default"]
    one, group_key = add(one, group(name, x, y, current))
    for key in keys:
        one = put_into(one, key, group_key)
    inner = start if start in keys else keys[0]
    one = change(one, group_key, default=inner)
    return (set_default(one, current, group_key) if start in keys else one), group_key


def dissolve(one, dissolved_key):
    """Разобрать группу: всё, что внутри, — наружу. Стрелки к группе ведут теперь к её первому состоянию."""
    gone = one["groups"][dissolved_key]
    parent = home(one, dissolved_key)
    for key in [item_key for item_key in (*one["states"], *one["groups"]) if home(one, item_key) == dissolved_key]:
        one = put_into(one, key, parent)
    start = gone["default"]

    def swap(key):
        return start if key == dissolved_key else key
    links = [{**transition, "to": swap(transition["to"])} for transition in one["transitions"] if transition["from"] != dissolved_key and transition["from"] != ENTRY + dissolved_key]
    groups = {group_key: {**group_record, "default": swap(group_record["default"])} for group_key, group_record in one["groups"].items() if group_key != dissolved_key}
    return clean({**one, "groups": groups, "transitions": links, "default": swap(one["default"])})


def remove(one, group_key):
    """Убрать группу со всем, что внутри."""
    inside = {item_key for item_key in (*one["states"], *one["groups"]) if group_key in chain(one, item_key)}
    return clean({**one, **{kind: {key: value for key, value in one[kind].items() if key not in inside} for kind in ("states", "groups")}})
