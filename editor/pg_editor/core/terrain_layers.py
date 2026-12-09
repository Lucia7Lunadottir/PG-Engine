"""Слои краски земли для палитры в «Свойствах»: что за слой и как поменять одно его поле.

Сейчас слоёв четыре, и лежат они полями Layer1…4, Texture1…4, Tiling1…4, Softness1…4 компонента Terrain.
Палитра (panels/inspector/terrain_pages.py) знает слои только через этот модуль.
"""
from . import terrain

PARTS = ("Color", "Texture", "Tiling", "Softness")          # поля одного слоя
_FIELD = {"Color": "Layer{}", "Texture": "Texture{}", "Tiling": "Tiling{}", "Softness": "Softness{}"}


def field_name(number, part):
    """Имя поля компонента: номер слоя с 1."""
    return _FIELD[part].format(number)


def layers_of(values):
    """[{Color, Texture, Tiling, Softness}] по порядку."""
    return [{part: values.get(field_name(n, part)) for part in PARTS} for n in range(1, terrain.LAYERS + 1)]
