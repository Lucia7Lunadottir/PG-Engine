"""Правки контроллера по просьбе окна «Аниматор» (оно на C#). Поле — общие правки графа (app/graph_edits.py: узлы, провода,
места, группы); здесь только то, что есть у «Аниматора» сверх общего: имя нового состояния, Entry и Exit у новой группы,
Exit Time у перехода из состояния, начальное состояние, свойства справа, параметры и слои.
Всё — новые записи в документе, поэтому Ctrl+Z отменяет любую правку."""
from ..core import graph_groups, graph_settings, schema
from ..core.document import new_id
from ..kit import tr
from . import animator_shown
from .graph_edits import GraphEdits

SECTION = "animator"
# поля, которые окно может менять у состояния, группы и перехода: имя в окне -> поле записи
STATE = {"name": "Name", "speed": "Speed", "speedParameter": "SpeedParameter", "tree": "Tree", "blend": "Blend", "blendY": "BlendY"}
GROUP = {"name": "Name"}
TRANSITION = {"duration": "Duration", "fixed": "Fixed", "offset": "Offset", "toSelf": "ToSelf"}
KINDS = ("state", "group", "transition")
MOTION = {"clip": "Clip", "threshold": "Threshold", "speed": "Speed", "x": "X", "y": "Y"}
CONDITION = {"parameter": "Parameter", "mode": "Mode", "value": "Value"}
SPECIAL_GAP = 240               # Entry и Exit новой группы: слева и справа от её середины
ANY_BELOW = 60                  # Any State новой группы — под её Entry


class AnimatorEdits(GraphEdits):
    def __init__(self, link):
        super().__init__(link.doc, SECTION, lambda: link.file, inside=lambda: link.inside, layer=lambda: link.layer)
        self.link = link

    def _type(self, kind):
        return schema.GRAPHS[SECTION][kind]

    # --- поле графа ------------------------------------------------------------------------------------
    def add(self, kind, x, y):
        """Новый узел. Состояние — с именем «Состояние» и одним пустым клипом; группа — сразу со своими Entry и Exit."""
        item_id = new_id()
        values = schema.defaults(self._type(kind).fields)
        if kind == "State":
            values = {**values, "Name": str(tr("animator.state")), "Motions": [self.motion()]}
        elif kind == "Group":
            values = {**values, "Name": str(tr("animator.group"))}
        record = {"type": kind, "x": x, "y": y, "values": values, **self._mark(), **self._place()}
        changes = {item_id: record}
        if kind == "Group":
            changes.update(self.specials(item_id, x, y))
        if kind in ("State", "Group"):
            changes.update(self.first_on_level(item_id))
        self.doc.edit("edit.create", SECTION, changes)
        self.doc.select(SECTION, [item_id] if kind in ("State", "Group") else [])
        return item_id

    def group(self, ids):
        """G: собрать состояния в группу — у неё сразу свои Entry, Any State и Exit. Их у уровня не собрать."""
        chosen = [item_id for item_id in ids if item_id in self.items and not fixed(self.items[item_id])]
        self.doc.undo.beginMacro(str(tr("graph.group")))           # одна отмена на группу и её Entry с Exit
        group_id = super().group(chosen)
        if group_id:
            record = self.items[group_id]
            values = {**record["values"], "Name": str(tr("animator.group"))}
            changes = {group_id: {**self.doc.copy(SECTION, group_id), "values": values}, **self.specials(group_id, record["x"], record["y"])}
            self.doc.edit("graph.group", SECTION, changes)
        self.doc.undo.endMacro()
        return group_id

    def move(self, places):
        """Перетащили плашки. «↑ наверх» — не узел: его место пишется в запись открытой группы (ключ "up").
        Всё вместе — одна отмена."""
        places = dict(places)
        up = places.pop(animator_shown.UP, None)
        group = self.link.inside
        if up is None or group not in self.items:
            return super().move(places)
        record = {**self.doc.copy(SECTION, group), animator_shown.UP: [float(up[0]), float(up[1])]}
        self.doc.undo.beginMacro(str(tr("edit.move")))
        super().move(places)
        self.doc.edit("edit.move", SECTION, {group: record})
        self.doc.undo.endMacro()

    def specials(self, group, x, y):
        """Entry, Any State и Exit внутри новой группы: {id: запись}."""
        place = {key: value for key, value in self._place().items() if key == "layer"}
        made = {}
        for kind, shift_x, shift_y in (("Entry", -SPECIAL_GAP, 0), ("AnyState", -SPECIAL_GAP, ANY_BELOW), ("Exit", SPECIAL_GAP, 0)):
            made[new_id()] = {"type": kind, "x": x + shift_x, "y": y + shift_y, "values": {}, "group": group, **self._mark(), **place}
        return made

    def first_on_level(self, item_id):
        """Уровню не с чего начинать (пусто или того уже нет) — пусть начинает с item_id: {id: запись} или {}."""
        holder = self.link.inside or self.link.layer
        if not holder or holder not in self.items:
            return {}
        record = self.doc.copy(SECTION, holder)
        if record["values"].get("Default", "") in self.items:
            return {}
        record["values"] = {**record["values"], "Default": item_id}
        return {holder: record}

    @staticmethod
    def motion(clip=""):
        return {"Clip": clip, "Threshold": 0.0, "Speed": 1.0, "X": 0.0, "Y": 0.0}

    def add_state(self, x, y, clip=""):
        """Новое состояние на открытом уровне; с клипом — сразу с ним и его именем. Возвращает id."""
        state_id = self.add("State", x, y)
        if clip:
            name = clip.rsplit("/", 1)[-1].rsplit("#", 1)[-1].rsplit(".", 1)[0]
            record = self.doc.copy(SECTION, state_id)
            record["values"] = {**record["values"], "Name": name, "Motions": [self.motion(clip)]}
            self.doc.edit("edit.create", SECTION, {state_id: record}, ("animator-new", state_id))
        return state_id

    def wired(self, wire):
        """Переход из состояния ждёт конца клипа (Exit Time), как в новом переходе Unity; из Any State и Entry — сразу."""
        source = self.items.get(wire["from"][0], {})
        if source.get("type") == "State" and "values" in wire:
            wire["values"] = {**wire["values"], "HasExitTime": True}
        return wire

    def arrow(self, start, end):
        """Стрелка между плашками (end — ещё и id снаружи открытой группы). Возвращает id перехода; "" — так нельзя."""
        items = self.items
        if start == end or start not in items or end not in items:
            return ""
        if items[start]["type"] not in ("State", "Group", "Entry", "AnyState") or items[end]["type"] not in ("State", "Group", "Exit"):
            return ""
        if items[start]["type"] == "Entry" and items[end]["type"] == "Exit":
            return ""
        if items[start]["type"] == "AnyState":
            start = animator_shown.any_state(self.link.records(), "")      # переходы из Any State — у верхнего, см. dissolve
        return self.last_wire if self.connect(start, "Out", end, "In") else ""

    def set_default(self, item_id):
        """С этого состояния (или группы) начинает открытый уровень: у слоя — его Default, у группы — её."""
        level = self.link.inside
        holder = level or self.link.layer
        if not holder or holder not in self.items:
            return
        record = self.doc.copy(SECTION, holder)
        record["values"] = {**record["values"], "Default": item_id}
        self.doc.edit("animator.default", SECTION, {holder: record})

    def dissolve(self, group):
        """Разобрать группу: всё, что внутри, — на её уровень; её Entry, Any State и Exit и стрелки к ним уходят вместе
        с ней (переходы из Any State живут у верхнего Any State слоя — они не пропадают)."""
        items = self.items
        outer = graph_groups.group_of(items[group])
        changes = {}
        gone = {group}
        for record_key, record in items.items():
            if graph_groups.group_of(record) != group:
                continue
            if record["type"] in animator_shown.FIXED:
                gone.add(record_key)
                continue
            moved = self.doc.copy(SECTION, record_key)
            if outer:
                moved["group"] = outer
            else:
                moved.pop("group", None)
            changes[record_key] = moved
        for record_key, record in items.items():
            if record["type"] == "link" and {record["from"][0], record["to"][0]} & gone:
                changes[record_key] = None
        changes.update({record_key: None for record_key in gone})
        self.doc.edit("animator.dissolve", SECTION, changes)

    # --- свойства выбранного -----------------------------------------------------------------------------
    def change(self, kind, item_id, values, merge=None):
        """Поменять поля состояния, группы или перехода (имена — как их шлёт окно). merge — метка: ползунок тянут — одна отмена."""
        record = self.doc.copy(SECTION, item_id)
        own = dict(record.get("values", {}))
        names = {"state": STATE, "group": GROUP, "transition": TRANSITION}[kind]
        for name, value in values.items():
            if name in names:
                own[names[name]] = value
        if "name" in values and not str(values["name"]).strip():
            own["Name"] = record["values"].get("Name", "")             # пустое имя не берём
        if kind == "state" and "motions" in values:
            own["Motions"] = [{MOTION[name]: value for name, value in motion.items() if name in MOTION} for motion in values["motions"]]
        if kind == "transition" and "conditions" in values:
            own["Conditions"] = [{CONDITION[name]: value for name, value in condition.items() if name in CONDITION} for condition in values["conditions"]]
        if kind == "transition" and "exitTime" in values:
            own["HasExitTime"] = values["exitTime"] is not None
            if values["exitTime"] is not None:
                own["ExitTime"] = float(values["exitTime"])
        record["values"] = own
        if kind in ("state", "group") and "behaviours" in values:
            record["behaviours"] = list(values["behaviours"])
        self.doc.edit("animator.edit", SECTION, {item_id: record}, (SECTION, item_id, merge) if merge else None)

    # --- параметры ---------------------------------------------------------------------------------------
    def _settings(self):
        settings = self.link.shown.settings(self.link.file)
        return graph_settings.settings_of(settings)

    def _parameters(self):
        holder = self._settings()
        return list(self.items[holder]["values"].get("Parameters", [])) if holder else []

    def _write_parameters(self, parameters, merge=None, extra=None):
        holder = self._settings()
        if not holder:
            return
        record = self.doc.copy(SECTION, holder)
        record["values"] = {**record["values"], "Parameters": parameters}
        self.doc.edit("animator.parameters", SECTION, {holder: record, **(extra or {})}, (SECTION, holder, merge) if merge else None)

    def add_parameter(self, kind):
        """Новый параметр типа kind («New Float», «New Float 2»…)."""
        taken = {one.get("Name") for one in self._parameters()}
        name = f"New {kind}"
        number = 2
        while name in taken:
            name = f"New {kind} {number}"
            number += 1
        self._write_parameters([*self._parameters(), {"Name": name, "Type": kind, "Default": 0.0}])

    def rename_parameter(self, old, new):
        """Вместе со всеми условиями и Blend Tree, где он встречается. Занятое или пустое имя — ничего не меняется."""
        new = new.strip()
        parameters = self._parameters()
        if not new or new == old or any(one.get("Name") == new for one in parameters):
            return
        renamed = [{**one, "Name": new} if one.get("Name") == old else one for one in parameters]
        self._write_parameters(renamed, extra=self._everywhere(lambda name: new if name == old else name, drop=None))

    def remove_parameter(self, name):
        """Без параметра; условия переходов с ним тоже убираются."""
        parameters = [one for one in self._parameters() if one.get("Name") != name]
        self._write_parameters(parameters, extra=self._everywhere(lambda found: found, drop=name))

    def _everywhere(self, swap, drop):
        """Записи контроллера, где встречается параметр: Blend, BlendY, SpeedParameter у состояний и условия переходов.
        swap — что сделать с именем; drop — условия с этим параметром убрать."""
        changes = {}
        for record_key, record in self.link.shown.records(self.link.file).items():
            values = record.get("values", {})
            if record["type"] == "State":
                own = {name: swap(values.get(name, "")) for name in ("Blend", "BlendY", "SpeedParameter")}
                if any(own[name] != values.get(name, "") for name in own):
                    changes[record_key] = {**self.doc.copy(SECTION, record_key), "values": {**values, **own}}
            elif record["type"] == "link" and values.get("Conditions"):
                conditions = [{**condition, "Parameter": swap(condition.get("Parameter", ""))} for condition in values["Conditions"]
                              if drop is None or condition.get("Parameter") != drop]
                if conditions != values["Conditions"]:
                    changes[record_key] = {**self.doc.copy(SECTION, record_key), "values": {**values, "Conditions": conditions}}
        return changes

    def set_parameter(self, name, value, merge=None):
        """Значение параметра по умолчанию."""
        parameters = [{**one, "Default": value} if one.get("Name") == name else one for one in self._parameters()]
        self._write_parameters(parameters, merge)

    # --- слои --------------------------------------------------------------------------------------------
    def layer_ids(self):
        return [layer_key for layer_key, _layer in graph_settings.layers_of(self.link.shown.settings(self.link.file))]

    def remove_layer(self, layer):
        """Основной слой (первый) есть всегда; со слоем уходят его состояния и переходы."""
        layers = self.layer_ids()
        if layer in layers[1:]:
            self.doc.delete("animator.remove_layer", SECTION, [layer])

    def change_layer(self, layer, values, merge=None):
        """Вес слоя или его маска (список костей; None — двигает все)."""
        record = self.doc.copy(SECTION, layer)
        own = dict(record["values"])
        if "weight" in values:
            own["Weight"] = min(1.0, max(0.0, float(values["weight"])))
        if "mask" in values:
            own["Masked"] = values["mask"] is not None
            own["Mask"] = sorted(str(bone) for bone in values["mask"] or [])
        record["values"] = own
        self.doc.edit("animator.layer", SECTION, {layer: record}, (SECTION, layer, merge) if merge else None)


def fixed(record):
    """Entry, Any State и Exit: есть всегда, их не выделить и не удалить."""
    return record["type"] in animator_shown.FIXED
