"""Слои и теги проекта: файл Layers.pglayers и код C#, который по ним пишется.

{"layers": [имена], "ignore": [[слой, слой]] — кто с кем не сталкивается, "tags": [имена]}
"""
import json
import re

from . import layout
from .document import write_file

FILE = "Layers.pglayers"
CODE = "GameLayers.g.cs"
USUAL = "Default"
MOST = 60


def empty():
    return {"layers": [], "ignore": [], "tags": []}


def valid_name(name, taken=()):
    """Имя станет словом в C#."""
    return bool(re.fullmatch(r"[A-Z][A-Za-z0-9]*", name)) and name != USUAL and name not in taken


def load(project):
    """Испорченный файл — пустой список: игра важнее."""
    try:
        raw = json.loads((layout.settings(project) / FILE).read_text(encoding="utf-8")) if project else {}
        names = [fromkey for fromkey in dict.fromkeys(raw.get("layers", [])) if isinstance(fromkey, str) and valid_name(fromkey)][:MOST]
        tags = [fromkey for fromkey in dict.fromkeys(raw.get("tags", [])) if isinstance(fromkey, str) and valid_name(fromkey)]
        known = {USUAL, *names}
        ignore = [list(pair) for pair in raw.get("ignore", []) if isinstance(pair, list) and len(pair) == 2 and set(pair) <= known]
    except (OSError, ValueError, TypeError, AttributeError):
        return empty()
    return {"layers": names, "ignore": ignore, "tags": tags}


def all_layers(data):
    return [USUAL, *data["layers"]]


def collides(data, first_layer, second_layer):
    return [first_layer, second_layer] not in data["ignore"] and [second_layer, first_layer] not in data["ignore"]


def set_collides(data, first_layer, second_layer, on):
    rest = [pair for pair in data["ignore"] if sorted(pair) != sorted([first_layer, second_layer])]
    return {**data, "ignore": rest if on else [*rest, [first_layer, second_layer]]}


def remove_layer(data, name):
    return {**data, "layers": [layer for layer in data["layers"] if layer != name], "ignore": [pair for pair in data["ignore"] if name not in pair]}


def csharp(data):
    def block(title, kind, names, about):
        lines = "".join(f'    public static readonly PG.{kind} {name} = new("{name}");\n' for name in names)
        return f"/// <summary>{about}</summary>\npublic static class {title}\n{{\n{lines}}}\n"
    return ("// Написано редактором: «Правка → Слои и теги». Не править: файл перезаписывается.\n\n"
            + block("Layers", "Layer", all_layers(data), "Слои: <c>Physics.Raycast(from, way, out var hit, 10, Layers.Enemy)</c>") + "\n"
            + block("Tags", "Tag", data["tags"], "Метки: <c>if (other.HasTag(Tags.Player))</c>"))


def write_code(project):
    path = layout.library(project) / CODE
    text = csharp(load(project))
    path.parent.mkdir(exist_ok=True)
    if not path.exists() or path.read_text(encoding="utf-8") != text:       # лишняя запись — лишняя пересборка
        path.write_text(text, encoding="utf-8")


def save(project, data):
    write_file(layout.settings(project) / FILE, data)
    write_code(project)
