"""Читает Animator Controller из Unity (.controller, сохранённый текстом) и переводит в .pgcontroller.

Переводится: параметры, слои, состояния, стрелки с условиями, Blend Tree по одному и двум параметрам, вложенные автоматы
(группы) и скрипты состояний: имя класса и значения полей, сам C# переносится отдельно. Не переводятся Direct Blend Tree и дерево в дереве.
"""
from pathlib import Path
import re

from ..anim import controller, controller_groups
from . import unity_mask

DOCUMENT = re.compile(r"^--- !u!(\d+) &(-?\d+).*\n", re.M)
KINDS = {"1": "Float", "3": "Int", "4": "Bool", "9": "Trigger"}
MODES = {"1": "If", "2": "IfNot", "3": "Greater", "4": "Less", "6": "Equals", "7": "NotEqual"}
STATE = "1102"
TRANSITION = "1101"
MACHINE = "1107"
ENTRY = "1109"
TREE = "206"
CONTROLLER = "91"
SCRIPT = "114"
TREE_KINDS = {"0": "Line", "1": "Directional", "2": "Directional", "3": "Cartesian"}
DEPTH = 8                       # вложенность автоматов и деревьев


def clip_guids(project):
    """{номер Unity: путь в проекте} по файлам .anim.meta, скопированным вместе с анимациями."""
    project, result = Path(project), {}
    for meta in project.rglob("*.anim.meta"):
        try:
            found = re.search(r"^guid: (\w+)", meta.read_text(encoding="utf-8", errors="replace"), re.M)
        except OSError:
            continue
        clip = meta.with_suffix("")
        if found and clip.exists():
            result[found[1]] = clip.relative_to(project).as_posix()
    return result


def _field(text, name, default=""):
    found = re.search(rf"^ *-? *{name}: ?(.*)$", text, re.M)
    return found[1].strip().strip("'\"") if found else default


def _number(text, name, default=0.0):
    try:
        return float(_field(text, name, default))
    except ValueError:
        return default


def _ref(text, name):
    found = re.search(rf"^ *-? *{name}: \{{fileID: (-?\d+)(?:, guid: (\w+))?", text, re.M)
    return (found[1], found[2]) if found else ("0", None)


def _block(text, name):
    """Список под заголовком name до следующего поля того же уровня."""
    found = re.search(rf"^( *){name}:[ ]*\n((?:(?:\1-.*|\1  .*)\n?)*)", text, re.M)
    return found[2] if found else ""


def _items(block):
    """Элементы списка: каждый начинается с «- » на самом левом уровне."""
    if not block.strip():
        return []
    indent = len(block) - len(block.lstrip(" "))
    return [text for text in re.split(rf"^ {{{indent}}}- ", block, flags=re.M) if text.strip()]


def _value(text):
    text = text.strip().strip("'\"")
    try:
        return float(text) if "." in text or "e" in text.lower() else int(text)
    except ValueError:
        return text


class _Reader:
    def __init__(self, text, clips, masks):
        parts = DOCUMENT.split(text)
        self.docs = {parts[step + 1]: (parts[step], parts[step + 2]) for step in range(1, len(parts) - 2, 3)}
        self.masks = masks
        self.clips = clips
        self.missing = set()
        self.lost = set()
        self.root = "0"

    def _text(self, file_id, kind):
        found = self.docs.get(file_id)
        return found[1] if found and found[0] == kind else ""

    def read(self):
        text = next((text_value for kind, text_value in self.docs.values() if kind == CONTROLLER), None)
        if text is None:
            raise ValueError("not a Unity animator controller (save it as text: Project Settings → Editor → Force Text)")
        parameters = []
        for item in _items(_block(text, "m_AnimatorParameters")):
            kind = KINDS.get(_field(item, "m_Type"), "Float")
            default = _number(item, {"Float": "m_DefaultFloat", "Int": "m_DefaultInt"}.get(kind, "m_DefaultBool"))
            parameters.append({"name": _field(item, "m_Name"), "type": kind, "default": default})
        layers = [self._layer(item, index) for index, item in enumerate(_items(_block(text, "m_AnimatorLayers")))]
        return {"parameters": parameters, "layers": layers or [controller.layer("Base Layer")]}

    def _layer(self, item, number):
        one = controller.layer(_field(item, "m_Name"), 1.0 if number == 0 else _number(item, "m_DefaultWeight"))
        mask = _ref(item, "m_Mask")[1]
        if mask and (found := self.masks.get(mask)):
            one["mask"] = unity_mask.bones(found)
        if mask and one["mask"] is None:
            self.lost.add(f"AvatarMask ({one['name']})")
        root = self.root = _ref(item, "m_StateMachine")[0]
        self._machine(one, root, "", 0)
        one["default"] = _ref(self._text(root, MACHINE), "m_DefaultState")[0]
        return controller_groups.clean(one)

    def _machine(self, one, file_id, where, depth):
        """where — id группы, в которую он превратился; у самого слоя — пусто."""
        text = self._text(file_id, MACHINE)
        if not text or depth > DEPTH:
            return
        for item in _items(_block(text, "m_ChildStates")):
            self._state(one, _ref(item, "m_State")[0], where, *self._place(item))
        for ref in re.findall(r"fileID: (-?\d+)", _block(text, "m_AnyStateTransitions")):
            self._transition(one, ref, controller.ANY)
        for ref in re.findall(r"fileID: (-?\d+)", _block(text, "m_EntryTransitions")):
            self._transition(one, ref, controller_groups.ENTRY + where)
        for item in _items(_block(text, "m_ChildStateMachines")):
            child = _ref(item, "m_StateMachine")[0]
            inner = self._text(child, MACHINE)
            if inner and child not in one["groups"]:
                one["groups"][child] = {**controller_groups.group(_field(inner, "m_Name"), *self._place(item), where), "default": _ref(inner, "m_DefaultState")[0], "behaviours": self._scripts(inner)}
                self._machine(one, child, child, depth + 1)
        start = None            # стрелки от групп: «first: группа, second: стрелки»
        for word, ref in re.findall(r"(first: |- )\{fileID: (-?\d+)", _block(text, "m_StateMachineTransitions").replace("- first", "first")):
            if word == "first: ":
                start = ref
            elif start in one["groups"]:
                self._transition(one, ref, start)

    @staticmethod
    def _place(item):
        at = re.search(r"m_Position: \{x: ([-\d.]+), y: ([-\d.]+)", item)
        return (float(at[1]), float(at[2])) if at else (0.0, 0.0)

    def _state(self, one, file_id, where, x, y):
        text = self._text(file_id, STATE)
        if not text:
            return
        motions, tree = self._motion(_ref(text, "m_Motion"), 0)
        on = _field(text, "m_SpeedParameterActive") == "1"
        one["states"][file_id] = {**controller.state(_field(text, "m_Name"), x, y), "motions": motions, **tree, "group": where, "behaviours": self._scripts(text),
                            "speed": _number(text, "m_Speed", 1.0), "speedParameter": _field(text, "m_SpeedParameter") if on else ""}
        for ref in re.findall(r"fileID: (-?\d+)", _block(text, "m_Transitions")):
            self._transition(one, ref, file_id)

    def _scripts(self, text):
        """Скрипты состояния: имя класса и простые поля. Сам класс на C# надо перенести отдельно."""
        result = []
        for ref in re.findall(r"fileID: (-?\d+)", _block(text, "m_StateMachineBehaviours")):
            body = self._text(ref, SCRIPT)
            name = _field(body, "m_EditorClassIdentifier").rpartition("::")[2]
            if not name:
                self.lost.add("StateMachineBehaviour")
                continue
            fields = body[body.index("m_EditorClassIdentifier"):].splitlines()[1:]
            pairs = (re.match(r"^  (\w+): ([^{\[].*)$", line) for line in fields)
            result.append({"type": name, "values": {pair[1]: _value(pair[2]) for pair in pairs if pair}})
        return result

    def _motion(self, ref, depth):
        """([клипы], {вид и параметры Blend Tree})."""
        file_id, guid = ref
        if guid:
            clip = self.clips.get(guid, "")
            if not clip:
                self.missing.add(guid)
            return [controller.motion(clip)], {}
        text = self._text(file_id, TREE)
        if not text or depth > DEPTH:
            return [], {}
        kind = TREE_KINDS.get(_field(text, "m_BlendType", "0"))
        if kind is None:
            self.lost.add("Direct Blend Tree")
        motions = []
        for item in _items(_block(text, "m_Childs")):
            inner, _tree = self._motion(_ref(item, "m_Motion"), depth + 1)
            if len(inner) > 1:
                self.lost.add("Blend Tree inside Blend Tree")
            motions.append(controller.motion(inner[0]["clip"] if inner else "", _number(item, "m_Threshold"), _number(item, "m_TimeScale", 1.0), *self._place(item)))
        return motions, {"tree": kind or controller.TREES[0], "blend": _field(text, "m_BlendParameter"), "blendY": _field(text, "m_BlendParameterY")}

    def _transition(self, one, file_id, start):
        text = self._text(file_id, TRANSITION) or self._text(file_id, ENTRY)
        if not text or _field(text, "m_Mute") == "1":
            return
        end = _ref(text, "m_DstState")[0]
        machine = _ref(text, "m_DstStateMachine")[0]
        if not self._text(end, STATE):
            end = _ref(self._text(machine, MACHINE), "m_DefaultState")[0] if machine == self.root else machine if self._text(machine, MACHINE) else controller_groups.EXIT
        conditions = [{"parameter": _field(item, "m_ConditionEvent"), "mode": MODES.get(_field(item, "m_ConditionMode"), "If"), "value": _number(item, "m_EventTreshold")}
                      for item in _items(_block(text, "m_Conditions"))]
        one["transitions"].append({**controller.transition(start, end), "conditions": conditions, "duration": _number(text, "m_TransitionDuration"),
                                   "exitTime": _number(text, "m_ExitTime") if _field(text, "m_HasExitTime") == "1" else None,
                                   "fixed": _field(text, "m_HasFixedDuration") == "1", "offset": _number(text, "m_TransitionOffset"),
                                   "toSelf": _field(text, "m_CanTransitionToSelf") == "1"})


def convert(path, project):
    """(контроллер, {что не перевелось}). ValueError, если это не контроллер Unity."""
    reader = _Reader(Path(path).read_text(encoding="utf-8", errors="replace"), clip_guids(project), unity_mask.files(project, path))
    result = reader.read()
    lost = set(reader.lost)
    if reader.missing:
        lost.add(f"{len(reader.missing)} clips")
    return result, lost
