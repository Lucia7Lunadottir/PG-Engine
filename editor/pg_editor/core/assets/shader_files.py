"""Shader Graph на диске: *.pgshader."""
from dataclasses import replace

from . import graph_files
from .. import schema
from ..document import new_id
from .graph_files import by_file, with_file

SUFFIX = ".pgshader"
SECTION = "shader"
FORMAT = 2
NAMED = {"Float": ("Value", "float"), "Color": ("Color", "color"), "Texture": ("File", "file")}


def starter():
    """С чего начинается новый шейдер: цвет, подключённый к поверхности."""
    surface = new_id()
    color = new_id()
    types = schema.GRAPHS[SECTION]
    return {color: {"type": "Color", "x": -320.0, "y": 0.0, "values": {**schema.defaults(types["Color"].fields), "Name": "Color"}},
            surface: {"type": "Surface", "x": 0.0, "y": 0.0, "values": schema.defaults(types["Surface"].fields)},
            new_id(): {"type": "link", "from": [color, "RGB"], "to": [surface, "Color"]}}


def load(path):
    """ValueError, если файл испорчен."""
    version, nodes = graph_files.read(path, SECTION)
    return nodes if version >= FORMAT else upgraded(nodes)


def save(path, nodes):
    graph_files.write(path, nodes, FORMAT)


def exposed(nodes):
    """Поля, которые граф отдаёт материалу: узлы, у которых есть имя."""
    fields = {}
    for node in nodes.values():
        name = node["values"].get("Name", "") if node["type"] in NAMED else ""
        if name and name not in fields:
            value, kind = NAMED[node["type"]]
            spec = next(field for field in schema.GRAPHS[SECTION][node["type"]].fields if field.name == value)
            fields[name] = schema.Field(name, kind, node["values"][value], options=spec.options)
    return tuple(fields.values())


def surface(nodes):
    """Все настройки узла Surface; значения по умолчанию — из графа. Куда подведён провод, там решает граф: поле видно, но заперто."""
    found = _surface(nodes)
    if found is None:
        return ()
    wired = {node["to"][1] for node in nodes.values() if node["type"] == "link" and node["to"][0] == found}
    values = nodes[found]["values"]
    return tuple(replace(field, default=values.get(field.name, field.default), locked=field.name in wired) for field in schema.GRAPHS[SECTION]["Surface"].fields)


def _surface(nodes):
    return next((node for node in sorted(nodes) if nodes[node]["type"] == "Surface"), None)


def upgraded(nodes):
    """До формата 2 сила свечения (EmissionPower) не действовала, если к Emission подведён провод. Чтобы такие шейдеры не погасли, ставим 1."""
    found = _surface(nodes)
    if found and any(node["type"] == "link" and node["to"] == [found, "Emission"] for node in nodes.values()) and not nodes[found]["values"].get("EmissionPower"):
        return {**nodes, found: {**nodes[found], "values": {**nodes[found]["values"], "EmissionPower": 1.0}}}
    return nodes


def learn(key, nodes):
    schema.SHADERS[key], schema.SURFACES[key] = exposed(nodes), surface(nodes)


def forget():
    schema.SHADERS.clear()
    schema.SURFACES.clear()


def stores():
    """Где редактор помнит выученное о файлах."""
    return schema.SHADERS, schema.SURFACES
