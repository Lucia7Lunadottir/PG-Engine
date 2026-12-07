"""Описание данных: какие бывают компоненты, элементы UI и узлы графов.

Всё читается из data/*.json. Новый компонент или узел = новая запись в JSON,
код редактора менять не нужно. Позже эти файлы сможет создавать C#-движок.
"""
from copy import deepcopy
from dataclasses import dataclass
import json

from .kit import ROOT


@dataclass(frozen=True)
class Field:
    name: str
    kind: str                 # float, int, bool, str, vec3, color, enum
    default: object
    min: float = -1e6
    max: float = 1e6
    options: tuple = ()


@dataclass(frozen=True)
class NodeType:
    name: str
    category: str
    inputs: dict              # имя порта -> тип
    outputs: dict
    fields: tuple


def _load(name):
    return json.loads((ROOT / "data" / name).read_text(encoding="utf-8"))


def _fields(raw):
    return tuple(Field(name, **spec) for name, spec in raw.items())


def _nodes(filename):
    return {name: NodeType(name, spec["category"], spec.get("in", {}), spec.get("out", {}),
                           _fields(spec.get("fields", {})))
            for name, spec in _load(filename).items()}


COMPONENTS = {name: _fields(raw) for name, raw in _load("components.json").items()}
UI_TYPES = {name: _fields(raw) for name, raw in _load("ui.json").items()}
GRAPHS = {"shader": _nodes("shader_nodes.json"), "vfx": _nodes("vfx_nodes.json")}


def defaults(fields):
    return {f.name: deepcopy(f.default) for f in fields}


def compatible(source, target):
    """Число можно подключить к вектору; остальные типы должны совпадать."""
    return source == target or (source == "float" and target in ("vec2", "vec3", "vec4"))
