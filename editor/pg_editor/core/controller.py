"""Контроллер анимаций (.pgcontroller). Данные неизменяемые: каждая функция возвращает новый контроллер.

{"parameters": [{"name", "type", "default"}], "layers": [{"name", "weight", "mask", "default", "states": {id: {...}}, "transitions": [{...}]}]}
"groups" — вложенные группы состояний: controller_groups.py. behaviours — скрипты состояния [{type, values}].
Состояние: name, x, y, motions [{clip, threshold, speed, x, y}], blend и blendY (параметры Blend Tree), tree (см. TREES), speed, speedParameter.
Стрелка: id, from (или "any"), to, conditions [{parameter, mode, value}], exitTime (или null), duration, fixed, offset.
"""
import json
from pathlib import Path

from .document import new_id

SUFFIX = ".pgcontroller"
TYPES = ("Float", "Int", "Bool", "Trigger")
MODES = {"Float": ("Greater", "Less"), "Int": ("Greater", "Less", "Equals", "NotEqual"), "Bool": ("If", "IfNot"), "Trigger": ("If",)}
ANY = "any"
TREES = ("Line", "Cartesian", "Directional")      # по одному параметру; по двум числам; по направлению и скорости


def layer(name, weight=1.0):
    return {"name": name, "weight": weight, "mask": None, "default": "", "states": {}, "groups": {}, "transitions": []}


def empty():
    return {"parameters": [], "layers": [layer("Base Layer")]}


def motion(clip="", threshold=0.0, speed=1.0, x=0.0, y=0.0):
    return {"clip": clip, "threshold": threshold, "speed": speed, "x": x, "y": y}


def state(name, x=0.0, y=0.0, clip=""):
    return {"name": name, "x": x, "y": y, "motions": [motion(clip)], "tree": TREES[0], "blend": "", "blendY": "", "speed": 1.0, "speedParameter": "",
            "group": "", "behaviours": []}


def transition(start, end):
    return {"id": new_id(), "from": start, "to": end, "conditions": [], "exitTime": None if start == ANY or start.startswith("entry:") else .9, "duration": .2, "fixed": True, "offset": 0.0}


def load(path):
    """ValueError, если файл испорчен."""
    raw = json.loads(Path(path).read_text(encoding="utf-8"))
    try:
        result = {"parameters": [{"name": str(p["name"]), "type": p["type"] if p["type"] in TYPES else "Float", "default": float(p.get("default", 0))} for p in raw["parameters"]],
                  "layers": [_layer(one) for one in raw["layers"]]}
    except (KeyError, TypeError, AttributeError, ValueError) as error:
        raise ValueError(f"bad controller: {error!r}") from error
    return result if result["layers"] else empty()


def _layer(raw):
    states = {str(i): {**state(str(s.get("name", i))), **s} for i, s in raw.get("states", {}).items()}
    for one in states.values():
        one["motions"] = [{**motion(), **m} for m in one["motions"]]
        one["tree"] = one["tree"] if one["tree"] in TREES else TREES[0]
    boxes = {str(i): {**groups.group(str(g.get("name", i))), **g} for i, g in raw.get("groups", {}).items()}
    for item, field in [(s, "group") for s in states.values()] + [(g, "parent") for g in boxes.values()]:
        item[field] = item[field] if item[field] in boxes else ""
    one = {**layer(str(raw.get("name", ""))), **raw, "states": states, "groups": boxes, "transitions": []}
    links = [{**transition(t["from"], t["to"]), **t} for t in raw.get("transitions", ()) if groups.known(one, t)]
    return groups.clean({**one, "transitions": links})


# --- слой ------------------------------------------------------------------------------------
def with_layer(controller, number, new):
    return {**controller, "layers": [new if n == number else one for n, one in enumerate(controller["layers"])]}


def add_state(one, new):
    """Возвращает слой и id нового состояния."""
    i = new_id()
    return groups.clean({**one, "states": {**one["states"], i: new}}), i


def set_state(one, i, **values):
    return {**one, "states": {**one["states"], i: {**one["states"][i], **values}}}


def remove_state(one, i):
    states = {k: v for k, v in one["states"].items() if k != i}
    return groups.clean({**one, "states": states})


def connect(one, start, end):
    new = transition(start, end)
    return {**one, "transitions": [*one["transitions"], new]}, new["id"]


def set_transition(one, i, **values):
    return {**one, "transitions": [{**t, **values} if t["id"] == i else t for t in one["transitions"]]}


def remove_transition(one, i):
    return {**one, "transitions": [t for t in one["transitions"] if t["id"] != i]}


def find_transition(one, i):
    return next((t for t in one["transitions"] if t["id"] == i), None)


# --- параметры ------------------------------------------------------------------------------------
def kind_of(controller, name):
    return next((p["type"] for p in controller["parameters"] if p["name"] == name), "Float")


def free_name(controller, base):
    taken, name, n = {p["name"] for p in controller["parameters"]}, base, 2
    while name in taken:
        name, n = f"{base} {n}", n + 1
    return name


def add_parameter(controller, kind):
    return {**controller, "parameters": [*controller["parameters"], {"name": free_name(controller, f"New {kind}"), "type": kind, "default": 0.0}]}


def rename_parameter(controller, old, new):
    """Вместе со всеми условиями, где он встречается."""
    if not new or new == old or any(p["name"] == new for p in controller["parameters"]):
        return controller

    def swap(name):
        return new if name == old else name
    layers = [{**one,
               "states": {i: {**s, "blend": swap(s["blend"]), "blendY": swap(s["blendY"]), "speedParameter": swap(s["speedParameter"])} for i, s in one["states"].items()},
               "transitions": [{**t, "conditions": [{**c, "parameter": swap(c["parameter"])} for c in t["conditions"]]} for t in one["transitions"]]}
              for one in controller["layers"]]
    return {"parameters": [{**p, "name": swap(p["name"])} for p in controller["parameters"]], "layers": layers}


def remove_parameter(controller, name):
    layers = [{**one, "transitions": [{**t, "conditions": [c for c in t["conditions"] if c["parameter"] != name]} for t in one["transitions"]]}
              for one in controller["layers"]]
    return {"parameters": [p for p in controller["parameters"] if p["name"] != name], "layers": layers}


def new_condition(controller):
    if not controller["parameters"]:
        return None
    first = controller["parameters"][0]
    return {"parameter": first["name"], "mode": MODES[first["type"]][0], "value": 0.0}


from . import controller_groups as groups  # noqa: E402  группы сами пользуются этим файлом
