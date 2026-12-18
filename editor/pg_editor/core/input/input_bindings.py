"""Назначения действия, как их видно во вкладке «Управление»: обычное, ось из двух кнопок, четыре кнопки (2D), с одним
или двумя модификаторами. В файле это те же записи, что читает движок (PG.Game/Inputs/InputBinding.cs):
  обычное         {"kind": "control", "path": "Key/W"}
  ось             {"kind": "keys", "left": отрицательная, "right": положительная}
  2D              {"kind": "keys", "up", "down", "left", "right"}
  с модификатором {"kind": "control", "path", "with"[, "with2"], "composite": "mod1" | "mod2"}
"""
PLAIN = "plain"
AXIS = "axis"
VECTOR = "vector"
MOD1 = "mod1"
MOD2 = "mod2"
COMPOSITES = (VECTOR, AXIS, MOD1, MOD2)
SIDES = ("up", "down", "left", "right")

# что добавить: вид -> пустое назначение
NEW = {PLAIN: {"kind": "control", "path": ""}, AXIS: {"kind": "keys", "left": "", "right": ""},
       VECTOR: {"kind": "keys", "up": "", "down": "", "left": "", "right": ""},
       MOD1: {"kind": "control", "path": "", "with": "", "composite": MOD1},
       MOD2: {"kind": "control", "path": "", "with": "", "with2": "", "composite": MOD2}}

# какие составные подходят к типу действия (её снимки 10.12: у Vector2 — Up/Down/Left/Right, у кнопки — модификаторы)
FOR_TYPE = {"Button": (PLAIN, MOD1, MOD2), "Axis": (PLAIN, AXIS, MOD1, MOD2), "Vector2": (PLAIN, VECTOR, MOD1, MOD2),
            "Vector3": (PLAIN, MOD1, MOD2), "Quaternion": (PLAIN, MOD1, MOD2), "Integer": (PLAIN, AXIS, MOD1, MOD2)}

DEVICES = {"Key": "keyboard", "Mouse": "mouse", "Pad": "gamepad", "Joy": "joystick", "Touch": "touch"}

# Processors, как в документации Input System: имя -> параметры с обычными значениями (0 у мёртвых зон — из «Настроек проекта»)
PROCESSORS = {"Clamp": {"min": 0.0, "max": 1.0}, "Invert": {}, "InvertVector2": {"invertX": True, "invertY": True},
              "Normalize": {"min": 0.0, "max": 1.0, "zero": 0.0}, "NormalizeVector2": {}, "Scale": {"factor": 1.0},
              "ScaleVector2": {"x": 1.0, "y": 1.0}, "AxisDeadzone": {"min": 0.0, "max": 0.0}, "StickDeadzone": {"min": 0.0, "max": 0.0},
              "InvertVector3": {"invertX": True, "invertY": True, "invertZ": True}, "NormalizeVector3": {}, "ScaleVector3": {"x": 1.0, "y": 1.0, "z": 1.0}}
# какие подходят значению: у оси и кнопки — числу, у Vector2 — паре
FOR_VALUE = {"Axis": ("Clamp", "Invert", "Normalize", "Scale", "AxisDeadzone"), "Button": ("Clamp", "Invert", "Normalize", "Scale", "AxisDeadzone"),
             "Vector2": ("InvertVector2", "NormalizeVector2", "ScaleVector2", "StickDeadzone"),
             "Vector3": ("InvertVector3", "NormalizeVector3", "ScaleVector3"), "Quaternion": (), "Integer": ()}

# Interactions с параметрами; 0 — из «Настроек проекта»
INTERACTIONS = {"Hold": {"duration": 0.0, "pressPoint": 0.0}, "MultiTap": {"tapTime": 0.0, "tapDelay": 0.0, "tapCount": 2, "pressPoint": 0.0},
                "Press": {"behavior": "PressOnly", "pressPoint": 0.0}, "SlowTap": {"duration": 0.0, "pressPoint": 0.0},
                "Tap": {"duration": 0.0, "pressPoint": 0.0}}
CHOICES = {"behavior": ("PressOnly", "ReleaseOnly", "PressAndRelease"), "mode": ("DigitalNormalized", "Digital", "Analog"),
           "whichSideWins": ("Neither", "Positive", "Negative")}

# параметры составных
COMPOSITE_PARAMS = {VECTOR: {"mode": "DigitalNormalized"}, AXIS: {"minValue": -1.0, "maxValue": 1.0, "whichSideWins": "Neither"}}


def kind_of(binding):
    if binding.get("kind") == "keys":
        return VECTOR if "up" in binding or "down" in binding else AXIS
    if binding.get("composite") == MOD2 or "with2" in binding:
        return MOD2
    return MOD1 if binding.get("composite") == MOD1 or binding.get("with") else PLAIN


def parts(binding):
    """Части составного назначения по порядку: [(ключ, путь)]; у обычного — одна часть «path»."""
    kind = kind_of(binding)
    if kind == VECTOR:
        return [(side, binding.get(side, "")) for side in SIDES]
    if kind == AXIS:
        return [(side, binding.get(side, "")) for side in ("left", "right")]
    keys = {MOD1: ("with", "path"), MOD2: ("with", "with2", "path")}.get(kind, ("path",))
    return [(key, binding.get(key, "")) for key in keys]


def part_title(kind, key):
    """Ключ перевода части: «Up», «Negative», «Modifier», «Binding»."""
    if kind == AXIS:
        return {"left": "input.part_negative", "right": "input.part_positive"}[key]
    return f"input.part_{key}"


def device(path):
    """Ключ перевода устройства по пути: Key/W -> клавиатура."""
    return f"input.device_{DEVICES.get(path.split('/')[0], 'other')}" if path else ""


def convert(binding, kind):
    """Сменить вид составного назначения, сохранив, что можно: пути, обработчики."""
    extra = {key: value for key, value in binding.items() if key == "processors"}
    old = dict(parts(binding))
    new = dict(NEW[kind])
    for key in new:
        if key not in ("kind", "composite") and old.get(key):
            new[key] = old[key]
    if kind in (MOD1, MOD2, PLAIN) and not new.get("path"):
        new["path"] = next((path for _, path in parts(binding) if path), "")
    return {**new, **extra}


def set_part(binding, key, path):
    return {**binding, key: path}


# --- списки Processors и Interactions: [{"name": …, параметры}] по порядку ---------------------------
def added(items, name, table):
    return [*items, {"name": name, **table[name]}]


def moved(items, index, step):
    """Сдвинуть пункт вверх (−1) или вниз (+1)."""
    other = index + step
    if not 0 <= other < len(items):
        return list(items)
    result = list(items)
    result[index], result[other] = result[other], result[index]
    return result


def changed(items, index, key, value):
    return [{**item, key: value} if other_index == index else item for other_index, item in enumerate(items)]


def removed(items, index):
    return [item for other_index, item in enumerate(items) if other_index != index]


def upgraded_binding(binding):
    """Старые ключи обработки (scale, invertX, clampMin, normalize, deadzone) — в список processors, как их читает движок."""
    old = {setting: binding[setting] for setting in ("scale", "invertX", "invertY", "clampMin", "clampMax", "normalize", "deadzone") if setting in binding}
    if not old:
        return binding
    vector = binding.get("kind") == "keys" and ("up" in binding or "down" in binding) or binding.get("path", "") in VECTOR_PATHS
    steps = []
    if "deadzone" in old:
        steps.append({"name": "StickDeadzone" if vector else "AxisDeadzone", "min": float(old["deadzone"]), "max": 1.0})
    scale = float(old.get("scale", 1))
    if scale != 1:
        steps.append({"name": "ScaleVector2", "x": scale, "y": scale} if vector else {"name": "Scale", "factor": scale})
    if old.get("invertX") or old.get("invertY"):
        steps.append({"name": "InvertVector2", "invertX": bool(old.get("invertX")), "invertY": bool(old.get("invertY"))} if vector else {"name": "Invert"})
    if "clampMin" in old or "clampMax" in old:
        steps.append({"name": "Clamp", "min": float(old.get("clampMin", -1)), "max": float(old.get("clampMax", 1))})
    if old.get("normalize"):
        steps.append({"name": "NormalizeVector2" if vector else "Normalize", **({} if vector else PROCESSORS["Normalize"])})
    rest = {key: value for key, value in binding.items() if key not in old}
    return {**rest, "processors": [*rest.get("processors", []), *steps]}


def upgraded_action(action):
    """Старый жест (interaction, time, count) — в список interactions; назначения — с новым списком обработки."""
    action = {**action, "bindings": [upgraded_binding(binding) for binding in action.get("bindings", [])]}
    name = action.pop("interaction", None)
    time = action.pop("time", None)
    count = action.pop("count", None)
    if name and name in INTERACTIONS:
        item = {"name": name, **INTERACTIONS[name]}
        if time is not None:
            item["tapDelay" if name == "MultiTap" else "duration"] = float(time)
        if count is not None and name == "MultiTap":
            item["tapCount"] = int(count)
        action["interactions"] = [item, *action.get("interactions", [])]
    return action


VECTOR_PATHS = ("Pad/LeftStick", "Pad/RightStick", "Pad/DPad", "Mouse/Delta", "Mouse/Position", "Pad/Touchpad", "Pad/Touchpad2", "Pad/Gyro", "Pad/Tilt",
                "Touch/Position", "Touch/Delta", "Joy/Hat")


# --- тип действия: как Action Type и Control Type --------------------------------------------------
ACTION_TYPES = ("Value", "Button", "PassThrough")
# Control Type, как в Input System: во что превращается значение у нас (ось или пара чисел); Vector3 и Quaternion движок пока не умеет
# все Control Type Input System; Bone, Eyes и Pose — у устройств VR, которых у движка пока нет
CONTROL_TYPES = {"Any": "Vector2", "Analog": "Axis", "Axis": "Axis", "Bone": None, "Button": "Axis", "Delta": "Vector2", "Digital": "Axis",
                 "Double": "Axis", "Dpad": "Vector2", "Eyes": None, "Integer": "Integer", "Key": "Axis", "Pose": None, "Quaternion": "Quaternion",
                 "Stick": "Vector2", "Touch": "Vector2", "TouchPhase": "Integer", "TouchPress": "Axis", "Vector2": "Vector2", "Vector3": "Vector3"}


def action_type(action):
    if action["type"] == "Button":
        return "Button"
    return "PassThrough" if action.get("pass") else "Value"


def control_type(action):
    """Что выбрано в Control Type; у старых действий — по типу значения."""
    chosen = action.get("control")
    if chosen in CONTROL_TYPES and CONTROL_TYPES[chosen] == action["type"]:
        return chosen
    return action["type"] if action["type"] in CONTROL_TYPES else "Vector2"


def with_types(action, kind, control):
    """Действие с новыми Action Type и Control Type. Кнопка — тип Button; Value и Pass Through — тип значения."""
    new = {key: value for key, value in action.items() if key not in ("pass", "control")}
    new["type"] = "Button" if kind == "Button" else CONTROL_TYPES.get(control) or "Vector2"
    if kind != "Button":
        new["control"] = control
    if kind == "PassThrough":
        new["pass"] = True
    return new
