"""Частицы Unity (Particle System) -> наш ParticleSystem.

Чего у нас нет, то называется в lost: что потеряно при переводе.
"""
import math

from .. import schema
from .unity_yaml import link, number, vector

EARTH = 9.81
MOST = 20_000
SHAPES = {0: "Sphere", 1: "Sphere", 2: "Hemisphere", 3: "Hemisphere", 4: "Cone", 5: "Box", 7: "Cone", 8: "Cone", 9: "Cone", 10: "Circle", 11: "Circle", 12: "Edge", 15: "Box", 16: "Box", 17: "Circle", 18: "Box"}
RENDERS = {1: "Stretched", 2: "Horizontal", 4: "Mesh"}
CURVE = 1
TWO_CURVES = 2
TWO_NUMBERS = 3


class Value:
    """Число Unity: одно, два (между ними случайно) или кривая."""

    def __init__(self, raw):
        self.raw = raw if isinstance(raw, dict) else {}
        self.kind = int(number(self.raw.get("minMaxState")))
        self.scalar = number(self.raw.get("scalar"))

    def keys(self):
        curve = self.raw.get("maxCurve")
        found = curve.get("m_Curve") if isinstance(curve, dict) else None
        return [(number(k.get("time")), number(k.get("value"))) for k in found or () if isinstance(k, dict)]

    @property
    def range(self):
        """(меньшее по модулю, большее по модулю)."""
        if self.kind == TWO_NUMBERS:
            low = number(self.raw.get("minScalar"))
            high = self.scalar
        elif self.kind in (CURVE, TWO_CURVES) and (keys := self.keys()):
            high = low = self.scalar * max((v for _t, v in keys), key=abs)
        else:
            low = high = self.scalar
        return sorted((low, high), key=abs)

    @property
    def top(self):
        return self.range[1]

    @property
    def average(self):
        return sum(self.range) / 2

    def spread(self, most):
        """На какую долю меньше бывает."""
        low, high = self.range
        return 0.0 if high == 0 else min(most, max(0.0, 1 - low / high))


def _on(module):
    return isinstance(module, dict) and number(module.get("enabled")) > .5


def _module(raw, name):
    return raw[name] if isinstance(raw.get(name), dict) else {}


# --- цвет ----------------------------------------------------------------------------------------
def _gradient(raw):
    """Градиент Unity: [(время, (r, g, b))] и [(время, прозрачность)]."""
    raw = raw if isinstance(raw, dict) else {}

    def keys(count, prefix, pick):
        found = [(number(raw.get(f"{prefix}{n}")) / 65535, pick(raw.get(f"key{n}"))) for n in range(int(min(8, max(1, number(raw.get(count), 2)))))]
        return sorted(found, key=lambda k: k[0])
    return keys("m_NumColorKeys", "ctime", lambda k: vector(k, "rgb", 1.0)), keys("m_NumAlphaKeys", "atime", lambda k: vector(k, "a", 1.0)[0])


def _colors(raw):
    """То же для поля цвета: один цвет, градиент или случайный между двумя."""
    raw = raw if isinstance(raw, dict) else {}
    if int(number(raw.get("minMaxState"))) in (1, 3, 4):
        return _gradient(raw.get("maxGradient"))
    r, g, b, a = vector(raw.get("maxColor"), "rgba", 1.0)
    return [(0.0, [r, g, b])], [(0.0, a)]


def _mixed(keys, time, mix):
    for (ta, a), (tb, b) in zip(keys, keys[1:]):
        if ta <= time <= tb:
            return mix(a, b, (time - ta) / (tb - ta) if tb > ta else 1.0)
    return keys[0][1] if time <= keys[0][0] else keys[-1][1]


def linear(c):
    """Цвет, каким его видит глаз, -> сколько в нём света."""
    return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4


def seen(c):
    c = min(1.0, max(0.0, c))
    return c * 12.92 if c <= .0031308 else 1.055 * c ** (1 / 2.4) - .055


def colors(start, over, tint=(1.0, 1.0, 1.0, 1.0)):
    """(наш градиент, яркость). start — цвет при рождении, over — градиент по жизни или None, tint — цвет материала, в количестве света."""
    rgb, alpha = over or ([(0.0, [1.0, 1.0, 1.0])], [(0.0, 1.0)])
    born = start[0][0][1]
    solid = start[1][0][1]
    result = []
    for time in sorted({0.0, 1.0, *(t for t, _v in rgb), *(t for t, _v in alpha)}):
        color = _mixed(rgb, time, lambda a, b, k: [x + (y - x) * k for x, y in zip(a, b)])
        result.append((time, [linear(c) * linear(s) * t for c, s, t in zip(color, born, tint)], _mixed(alpha, time, lambda a, b, k: a + (b - a) * k) * solid * tint[3]))
    glow = max(1.0, *(c for _t, color, _a in result for c in color))
    return [[round(t, 4), "#" + "".join(f"{round(255 * seen(c / glow)):02x}" for c in color), round(min(1.0, max(0.0, a)), 4)] for t, color, a in result], round(glow, 3)


# --- сам источник ------------------------------------------------------------------------------------
def _emission(raw, result, lost):
    module = _module(raw, "EmissionModule")
    if not _on(module):
        result["Rate"] = 0.0
        return
    rate = Value(module.get("rateOverTime"))
    bursts = [b for b in module.get("m_Bursts") or () if isinstance(b, dict)]
    result["RateOverDistance"] = max(0.0, Value(module.get("rateOverDistance")).top)
    count = sum(Value(b.get("countCurve")).top * max(1.0, number(b.get("cycleCount"), 1)) for b in bursts)
    if rate.top > 0 or not bursts:
        result["Rate"] = max(0.0, rate.average)
        if bursts:
            lost.add("bursts")
    else:
        result["Emission"], result["Count"] = "Burst", int(min(MOST, max(1, round(count))))


def _birth(raw, result):
    first = _module(raw, "InitialModule")
    for field, spread, name, most in (("Lifetime", "LifetimeSpread", "startLifetime", .95), ("Speed", "SpeedSpread", "startSpeed", 1.0), ("StartSize", "SizeSpread", "startSize", .95)):
        value = Value(first.get(name))
        result[field], result[spread] = value.top, value.spread(most)
    result["Lifetime"] = min(60.0, max(.01, result["Lifetime"]))
    result["MaxParticles"] = int(min(MOST, max(1, number(first.get("maxNumParticles"), 1000))))
    result["RandomRotation"] = abs(Value(first.get("startRotation")).range[1] - Value(first.get("startRotation")).range[0]) > .1
    result["Gravity"] = Value(first.get("gravityModifier")).average * EARTH
    return first


def _shape(raw, result, lost):
    """Возвращает (место, поворот) источника внутри объекта."""
    module = _module(raw, "ShapeModule")
    if not _on(module):
        result.update(Shape="Cone", Radius=0.0, Angle=0.0)
        return [0.0] * 3, [0.0] * 3
    kind = int(number(module.get("type")))
    scale = [abs(n) for n in vector(module.get("m_Scale"), default=1.0)]
    if kind not in SHAPES:
        lost.add("mesh shape")
    radius = module.get("radius")
    radius = number(radius.get("value") if isinstance(radius, dict) else radius, 1.0) * max(scale)
    result["Shape"] = SHAPES.get(kind, "Sphere")
    if kind == 10 and number(module.get("radiusThickness"), 1) > .3:
        result["Shape"] = "Disk"
    result["Radius"] = max(scale) / 2 if result["Shape"] == "Box" else max(0.0, radius)
    result["Angle"] = 0.0 if result["Shape"] == "Box" else min(180.0, max(0.0, number(module.get("angle"), 25)))
    return vector(module.get("m_Position")), vector(module.get("m_Rotation"))


def _motion(raw, result, lost):
    if _on(module := _module(raw, "VelocityModule")):
        x, y, z = (Value(module.get(n)).average for n in "xyz")
        result["Wind"] = [x, y, -z]
        result["Orbit"] = math.degrees(Value(module.get("orbitalY")).average)
        if any(Value(module.get(n)).top for n in ("orbitalX", "orbitalZ", "radial")):
            lost.add("orbital velocity")
    if _on(module := _module(raw, "ForceModule")):
        result["Gravity"] -= Value(module.get("y")).average
        if Value(module.get("x")).top or Value(module.get("z")).top:
            lost.add("force")
    if _on(module := _module(raw, "ClampVelocityModule")):
        result["Drag"] = max(0.0, Value(module.get("drag")).average)
        if number(module.get("dampen")) > 0:
            result["SpeedLimit"] = max(0.0, Value(module.get("magnitude")).top)
    if _on(module := _module(raw, "NoiseModule")):
        result["Turbulence"] = abs(Value(module.get("strength")).average) / 2
        result["TurbulenceScale"] = max(.01, number(module.get("frequency"), .5) * 2)


def _over_life(raw, result):
    if _on(module := _module(raw, "SizeModule")):
        curve = Value(module.get("curve"))
        result["SizeOverLife"] = [[min(1.0, max(0.0, t)), v * curve.scalar] for t, v in curve.keys()] or [[0.0, curve.scalar]]
    else:
        result["SizeOverLife"] = [[0.0, 1.0], [1.0, 1.0]]
    if _on(module := _module(raw, "RotationModule")):
        result["Spin"] = math.degrees(Value(module.get("curve")).average)
    if _on(module := _module(raw, "UVModule")):
        result.update({k: int(min(64, max(1, number(module.get(n), 1)))) for k, n in (("TilesX", "tilesX"), ("TilesY", "tilesY"))})
        result["Cycles"] = max(0.0, number(module.get("cycles"), 1))


def _extras(raw, result, lost):
    if _on(module := _module(raw, "CollisionModule")):
        result["Collision"] = True
        for field, name in (("Bounce", "m_Bounce"), ("Friction", "m_Dampen"), ("LifeLoss", "m_EnergyLossOnCollision")):
            result[field] = min(1.0, max(0.0, Value(module.get(name)).average))
    if _on(module := _module(raw, "TrailModule")):
        result["Trails"], result["TrailTime"] = True, min(10.0, max(.02, Value(module.get("lifetime")).average * result["Lifetime"]))
        result["TrailWidth"] = max(0.0, Value(module.get("widthOverTrail")).top)
    result["CastLight"] = _on(_module(raw, "LightsModule"))
    for name, word in (("TriggerModule", "triggers"), ("ExternalForcesModule", "external forces"), ("InheritVelocityModule", "inherited velocity")):
        if _on(_module(raw, name)):
            lost.add(word)


def children_on_death(raw):
    """Номера источников, которые срабатывают, когда частица исчезла."""
    module = _module(raw, "SubModule")
    subs = module.get("subEmitters") if _on(module) else ()
    return [link(s.get("emitter"))[0] for s in subs or () if isinstance(s, dict) and number(s.get("type")) == 2]


def convert(raw, renderer, look, lost):
    """(поля ParticleSystem, место и поворот источника). renderer — запись ParticleSystemRenderer, look — {Texture, Additive, Tint}."""
    result = schema.defaults(schema.COMPONENTS["ParticleSystem"])
    result.update(PlayOnAwake=number(raw.get("playOnAwake"), 1) > .5, Loop=number(raw.get("looping"), 1) > .5, Duration=max(.05, number(raw.get("lengthInSec"), 5)),
                  Prewarm=number(raw.get("prewarm")) > .5, Delay=max(0.0, Value(raw.get("startDelay")).average), Space="World" if number(raw.get("moveWithTransform")) == 1 else "Local")
    first = _birth(raw, result)
    _emission(raw, result, lost)
    place = _shape(raw, result, lost)
    _motion(raw, result, lost)
    _over_life(raw, result)
    _extras(raw, result, lost)
    over = _module(raw, "ColorModule")
    result["Colors"], result["Glow"] = colors(_colors(first.get("startColor")), _colors(over.get("gradient")) if _on(over) else None, look["Tint"])
    render = int(number(renderer.get("m_RenderMode")))
    result["Render"] = RENDERS.get(render, "Billboard")
    result["Stretch"] = max(0.0, number(renderer.get("m_VelocityScale"))) + (number(renderer.get("m_LengthScale")) - 1) * result["StartSize"] / max(.1, abs(result["Speed"])) if render == 1 else result["Stretch"]
    result["Stretch"] = max(0.0, result["Stretch"])
    if render == 4:
        lost.add("mesh particles")
        result["Render"] = "Billboard"
    if render == 5 or number(renderer.get("m_Enabled"), 1) < .5:
        result["Render"] = "None"           # сами частицы не рисуются: нужны только следы или дети
    result.update(Texture=look["Texture"], Blend="Additive" if look["Additive"] else "Transparent")
    return {k: round(v, 5) if isinstance(v, float) else v for k, v in result.items()}, place
