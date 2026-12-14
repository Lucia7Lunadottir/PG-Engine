"""Маленькие картинки для Shader Graph: что выходит из каждой ноды. Считает процессор, движок не нужен.

Формулы те же, что в ShaderGraph.cs и PgGraphBase.sdsl. Новая нода = строка в NODES.
Значение — массив чисел [высота, ширина, 1…4]: по одному на каждую точку картинки.
"""
from pathlib import Path

import numpy as np
from PyQt6.QtGui import QImage

from .. import schema
from .preview_ball import Ball, grown, linear, to_image

SIZE = 64
DEEPEST = 64
PLAIN = {"Float", "Vector2", "Time", "InstanceData", "SceneDepth", "SampleVAT", "Comment", "Reroute"}     # смотреть не на что
BLANK = (0.0, 0.0, 0.0)


# --- узоры --------------------------------------------------------------------------------------
def _random(p, a, b):
    return np.modf(np.sin(p[..., :1] * a + p[..., 1:2] * b) * 43758.5453)[0] % 1


def _noise(p):
    i = np.floor(p)
    f = p - i
    f = f * f * (3 - 2 * f)

    def at(x, y):
        return _random(i + (x, y), 127.1, 311.7)
    low = at(0, 0) + (at(1, 0) - at(0, 0)) * f[..., :1]
    high = at(0, 1) + (at(1, 1) - at(0, 1)) * f[..., :1]
    return low + (high - low) * f[..., 1:2]


def _fractal(p, detail, roughness, contrast):
    total = 0
    weight = 0
    power = 1
    for _ in range(int(min(8, max(1, float(np.mean(detail)))))):
        total, weight = total + _noise(p) * power, weight + power
        power, p = power * roughness, p * 2 + 17.3
    return np.clip((total / np.maximum(weight, 1e-4) - .5) * contrast + .5, 0, 1)


def _voronoi(p, randomness):
    i = np.floor(p)
    near = 8.0
    for y in (-1, 0, 1):
        for x in (-1, 0, 1):
            cell = i + (x, y)
            spot = np.concatenate([_random(cell, 127.1, 311.7), _random(cell, 269.5, 183.3)], 2)
            near = np.minimum(near, np.linalg.norm(np.array((x, y)) + .5 + (spot - .5) * randomness - (p - i), axis=2, keepdims=True))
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
                pixels = np.frombuffer(image.constBits().asstring(size * size * 4), np.uint8).reshape(size, size, 4) / 255.0
            self.known[key] = stamp, pixels
        return self.known[key][1]


class GraphPreview:
    def __init__(self, nodes, project=None, textures=None, size=SIZE, time=0.0, own=None):
        """nodes — записи одного графа; own — что материал поменял у узлов с именем."""
        self.nodes = {i: v for i, v in nodes.items() if v["type"] != "link"}
        self.wires = {tuple(v["to"]): tuple(v["from"]) for v in nodes.values() if v["type"] == "link"}
        self.project = project
        self.textures = textures or Textures()
        self.size = size
        self.time = time
        self.own = own or {}
        self.made = {}
        self.open = set()
        across = (np.arange(size) + .5) / size
        self.uv = np.stack(np.meshgrid(across, across), 2)
        self.ball = Ball(self.uv)

    # --- входы ------------------------------------------------------------------------------
    def fill(self, *numbers):
        return np.broadcast_to(np.array(numbers, float), (self.size, self.size, len(numbers)))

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

    def get(self, node, port, usual=0.0, k=None):
        """Что пришло на вход; без провода — число, вписанное у ноды, а если и его нет — usual."""
        source = self.wired(node, port)
        if source:
            a = self.value(*source)
        elif isinstance(self.field(node, port, None), (int, float)):
            a = self.number(node, port)
        else:
            a = usual if isinstance(usual, np.ndarray) else self.fill(usual)
        return grown(a, k) if k else a

    def value(self, node, port):
        if (node, port) not in self.made:
            self.open.add(node)
            with np.errstate(all="ignore"):
                make = NODES.get(self.nodes[node]["type"])
                self.made[node, port] = make(self, node, port) if make else self.fill(0)
            self.open.discard(node)
        return self.made[node, port]

    def same(self, node, *ports):
        """Входы, которые подстраиваются друг под друга: число и цвет сложить можно."""
        all_ = [self.get(node, name, usual) for name, usual in ports]
        k = max(a.shape[2] for a in all_)
        return [grown(a, k) for a in all_]

    def sample(self, node, data=False):
        source = self.wired(node, "Texture")
        file = self.field(source[0], "File", "") if source and self.nodes[source[0]]["type"] == "Texture" else ""
        return self.read(file, self.get(node, "UV", self.uv, 2), data)

    def read(self, file, uv, data=False):
        pixels = self.textures.get(Path(self.project) / file) if file and self.project else None
        if pixels is None:
            return self.fill(.5, .5, 1, 1) if data else self.fill(1, 1, 1, 1)
        side = len(pixels)
        at = (np.nan_to_num(uv) % 1 * side).astype(int) % side
        found = pixels[at[..., 1], at[..., 0]]
        return found if data else np.concatenate([found[..., :3] ** 2.2, found[..., 3:]], 2)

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

        def port(name, k, usual):
            return self.get(node, name, usual, k) if self.wired(node, name) else usual
        glow = port("Emission", 3, self.fill(*linear(look["Emission"]))) * float(look["EmissionPower"])
        bump = port("Normal", 3, self.fill(0, 0, 1))
        return self.ball.shade(port("Color", 3, self.fill(*linear(look["Color"]))), port("Metallic", 1, self.fill(look["Metallic"])), port("Roughness", 1, self.fill(look["Roughness"])),
                          glow, port("Alpha", 1, self.fill(look["Alpha"])) if look["Blend"] != "Opaque" else self.fill(1), bump, look["Style"])


# --- ноды: (граф, нода, выход) -> значение --------------------------------------------------------
def _two(code, a=0.0, b=0.0):
    return lambda g, n, _out: code(*g.same(n, ("A", a), ("B", b)))


def _one(code):
    return lambda g, n, _out: code(g.get(n, "X"))


def _three(code, *ports):
    return lambda g, n, _out: code(*g.same(n, *ports))


def _length(a):
    return np.linalg.norm(a, axis=2, keepdims=True)


def _lerp(g, n, _out):
    a, b = g.same(n, ("A", 0.0), ("B", 1.0))
    return a + (b - a) * g.get(n, "T", .5, 1)


def _dots(g, n, port):
    return g.get(n, port, g.fill(*BLANK), 3)


def _tiling(g, n, _out):
    def pair(x, y, usual):
        return np.concatenate([g.get(n, x, usual, 1), g.get(n, y, usual, 1)], 2)
    return g.get(n, "UV", g.uv, 2) * pair("X", "Y", 1.0) + pair("ScrollX", "ScrollY", 0.0) * g.time


def _sample(g, n, out):
    found = g.sample(n)
    return found[..., 3:] if out == "Alpha" else found[..., :3]


def _bump(g, n, _out):
    a = g.sample(n, True)[..., :3] * 2 - 1
    k = g.get(n, "Strength", 1.0, 1)
    return np.concatenate([a[..., :2] * k, a[..., 2:]], 2)


def _combine(g, n, out):
    return np.concatenate([g.get(n, c, 0.0, 1) for c in ("RG" if out == "RG" else "RGB")], 2)


NODES = {
    "Reroute": lambda g, n, _out: g.get(n, "In"),               # перегиб: то, что пришло (картинки у него нет, у тех, кто после, — есть)
    "Comment": lambda g, _n, _out: g.fill(0),
    "Float": lambda g, n, o: g.number(n, "Value", 1.0), "Time": lambda g, n, o: g.fill(g.time), "Vector2": lambda g, n, o: g.fill(float(g.field(n, "X", 0)), float(g.field(n, "Y", 0))),
    "Color": lambda g, n, o: g.fill(*linear(g.field(n, "Color", "#ffffff"))), "UV": lambda g, n, o: g.uv,
    "WorldPosition": lambda g, n, o: g.ball.normal, "WorldNormal": lambda g, n, o: g.ball.normal, "ViewDirection": lambda g, n, o: g.fill(0, 0, 1),
    "Texture": lambda g, n, o: g.read(g.field(n, "File", ""), g.uv)[..., :3], "SampleTexture": _sample, "SampleNormal": _bump, "Tiling": _tiling,
    "Add": _two(np.add), "Subtract": _two(np.subtract), "Multiply": _two(np.multiply, 0.0, 1.0), "MultiplyFloat": _two(np.multiply, 0.0, 1.0), "Divide": _two(np.divide, 0.0, 1.0),
    "Power": _two(lambda a, b: np.maximum(a, 1e-5) ** b, 0.0, 1.0), "Min": _two(np.minimum), "Max": _two(np.maximum), "Step": _two(lambda a, b: (a >= b) * 1.0, 0.0, .5), "Lerp": _lerp,
    "Sine": _one(np.sin), "Cosine": _one(np.cos), "Saturate": _one(lambda a: np.clip(a, 0, 1)), "OneMinus": _one(lambda a: 1 - a), "Abs": _one(np.abs), "Floor": _one(np.floor),
    "Fraction": _one(lambda a: a - np.floor(a)), "Negate": _one(np.negative), "Normalize": _one(lambda a: a / np.maximum(_length(a), 1e-5)),
    "Clamp": _three(np.clip, ("X", 0.0), ("Min", 0.0), ("Max", 1.0)),
    "Smoothstep": _three(lambda x, a, b: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / np.where(b == a, 1e-5, b - a), 0, 1)), ("X", 0.0), ("Min", 0.0), ("Max", 1.0)),
    "Dot": lambda g, n, o: np.sum(_dots(g, n, "A") * g.get(n, "B", g.fill(0, 1, 0), 3), 2, keepdims=True), "Distance": lambda g, n, o: _length(_dots(g, n, "A") - _dots(g, n, "B")),
    "Length": lambda g, n, o: _length(_dots(g, n, "X")), "Split": lambda g, n, o: _dots(g, n, "X")[..., "RGB".index(o):"RGB".index(o) + 1], "Combine": _combine,
    "Noise": lambda g, n, o: _fractal(g.get(n, "UV", g.uv, 2) * g.get(n, "Scale", 10.0, 1), g.get(n, "Detail", 1.0, 1), g.get(n, "Roughness", .5, 1), g.get(n, "Contrast", 1.0, 1)),
    "Voronoi": lambda g, n, o: _voronoi(g.get(n, "UV", g.uv, 2) * g.get(n, "Scale", 5.0, 1), g.get(n, "Randomness", 1.0, 1)),
    "Checker": lambda g, n, o: (np.sum(np.floor(g.get(n, "UV", g.uv, 2) * g.get(n, "Scale", 4.0, 1)), 2, keepdims=True) * .5 % 1) * 2,
    "Fresnel": lambda g, n, o: np.clip(1 - g.ball.normal[..., 2:], 0, 1) ** np.maximum(g.get(n, "Power", 3.0, 1), .001),
    "Parallax": lambda g, n, o: g.get(n, "UV", g.uv, 2), "Refraction": lambda g, n, o: g.get(n, "UV", g.uv, 2),
    "InstanceData": lambda g, n, o: g.fill(*BLANK) if o == "RGB" else g.fill(0), "TerrainLayers": lambda g, n, o: g.fill(1 if o == "Layer1" else 0), "SceneColor": lambda g, n, o: g.fill(.2, .2, .2), "SceneDepth": lambda g, n, o: g.fill(0),
}
