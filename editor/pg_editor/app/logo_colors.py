"""Лого в цветах темы (её просьба 10.12: «фон картинки чисто перекрасить можно?»). Logo.png — три цвета: фиолетовый шестиугольник,
белое кольцо, золотая звезда; края сглажены их смесью. Каждый пиксель раскладывается на доли этих трёх цветов, и фиолетовая
доля берёт цвет темы — края остаются гладкими, кольцо и звезда не меняются."""
import numpy
from PyQt6.QtGui import QColor, QImage, QPixmap

PURPLE = (130, 67, 199)
WHITE = (255, 255, 255)
GOLD = (255, 209, 0)
_BASIS = numpy.array([PURPLE, WHITE, GOLD], dtype=numpy.float64).T / 255         # столбцы — три цвета лого
_UNMIX = numpy.linalg.inv(_BASIS)


def main_colour(theme):
    """Цвет лого и свечения: главный цвет темы. Он почти как золотая звезда (Sunset Shimmer) — второй, иначе звезду не видно.
    Второй цвет у тем случайный (у Canterlot розовый при зелёной теме), поэтому он — только запасной (её 10.12)."""
    first = QColor(theme.get("accent", "#8243c7"))
    second = QColor(theme.get("accent2", "#8243c7"))
    gold = QColor(*GOLD)
    near = abs(first.hueF() - gold.hueF()) < .03 and first.saturationF() > .5
    return second if near else first


def recoloured(pixmap, color):
    """Тот же рисунок, только фиолетовое — цветом color (QColor или «#rrggbb»)."""
    image = pixmap.toImage().convertToFormat(QImage.Format.Format_RGBA8888)
    width = image.width()
    height = image.height()
    raw = numpy.frombuffer(image.constBits().asstring(image.sizeInBytes()), dtype=numpy.uint8).reshape(height, image.bytesPerLine())
    pixels = raw[:, :width * 4].reshape(height, width, 4).astype(numpy.float64)
    parts = numpy.clip(pixels[..., :3] / 255 @ _UNMIX.T, 0, None)                # доли фиолетового, белого, золотого
    target = QColor(color)
    basis = _BASIS.copy()
    basis[:, 0] = (target.redF(), target.greenF(), target.blueF())
    rgb = numpy.clip(parts @ basis.T * 255, 0, 255)
    out = numpy.dstack([rgb, pixels[..., 3]]).astype(numpy.uint8).copy()
    made = QImage(out.tobytes(), width, height, width * 4, QImage.Format.Format_RGBA8888).copy()
    return QPixmap.fromImage(made)
