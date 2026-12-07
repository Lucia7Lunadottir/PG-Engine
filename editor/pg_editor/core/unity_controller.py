"""Читает Animator Controller из Unity (.controller, сохранённый текстом) и переводит в .pgcontroller.

Переводится: параметры, слои, состояния, стрелки с условиями, Blend Tree по одному параметру, вложенные автоматы
(они становятся обычными состояниями с именем «Автомат/Состояние»). Не переводятся скрипты состояний и 2D Blend Tree.
"""
from pathlib import Path
import re

from . import controller as c

DOCUMENT = re.compile(r"^--- !u!(\d+) &(-?\d+).*\n", re.M)
KINDS = {"1": "Float", "3": "Int", "4": "Bool", "9": "Trigger"}
MODES = {"1": "If", "2": "IfNot", "3": "Greater", "4": "Less", "6": "Equals", "7": "NotEqual"}
STATE, TRANSITION, MACHINE, ENTRY, TREE, CONTROLLER = "1102", "1101", "1107", "1109", "206", "91"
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
    return [p for p in re.split(rf"^ {{{indent}}}- ", block, flags=re.M) if p.strip()]


class _Reader:
    def __init__(self, text, clips):
        parts = DOCUMENT.split(text)
        self.docs = {parts[n + 1]: (parts[n], parts[n + 2]) for n in range(1, len(parts) - 2, 3)}
        self.clips, self.missing, self.lost, self.root = clips, set(), set(), "0"

    def _text(self, i, kind):
        found = self.docs.get(i)
        return found[1] if found and found[0] == kind else ""

    def read(self):
        text = next((t for k, t in self.docs.values() if k == CONTROLLER), None)
        if text is None:
            raise ValueError("not a Unity animator controller (save it as text: Project Settings → Editor → Force Text)")
        parameters = []
        for item in _items(_block(text, "m_AnimatorParameters")):
            kind = KINDS.get(_field(item, "m_Type"), "Float")
            default = _number(item, {"Float": "m_DefaultFloat", "Int": "m_DefaultInt"}.get(kind, "m_DefaultBool"))
            parameters.append({"name": _field(item, "m_Name"), "type": kind, "default": default})
        layers = [self._layer(item, n) for n, item in enumerate(_items(_block(text, "m_AnimatorLayers")))]
        return {"parameters": parameters, "layers": layers or [c.layer("Base Layer")]}

    def _layer(self, item, number):
        one = c.layer(_field(item, "m_Name"), 1.0 if number == 0 else _number(item, "m_DefaultWeight"))
        if _ref(item, "m_Mask")[1]:
            self.lost.add(f"AvatarMask ({one['name']})")
        root = self.root = _ref(item, "m_StateMachine")[0]
        self._machine(one, root, "", 0, 0, 0)
        one["default"] = self._default(root) if self._default(root) in one["states"] else next(iter(one["states"]), "")
        one["transitions"] = [t for t in one["transitions"] if t["to"] in one["states"] and (t["from"] == c.ANY or t["from"] in one["states"])]
        return one

    def _default(self, machine, depth=0):
        """Первое состояние автомата; если оно во вложенном — внутрь."""
        text = self._text(machine, MACHINE)
        own = _ref(text, "m_DefaultState")[0]
        if self._text(own, STATE) or depth > DEPTH:
            return own
        children = [_ref(i, "m_StateMachine")[0] for i in _items(_block(text, "m_ChildStateMachines"))]
        return next((d for child in children if self._text(d := self._default(child, depth + 1), STATE)), "0")

    def _machine(self, one, i, prefix, x, y, depth):
        text = self._text(i, MACHINE)
        if not text or depth > DEPTH:
            return
        for item in _items(_block(text, "m_ChildStates")):
            at = re.search(r"m_Position: \{x: ([-\d.]+), y: ([-\d.]+)", item)
            self._state(one, _ref(item, "m_State")[0], prefix, x + float(at[1]) if at else x, y + float(at[2]) if at else y)
        for ref in re.findall(r"fileID: (-?\d+)", _block(text, "m_AnyStateTransitions")):
            self._transition(one, ref, c.ANY)
        for item in _items(_block(text, "m_ChildStateMachines")):
            at = re.search(r"m_Position: \{x: ([-\d.]+), y: ([-\d.]+)", item)
            child = _ref(item, "m_StateMachine")[0]
            name = _field(self._text(child, MACHINE), "m_Name")
            self._machine(one, child, f"{prefix}{name}/", x + (float(at[1]) if at else 0) + 260, y + (float(at[2]) if at else 0), depth + 1)

    def _state(self, one, i, prefix, x, y):
        text = self._text(i, STATE)
        if not text:
            return
        motions, blend = self._motion(_ref(text, "m_Motion"), 0)
        on = _field(text, "m_SpeedParameterActive") == "1"
        one["states"][i] = {"name": prefix + _field(text, "m_Name"), "x": x, "y": y, "motions": motions, "blend": blend,
                            "speed": _number(text, "m_Speed", 1.0), "speedParameter": _field(text, "m_SpeedParameter") if on else ""}
        for ref in re.findall(r"fileID: (-?\d+)", _block(text, "m_Transitions")):
            self._transition(one, ref, i)

    def _motion(self, ref, depth):
        """([клипы], параметр Blend Tree)."""
        i, guid = ref
        if guid:
            clip = self.clips.get(guid, "")
            if not clip:
                self.missing.add(guid)
            return [{"clip": clip, "threshold": 0.0, "speed": 1.0}], ""
        text = self._text(i, TREE)
        if not text or depth > DEPTH:
            return [], ""
        if _field(text, "m_BlendType", "0") != "0":
            self.lost.add("2D Blend Tree")
        motions = []
        for item in _items(_block(text, "m_Childs")):
            inner, _parameter = self._motion(_ref(item, "m_Motion"), depth + 1)
            motions.append({"clip": inner[0]["clip"] if inner else "", "threshold": _number(item, "m_Threshold"), "speed": _number(item, "m_TimeScale", 1.0)})
        return motions, _field(text, "m_BlendParameter")

    def _transition(self, one, i, start):
        text = self._text(i, TRANSITION)
        if not text or _field(text, "m_Mute") == "1":
            return
        end, machine = _ref(text, "m_DstState")[0], _ref(text, "m_DstStateMachine")[0]
        if not self._text(end, STATE):
            end = self._default(machine if self._text(machine, MACHINE) else self.root)         # выход из вложенного автомата — к началу слоя
        conditions = [{"parameter": _field(item, "m_ConditionEvent"), "mode": MODES.get(_field(item, "m_ConditionMode"), "If"), "value": _number(item, "m_EventTreshold")}
                      for item in _items(_block(text, "m_Conditions"))]
        one["transitions"].append({**c.transition(start, end), "conditions": conditions, "duration": _number(text, "m_TransitionDuration"),
                                   "exitTime": _number(text, "m_ExitTime") if _field(text, "m_HasExitTime") == "1" else None,
                                   "fixed": _field(text, "m_HasFixedDuration") == "1", "offset": _number(text, "m_TransitionOffset")})


def convert(path, project):
    """(контроллер, {что не перевелось}). ValueError, если это не контроллер Unity."""
    reader = _Reader(Path(path).read_text(encoding="utf-8", errors="replace"), clip_guids(project))
    result = reader.read()
    lost = set(reader.lost)
    if reader.missing:
        lost.add(f"{len(reader.missing)} clips")
    if any(kind == "114" for kind, _t in reader.docs.values()):
        lost.add("StateMachineBehaviour")
    return result, lost
