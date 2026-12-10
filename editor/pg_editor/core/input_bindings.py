"""Назначения действия, как их видно во вкладке «Управление»: обычное, ось из двух кнопок, четыре кнопки (2D), с одним
или двумя модификаторами. В файле это те же записи, что читает движок (PG.Game/Inputs/InputBinding.cs):
  обычное         {"kind": "control", "path": "Key/W"}
  ось             {"kind": "keys", "left": отрицательная, "right": положительная}
  2D              {"kind": "keys", "up", "down", "left", "right"}
  с модификатором {"kind": "control", "path", "with"[, "with2"], "composite": "mod1" | "mod2"}
"""
PLAIN, AXIS, VECTOR, MOD1, MOD2 = "plain", "axis", "vector", "mod1", "mod2"
COMPOSITES = (VECTOR, AXIS, MOD1, MOD2)
SIDES = ("up", "down", "left", "right")

# что добавить: вид -> пустое назначение
NEW = {PLAIN: {"kind": "control", "path": ""}, AXIS: {"kind": "keys", "left": "", "right": ""},
       VECTOR: {"kind": "keys", "up": "", "down": "", "left": "", "right": ""},
       MOD1: {"kind": "control", "path": "", "with": "", "composite": MOD1},
       MOD2: {"kind": "control", "path": "", "with": "", "with2": "", "composite": MOD2}}

# какие составные подходят к типу действия (её снимки 10.12: у Vector2 — Up/Down/Left/Right, у кнопки — модификаторы)
FOR_TYPE = {"Button": (PLAIN, MOD1, MOD2), "Axis": (PLAIN, AXIS, MOD1, MOD2), "Vector2": (PLAIN, VECTOR, MOD1, MOD2)}

DEVICES = {"Key": "keyboard", "Mouse": "mouse", "Pad": "gamepad", "Joy": "joystick", "Touch": "touch"}

# обработчики: имя -> {ключ в записи: обычное значение}
PROCESSORS = {"AxisDeadzone": {"deadzone": .15}, "Clamp": {"clampMin": -1.0, "clampMax": 1.0}, "Invert": {"invertX": True, "invertY": False},
              "Normalize": {"normalize": True}, "Scale": {"scale": 1.0}}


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
    extra = {k: v for k, v in binding.items() if any(k in p for p in PROCESSORS.values())}
    old = dict(parts(binding))
    new = dict(NEW[kind])
    for key in new:
        if key not in ("kind", "composite") and old.get(key):
            new[key] = old[key]
    if kind in (MOD1, MOD2, PLAIN) and not new.get("path"):
        new["path"] = next((p for _, p in parts(binding) if p), "")
    return {**new, **extra}


def set_part(binding, key, path):
    return {**binding, key: path}


def processors(binding):
    """Какие обработчики стоят у назначения, по порядку списка."""
    return [name for name, keys in PROCESSORS.items() if any(k in binding for k in keys)]


def add_processor(binding, name):
    return {**binding, **PROCESSORS[name]}


def remove_processor(binding, name):
    return {k: v for k, v in binding.items() if k not in PROCESSORS[name]}


# --- тип действия: как Action Type и Control Type --------------------------------------------------
ACTION_TYPES = ("Value", "Button", "PassThrough")
CONTROL_TYPES = ("Axis", "Vector2")


def action_type(action):
    if action["type"] == "Button":
        return "Button"
    return "PassThrough" if action.get("pass") else "Value"


def control_type(action):
    return action["type"] if action["type"] in CONTROL_TYPES else "Vector2"


def with_types(action, kind, control):
    """Действие с новыми Action Type и Control Type. Кнопка — тип Button; Value и Pass Through — тип значения."""
    new = {k: v for k, v in action.items() if k != "pass"}
    new["type"] = "Button" if kind == "Button" else control
    if kind == "PassThrough":
        new["pass"] = True
    return new
