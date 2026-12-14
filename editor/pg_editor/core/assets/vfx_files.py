"""VFX Graph на диске: *.pgvfx."""
from . import graph_files
from .. import schema
from ..document import new_id
from .graph_files import by_file, with_file

SUFFIX = ".pgvfx"
SECTION = "vfx"
FORMAT = 1
NAMED = {"Float": ("Value", "float"), "Vector3": ("Value", "vec3"), "Color": ("Color", "color")}
CHAIN = (("Spawn", 0), ("Initialize", 1), ("Update", 2), ("OutputBillboard", 3))
STEP = 260.0


def starter():
    """С чего начинается новый эффект: огонёк, который уже видно."""
    types = schema.GRAPHS[SECTION]
    nodes = {}
    chain = []

    def put(kind, x, y, **values):
        item = new_id()
        nodes[item] = {"type": kind, "x": x, "y": y, "values": {**schema.defaults(types[kind].fields), **values}}
        return item

    def wire(source, out, target, inp):
        nodes[new_id()] = {"type": "link", "from": [source, out], "to": [target, inp]}
    for kind, n in CHAIN:
        chain.append(put(kind, n * STEP, 0.0))
        if n:
            wire(chain[n - 1], "Particles", chain[n], "Particles")
    cone = put("Cone", STEP * .2, 300.0, Radius=.3)
    speed = put("RandomVelocity", STEP * .2, 460.0)
    whirl = put("Turbulence", STEP * 1.3, 300.0)
    colors = put("Gradient", STEP * 2.3, 300.0)
    shrink = put("Curve", STEP * 2.3, 460.0, Points=[[0.0, .3], [1.0, .05]])
    wire(cone, "Position", chain[1], "Position")
    wire(speed, "Velocity", chain[1], "Velocity")
    wire(whirl, "Force", chain[2], "Force")
    wire(colors, "RGB", chain[3], "Color")
    wire(colors, "Alpha", chain[3], "Alpha")
    wire(shrink, "Value", chain[3], "Size")
    return nodes


def load(path):
    """ValueError, если файл испорчен."""
    return graph_files.read(path, SECTION)[1]


def save(path, nodes):
    graph_files.write(path, nodes, FORMAT)


def exposed(nodes):
    """Поля, которые граф отдаёт объекту: узлы, у которых есть имя."""
    fields = {}
    for i in sorted(nodes):
        v = nodes[i]
        name = v["values"].get("Name", "") if v["type"] in NAMED else ""
        if name and name not in fields:
            value, kind = NAMED[v["type"]]
            fields[name] = schema.Field(name, kind, v["values"][value])
    return tuple(fields.values())


def learn(key, nodes):
    schema.EFFECTS[key] = exposed(nodes)


def forget():
    schema.EFFECTS.clear()


def stores():
    """Где редактор помнит выученное о файлах."""
    return (schema.EFFECTS,)
