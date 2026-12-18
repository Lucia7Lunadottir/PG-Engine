"""Что превью материала дорисовывает поверх шарика: мех и контур (её 11.12: «новые свойства не показывают
превью у материалов»). Как в игре — Fur/FurShells.cs и контур Materials.Contour, — но картинкой на процессоре."""
import numpy

from .preview_ball import linear


def _noise(shape, cells, seed=7):
    """Свой случайный волосок на каждую клетку: cells клеток поперёк картинки. Одинаковый при каждом рисовании."""
    height, width = shape
    grid = numpy.random.default_rng(seed).random((cells, cells))
    y, x = numpy.mgrid[0:height, 0:width]
    return grid[y * cells // height, x * cells // width][..., None]


def _tips(normal, count=160, seed=11):
    """Длина кончика по краю: свой волосок на каждый угол — край шарика рваный, как мех."""
    angle = (numpy.arctan2(normal[..., 1], normal[..., 0]) / (2 * numpy.pi) + .5) * count
    tips = numpy.random.default_rng(seed).random(count)
    return tips[numpy.clip(angle.astype(int), 0, count - 1)][..., None]


class LookExtras:
    """look — значения материала (как в .pgmat, с запасными), read(путь) — картинка по развёртке шарика или None."""

    def __init__(self, look, ball, read):
        self.look = look
        self.ball = ball
        self.read = read

    def apply(self, color, alpha):
        if self.look.get("Style") == "Fur" and float(self.look.get("FurLength", 0)) > 0:
            color, alpha = self._fur(color, alpha)
        if float(self.look.get("Outline", 0) or 0) > 0:
            color, alpha = self._outline(color, alpha)
        return color, alpha

    def _fur(self, color, alpha):
        look = self.look
        radius = self.ball.radius
        cells = int(numpy.clip(numpy.sqrt(float(look["FurDensity"])) * 2, 12, 64))           # гуще мех — мельче волоски
        strand = _noise(color.shape[:2], cells)
        length = numpy.clip(float(look["FurLength"]) * 1.5, .03, .25)                    # метры → доля шарика
        mask = self.read(look.get("FurMask", "")) if look.get("FurMask") else None
        if mask is not None:
            length = length * mask[..., :1]
        thin = strand < float(look["FurThickness"])                                    # волосок или просвет между ними
        root = 1 - float(look["FurShade"]) * (1 - strand) * .8                         # у корня темнее
        color = numpy.where(thin, color * root, color * (1 - float(look["FurShade"]) * .6))
        edge = radius > 1 - length * _tips(self.ball.normal)                                # у каждого угла свой кончик: рваный край
        return color, numpy.where(edge, 0, alpha)

    def _outline(self, color, alpha):
        width = numpy.clip(float(self.look["Outline"]) * 4, .02, .2)
        ring = (self.ball.radius > 1 - width) & (alpha > 0)
        return numpy.where(ring, linear(self.look.get("OutlineColor", "#000000")), color), alpha
