"""VFX Graph на диске: *.pgvfx."""
from . import graph_files
from .. import schema
from ..document import new_id
from .graph_files import by_file, with_file

SUFFIX = ".pgvfx"
SECTION = "vfx"
FORMAT = 1
NAMED = {"Float": ("Value", "float"), "Vector3": ("Value", "vec3"), "Color": ("Color", "color")}
CHAIN = ("Spawn", "Initialize", "Update", "OutputBillboard")
STEP = 260.0
GAP = 70.0          # между блоками цепочки по вертикали


def _height(node_type):
    """Примерная высота узла на поле: заголовок и строка на каждый кружок сбоку (поток частиц — сверху и снизу)."""
    side = [kind for kind in (*node_type.inputs.values(), *node_type.outputs.values()) if kind != "particles"]
    return 34 + 26 * max(1, len(side)) + 10


def starter():
    """С чего начинается новый эффект: огонёк, который уже видно. Блоки — столбиком сверху вниз, значения — слева."""
    types = schema.GRAPHS[SECTION]
    nodes = {}
    chain = []

    def put(kind, x, y, **values):
        item = new_id()
        nodes[item] = {"type": kind, "x": x, "y": y, "values": {**schema.defaults(types[kind].fields), **values}}
        return item

    def wire(source, out, target, inp):
        nodes[new_id()] = {"type": "link", "from": [source, out], "to": [target, inp]}
    y = 0.0
    tops = []
    for index, kind in enumerate(CHAIN):
        chain.append(put(kind, 0.0, y))
        tops.append(y)
        if index:
            wire(chain[index - 1], "Particles", chain[index], "Particles")
        y += _height(types[kind]) + GAP
    left = -STEP - 40
    cone = put("Cone", left, tops[1], Radius=.3)
    speed = put("RandomVelocity", left, tops[1] + _height(types["Cone"]) + 30)          # столбцом под Cone: провода не прячутся за узлами
    whirl = put("Turbulence", left, tops[2])
    colors = put("Gradient", left, tops[3])
    shrink = put("Curve", left, tops[3] + _height(types["Gradient"]) + 30, Points=[[0.0, .3], [1.0, .05]])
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
    for node_record in sorted(nodes):
        node = nodes[node_record]
        name = node["values"].get("Name", "") if node["type"] in NAMED else ""
        if name and name not in fields:
            value, kind = NAMED[node["type"]]
            fields[name] = schema.Field(name, kind, node["values"][value])
    return tuple(fields.values())


def learn(key, nodes):
    schema.EFFECTS[key] = exposed(nodes)


def forget():
    schema.EFFECTS.clear()


def stores():
    """Где редактор помнит выученное о файлах."""
    return (schema.EFFECTS,)
