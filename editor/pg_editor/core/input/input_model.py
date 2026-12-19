"""Управление игрой: действия, файл Input.pginput и код C#, который по ним пишется."""
import json
from pathlib import Path
import re

from . import input_bindings
from .. import layout
from ..document import write_file

FILE = "Input.pginput"
FORMAT = 1
TYPES = {"Button": ("ButtonControl", "Button"), "Axis": ("float", "Axis"), "Vector2": ("Vector2", "Vector"),
         "Vector3": ("Vector3", "Vector3"), "Quaternion": ("Quaternion", "Rotation"), "Integer": ("int", "Integer")}   # тип -> (тип C#, чтение)
GESTURES = {"Press": None, "Hold": .4, "Tap": .2, "MultiTap": .3}     # жест -> сколько секунд
FIRST_MAP = "Game"
RESERVED = {"Device", "Read"}
BUTTONS = ("Pad/South", "Pad/East", "Pad/West", "Pad/North", "Pad/LeftShoulder", "Pad/RightShoulder", "Pad/LeftTrigger",
           "Pad/RightTrigger", "Pad/LeftStickPress", "Pad/RightStickPress", "Pad/Start", "Pad/Back", "Pad/DPadUp",
           "Pad/DPadDown", "Pad/DPadLeft", "Pad/DPadRight")
STICKS = ("Pad/LeftStick", "Pad/RightStick", "Pad/DPad")
MOUSE = ("Mouse/Delta", "Mouse/Wheel")


def control(path):
    return {"kind": "control", "path": path}


def keys(up, down, left, right):
    return {"kind": "keys", "up": up, "down": down, "left": left, "right": right}


WASD = keys("Key/W", "Key/S", "Key/A", "Key/D")


def _action(order, name, kind, *bindings):
    return {"name": name, "type": kind, "order": order, "bindings": list(bindings)}


def defaults():
    """Управление нового проекта."""
    actions = (
        ("Move", "Vector2", WASD, keys("Key/Up", "Key/Down", "Key/Left", "Key/Right"), control("Pad/LeftStick"), control("Pad/DPad")),
        ("Look", "Vector2", {**control("Mouse/Delta"), "scale": .1}, control("Pad/RightStick")),
        ("Jump", "Button", control("Key/Space"), control("Pad/South")),
        ("Attack", "Button", control("Mouse/Left"), control("Pad/West")),
        ("Interact", "Button", control("Key/E"), control("Pad/North")),
        ("Sprint", "Button", control("Key/Shift"), control("Pad/LeftStickPress")),
        ("Dash", "Button", control("Key/Q"), control("Pad/East")),
        # полёт пегаса (FlyController), как в World without Time: парить — та же кнопка, что прыжок, в воздухе
        ("Glide", "Button", control("Key/Space"), control("Pad/South")),
        ("FlyUp", "Button", control("Key/R"), control("Pad/LeftShoulder")),
        ("FlyDown", "Button", control("Key/C"), control("Pad/LeftTrigger")),
        ("Pause", "Button", control("Key/Escape"), control("Pad/Start")),
    )
    return {str(index): input_bindings.upgraded_action(_action(index, name, kind, *bindings)) for index, (name, kind, *bindings) in enumerate(actions)}


def names(items):
    """Имена действий по порядку вкладки «Управление» (в документе они лежат под номерами)."""
    return [action["name"] for action in ordered(items)]


def map_of(action):
    return action.get("map", FIRST_MAP)


def maps(items):
    """Наборы действий по порядку; первый включён с начала игры."""
    return list(dict.fromkeys(map_of(action) for action in ordered(items))) or [FIRST_MAP]


def valid_name(name, others):
    return bool(re.fullmatch(r"[A-Z][A-Za-z0-9]*", name)) and name not in RESERVED and name not in others


def repair(items):
    """Бросает KeyError/TypeError, если данные испорчены."""
    for item in items.values():
        item["name"] = str(item["name"])
        item.setdefault("order", 0)
        if not isinstance(map_of(item), str):
            raise TypeError("bad map")
        if item["type"] not in TYPES:
            raise KeyError(item["type"])
        if not isinstance(item["bindings"], list) or not all(isinstance(binding, dict) and "kind" in binding for binding in item["bindings"]):
            raise TypeError("bad bindings")


def ordered(items):
    return sorted(items.values(), key=lambda action: action["order"])


def csharp(items):
    """struct GameInput: по нему UniPy Studio подсказывает действия, а опечатку ловит компилятор."""
    fields = []
    reads = []
    for action in ordered(items):
        name = action["name"]
        if valid_name(name, ()):
            kind, read = TYPES[action["type"]]
            fields.append(f"    public {kind} {name};\n")
            reads.append(f'        {name} = actions.{read}("{name}"),\n')
    sets = "".join(f'    public const string {map} = "{map}";\n' for map in maps(items) if valid_name(map, ()))
    return ("// Написано редактором по вкладке «Управление». Не править: файл перезаписывается.\n#nullable enable\n\n"
            "/// <summary>Управление игры. В системе: <c>in GameInput input</c>.</summary>\n"
            "public struct GameInput : PG.IGameInput<GameInput>\n{\n" + "".join(fields)
            + "\n    /// <summary>Чем играют сейчас: клавиатура, Xbox, PlayStation…</summary>\n    public PG.DeviceKind Device;\n\n"
            "    public static GameInput Read(PG.InputActions actions) => new()\n    {\n"
            + "".join(reads) + "        Device = actions.Now.Device,\n    };\n}\n\n"
            "/// <summary>Наборы действий: <c>Controls.Use(InputMaps.Menu);</c></summary>\npublic static class InputMaps\n{\n" + sets + "}\n")


class InputFiles:
    def __init__(self):
        self.project = None

    def open_project(self, folder):
        self.project = Path(folder)

    def load(self):
        """Действия проекта; файла нет — обычный набор. ValueError, если файл испорчен."""
        path = layout.settings(self.project) / FILE
        if not path.exists():
            return defaults()
        try:
            raw = json.loads(path.read_text(encoding="utf-8"))
            items = {str(index): {**action, "order": index} for index, action in enumerate(raw["actions"])}
            repair(items)
        except (KeyError, TypeError) as error:
            raise ValueError(f"bad input file: {error!r}") from error
        return {key: input_bindings.upgraded_action(action) for key, action in items.items()}     # старые ключи — в списки Processors и Interactions

    def save(self, items):
        if self.project and items:
            write_file(layout.settings(self.project) / FILE, {"format": FORMAT, "actions": [
                {key: value for key, value in action.items() if key != "order"} for action in ordered(items)]})
            self.write_code(items)

    def write_code(self, items):
        path = layout.library(self.project) / "GameInput.g.cs"
        text = csharp(items)
        path.parent.mkdir(exist_ok=True)
        if not path.exists() or path.read_text(encoding="utf-8") != text:       # лишняя запись — лишняя пересборка
            path.write_text(text, encoding="utf-8")
