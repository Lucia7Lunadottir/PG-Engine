"""Шарик для превью материала и перевод чисел в картинку. Значение — массив [высота, ширина, 1…4]."""
import numpy
from PyQt6.QtGui import QColor, QImage


def linear(color):
    """#rrggbb -> три числа, с которыми считает видеокарта."""
    pixel_color = QColor(color)
    return numpy.array([pixel_color.redF(), pixel_color.greenF(), pixel_color.blueF()]) ** 2.2


def grown(values, channels):
    """То же значение, но из k чисел: одно повторяется, лишние отбрасываются."""
    have = values.shape[2]
    if have == channels:
        return values
    if have == 1:
        return numpy.repeat(values, channels, 2)
    return values[..., :channels] if have > channels else numpy.concatenate([values, numpy.zeros((*values.shape[:2], channels - have))], 2)


def to_image(values, alpha=None):
    values = numpy.nan_to_num(grown(values, 3) if values.shape[2] != 2 else grown(values, 3), nan=0, posinf=1, neginf=0)
    pixels = numpy.ones((*values.shape[:2], 4), numpy.uint8) * 255
    pixels[..., :3] = numpy.clip(numpy.clip(values, 0, 1) ** (1 / 2.2) * 255 + .5, 0, 255)
    if alpha is not None:
        pixels[..., 3] = numpy.clip(alpha, 0, 1)[..., 0] * 255
    data = pixels.tobytes()
    return QImage(data, values.shape[1], values.shape[0], values.shape[1] * 4, QImage.Format.Format_RGBA8888).copy()


class Ball:
    """Шар, на который смотрим прямо: его нормали и свет на нём."""

    def __init__(self, uv):
        x = uv[..., 0] * 2 - 1
        y = 1 - uv[..., 1] * 2
        self.inside = (x * x + y * y <= 1)[..., None]
        self.normal = numpy.stack([x, y, numpy.sqrt(numpy.clip(1 - x * x - y * y, 0, 1))], 2)

    def shade(self, color, metallic, roughness, glow, alpha, bump, style):
        return to_image(*self.lit(color, metallic, roughness, glow, alpha, bump, style))

    @property
    def radius(self):
        """Расстояние от середины шарика: 0 — центр, 1 — край."""
        return numpy.sqrt(numpy.sum(self.normal[..., :2] ** 2, axis=2, keepdims=True))

    def lit(self, color, metallic, roughness, glow, alpha, bump, style):
        """Цвет и прозрачность шарика массивами — их ещё можно дорисовать (мех, контур), потом to_image."""
        normal = self.normal.copy()
        normal[..., :2] += bump[..., :2]
        normal /= numpy.maximum(numpy.linalg.norm(normal, axis=2, keepdims=True), 1e-4)
        sun = numpy.array([-.45, .65, .6]) / numpy.linalg.norm([-.45, .65, .6])
        facing = numpy.clip((normal @ sun)[..., None], 0, 1)
        if style == "Toon":
            facing = numpy.where(facing > .35, .9, .35)
        shine = numpy.clip((normal @ ((sun + (0, 0, 1)) / numpy.linalg.norm(sun + (0, 0, 1))))[..., None], 0, 1) ** (2 / numpy.clip(roughness, .05, 1) ** 3) * (1 - roughness) * .4
        sky = .15 + .2 * (normal[..., 1:2] * .5 + .5)
        lit = color if style == "Unlit" else color * (1 - metallic * .6) * (facing + sky) + shine * (1 - metallic + color * metallic)
        return lit + glow, numpy.where(self.inside, alpha, 0) * numpy.ones_like(self.normal[..., :1])
