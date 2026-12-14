"""Что окно «Управление» показывает (само окно — на C#: engine/src/PG.Editor/InputActions). Здесь действия и назначения
превращаются в готовые строки и поля с подписями на языке редактора: окну остаётся их нарисовать.
Правила назначений — core/input/input_bindings.py, выбранное и правки — app/input_link.py."""
from ..core.input import input_bindings as kinds
from ..core.input import input_controls as controls
from ..kit import tr

DEFAULT_IF_ZERO = ("duration", "tapTime", "tapDelay", "pressPoint", "min", "max")      # 0 — взять из «Настроек проекта»


def word(key):
    return str(tr(key))


def label(path):
    """Название кнопки или оси по пути: Key/Space -> «Space»."""
    name = word(f"control.{path.replace('/', '')}")
    return name if not name.startswith("control.") else path.split("/")[-1]


def path_title(path):
    """«W [Клавиатура]»; пусто — «<нет назначения>»."""
    return f"{label(path)} [{word(kinds.device(path))}]" if path else word("input.no_binding")


def binding_title(binding):
    kind = kinds.kind_of(binding)
    if kind == kinds.PLAIN:
        return path_title(binding.get("path", ""))
    paths = [p for _, p in kinds.parts(binding)]
    if kind == kinds.VECTOR and paths == ["Key/W", "Key/S", "Key/A", "Key/D"]:
        return "WASD"
    if kind == kinds.VECTOR and paths == ["Key/Up", "Key/Down", "Key/Left", "Key/Right"]:
        return word("input.arrows")
    return word(f"input.composite_{kind}")


# --- средняя колонка: действия, назначения, части составных --------------------------------------------
def action_rows(items, shown):
    """shown — id действий набора по порядку. У действия — что добавляет его «＋» (kinds), назначения и их части."""
    return [{"id": action_id, "name": items[action_id]["name"],
             "kinds": [[kind, word(f"input.add_{kind}")] for kind in kinds.FOR_TYPE[items[action_id]["type"]]],
             "bindings": [_binding_row(binding) for binding in items[action_id]["bindings"]]} for action_id in shown]


def _binding_row(binding):
    kind = kinds.kind_of(binding)
    parts = []
    if kind != kinds.PLAIN:
        parts = [[key, f"{word(kinds.part_title(kind, key))}: {path_title(path)}"] for key, path in kinds.parts(binding)]
    return {"title": binding_title(binding), "parts": parts}


# --- правая колонка: свойства действия или назначения --------------------------------------------------
def field(key, value):
    """Поле одного параметра: да/нет, выбор из списка, целое или дробное число."""
    if isinstance(value, bool):
        kind = "bool"
    elif key in kinds.CHOICES:
        kind = "choice"
    else:
        kind = "int" if isinstance(value, int) else "float"
    choices = [[choice, word(f"input.choice_{choice}")] for choice in kinds.CHOICES.get(key, ())] if kind == "choice" else []
    hint = word("input.value_default") if kind == "float" and key in DEFAULT_IF_ZERO and not value else ""
    return {"key": key, "title": word(f"input.value_{key}"), "kind": kind, "value": value, "choices": choices, "hint": hint}


def stack(items, choices, title, prefix):
    """Interactions или Processors: пункты по порядку и что можно добавить «＋» (только подходящее значению действия)."""
    return {"title": word(title), "empty": word(f"{prefix}none"),
            "items": [{"title": word(f"{prefix}{item['name']}"), "fields": [field(k, v) for k, v in item.items() if k != "name"]} for item in items],
            "choices": [[name, word(f"{prefix}{name}")] for name in choices]}


def action_props(action):
    kind = kinds.action_type(action)
    return {"kind": "action", "title": word("input.action_properties"), "section": word("input.section_action"), "name": action["name"],
            "action_type": kind, "action_types": [[name, word(f"input.action_{name}")] for name in kinds.ACTION_TYPES],
            "control_type": kinds.control_type(action),
            # Bone, Eyes, Pose — устройства VR, их пока нет: в списке видны, но не выбираются
            "control_types": [[name, word(f"input.control_{name}"), value is not None] for name, value in kinds.CONTROL_TYPES.items()],
            "show_control": action["type"] != "Button", "initial": bool(action.get("initial")),
            "show_initial": kind != "Value",                # у Value проверка и так всегда есть
            "interactions": stack(action.get("interactions", []), tuple(kinds.INTERACTIONS), "input.interactions", "input.interaction_"),
            "processors": stack(action.get("processors", []), kinds.FOR_VALUE[action["type"]], "input.processors", "input.processor_")}


def binding_props(binding, part, action_type):
    """part — ключ части составного (up, with…) или None: само назначение."""
    kind = kinds.kind_of(binding)
    whole = part is None and kind != kinds.PLAIN            # составное целиком: его вид и параметры, а не путь
    shown = {"kind": "binding", "title": word("input.binding_properties"),
             "section": word("input.section_composite" if whole else "input.section_binding"), "composite": None, "path": None, "part": None,
             "processors": None}
    if whole:
        types = [k for k in kinds.FOR_TYPE[action_type] if k != kinds.PLAIN] or kinds.COMPOSITES
        params = [field(key, binding.get(key, usual)) for key, usual in kinds.COMPOSITE_PARAMS.get(kind, {}).items()]
        shown["composite"] = {"type": kind, "types": [[k, word(f"input.composite_{k}")] for k in types], "params": params}
    else:
        path = binding.get(part or "path", "")
        shown["path"] = {"value": path, "title": path_title(path)}
    if part is not None:
        shown["part"] = {"value": part, "choices": [[key, word(kinds.part_title(kind, key))] for key, _path in kinds.parts(binding)]}
    else:
        shown["processors"] = stack(binding.get("processors", []), kinds.FOR_VALUE[action_type], "input.processors", "input.processor_")
    return shown


# --- окно «Чем вызывать действие» ----------------------------------------------------------------------
def devices(action_type):
    """Все устройства деревом: устройство -> группа (с видом: кнопка, ось, X и Y) -> кнопки и оси [путь, название].
    fits — подходит ли группа действию: стик для кнопки не подходит."""
    fits = controls.FITS.get(action_type, ())
    return [{"title": word(f"input.device_{device['name']}"),
             "groups": [{"title": f"{word('input.group_' + group['name'])} · {word('input.kind_' + group['kind'])}",
                         "fits": not fits or group["kind"] in fits,
                         "controls": [[path, label(path)] for path in group["controls"]]} for group in device["groups"]]}
            for device in controls.devices()]
