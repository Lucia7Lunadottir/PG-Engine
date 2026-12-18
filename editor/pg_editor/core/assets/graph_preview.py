"""Маленькие картинки для Shader Graph: что выходит из каждой ноды. Считает процессор, движок не нужен.

Формулы те же, что в ShaderGraph.cs и PgGraphBase.sdsl. Новая нода = строка в NODES.
Значение — массив чисел [высота, ширина, 1…4]: по одному на каждую точку картинки.
"""
from pathlib import Path

import numpy
from PyQt6.QtGui import QImage

from .. import schema
from .preview_ball import Ball, grown, linear, to_image

SIZE = 64
DEEPEST = 64
PLAIN = {"Float", "Vector2", "Time", "InstanceData", "SceneDepth", "SampleVAT", "Comment", "Reroute"}     # смотреть не на что
BLANK = (0.0, 0.0, 0.0)


# --- узоры --------------------------------------------------------------------------------------
def _random(point, scale_x, scale_y):
    return numpy.modf(numpy.sin(point[..., :1] * scale_x + point[..., 1:2] * scale_y) * 43758.5453)[0] % 1


def _noise(point):
    cell_corner = numpy.floor(point)
    fraction = point - cell_corner
    fraction = fraction * fraction * (3 - 2 * fraction)

    def at(x, y):
        return _random(cell_corner + (x, y), 127.1, 311.7)
    low = at(0, 0) + (at(1, 0) - at(0, 0)) * fraction[..., :1]
    high = at(0, 1) + (at(1, 1) - at(0, 1)) * fraction[..., :1]
    return low + (high - low) * fraction[..., 1:2]


def _fractal(point, detail, roughness, contrast):
    total = 0
    weight = 0
    power = 1
    for _ in range(int(min(8, max(1, float(numpy.mean(detail)))))):
        total, weight = total + _noise(point) * power, weight + power
        power, point = power * roughness, point * 2 + 17.3
    return numpy.clip((total / numpy.maximum(weight, 1e-4) - .5) * contrast + .5, 0, 1)


def _voronoi(point, randomness):
    cell_corner = numpy.floor(point)
    near = 8.0
    for y in (-1, 0, 1):
        for x in (-1, 0, 1):
            cell = cell_corner + (x, y)
            spot = numpy.concatenate([_random(cell, 127.1, 311.7), _random(cell, 269.5, 183.3)], 2)
            near = numpy.minimum(near, numpy.linalg.norm(numpy.array((x, y)) + .5 + (spot - .5) * randomness - (point - cell_corner), axis=2, keepdims=True))
    return near


class Textures:
    """Картинки проекта, уменьшенные. Один и тот же файл читается один раз."""

    def __init__(self):
        self.known = {}

    def get(self, path, size=128):
        try:
            stamp = Path(path).stat().st_mtime_ns
        except OSError:
            return None
        key = str(path)
        if key not in self.known or self.known[key][0] != stamp:
            image = QImage(key)
            pixels = None
            if not image.isNull():
                image = image.scaled(size, size).convertToFormat(QImage.Format.Format_RGBA8888)
                pixels = numpy.frombuffer(image.constBits().asstring(size * size * 4), numpy.uint8).reshape(size, size, 4) / 255.0
            self.known[key] = stamp, pixels
        return self.known[key][1]


class GraphPreview:
    def __init__(self, nodes, project=None, textures=None, size=SIZE, time=0.0, own=None):
        """nodes — записи одного графа; own — что материал поменял у узлов с именем."""
        self.nodes = {node_key: node for node_key, node in nodes.items() if node["type"] != "link"}
        self.wires = {tuple(node["to"]): tuple(node["from"]) for node in nodes.values() if node["type"] == "link"}
        self.project = project
        self.textures = textures or Textures()
        self.size = size
        self.time = time
        self.own = own or {}
        self.made = {}
        self.open = set()
        across = (numpy.arange(size) + .5) / size
        self.uv = numpy.stack(numpy.meshgrid(across, across), 2)
        self.ball = Ball(self.uv)

    # --- входы ------------------------------------------------------------------------------
    def fill(self, *numbers):
        return numpy.broadcast_to(numpy.array(numbers, float), (self.size, self.size, len(numbers)))

    def field(self, node, name, usual):
        value = self.nodes[node].get("values", {}).get(name, usual)
        named = self.nodes[node].get("values", {}).get("Name", "")
        return self.own.get(named, value) if named and name in ("Value", "Color", "File") else value

    def number(self, node, name, usual=0.0):
        value = self.field(node, name, usual)
        return self.fill(float(value) if isinstance(value, (int, float)) else usual)

    def wired(self, node, port):
        source = self.wires.get((node, port))
        return source if source and source[0] in self.nodes and source[0] not in self.open and len(self.open) < DEEPEST else None

    def get(self, node, port, usual=0.0, channels=None):
        """Что пришло на вход; без провода — число, вписанное у ноды, а если и его нет — usual."""
        source = self.wired(node, port)
        if source:
            result = self.value(*source)
        elif isinstance(self.field(node, port, None), (int, float)):
            result = self.number(node, port)
        else:
            result = usual if isinstance(usual, numpy.ndarray) else self.fill(usual)
        return grown(result, channels) if channels else result

    def value(self, node, port):
        if (node, port) not in self.made:
            self.open.add(node)
            with numpy.errstate(all="ignore"):
                make = NODES.get(self.nodes[node]["type"])
                self.made[node, port] = make(self, node, port) if make else self.fill(0)
            self.open.discard(node)
        return self.made[node, port]

    def same(self, node, *ports):
        """Входы, которые подстраиваются друг под друга: число и цвет сложить можно."""
        all_ = [self.get(node, name, usual) for name, usual in ports]
        channels = max(input_value.shape[2] for input_value in all_)
        return [grown(input_value, channels) for input_value in all_]

    def sample(self, node, data=False):
        source = self.wired(node, "Texture")
        file = self.field(source[0], "File", "") if source and self.nodes[source[0]]["type"] == "Texture" else ""
        return self.read(file, self.get(node, "UV", self.uv, 2), data)

    def read(self, file, uv, data=False):
        pixels = self.textures.get(Path(self.project) / file) if file and self.project else None
        if pixels is None:
            return self.fill(.5, .5, 1, 1) if data else self.fill(1, 1, 1, 1)
        side = len(pixels)
        at = (numpy.nan_to_num(uv) % 1 * side).astype(int) % side
        found = pixels[at[..., 1], at[..., 0]]
        return found if data else numpy.concatenate([found[..., :3] ** 2.2, found[..., 3:]], 2)

    # --- картинки -----------------------------------------------------------------------------
    def image(self, node):
        """Картинка ноды или None."""
        kind = schema.GRAPHS["shader"].get(self.nodes[node]["type"])
        if kind is None or kind.name in PLAIN:
            return None
        if kind.name == "Surface":
            return self.surface(node)
        return to_image(self.value(node, next(iter(kind.outputs))))

    def surface(self, node, above=None):
        """Шарик из этого материала. above — что материал поменял у поверхности."""
        look = {**schema.defaults(schema.GRAPHS["shader"]["Surface"].fields), **self.nodes[node].get("values", {}), **(above or {})}

        def port(name, channels, usual):
            return self.get(node, name, usual, channels) if self.wired(node, name) else usual
        glow = port("Emission", 3, self.fill(*linear(look["Emission"]))) * float(look["EmissionPower"])
        bump = port("Normal", 3, self.fill(0, 0, 1))
        return self.ball.shade(port("Color", 3, self.fill(*linear(look["Color"]))), port("Metallic", 1, self.fill(look["Metallic"])), port("Roughness", 1, self.fill(look["Roughness"])),
                          glow, port("Alpha", 1, self.fill(look["Alpha"])) if look["Blend"] != "Opaque" else self.fill(1), bump, look["Style"])


# --- ноды: (граф, нода, выход) -> значение --------------------------------------------------------
def _two(code, default_a=0.0, default_b=0.0):
    return lambda graph, node, _out: code(*graph.same(node, ("A", default_a), ("B", default_b)))


def _one(code):
    return lambda graph, node, _out: code(graph.get(node, "X"))


def _three(code, *ports):
    return lambda graph, node, _out: code(*graph.same(node, *ports))


def _length(values):
    return numpy.linalg.norm(values, axis=2, keepdims=True)


def _lerp(graph, node, _out):
    start, end = graph.same(node, ("A", 0.0), ("B", 1.0))
    return start + (end - start) * graph.get(node, "T", .5, 1)


def _dots(graph, node, port):
    return graph.get(node, port, graph.fill(*BLANK), 3)


def _tiling(graph, node, _out):
    def pair(x, y, usual):
        return numpy.concatenate([graph.get(node, x, usual, 1), graph.get(node, y, usual, 1)], 2)
    return graph.get(node, "UV", graph.uv, 2) * pair("X", "Y", 1.0) + pair("ScrollX", "ScrollY", 0.0) * graph.time


def _sample(graph, node, out):
    found = graph.sample(node)
    return found[..., 3:] if out == "Alpha" else found[..., :3]


def _bump(graph, node, _out):
    normal = graph.sample(node, True)[..., :3] * 2 - 1
    strength = graph.get(node, "Strength", 1.0, 1)
    return numpy.concatenate([normal[..., :2] * strength, normal[..., 2:]], 2)


def _combine(graph, node, out):
    return numpy.concatenate([graph.get(node, channel, 0.0, 1) for channel in ("RG" if out == "RG" else "RGB")], 2)


NODES = {
    "Reroute": lambda graph, node, _out: graph.get(node, "In"),               # перегиб: то, что пришло (картинки у него нет, у тех, кто после, — есть)
    "Comment": lambda graph, _n, _out: graph.fill(0),
    "Float": lambda graph, node, output: graph.number(node, "Value", 1.0), "Time": lambda graph, node, output: graph.fill(graph.time), "Vector2": lambda graph, node, output: graph.fill(float(graph.field(node, "X", 0)), float(graph.field(node, "Y", 0))),
    "Color": lambda graph, node, output: graph.fill(*linear(graph.field(node, "Color", "#ffffff"))), "UV": lambda graph, node, output: graph.uv,
    "WorldPosition": lambda graph, node, output: graph.ball.normal, "WorldNormal": lambda graph, node, output: graph.ball.normal, "ViewDirection": lambda graph, node, output: graph.fill(0, 0, 1),
    "Texture": lambda graph, node, output: graph.read(graph.field(node, "File", ""), graph.uv)[..., :3], "SampleTexture": _sample, "SampleNormal": _bump, "Tiling": _tiling,
    "Add": _two(numpy.add), "Subtract": _two(numpy.subtract), "Multiply": _two(numpy.multiply, 0.0, 1.0), "MultiplyFloat": _two(numpy.multiply, 0.0, 1.0), "Divide": _two(numpy.divide, 0.0, 1.0),
    "Power": _two(lambda left, right: numpy.maximum(left, 1e-5) ** right, 0.0, 1.0), "Min": _two(numpy.minimum), "Max": _two(numpy.maximum), "Step": _two(lambda left, right: (left >= right) * 1.0, 0.0, .5), "Lerp": _lerp,
    "Sine": _one(numpy.sin), "Cosine": _one(numpy.cos), "Saturate": _one(lambda values: numpy.clip(values, 0, 1)), "OneMinus": _one(lambda values: 1 - values), "Abs": _one(numpy.abs), "Floor": _one(numpy.floor),
    "Fraction": _one(lambda values: values - numpy.floor(values)), "Negate": _one(numpy.negative), "Normalize": _one(lambda values: values / numpy.maximum(_length(values), 1e-5)),
    "Clamp": _three(numpy.clip, ("X", 0.0), ("Min", 0.0), ("Max", 1.0)),
    "Smoothstep": _three(lambda x, low, high: (lambda fraction: fraction * fraction * (3 - 2 * fraction))(numpy.clip((x - low) / numpy.where(high == low, 1e-5, high - low), 0, 1)), ("X", 0.0), ("Min", 0.0), ("Max", 1.0)),
    "Dot": lambda graph, node, output: numpy.sum(_dots(graph, node, "A") * graph.get(node, "B", graph.fill(0, 1, 0), 3), 2, keepdims=True), "Distance": lambda graph, node, output: _length(_dots(graph, node, "A") - _dots(graph, node, "B")),
    "Length": lambda graph, node, output: _length(_dots(graph, node, "X")), "Split": lambda graph, node, output: _dots(graph, node, "X")[..., "RGB".index(output):"RGB".index(output) + 1], "Combine": _combine,
    "Noise": lambda graph, node, output: _fractal(graph.get(node, "UV", graph.uv, 2) * graph.get(node, "Scale", 10.0, 1), graph.get(node, "Detail", 1.0, 1), graph.get(node, "Roughness", .5, 1), graph.get(node, "Contrast", 1.0, 1)),
    "Voronoi": lambda graph, node, output: _voronoi(graph.get(node, "UV", graph.uv, 2) * graph.get(node, "Scale", 5.0, 1), graph.get(node, "Randomness", 1.0, 1)),
    "Checker": lambda graph, node, output: (numpy.sum(numpy.floor(graph.get(node, "UV", graph.uv, 2) * graph.get(node, "Scale", 4.0, 1)), 2, keepdims=True) * .5 % 1) * 2,
    "Fresnel": lambda graph, node, output: numpy.clip(1 - graph.ball.normal[..., 2:], 0, 1) ** numpy.maximum(graph.get(node, "Power", 3.0, 1), .001),
    "Parallax": lambda graph, node, output: graph.get(node, "UV", graph.uv, 2), "Refraction": lambda graph, node, output: graph.get(node, "UV", graph.uv, 2),
    "InstanceData": lambda graph, node, output: graph.fill(*BLANK) if output == "RGB" else graph.fill(0), "TerrainLayers": lambda graph, node, output: graph.fill(1 if output == "Layer1" else 0), "SceneColor": lambda graph, node, output: graph.fill(.2, .2, .2), "SceneDepth": lambda graph, node, output: graph.fill(0),
}
