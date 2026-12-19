"""Что показывает окно «Аниматор» (оно на C#: engine/src/PG.Editor/Animators): плашки и стрелки открытого уровня, путь
до него, свойства выбранного и что играет в идущей игре. Данные — записи графа «Аниматор» на общем API
(core/assets/controller_files.py): состояния, группы, Entry, Any State, Exit — узлы, переходы — провода с полями.
Здесь только чтение — правки в app/animator_edits.py.

Окно рисует поле по-своему (плашки и стрелки, как машина состояний), поэтому ему нужны не кружки узлов, а плашки:
стрелка — от плашки к плашке, несколько переходов между одной парой — одна стрелка со списком их id."""
from ..core import graph_groups, graph_settings, schema

# размеры плашки — те же, что в StateLayout.cs: по ним «наверх» встаёт слева от плашек
WIDTH = 180
HEIGHT = 42
GAP = 60
STEP = HEIGHT + 18
UP = "up"                   # плашка «↑ Слой» внутри группы: к ней идут стрелки к тому, что снаружи
LOOKS = {"State": "state", "Group": "group", "Entry": "entry", "AnyState": "any", "Exit": "exit"}
TITLES = {"Entry": "Entry", "AnyState": "Any State", "Exit": "Exit"}
FIXED = ("Entry", "AnyState", "Exit")           # есть всегда: их не выделить и не удалить
TYPES = ("Float", "Int", "Bool", "Trigger")
MODES = {"Float": ("Greater", "Less"), "Int": ("Greater", "Less", "Equals", "NotEqual"), "Bool": ("If", "IfNot"), "Trigger": ("If",)}
TREES = ("Line", "Cartesian", "Directional")


def name_of(record):
    """Как плашка подписана: имя состояния или группы, у Entry, Any State и Exit — их название."""
    return TITLES.get(record["type"]) or str(record.get("values", {}).get("Name", ""))


def any_state(records, level=""):
    """Any State уровня. Он у каждого уровня свой (со своим местом), но для игры все Any State слоя — один:
    стрелка из него видна на любом уровне. Нет своего — первый попавшийся; пусто — Any State нет совсем."""
    found = ""
    for record_key, record in records.items():
        if record["type"] != "AnyState":
            continue
        if graph_groups.group_of(record) == level:
            return record_key
        found = found or record_key
    return found


def default_of(records, layer, level):
    """id того, с чего начинает уровень: у слоя — его Default, у группы — её."""
    holder = records.get(level) if level else layer
    return str((holder or {}).get("values", {}).get("Default", ""))


def boxes(records, layer, level):
    """Плашки открытого уровня: [{id, name, x, y, look, first}]; внутри группы — ещё «↑ наверх»."""
    first = default_of(records, layer, level)
    start = graph_groups.shown_end(records, first, level) if first else None
    shown = []
    for record_key, record in records.items():
        if record["type"] == "link" or record["type"] not in LOOKS:
            continue
        if graph_groups.level(records, record_key) == level:
            shown.append({"id": record_key, "name": name_of(record), "x": record["x"], "y": record["y"],
                          "look": LOOKS[record["type"]], "first": record_key == start})
    if level:
        shown.append(_up(records, layer, level, shown))
    return shown


def _up(records, layer, level, shown):
    """«↑ Слой» или «↑ Группа»: где его поставили (запись группы, ключ "up"), иначе — слева под остальными, как раньше."""
    outside = graph_groups.group_of(records[level])
    title = name_of(records[outside]) if outside in records else (layer or {}).get("values", {}).get("Name", "")
    kept = records[level].get(UP)
    if kept:
        left, top = kept
    else:
        left = min((box["x"] for box in shown), default=0)
        top = max((box["y"] for box in shown), default=0) + STEP
    return {"id": UP, "name": f"↑ {title}", "x": float(left), "y": float(top), "look": "up", "first": False}


def end_at(records, node, level):
    """Чем конец стрелки виден на уровне: сам, группой, где лежит, «наверх» (снаружи) или None (не видно)."""
    if node not in records:
        return None
    if records[node]["type"] == "AnyState":
        return any_state(records, level)
    shown = graph_groups.shown_end(records, node, level)
    if shown is not None:
        return shown
    return UP if level else None


def arrows(records, level, shown_ids):
    """Стрелки уровня между плашками shown_ids: [{from, to, ids}]. Из Any State наружу — не видны."""
    found = {}
    for record_key, record in records.items():
        if record["type"] != "link":
            continue
        start = end_at(records, record["from"][0], level)
        end = end_at(records, record["to"][0], level)
        if start is None or end is None or start == end or start not in shown_ids or end not in shown_ids:
            continue
        if records[record["from"][0]]["type"] == "AnyState" and end == UP:
            continue
        found.setdefault((start, end), []).append(record_key)
    return [{"from": start, "to": end, "ids": ids} for (start, end), ids in found.items()]


def path(records, layer, level):
    """Где мы: [[id группы, название]] от слоя до открытой группы — «Base Layer › Air › Fall»."""
    layer_name = (layer or {}).get("values", {}).get("Name", "")
    return [["", layer_name], *[[group, name_of(records[group])] for group in graph_groups.path(records, level)]]


def outside(records, level):
    """Куда можно вести стрелку из открытой группы наружу: [[id, «Группа / Состояние»]]."""
    found = []
    above = set(graph_groups.chain(records, level)) | {level}
    for record_key, record in records.items():
        if record["type"] not in ("State", "Group") or record_key in above:
            continue
        if end_at(records, record_key, level) != UP:
            continue
        folders = [name_of(records[group]) for group in graph_groups.chain(records, record_key)]
        found.append([record_key, " / ".join([*folders, name_of(record)])])
    return found


# --- панели: параметры и слои -----------------------------------------------------------------------
def parameters(settings):
    """Параметры контроллера: [{name, type, default}] (окно рисует их списком слева)."""
    graph = settings.get(graph_settings.settings_of(settings), {})
    return [{"name": str(one.get("Name", "")), "type": str(one.get("Type", "Float")), "default": float(one.get("Default", 0))}
            for one in graph.get("values", {}).get("Parameters", [])]


def layers(settings):
    """Слои по порядку: [{id, name, weight, masked}]."""
    return [{"id": layer_key, "name": layer["values"].get("Name", ""), "weight": float(layer["values"].get("Weight", 1)),
             "masked": bool(layer["values"].get("Masked", False))} for layer_key, layer in graph_settings.layers_of(settings)]


def kind_of(parameter_list, name):
    """Тип параметра (Float, Int, Bool, Trigger); нет такого — Float."""
    return next((one["type"] for one in parameter_list if one["name"] == name), "Float")


# --- свойства выбранного -----------------------------------------------------------------------------
def chosen(records, ids):
    """Что показать справа по выделенному: ("state" | "group" | "transition" | "", ids)."""
    known = [item_id for item_id in ids if item_id in records]
    links = [item_id for item_id in known if records[item_id]["type"] == "link"]
    if links and len(links) == len(known):
        return "transition", links
    nodes = [item_id for item_id in known if records[item_id]["type"] in ("State", "Group")]
    if nodes:
        return ("state" if records[nodes[0]]["type"] == "State" else "group"), nodes[:1]
    return "", []


def side(records, settings, ids):
    """Что показать справа: состояние, группу или переходы выбранной стрелки. Ничего не выбрано — {"kind": ""}."""
    kind, ids = chosen(records, ids)
    if not kind:
        return {"kind": ""}
    record = records[ids[0]]
    values = record.get("values", {})
    behaviours = list(record.get("behaviours", []))
    if kind == "group":
        return {"kind": "group", "id": ids[0], "name": values.get("Name", ""), "behaviours": behaviours}
    if kind == "state":
        motions = [{"clip": str(motion.get("Clip", "")), "threshold": float(motion.get("Threshold", 0)), "speed": float(motion.get("Speed", 1)),
                    "x": float(motion.get("X", 0)), "y": float(motion.get("Y", 0))} for motion in values.get("Motions", [])]
        return {"kind": "state", "id": ids[0], "name": values.get("Name", ""), "speed": float(values.get("Speed", 1)),
                "speedParameter": values.get("SpeedParameter", ""), "tree": values.get("Tree", TREES[0]), "blend": values.get("Blend", ""),
                "blendY": values.get("BlendY", ""), "motions": motions, "behaviours": behaviours}
    parameter_list = parameters(settings)
    return {"kind": "transition", "items": [_transition(records, parameter_list, item_id) for item_id in ids]}


def _transition(records, parameter_list, wire_key):
    """Один переход: заголовок «Idle → Run», есть ли у него время (у стрелок от группы и от Entry — только условия), условия.
    any — стрелка из Any State: у неё есть галочка «можно в себя» (toSelf)."""
    wire = records[wire_key]
    values = wire.get("values", {})
    source = records.get(wire["from"][0], {"type": ""})
    target = records.get(wire["to"][0], {"type": ""})
    timing = source["type"] in ("State", "AnyState")
    conditions = []
    for condition in values.get("Conditions", []):
        parameter = str(condition.get("Parameter", ""))
        kind = kind_of(parameter_list, parameter)
        conditions.append({"parameter": parameter, "mode": str(condition.get("Mode", "If")), "value": float(condition.get("Value", 0)),
                           "type": kind, "modes": list(MODES[kind])})
    exit_time = float(values.get("ExitTime", .9)) if values.get("HasExitTime") else None
    return {"id": wire_key, "title": f"{name_of(source) if source['type'] else 'Entry'}  →  {name_of(target)}", "timing": timing,
            "any": source["type"] == "AnyState", "exitTime": exit_time, "duration": float(values.get("Duration", .2)),
            "fixed": bool(values.get("Fixed", True)), "toSelf": bool(values.get("ToSelf", False)), "conditions": conditions}


def scripts():
    """Скрипты состояний из кода проекта (StateMachineBehaviour): {имя класса: поля} — как описание компонентов."""
    return schema.plain(schema.BEHAVIOURS)


# --- идущая игра -------------------------------------------------------------------------------------
def states_in_order(records):
    """Состояния слоя по порядку: игра нумерует их так же (PG.Core/Animation/GraphControllerReader.cs)."""
    return [record_key for record_key, record in records.items() if record["type"] == "State"]


def live(records, level, now, shown_arrows):
    """Что играет сейчас. now — рассказ движка о слое: номера состояний state и next и доля перехода progress.
    Возвращает ({плашка: доля полоски}, [[начало, конец] живых стрелок])."""
    order = states_in_order(records)

    def box(position):
        state = order[position] if 0 <= position < len(order) else None
        return end_at(records, state, level) if state else None

    current = box(now["state"])
    coming = box(now["next"])
    progress = now["progress"]
    bars = {}
    if current is not None:
        bars[current] = progress if coming in (None, current) else 1 - progress
    if coming is not None and coming != current:
        bars[coming] = progress
    anyone = any_state(records, level)
    lit = [[arrow["from"], arrow["to"]] for arrow in shown_arrows
           if coming is not None and arrow["to"] == coming and arrow["from"] in (current, anyone)]
    return bars, lit
