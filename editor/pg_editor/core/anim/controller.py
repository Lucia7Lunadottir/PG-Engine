"""Контроллер анимаций (.pgcontroller), как Animator Controller в Unity. Данные неизменяемые: каждая функция
возвращает новый контроллер, старый не трогает — поэтому его можно отдать в doc.edit, и Ctrl+Z вернёт прежний.

Запись `{**old, "key": new}` — «копия old, но key другой» (как `old with { Key = new }` у record в C#).

{"parameters": [{"name", "type", "default"}], "layers": [{"name", "weight", "mask", "default", "states": {id: {...}}, "transitions": [{...}]}]}
"groups" — вложенные группы состояний: controller_groups.py. behaviours — скрипты состояния [{type, values}].
Состояние: name, x, y, motions [{clip, threshold, speed, x, y}], blend и blendY (параметры Blend Tree), tree (см. TREES), speed, speedParameter.
Стрелка: id, from (или "any"), to, conditions [{parameter, mode, value}], exitTime (или null), duration, fixed, offset,
toSelf (только из "any": можно ли войти в состояние, которое уже играет, — Can Transition To Self).
"""
import json
from pathlib import Path

from ..document import new_id

SUFFIX = ".pgcontroller"
TYPES = ("Float", "Int", "Bool", "Trigger")
MODES = {"Float": ("Greater", "Less"), "Int": ("Greater", "Less", "Equals", "NotEqual"), "Bool": ("If", "IfNot"), "Trigger": ("If",)}
ANY = "any"
TREES = ("Line", "Cartesian", "Directional")      # по одному параметру; по двум числам; по направлению и скорости


def layer(name, weight=1.0):
    """Новый пустой слой (Base Layer и другие)."""
    return {"name": name, "weight": weight, "mask": None, "default": "", "states": {}, "groups": {}, "transitions": []}


def empty():
    """Новый контроллер: без параметров, один слой Base Layer."""
    return {"parameters": [], "layers": [layer("Base Layer")]}


def motion(clip="", threshold=0.0, speed=1.0, x=0.0, y=0.0):
    """Один клип в состоянии (у Blend Tree их несколько: threshold — где он на шкале, x и y — на плоскости)."""
    return {"clip": clip, "threshold": threshold, "speed": speed, "x": x, "y": y}


def state(name, x=0.0, y=0.0, clip=""):
    """Новое состояние (прямоугольник на графе) с одним клипом. x, y — где оно стоит на графе."""
    return {"name": name, "x": x, "y": y, "motions": [motion(clip)], "tree": TREES[0], "blend": "", "blendY": "", "speed": 1.0, "speedParameter": "",
            "group": "", "behaviours": []}


def transition(start, end):
    """Новая стрелка между состояниями. Из Any State и входа группы — без Exit Time (переход сразу по условию)."""
    instant = start == ANY or start.startswith("entry:")
    return {
        "id": new_id(),
        "from": start,
        "to": end,
        "conditions": [],
        "exitTime": None if instant else .9,
        "duration": .2,
        "fixed": True,
        "offset": 0.0,
        "toSelf": False,
    }


def load(path):
    """Прочитать .pgcontroller, дополнив недостающее. ValueError, если файл испорчен."""
    raw = json.loads(Path(path).read_text(encoding="utf-8"))
    try:
        parameters = [_parameter(parameter) for parameter in raw["parameters"]]
        layers = [_layer(one) for one in raw["layers"]]
        result = {"parameters": parameters, "layers": layers}
    except (KeyError, TypeError, AttributeError, ValueError) as error:
        raise ValueError(f"bad controller: {error!r}") from error
    return result if result["layers"] else empty()


def _parameter(raw):
    """Параметр из файла: имя строкой, неизвестный тип — Float, значение по умолчанию — числом."""
    kind = raw["type"] if raw["type"] in TYPES else "Float"
    return {"name": str(raw["name"]), "type": kind, "default": float(raw.get("default", 0))}


def _layer(raw):
    """Слой из файла: у состояний, клипов и групп — недостающие поля по умолчанию; ссылки на пропавшие группы
    и стрелки к пропавшим состояниям убираются."""
    states = {str(key): {**state(str(value.get("name", key))), **value} for key, value in raw.get("states", {}).items()}
    for one in states.values():
        one["motions"] = [{**motion(), **motion_record} for motion_record in one["motions"]]
        one["tree"] = one["tree"] if one["tree"] in TREES else TREES[0]
    boxes = {str(key): {**controller_groups.group(str(value.get("name", key))), **value} for key, value in raw.get("groups", {}).items()}
    for item, field in [(state_record, "group") for state_record in states.values()] + [(box, "parent") for box in boxes.values()]:
        item[field] = item[field] if item[field] in boxes else ""
    one = {**layer(str(raw.get("name", ""))), **raw, "states": states, "groups": boxes, "transitions": []}
    links = [{**transition(transition_record["from"], transition_record["to"]), **transition_record} for transition_record in raw.get("transitions", ()) if controller_groups.known(one, transition_record)]
    return controller_groups.clean({**one, "transitions": links})


# --- слой ------------------------------------------------------------------------------------
def with_layer(controller, number, new):
    """Контроллер, где слой номер number заменён на new."""
    return {**controller, "layers": [new if index == number else one for index, one in enumerate(controller["layers"])]}


def add_state(one, new):
    """Возвращает слой и id нового состояния."""
    state_key = new_id()
    return controller_groups.clean({**one, "states": {**one["states"], state_key: new}}), state_key


def set_state(one, state_key, **values):
    """Слой, где у состояния i поменяны поля: set_state(layer, i, name="Run", speed=2)."""
    return {**one, "states": {**one["states"], state_key: {**one["states"][state_key], **values}}}


def remove_state(one, state_key):
    """Слой без состояния i (и без стрелок к нему — groups.clean)."""
    states = {key: value for key, value in one["states"].items() if key != state_key}
    return controller_groups.clean({**one, "states": states})


def connect(one, start, end):
    """Слой с новой стрелкой start → end и id этой стрелки."""
    new = transition(start, end)
    return {**one, "transitions": [*one["transitions"], new]}, new["id"]


def set_transition(one, transition_key, **values):
    """Слой, где у стрелки i поменяны поля."""
    return {**one, "transitions": [{**transition_record, **values} if transition_record["id"] == transition_key else transition_record for transition_record in one["transitions"]]}


def remove_transition(one, transition_key):
    """Слой без стрелки i."""
    return {**one, "transitions": [transition_record for transition_record in one["transitions"] if transition_record["id"] != transition_key]}


def find_transition(one, transition_key):
    """Стрелка по id или None."""
    return next((transition_record for transition_record in one["transitions"] if transition_record["id"] == transition_key), None)


# --- параметры ------------------------------------------------------------------------------------
def kind_of(controller, name):
    """Тип параметра (Float, Int, Bool, Trigger); нет такого — Float."""
    return next((parameter["type"] for parameter in controller["parameters"] if parameter["name"] == name), "Float")


def free_name(controller, base):
    """Имя параметра, которого ещё нет: base, «base 2», «base 3»…"""
    taken = {parameter["name"] for parameter in controller["parameters"]}
    name = base
    number = 2
    while name in taken:
        name = f"{base} {number}"
        number += 1
    return name


def add_parameter(controller, kind):
    """Контроллер с новым параметром типа kind («New Float», «New Float 2»…)."""
    new = {"name": free_name(controller, f"New {kind}"), "type": kind, "default": 0.0}
    return {**controller, "parameters": [*controller["parameters"], new]}


def rename_parameter(controller, old, new):
    """Вместе со всеми условиями, где он встречается."""
    if not new or new == old or any(parameter["name"] == new for parameter in controller["parameters"]):
        return controller

    def swap(name):
        return new if name == old else name

    def renamed_state(state_record):
        return {**state_record, "blend": swap(state_record["blend"]), "blendY": swap(state_record["blendY"]), "speedParameter": swap(state_record["speedParameter"])}

    def renamed_transition(transition_record):
        conditions = [{**condition, "parameter": swap(condition["parameter"])} for condition in transition_record["conditions"]]
        return {**transition_record, "conditions": conditions}

    layers = []
    for one in controller["layers"]:
        states = {state_key: renamed_state(state_record) for state_key, state_record in one["states"].items()}
        transitions = [renamed_transition(transition_record) for transition_record in one["transitions"]]
        layers.append({**one, "states": states, "transitions": transitions})
    parameters = [{**parameter, "name": swap(parameter["name"])} for parameter in controller["parameters"]]
    return {"parameters": parameters, "layers": layers}


def remove_parameter(controller, name):
    """Контроллер без параметра name; условия стрелок с ним тоже убираются."""
    def without(transition_record):
        return {**transition_record, "conditions": [condition for condition in transition_record["conditions"] if condition["parameter"] != name]}

    layers = [{**one, "transitions": [without(transition_record) for transition_record in one["transitions"]]} for one in controller["layers"]]
    parameters = [parameter for parameter in controller["parameters"] if parameter["name"] != name]
    return {"parameters": parameters, "layers": layers}


def new_condition(controller):
    """Условие для новой стрелки: первый параметр и его первый режим (Greater, If…). Параметров нет — None."""
    if not controller["parameters"]:
        return None
    first = controller["parameters"][0]
    return {"parameter": first["name"], "mode": MODES[first["type"]][0], "value": 0.0}


from . import controller_groups
