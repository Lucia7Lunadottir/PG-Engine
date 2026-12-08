"""Shader Graph на диске: *.pgshader, {"nodes": {id: узел или провод}}.

Открытые графы лежат в разделе документа «shader» все вместе; у каждой записи поле file — из какого она файла.
"""
from dataclasses import replace
import json
from pathlib import Path

from . import schema
from .sections import SECTIONS
from .document import new_id, write_file

SUFFIX, SECTION, FORMAT = ".pgshader", "shader", 2
NAMED = {"Float": ("Value", "float"), "Color": ("Color", "color"), "Texture": ("File", "file")}


def starter():
    """С чего начинается новый шейдер: цвет, подключённый к поверхности."""
    surface, color = new_id(), new_id()
    types = schema.GRAPHS[SECTION]
    return {color: {"type": "Color", "x": -320.0, "y": 0.0, "values": {**schema.defaults(types["Color"].fields), "Name": "Color"}},
            surface: {"type": "Surface", "x": 0.0, "y": 0.0, "values": schema.defaults(types["Surface"].fields)},
            new_id(): {"type": "link", "from": [color, "RGB"], "to": [surface, "Color"]}}


def load(path):
    """ValueError, если файл испорчен."""
    try:
        raw = json.loads(Path(path).read_text(encoding="utf-8"))
        nodes = raw["nodes"]
        SECTIONS[SECTION].repair(nodes)
    except (KeyError, TypeError, AttributeError, IndexError) as error:
        raise ValueError(f"bad shader: {error!r}") from error
    return nodes if raw.get("format", 1) >= FORMAT else upgraded(nodes)


def save(path, nodes):
    write_file(path, {"format": FORMAT, "nodes": nodes})


def with_file(nodes, key):
    """Записи файла для документа. Номера свои: два файла — копии друг друга — не перепутаются."""
    names = {i: new_id() for i in nodes}
    result = {}
    for i, v in nodes.items():
        ends = {end: [names[v[end][0]], v[end][1]] for end in ("from", "to")} if v["type"] == "link" else {}
        result[names[i]] = {**v, **ends, "file": key}
    return result


def by_file(items):
    """{файл: его записи} по разделу документа."""
    result = {}
    for i, v in items.items():
        if key := v.get("file"):
            result.setdefault(key, {})[i] = {k: x for k, x in v.items() if k != "file"}
    return result


def exposed(nodes):
    """Поля, которые граф отдаёт материалу: узлы, у которых есть имя."""
    fields = {}
    for v in nodes.values():
        name = v["values"].get("Name", "") if v["type"] in NAMED else ""
        if name and name not in fields:
            value, kind = NAMED[v["type"]]
            spec = next(f for f in schema.GRAPHS[SECTION][v["type"]].fields if f.name == value)
            fields[name] = schema.Field(name, kind, v["values"][value], options=spec.options)
    return tuple(fields.values())


def surface(nodes):
    """Все настройки узла Surface; значения по умолчанию — из графа. Куда подведён провод, там решает граф: поле видно, но заперто."""
    found = _surface(nodes)
    if found is None:
        return ()
    wired = {v["to"][1] for v in nodes.values() if v["type"] == "link" and v["to"][0] == found}
    values = nodes[found]["values"]
    return tuple(replace(f, default=values.get(f.name, f.default), locked=f.name in wired) for f in schema.GRAPHS[SECTION]["Surface"].fields)


def _surface(nodes):
    return next((i for i in sorted(nodes) if nodes[i]["type"] == "Surface"), None)


def upgraded(nodes):
    """До формата 2 сила свечения (EmissionPower) не действовала, если к Emission подведён провод. Чтобы такие шейдеры не погасли, ставим 1."""
    found = _surface(nodes)
    if found and any(v["type"] == "link" and v["to"] == [found, "Emission"] for v in nodes.values()) and not nodes[found]["values"].get("EmissionPower"):
        return {**nodes, found: {**nodes[found], "values": {**nodes[found]["values"], "EmissionPower": 1.0}}}
    return nodes


def learn(key, nodes):
    schema.SHADERS[key], schema.SURFACES[key] = exposed(nodes), surface(nodes)
