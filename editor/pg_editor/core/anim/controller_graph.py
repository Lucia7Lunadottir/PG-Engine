"""Старый .pgcontroller (до 20.12.2026: {"parameters", "layers": [{states, groups, transitions}]}) → вид «Аниматор» на общем
API графов (engine/src/PG.Game/Graphs/Animator/AnimatorGraph.cs): параметры — поле графа, слои — "layers", состояния,
группы, Entry, Any State и Exit — узлы, переходы — провода с полями. Порядок состояний и переходов сохраняется: игра
нумерует состояния по порядку файла, а из двух подходящих переходов срабатывает первый.

Игра читает оба вида (engine/src/PG.Core/Animation/Controller.cs), так что её старые файлы работают и без перевода."""
from ..document import new_id
from . import controller_groups

KIND = "AnimatorGraph"
WIDTH = 180                 # плашка состояния — как StateLayout.cs; по ней Entry, Any State и Exit встают по краям
GAP = 60
STEP = 60
FORMAT = 1
ANY = "any"
EXIT = "exit"
ENTRY = "entry:"


def to_graph(old):
    """Старый контроллер (словарь из файла) → новый (словарь для файла)."""
    nodes = {}
    layers = []
    for layer in old.get("layers", []):
        layers.append(_layer(layer, nodes))
    parameters = [{"Name": str(parameter.get("name", "")), "Type": str(parameter.get("type", "Float")), "Default": float(parameter.get("default", 0))}
                  for parameter in old.get("parameters", [])]
    return {"format": FORMAT, "kind": KIND, "values": {"Parameters": parameters}, "layers": layers, "nodes": nodes}


def _layer(layer, nodes):
    """Один слой: его узлы и провода — в nodes, возвращает запись слоя для "layers"."""
    layer_id = new_id()
    mask = layer.get("mask")
    about = {"id": layer_id, "name": str(layer.get("name", "")),
             "values": {"Weight": float(layer.get("weight", 1)), "Masked": mask is not None, "Mask": list(mask or []), "Default": str(layer.get("default", ""))}}
    names = _Names(nodes)
    for state_key, state in layer.get("states", {}).items():
        nodes[names.own(state_key)] = _place(_state(state), state, layer_id, names, state.get("group", ""))
    for group_key, group in layer.get("groups", {}).items():
        values = {"Name": str(group.get("name", "")), "Default": str(group.get("default", ""))}
        record = {"type": "Group", "values": values, "behaviours": list(group.get("behaviours", []))}
        nodes[names.own(group_key)] = _place(record, group, layer_id, names, group.get("parent", ""))
    for key in [names.mapped(item_key) for item_key in (*layer.get("states", {}), *layer.get("groups", {}))]:
        if nodes[key].get("group"):
            nodes[key]["group"] = names.mapped(nodes[key]["group"])          # старый id группы → новый; пропавшей группы нет
            if not nodes[key]["group"]:
                del nodes[key]["group"]
    levels = [""] + list(layer.get("groups", {}))
    entries = {level: _special(nodes, "Entry", layer_id, names, level) for level in levels}
    exits = {level: _special(nodes, "Exit", layer_id, names, level) for level in levels}
    anys = {level: _special(nodes, "AnyState", layer_id, names, level) for level in levels}
    any_state = anys[""]                    # переходы из Any State — у верхнего: группу можно разобрать, они останутся
    for level in levels:
        _put_aside(nodes, names.mapped(level) if level else "", entries[level], anys[level], exits[level])
    about["values"]["Default"] = names.mapped(about["values"]["Default"])
    for group_key in layer.get("groups", {}):
        record = nodes[names.mapped(group_key)]
        record["values"]["Default"] = names.mapped(record["values"]["Default"])
    for transition in layer.get("transitions", []):
        start = transition.get("from", "")
        end = transition.get("to", "")
        if start == ANY:
            source = any_state
        elif start.startswith(ENTRY):
            source = entries.get(start[len(ENTRY):])
        else:
            source = names.mapped(start)
        if end == EXIT:
            target = exits.get(controller_groups.home(layer, start)) if start in layer.get("states", {}) or start in layer.get("groups", {}) else None
        else:
            target = names.mapped(end)
        if source in nodes and target in nodes:
            nodes[names.own(transition.get("id") or new_id())] = _wire(transition, source, target)
    return about


class _Names:
    """id из старого файла — те же в новом, если не заняты (у разных слоёв старого файла id могли совпасть)."""

    def __init__(self, nodes):
        self.nodes = nodes
        self.renamed = {}

    def own(self, old_id):
        new = str(old_id)
        if new in self.nodes or new in self.renamed.values():
            new = new_id()
        self.renamed[str(old_id)] = new
        return new

    def mapped(self, old_id):
        return self.renamed.get(str(old_id), "") if old_id else ""


def _place(record, old, layer_id, names, group):
    """Место на поле, слой и группа (пока старым id: переводится, когда все группы слоя получат новые id)."""
    record.update({"x": float(old.get("x", 0)), "y": float(old.get("y", 0)), "layer": layer_id})
    if group:
        record["group"] = str(group)            # старый id группы: переводится в конце слоя
    return record


def _state(state):
    motions = [{"Clip": str(motion.get("clip", "")), "Threshold": float(motion.get("threshold", 0)), "Speed": float(motion.get("speed", 1)),
                "X": float(motion.get("x", 0)), "Y": float(motion.get("y", 0))} for motion in state.get("motions", [])]
    values = {"Name": str(state.get("name", "")), "Motions": motions, "Tree": str(state.get("tree", "Line")), "Blend": str(state.get("blend", "")),
              "BlendY": str(state.get("blendY", "")), "Speed": float(state.get("speed", 1)), "SpeedParameter": str(state.get("speedParameter", ""))}
    return {"type": "State", "values": values, "behaviours": list(state.get("behaviours", []))}


def _put_aside(nodes, level, entry, any_state, exit_key):
    """Entry и Any State — слева от состояний уровня, Exit — справа (как их раньше ставило окно): так они их не накрывают."""
    here = [record for record in nodes.values() if record.get("type") in ("State", "Group") and record.get("group", "") == level]
    left = min((record["x"] for record in here), default=0) - WIDTH - GAP
    right = max((record["x"] for record in here), default=0) + WIDTH + GAP
    top = min((record["y"] for record in here), default=0)
    for index, (key, x) in enumerate(((entry, left), (any_state, left), (exit_key, right))):
        if key:
            nodes[key].update({"x": float(x), "y": float(top + index * STEP)})


def _special(nodes, kind, layer_id, names, level):
    """Entry, Any State и Exit — на каждом уровне свои (у каждого своё место); места — _put_aside."""
    record = {"type": kind, "x": 0.0, "y": 0.0, "values": {}, "layer": layer_id}
    if level:
        record["group"] = names.mapped(level)
    key = new_id()
    nodes[key] = record
    return key


def _wire(transition, source, target):
    exit_time = transition.get("exitTime")
    conditions = [{"Parameter": str(condition.get("parameter", "")), "Mode": str(condition.get("mode", "If")), "Value": float(condition.get("value", 0))}
                  for condition in transition.get("conditions", [])]
    values = {"Conditions": conditions, "HasExitTime": exit_time is not None, "ExitTime": float(exit_time if exit_time is not None else .9),
              "Duration": float(transition.get("duration", .25)), "Fixed": bool(transition.get("fixed", True)), "Offset": float(transition.get("offset", 0)),
              "ToSelf": bool(transition.get("toSelf", False))}
    return {"type": "link", "from": [source, "Out"], "to": [target, "In"], "values": values}


def any_on_every_level(nodes):
    """У каждой группы — свой Any State (файлы, сохранённые до 20.12, держали один на слой): под её Entry."""
    owners = {record.get("group", "") for record in nodes.values() if record.get("type") == "AnyState"}
    for group_key, group in list(nodes.items()):
        if group.get("type") != "Group" or group_key in owners:
            continue
        entry = next((record for record in nodes.values() if record.get("type") == "Entry" and record.get("group") == group_key), None)
        x = entry["x"] if entry else 0.0
        y = entry["y"] + STEP if entry else 0.0
        record = {"type": "AnyState", "x": float(x), "y": float(y), "values": {}, "group": group_key}
        for key in ("layer", "file"):
            if key in group:
                record[key] = group[key]
        nodes[new_id()] = record
