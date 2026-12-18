"""Что показывает окно «Аниматор» (оно на C#: engine/src/PG.Editor/Animator): плашки и стрелки открытой группы,
путь до неё, свойства выбранного и что играет в идущей игре. Здесь только чтение — правки в app/animator_edits.py."""
from ..core import schema
from ..core.anim import controller as animation_controller, controller_groups

# размеры плашки — те же, что в StateLayout.cs: по ним Entry, Any State и Exit встают по краям
WIDTH = 180
HEIGHT = 42
GAP = 60
STEP = HEIGHT + 18
# плашки, которые есть всегда: надпись и вид (цвет — в стилях окна)
FIXED = {controller_groups.ENTRY: ("Entry", "entry"), animation_controller.ANY: ("Any State", "any"), controller_groups.EXIT: ("Exit", "exit"), controller_groups.UP: ("↑", "up")}


def inside(layer, group):
    """Состояния и группы, которые лежат прямо в группе group ("" — в самом слое): {id: запись}."""
    found = {}
    for kind in ("states", "groups"):
        for key, data in layer[kind].items():
            if controller_groups.home(layer, key) == group:
                found[key] = data
    return found


def nodes(layer, group):
    """Плашки открытой группы: состояния, вложенные группы и те, что есть всегда (Entry, Any State, Exit, «наружу»)."""
    here = inside(layer, group)
    first = layer["groups"][group]["default"] if group else layer["default"]
    start = controller_groups.shown(layer, first, group) if first else ""
    made = []
    for key, data in here.items():
        look = "group" if key in layer["groups"] else "state"
        made.append({"id": key, "name": data["name"], "x": data["x"], "y": data["y"], "look": look, "first": key == start})
    return made + _fixed(layer, group, here)


def _fixed(layer, group, here):
    """Entry, Any State и «наружу» — слева от состояний, Exit — справа: так они их не накрывают."""
    left = min((node["x"] for node in here.values()), default=0) - WIDTH - GAP
    right = max((node["x"] for node in here.values()), default=0) + WIDTH + GAP
    top = min((node["y"] for node in here.values()), default=0)
    keys = [key for key in FIXED if group or key != controller_groups.UP]
    made = []
    for index, key in enumerate(keys):
        name, look = FIXED[key]
        if key == controller_groups.UP:
            outside = controller_groups.home(layer, group)
            name = f"↑ {layer['groups'][outside]['name'] if outside else layer['name']}"
        x = right if key == controller_groups.EXIT else left
        made.append({"id": key, "name": name, "x": x, "y": top + index * STEP, "look": look, "first": False})
    return made


def arrows(layer, group, shown):
    """Стрелки между плашками shown. Несколько переходов между одной парой — одна стрелка со списком их id."""
    found = {}
    for transition in layer["transitions"]:
        pair = controller_groups.ends(layer, transition, group)
        if pair and pair[0] in shown and pair[1] in shown:
            found.setdefault(pair, []).append(transition["id"])
    return [{"from": a, "to": b, "ids": ids} for (a, b), ids in found.items()]


def path(layer, group):
    """Где мы: [[id группы, название]] от самого слоя до открытой группы — «Base Layer › Air › Fall»."""
    return [[group_key, layer["groups"][group_key]["name"] if group_key else layer["name"]] for group_key in controller_groups.chain(layer, group)]


def outside(layer, group):
    """Куда можно вести стрелку из открытой группы наружу: [[id, «Группа / Состояние»]]."""
    found = []
    above = controller_groups.chain(layer, group)
    for key in (*layer["states"], *layer["groups"]):
        if controller_groups.shown(layer, key, group) != controller_groups.UP or key in above:
            continue
        folders = [layer["groups"][group_key]["name"] for group_key in controller_groups.chain(layer, controller_groups.home(layer, key))[1:]]
        name = (layer["states"].get(key) or layer["groups"][key])["name"]
        found.append([key, " / ".join([*folders, name])])
    return found


# --- свойства выбранного -----------------------------------------------------------------------------
def chosen(layer, kind, ids):
    """Из выбранных — те, что ещё есть в слое (после отмены или удаления их может не быть)."""
    if kind in ("state", "group"):
        return [item_id for item_id in ids if item_id in layer[f"{kind}s"]]
    if kind == "transition":
        return [item_id for item_id in ids if animation_controller.find_transition(layer, item_id)]
    return []


def side(controller, layer, kind, ids):
    """Что показать справа: состояние, группу или переходы выбранной стрелки. Ничего не выбрано — {"kind": ""}."""
    ids = chosen(layer, kind, ids) if layer else []
    if not ids:
        return {"kind": ""}
    if kind == "state":
        data = {key: value for key, value in layer["states"][ids[0]].items() if key not in ("x", "y")}
        return {"kind": "state", "id": ids[0], **data}
    if kind == "group":
        data = layer["groups"][ids[0]]
        return {"kind": "group", "id": ids[0], "name": data["name"], "behaviours": data["behaviours"]}
    return {"kind": "transition", "items": [_transition(controller, layer, item_id) for item_id in ids]}


def _transition(controller, layer, transition_key):
    """Один переход: заголовок «Idle → Run», есть ли у него время (у стрелок от группы и от Entry — только условия), условия.
    any — стрелка из Any State: у неё есть галочка «можно в себя» (toSelf)."""
    transition = animation_controller.find_transition(layer, transition_key)
    names = {animation_controller.ANY: "Any State", controller_groups.EXIT: "Exit"}
    for kind in ("states", "groups"):
        names.update({key: item["name"] for key, item in layer[kind].items()})
    timing = transition["from"] in layer["states"] or transition["from"] == animation_controller.ANY
    conditions = []
    for condition in transition["conditions"]:
        kind = animation_controller.kind_of(controller, condition["parameter"])
        conditions.append({**condition, "type": kind, "modes": list(animation_controller.MODES[kind])})
    return {"id": transition_key, "title": f"{names.get(transition['from'], 'Entry')}  →  {names[transition['to']]}", "timing": timing, "any": transition["from"] == animation_controller.ANY,
            "exitTime": transition["exitTime"], "duration": transition["duration"], "fixed": transition["fixed"], "toSelf": transition["toSelf"], "conditions": conditions}


def scripts():
    """Скрипты состояний из кода проекта (StateMachineBehaviour): {имя класса: поля} — как описание компонентов."""
    return schema.plain(schema.BEHAVIOURS)


# --- идущая игра -------------------------------------------------------------------------------------
def live(layer, group, now):
    """Что играет сейчас. now — рассказ движка о слое: номера состояний state и next и доля перехода progress.
    Возвращает ({плашка: доля полоски}, [[начало, конец] живых стрелок])."""
    order = list(layer["states"])

    def key(position):
        item_key = order[position] if 0 <= position < len(order) else None
        return controller_groups.shown(layer, item_key, group) if item_key else None

    current = key(now["state"])
    coming = key(now["next"])
    progress = now["progress"]
    bars = {}
    if current is not None:
        bars[current] = progress if coming in (None, current) else 1 - progress
    if coming is not None and coming != current:
        bars[coming] = progress
    lit = []
    for arrow in arrows(layer, group, {node["id"] for node in nodes(layer, group)}):
        if coming is not None and arrow["to"] == coming and arrow["from"] in (current, animation_controller.ANY):
            lit.append([arrow["from"], arrow["to"]])
    return bars, lit
