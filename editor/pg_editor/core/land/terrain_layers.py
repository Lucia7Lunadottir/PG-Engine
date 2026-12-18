"""Слои краски земли для палитры в «Свойствах»: сколько их, что за слой, добавить и убрать.

Слоёв до восьми. Поля слоя n — Layer{n}, Texture{n}, Tiling{n}, Softness{n} компонента Terrain;
сколько слоёв в палитре — LayerCount. Краска слоёв лежит в Paint (1–4) и Paint2 (5–8).
Палитра слоёв в «Свойствах» знает слои только через этот модуль.
"""
import numpy
from PyQt6.QtGui import QVector3D

from .. import schema
from . import terrain

PARTS = ("Color", "Texture", "Tiling", "Softness")          # поля одного слоя
_FIELD = {"Color": "Layer{}", "Texture": "Texture{}", "Tiling": "Tiling{}", "Softness": "Softness{}"}
USUAL = 4                                                   # столько слоёв у новой земли


def field_name(number, part):
    """Имя поля компонента: номер слоя с 1."""
    return _FIELD[part].format(number)


def count(values):
    return min(max(int(values.get("LayerCount", USUAL)), 1), terrain.LAYERS)


def _default(name):
    return next(field.default for field in schema.COMPONENTS["Terrain"] if field.name == name)


def layers_of(values):
    """[{Color, Texture, Tiling, Softness}] по порядку, сколько их в палитре."""
    return [{part: values.get(field_name(step, part), _default(field_name(step, part))) for part in PARTS} for step in range(1, count(values) + 1)]


def added(values):
    """Ещё один слой в конце палитры; восемь — больше некуда."""
    return {**values, "LayerCount": min(count(values) + 1, terrain.LAYERS)}


def removed(values, number):
    """Убрать слой number (с 1): следующие сдвигаются на его место, его краска уходит первому оставшемуся слою."""
    total = count(values)
    if total <= 1 or not 1 <= number <= total:
        return values
    result = dict(values)
    for step in range(number, terrain.LAYERS + 1):             # сдвинуть поля, последний — как у новой земли
        for part in PARTS:
            name = field_name(step, part)
            result[name] = values.get(field_name(step + 1, part), _default(name)) if step < terrain.LAYERS else _default(name)
    side = terrain.side_of(values)
    weights = terrain.Terrain(values, QVector3D()).paint.astype(int)
    gone = weights[..., number - 1].copy()
    weights = numpy.concatenate([numpy.delete(weights, number - 1, -1), numpy.zeros((side, side, 1), int)], -1)
    weights[..., 0] += gone
    result["LayerCount"] = total - 1
    return terrain.painted(result, numpy.clip(weights, 0, 255))
