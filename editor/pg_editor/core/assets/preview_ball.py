"""Шарик для превью материала и перевод чисел в картинку. Значение — массив [высота, ширина, 1…4]."""
import numpy as np
from PyQt6.QtGui import QColor, QImage


def linear(color):
    """#rrggbb -> три числа, с которыми считает видеокарта."""
    c = QColor(color)
    return np.array([c.redF(), c.greenF(), c.blueF()]) ** 2.2


def grown(a, k):
    """То же значение, но из k чисел: одно повторяется, лишние отбрасываются."""
    have = a.shape[2]
    if have == k:
        return a
    if have == 1:
        return np.repeat(a, k, 2)
    return a[..., :k] if have > k else np.concatenate([a, np.zeros((*a.shape[:2], k - have))], 2)


def to_image(a, alpha=None):
    a = np.nan_to_num(grown(a, 3) if a.shape[2] != 2 else grown(a, 3), nan=0, posinf=1, neginf=0)
    pixels = np.ones((*a.shape[:2], 4), np.uint8) * 255
    pixels[..., :3] = np.clip(np.clip(a, 0, 1) ** (1 / 2.2) * 255 + .5, 0, 255)
    if alpha is not None:
        pixels[..., 3] = np.clip(alpha, 0, 1)[..., 0] * 255
    data = pixels.tobytes()
    return QImage(data, a.shape[1], a.shape[0], a.shape[1] * 4, QImage.Format.Format_RGBA8888).copy()


class Ball:
    """Шар, на который смотрим прямо: его нормали и свет на нём."""

    def __init__(self, uv):
        x = uv[..., 0] * 2 - 1
        y = 1 - uv[..., 1] * 2
        self.inside = (x * x + y * y <= 1)[..., None]
        self.normal = np.stack([x, y, np.sqrt(np.clip(1 - x * x - y * y, 0, 1))], 2)

    def shade(self, color, metallic, roughness, glow, alpha, bump, style):
        return to_image(*self.lit(color, metallic, roughness, glow, alpha, bump, style))

    @property
    def radius(self):
        """Расстояние от середины шарика: 0 — центр, 1 — край."""
        return np.sqrt(np.sum(self.normal[..., :2] ** 2, axis=2, keepdims=True))

    def lit(self, color, metallic, roughness, glow, alpha, bump, style):
        """Цвет и прозрачность шарика массивами — их ещё можно дорисовать (мех, контур), потом to_image."""
        n = self.normal.copy()
        n[..., :2] += bump[..., :2]
        n /= np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-4)
        sun = np.array([-.45, .65, .6]) / np.linalg.norm([-.45, .65, .6])
        facing = np.clip((n @ sun)[..., None], 0, 1)
        if style == "Toon":
            facing = np.where(facing > .35, .9, .35)
        shine = np.clip((n @ ((sun + (0, 0, 1)) / np.linalg.norm(sun + (0, 0, 1))))[..., None], 0, 1) ** (2 / np.clip(roughness, .05, 1) ** 3) * (1 - roughness) * .4
        sky = .15 + .2 * (n[..., 1:2] * .5 + .5)
        lit = color if style == "Unlit" else color * (1 - metallic * .6) * (facing + sky) + shine * (1 - metallic + color * metallic)
        return lit + glow, np.where(self.inside, alpha, 0) * np.ones_like(self.normal[..., :1])
